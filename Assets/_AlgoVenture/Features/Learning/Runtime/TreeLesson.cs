using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlgoVenture.Features.Learning
{
    internal sealed class TreeLesson : MonoBehaviour
    {
        private const float TimeLimit = 300;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedNames = { "1x", "1.5x", "2x" };
        private ApplicationServices _services;
        private TreeLessonView _view;
        private TreeLessonRound _state;
        private TreeLessonKind _lesson;
        private string _id;
        private AudioSource _audio;
        private AudioClip _stepSound, _retrySound, _winSound;
        private Guid _attempt;
        private int _round, _seed, _mistakes, _demoPosition, _demoCount, _speed, _seconds, _selectedNode = -1;
        private int? _selectedItem;
        private TreeMove? _move;
        private int[] _route = Array.Empty<int>();
        private bool _accepted, _demo, _autoplay, _motionPaused, _ended, _timeout, _syncQueued;
        private bool _focused = true, _background, _dragging, _dragSupply;
        private int _dragItem, _pointer;
        private float _elapsed, _motion, _demoWait, _wave = -1;
        private Vector2 _lastSize;
        private string _feedback;

        internal bool IsBasics => _lesson == TreeLessonKind.Basics;
        private bool Traversal => _lesson is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
        private bool FinalRound => _round + 1 == TreeLessonRound.RoundCount(_lesson, _demo);
        private bool Paused => !_focused || _background || _view.SettingsOpen;
        private bool CanInteract => !_demo && !_ended && !_move.HasValue;
        private bool CanAct => CanInteract && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, TreeLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _lesson = lesson;
            _id = request.LessonId;
            _demo = request.Mode == LearningMode.Demo;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _stepSound = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _retrySound = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _winSound = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new TreeLessonView((RectTransform)transform, this, request.Title, heading, body, happy, encouraging, back);
            _view.SoundLabel(services.Progress.SoundEnabled);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            StartRound(0, resetClock: true);
        }

        private TreeLessonRound NewState() => TreeLessonRound.Create(_lesson, _round, _demo, new System.Random(_seed));

        private void StartRound(int round, bool resetClock)
        {
            _audio.Stop();
            _round = round;
            _seed = UnityEngine.Random.Range(0, int.MaxValue);
            _state = NewState();
            _move = null;
            _autoplay = _motionPaused = _ended = _timeout = _syncQueued = false;
            _selectedNode = -1;
            _selectedItem = null;
            _feedback = null;
            _mistakes = _demoPosition = 0;
            _wave = -1;
            _demoWait = 0;
            _seconds = -1;
            if (resetClock) { _elapsed = 0; _attempt = Guid.NewGuid(); }
            if (_demo)
            {
                var sample = NewState();
                _demoCount = 0;
                while (!sample.Finished)
                {
                    if (!sample.TryApply(sample.Expected))
                        throw new InvalidOperationException("Invalid Tree demo step.");
                    _demoCount++;
                }
            }
            CancelDrag();
            _view.Sync("");
            _view.HideResult();
            Layout();
            Clock();
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size) Layout();
            if (_view.SettingsOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true) _view.Settings(false);
            if (Paused)
            {
                CancelDrag();
                if (_audio.isPlaying) _audio.Stop();
                return;
            }
            if (_services.Navigation.IsLoading || (_demo && _motionPaused)) return;
            float delta = Time.unscaledDeltaTime;
            if (!_demo && !_ended)
            {
                _elapsed = Mathf.Min(TimeLimit, _elapsed + delta);
                Clock();
                if (_elapsed >= TimeLimit)
                {
                    _ended = _timeout = true;
                    _move = null;
                    CancelDrag();
                    Render();
                    Sound(_retrySound);
                    ShowResult();
                    return;
                }
            }

            if (_demo) delta *= Speeds[_speed];
            if (_move.HasValue)
            {
                float duration = !_accepted ? .62f : Traversal ? .85f : .58f;
                _motion = Mathf.Min(1, _motion + delta / duration);
                if (_motion >= 1) Land();
                else _view.Motion(_state, _move.Value, _route, _accepted, _motion);
            }
            else if (_wave >= 0)
            {
                _wave += delta;
                _view.Wave(_wave);
                if (_wave >= .65f) { _wave = -1; ShowResult(); }
            }
            else if (_demo && _autoplay && !_state.Finished && (_demoWait -= delta) <= 0)
                StartDemoStep(_demoPosition + 1);
        }

        internal void Node(int slot)
        {
            if (!CanAct || _dragging) return;
            if (_selectedItem.HasValue && _state.Expected.Kind != TreeMoveKind.Visit)
            {
                Attempt(Placement(slot, _selectedItem.Value));
                return;
            }
            if (!_state.Nodes.ContainsKey(slot))
            {
                if (_selectedNode >= 0) Attempt(new TreeMove(TreeMoveKind.Replace, slot, _selectedNode));
                else { _feedback = "Chọn thẻ hoặc nút trước khi đặt."; Render(); }
                return;
            }
            if (_state.Expected.Kind == TreeMoveKind.Visit)
                Attempt(new TreeMove(TreeMoveKind.Visit, slot));
            else
            {
                _selectedNode = _selectedNode == slot ? -1 : slot;
                _feedback = null;
                _services.Audio.PlayTap();
                Render();
            }
        }

        internal void Supply(int item)
        {
            if (!CanAct || _dragging) return;
            _selectedItem = _selectedItem == item ? null : item;
            _selectedNode = -1;
            _feedback = null;
            _services.Audio.PlayTap();
            Render();
        }

        internal void RemoveSelected()
        {
            if (!CanAct) return;
            if (_selectedNode >= 0) Attempt(new TreeMove(TreeMoveKind.Remove, _selectedNode));
            else { _feedback = "Chọn nút cần tháo trước."; Render(); }
        }

        private TreeMove Placement(int slot, int item) => new TreeMove(
            _state.Expected.Kind == TreeMoveKind.Label ? TreeMoveKind.Label : TreeMoveKind.Place, slot, item);

        internal bool BeginDrag(int item, bool supply, PointerEventData input)
        {
            if (!CanAct || _dragging || (!supply && !_state.Nodes.ContainsKey(item))) return false;
            if (!supply && !Traversal && !IsBasics && _lesson != TreeLessonKind.Delete) return false;
            _dragging = true;
            _dragSupply = supply;
            _dragItem = item;
            _pointer = input.pointerId;
            Drag(input);
            return true;
        }

        internal void Drag(PointerEventData input)
        {
            if (!_dragging || _pointer != input.pointerId) return;
            _view.DragToken(_dragSupply ? _state.ItemText(_dragItem) : _state.Nodes[_dragItem].ToString(),
                _view.Local(input.position, input.pressEventCamera));
        }

        internal void Drop(PointerEventData input)
        {
            if (!_dragging || _pointer != input.pointerId) return;
            var point = _view.Local(input.position, input.pressEventCamera);
            int target = _view.SlotAt(point);
            CancelDrag();
            if (!CanAct) return;
            if (_dragSupply && target >= 0) Attempt(Placement(target, _dragItem));
            else if (!_dragSupply && _view.OverTray(point)) Attempt(new TreeMove(TreeMoveKind.Remove, _dragItem));
            else if (!_dragSupply && Traversal && _view.OverResult(point)) Attempt(new TreeMove(TreeMoveKind.Visit, _dragItem));
            else if (!_dragSupply && _lesson == TreeLessonKind.Delete && target >= 0 && target != _dragItem &&
                _state.Expected.Kind == TreeMoveKind.Replace) Attempt(new TreeMove(TreeMoveKind.Replace, target, _dragItem));
        }

        private void CancelDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            _view.ClearGhost();
        }

        private void Attempt(TreeMove move)
        {
            _move = move;
            _motion = 0;
            _accepted = _state.Accepts(move);
            _route = move.Kind == TreeMoveKind.Visit ? BinaryTreeSlots.Route(Math.Max(0, _state.Cursor), move.Slot) : Array.Empty<int>();
            _feedback = _accepted ? null : Error(move);
            Render();
            _view.Motion(_state, move, _route, _accepted, 0);
        }

        private string Error(TreeMove move)
        {
            if (move.Kind == TreeMoveKind.Label) return "Nhãn chưa đúng. Xem quan hệ cha–con hoặc đếm cạnh từ gốc.";
            if (move.Kind == TreeMoveKind.Place) return "Vị trí chưa đúng. So sánh với các nút trên đường từ gốc.";
            if (move.Kind == TreeMoveKind.Replace) return "Nút thay thế chưa đúng. Giữ thứ tự BST và nối lại cây.";
            if (move.Kind == TreeMoveKind.Remove) return "Chỉ tháo nút được yêu cầu.";
            return Traversal ? "Chưa đến lượt nút này. Kiểm tra thứ tự duyệt." :
                "Hãy đi theo từng phép so sánh, bắt đầu từ gốc.";
        }

        private void Land()
        {
            TreeMove move = _move.Value;
            _move = null;
            if (_accepted)
            {
                _state.TryApply(move);
                _selectedItem = null;
                _selectedNode = -1;
                Sound(_stepSound);
            }
            else
            {
                _mistakes++;
                Sound(_retrySound);
            }
            _demoWait = .72f;
            if (_state.Finished)
            {
                _autoplay = false;
                if (!_demo)
                {
                    _ended = true;
                    _wave = 0;
                    if (FinalRound) SaveWin();
                    Sound(_winSound);
                }
            }
            Render();
        }

        private void SaveWin()
        {
            try
            {
                var account = _services.Account;
                if (account?.IsSignedIn == true)
                {
                    account.QueueCompletion(_attempt, _id);
                    _syncQueued = true;
                    RenderSync();
                    _ = account.SyncAsync();
                }
                else _services.Progress.CompleteLesson(_id, recordGuestPractice: true);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save " + _id + " progress (" + error.GetType().Name + ").");
                _view.Sync("Đã thắng màn. Chưa lưu được tiến độ.");
            }
        }

        private void RenderSync()
        {
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ??
                (_services.Progress.IsCompleted(_id) ? "Đã đồng bộ tiến độ." : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            int seconds = Mathf.FloorToInt(_elapsed);
            int stars = _timeout ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            int score = Traversal ? _state.Output.Count * 100 : Mathf.Max(0, (_timeout ? 0 : 1000) - _mistakes * 25);
            string summary = $"Thời gian: {seconds / 60:00}:{seconds % 60:00}\nĐiểm: {score}\nLần thử sai: {_mistakes}";
            _view.ShowResult(_timeout ? "Hết thời gian" : $"Hoàn thành chặng {_round + 1}!", summary, stars, !_timeout && !FinalRound);
        }

        internal void Restart()
        {
            if (Paused) return;
            StartRound(!_demo && _state.Finished && FinalRound ? 0 : _round, resetClock: true);
        }

        internal void Advance()
        {
            if (!_demo && _state.Finished && !FinalRound) StartRound(_round + 1, resetClock: false);
        }

        internal void Play()
        {
            if (!_demo || Paused) return;
            if (_state.Finished)
            {
                if (FinalRound) { _demo = false; StartRound(0, resetClock: true); }
                else StartRound(_round + 1, resetClock: true);
                return;
            }
            _autoplay = !_autoplay;
            _motionPaused = !_autoplay;
            if (_autoplay && _demoPosition == 0) StartDemoStep(1);
            else Render();
        }

        internal void Step(int direction)
        {
            if (!_demo || Paused) return;
            _audio.Stop();
            _autoplay = _motionPaused = false;
            if (direction > 0 && _demoPosition < _demoCount)
                StartDemoStep(_demoPosition + 1);
            else
            {
                _demoPosition = direction > 0 ? 0 : Mathf.Max(0, _demoPosition - 1);
                RestoreDemo(_demoPosition);
                Render();
            }
        }

        private void StartDemoStep(int target)
        {
            RestoreDemo(target - 1);
            _demoPosition = target;
            Attempt(_state.Expected);
        }

        private void RestoreDemo(int steps)
        {
            _move = null;
            _state = NewState();
            for (int i = 0; i < steps; i++) _state.TryApply(_state.Expected);
        }

        internal void CycleSpeed()
        {
            if (!_demo || Paused) return;
            _speed = (_speed + 1) % Speeds.Length;
            RenderDemo();
        }

        private string DemoNarration()
        {
            if (IsBasics && _demoPosition == 0 && !_move.HasValue)
                return "Cây nhị phân có tối đa hai con mỗi nút. BST còn giữ thứ tự: nhỏ bên trái, lớn bên phải.";
            if (_state.Finished)
            {
                if (Traversal) return _state.Title + ": " + string.Join(" → ", _state.Output) + ".";
                return IsBasics ? "Gốc, cha, con, lá mô tả vai trò của nút. Độ sâu đếm số cạnh." : _state.Instruction;
            }
            TreeMove step = _move ?? _state.Expected;
            if (Traversal) return _state.Instruction + $" Ghi nút {_state.Nodes[step.Slot]} vào kết quả.";
            if (IsBasics && step.Kind == TreeMoveKind.Place)
                return step.Slot == 0 ? $"Đặt {step.Item} làm gốc. Gốc không có nút cha." :
                    $"Đặt {step.Item} làm con {(step.Slot % 2 == 1 ? "trái" : "phải")} của {_state.Nodes[BinaryTreeSlots.Parent(step.Slot)]}.";
            if (IsBasics && step.Kind == TreeMoveKind.Label)
                return $"Gắn “{_state.ItemText(step.Item)}” cho nút {_state.Nodes[step.Slot]}. Độ sâu tính theo số cạnh từ gốc.";
            return _state.Instruction;
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            CancelDrag();
            _view.Layout(_lastSize, _demo);
            Render();
            if (_move.HasValue) _view.Motion(_state, _move.Value, _route, _accepted, _motion);
        }

        private void Render()
        {
            bool removable = !_state.Finished && (_state.Expected.Kind == TreeMoveKind.Remove ||
                (IsBasics && _state.Expected.Kind == TreeMoveKind.Place && _state.Nodes.Count > 0 && !_demo));
            _view.Render(_state, _selectedItem, _selectedNode, CanInteract, removable);
            string text = _demo ? _state.Title + "\n" + DemoNarration() :
                $"Chặng {_round + 1}/3 · {_state.Title}\n{_feedback ?? _state.Instruction}";
            _view.Notice(text);
            if (_demo) RenderDemo();
        }

        private void RenderDemo()
        {
            string complexity = IsBasics ? "" : Traversal ? "Thời gian <b>O(n)</b>" : "Thời gian <b>O(h)</b>";
            _view.Demo(_demoPosition, _demoCount, _autoplay, _state.Finished, FinalRound, SpeedNames[_speed], complexity);
        }

        private void Clock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (seconds == _seconds) return;
            _seconds = seconds;
            _view.Clock(seconds);
        }

        internal void ToggleSound()
        {
            try
            {
                var progress = _services.Progress;
                progress.SetSoundEnabled(!progress.SoundEnabled);
                _services.Audio.Enabled = progress.SoundEnabled;
                if (progress.SoundEnabled) _services.Audio.PlayTap();
                else _audio.Stop();
                _view.SoundLabel(progress.SoundEnabled);
            }
            catch (Exception error) { Debug.LogException(error); }
        }

        private void Sound(AudioClip clip)
        {
            if (clip && _services.Progress.SoundEnabled) _audio.PlayOneShot(clip);
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) SuspendInput();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused) SuspendInput();
        }

        private void SuspendInput()
        {
            CancelDrag();
            if (_audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlgoVenture.Features.Learning
{
    internal sealed class TreeLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private float _timeLimit = 300;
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
        private CancellationTokenSource _challengeRequest;
        private string _assignmentId, _challengeStatus;
        private readonly List<GameplayAction> _actions = new();
        private readonly List<GameplayAction>[] _workActions = { new(), new(), new() };
        private TreeWorkRound[] _issuedRounds;
        private int _round, _seed, _mistakes, _demoPosition, _speed, _seconds, _selectedNode = -1;
        private IReadOnlyList<TreeDemoStep> _demoSteps;
        private int? _selectedItem;
        private TreeMove? _move;
        private Vector2? _dropPoint;
        private TreeLessonView.TraversalTransfer _transfer;
        private int[] _route = Array.Empty<int>();
        private bool _accepted, _demo, _autoplay, _motionPaused, _demoAnimating, _ended, _timeout, _syncQueued;
        private bool _focused = true, _background, _dragging, _dragSupply;
        private int _dragItem, _pointer;
        private float _elapsed, _motion, _demoTime, _demoWait, _wave = -1;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private string _feedback;

        internal bool IsBasics => _lesson == TreeLessonKind.Basics;
        internal TreeLessonKind Kind => _lesson;
        internal bool Traversal => _lesson is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
        private bool FinalRound => _round + 1 == TreeLessonRound.RoundCount(_lesson, _demo);
        private bool Paused => _telemetry?.LimitReached == true || _challengeStatus != null || !_focused || _background || _view.SettingsOpen;
        private bool CanInteract => _challengeStatus == null && !_demo && !_ended && !_move.HasValue;
        private bool CanAct => CanInteract && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, TreeLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartCourse());
            _timeLimit = services.Progress.LessonTimeLimit(request.LessonId, 300);
            _lesson = lesson;
            _id = request.LessonId;
            _assignmentId = services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            _demo = request.Mode == LearningMode.Demo;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _stepSound = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _retrySound = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _winSound = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new TreeLessonView((RectTransform)transform, services, this, heading, body, happy, encouraging, back);
            _view.Configure(request.Title, services.Progress.LessonStarThresholds(request.LessonId));

            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            StartCourse();
        }

        private async void StartCourse()
        {
            if (_challengeRequest != null) return;
            _telemetry.End("abandoned", "restart");
            _actions.Clear();
            foreach (var actions in _workActions) actions.Clear();
            _issuedRounds = null;
            _attempt = Guid.NewGuid();
            if (_demo || _services.Account?.IsSignedIn != true)
            {
                _challengeStatus = null;
                StartRound(0, resetClock: true);
                return;
            }

            using var request = new CancellationTokenSource();
            _challengeRequest = request;
            _attempt = Guid.Empty;
            _challengeStatus = "Đang lấy đề từ máy chủ…";
            StartRound(0, resetClock: true);
            try
            {
                var account = _services.Account;
                if (Traversal)
                {
                    var attempt = await account.IssueTreeTraversalChallengeAsync(_id, _assignmentId, request.Token);
                    if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                    _attempt = attempt;
                    _challengeStatus = null;
                    BeginTelemetry();
                    Render();
                }
                else
                {
                    var challenge = await account.IssueTreeWorkChallengeAsync(_id, _assignmentId, request.Token);
                    if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                    _attempt = Guid.Parse(challenge.ClientAttemptId);
                    _issuedRounds = challenge.Rounds;
                    _challengeStatus = null;
                    StartRound(0, resetClock: true);
                }
            }
            catch (Exception error)
            {
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = (error is GameServiceException ? error.Message : "Chưa lấy được đề cây.")
                    + " Nhấn Chơi lại để thử lại.";
                Render();
            }
            finally
            {
                if (ReferenceEquals(_challengeRequest, request)) _challengeRequest = null;
            }
        }

        private TreeLessonRound NewState() => _issuedRounds == null
            ? TreeLessonRound.Create(_lesson, _round, _demo, new System.Random(_seed))
            : TreeLessonRound.CreateIssued(_lesson, _round, _issuedRounds[_round]);

        private object TelemetrySnapshot() => Traversal
            ? new { breadthFirst = _lesson == TreeLessonKind.Bfs, flexibleWithinLevel = _lesson == TreeLessonKind.Bfs, sizes = _lesson == TreeLessonKind.Bfs ? new[] { 3, 5, 7 } : new[] { 7, 7, 7 }, roundIndex = _round, nodes = _state.Nodes }
            : new { rounds = _issuedRounds, roundIndex = _round, currentRound = new { nodes = _state.Nodes, tasks = IsBasics ? Array.Empty<int>() : _state.Supply, layoutSlots = _state.LayoutSlots.ToArray() } };

        private void BeginTelemetry()
        {
            _telemetry.Begin(_id, 2, 1, _assignmentId, _attempt, TelemetrySnapshot(), _demo, serverIssued: true);
            if (!Traversal) _telemetry.Action("round", _round, null, true);
        }

        private void StartRound(int round, bool resetClock)
        {
            _audio.Stop();
            _round = round;
            _seed = UnityEngine.Random.Range(0, int.MaxValue);
            _state = NewState();
            if (_attempt != Guid.Empty)
            {
                if (resetClock) BeginTelemetry();
                else
                {
                    _telemetry.Stage(TelemetrySnapshot());
                    if (!Traversal) _telemetry.Action("round", _round, null, true);
                }
            }
            _move = null;
            _transfer = null;
            _autoplay = _motionPaused = _demoAnimating = _ended = _timeout = _syncQueued = false;
            _selectedNode = -1;
            _selectedItem = null;
            _feedback = null;
            _mistakes = _demoPosition = 0;
            _wave = -1;
            _demoTime = _demoWait = 0;
            _seconds = -1;
            if (resetClock)
            {
                _elapsed = 0;
                if (Traversal) _actions.RemoveAll(action => action.Target >= round);
                else _workActions[round].Clear();
            }
            _demoSteps = _demo ? TreeDemoStep.Build(_lesson, NewState()) : null;
            CancelDrag();
            _view.Sync("");
            _view.HideResult();
            Layout();
            Clock();
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _lastCanvasScale != _view.CanvasScale) Layout();
            _view.UpdateSupplyLine(Time.unscaledDeltaTime);
            if (_view.SettingsOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true) _view.Settings(false);
            if (Paused)
            {
                CancelDrag();
                if (_audio.isPlaying) _audio.Stop();
                return;
            }
            if (_services.Navigation.IsLoading) return;
            float delta = Time.unscaledDeltaTime;
            if (_demo)
            {
                if (!_motionPaused) UpdateDemo(delta * Speeds[_speed]);
                return;
            }
            if (!_ended)
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + delta);
                Clock();
                if (_elapsed >= _timeLimit)
                {
                    _ended = _timeout = true;
                    _telemetry.End("timed_out");
                    _move = null;
                    _transfer = null;
                    CancelDrag();
                    Render();
                    Sound(_retrySound);
                    ShowResult();
                    return;
                }
            }

            if (_move.HasValue)
            {
                float duration = _transfer?.Duration ?? (!_accepted ? .62f : _dropPoint.HasValue ? .22f : Traversal ? .85f : .58f);
                _motion = Mathf.Min(1, _motion + delta / duration);
                if (_motion >= 1) Land();
                else RenderMotion();
            }
            else if (_wave >= 0)
            {
                _wave += delta;
                if (_view.Wave(_state, _wave)) { _wave = -1; ShowResult(); }
            }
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
            if (!supply && !Traversal && _lesson != TreeLessonKind.Delete && !(IsBasics && _state.Expected.Kind == TreeMoveKind.Place))
                return false;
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
            _view.DragToken(_state, _dragItem, _dragSupply, _view.Local(input.position, input.pressEventCamera));
        }

        internal void Drop(PointerEventData input)
        {
            if (!_dragging || _pointer != input.pointerId) return;
            var point = _view.Local(input.position, input.pressEventCamera);
            int target = _view.SlotAt(point);
            CancelDrag();
            if (!CanAct) return;
            if (_dragSupply && target >= 0) Attempt(Placement(target, _dragItem), point);
            else if (!_dragSupply && (_view.OverSupply(point) || _view.OverTray(point)))
                Attempt(new TreeMove(TreeMoveKind.Remove, _dragItem), point);
            else if (!_dragSupply && Traversal && _view.OverResult(point)) Attempt(new TreeMove(TreeMoveKind.Visit, _dragItem), point);
            else if (!_dragSupply && _lesson == TreeLessonKind.Delete && target >= 0 && target != _dragItem &&
                _state.Expected.Kind == TreeMoveKind.Replace) Attempt(new TreeMove(TreeMoveKind.Replace, target, _dragItem), point);
        }

        private void CancelDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            _view.ClearGhost();
        }

        private void Attempt(TreeMove move, Vector2? dropPoint = null)
        {
            _move = move;
            _dropPoint = dropPoint;
            _motion = 0;
            _accepted = _state.Accepts(move);
            string action = move.Kind switch { TreeMoveKind.Visit => "visit", TreeMoveKind.Place => IsBasics ? "node" : "insert", TreeMoveKind.Label => "label", TreeMoveKind.Remove => "remove", _ => "replace" };
            int index = move.Kind == TreeMoveKind.Replace ? move.Item : move.Slot;
            int? target = Traversal ? _round : move.Kind == TreeMoveKind.Replace ? move.Slot : move.Kind is TreeMoveKind.Place or TreeMoveKind.Label ? move.Item : (int?)null;
            _telemetry.Action(action, index, target, _accepted, new { roundIndex = _round });
            _transfer = Traversal && _accepted ? new TreeLessonView.TraversalTransfer(_state, move, dropPoint.HasValue) : null;
            _route = move.Kind == TreeMoveKind.Visit ? BinaryTreeSlots.Route(Math.Max(0, _state.Cursor), move.Slot) : Array.Empty<int>();
            _feedback = _accepted ? null : Error(move);
            if (IsBasics && _accepted && move.Kind == TreeMoveKind.Remove)
            {
                Land();
                return;
            }
            Render();
            RenderMotion();
        }

        private void RenderMotion()
        {
            if (_transfer != null) _view.Transfer(_state, _transfer, _route, _motion, _dropPoint);
            else _view.Motion(_state, _move.Value, _route, _accepted, _motion, _dropPoint);
        }

        private string Error(TreeMove move)
        {
            if (move.Kind == TreeMoveKind.Label) return "Nhãn chưa đúng. Xem quan hệ cha–con hoặc đếm cạnh từ gốc.";
            if (move.Kind == TreeMoveKind.Place) return "Vị trí chưa đúng. So sánh với các nút trên đường từ gốc.";
            if (move.Kind == TreeMoveKind.Replace) return "Nút thay thế chưa đúng. Giữ thứ tự BST và nối lại cây.";
            if (move.Kind == TreeMoveKind.Remove) return "Chỉ tháo nút được yêu cầu.";
            if (_lesson == TreeLessonKind.Bfs) return _state.Lit.Contains(move.Slot) ? "Nút này đã được duyệt." : _state.Instruction;
            if (_lesson == TreeLessonKind.Dfs) return _state.Instruction;
            return "Hãy đi theo từng phép so sánh, bắt đầu từ gốc.";
        }

        private void Land()
        {
            TreeMove move = _move.Value;
            _move = null;
            _transfer = null;
            if (_accepted)
            {
                _state.TryApply(move);
                if (Traversal) _actions.Add(new GameplayAction { Action = "visit", Index = move.Slot, Target = _round });
                else RecordWorkMove(move);
                _selectedItem = null;
                _selectedNode = -1;
                Sound(_stepSound);
            }
            else
            {
                _mistakes++;
                Sound(_retrySound);
            }
            if (_state.Finished)
            {
                _ended = true;
                _wave = 0;
                if (FinalRound) SaveWin();
                Sound(_winSound);
            }
            Render();
        }

        private void RecordWorkMove(TreeMove move)
        {
            var actions = _workActions[_round];
            if (IsBasics)
            {
                if (_round == 1)
                    actions.Add(new GameplayAction { Action = "label", Index = move.Slot, Target = move.Item });
                else if (_state.Finished)
                    foreach (var node in _state.Nodes)
                        actions.Add(new GameplayAction { Action = "node", Index = node.Key, Target = node.Value });
                return;
            }
            var action = move.Kind switch
            {
                TreeMoveKind.Visit => new GameplayAction { Action = "visit", Index = move.Slot },
                TreeMoveKind.Place => new GameplayAction { Action = "insert", Index = move.Slot, Target = move.Item },
                TreeMoveKind.Remove => new GameplayAction { Action = "remove", Index = move.Slot },
                TreeMoveKind.Replace => new GameplayAction { Action = "replace", Index = move.Item, Target = move.Slot },
                _ => throw new InvalidOperationException("Unexpected BST move.")
            };
            actions.Add(action);
        }

        private GameplayAction[] WorkCompletionActions()
        {
            var result = new List<GameplayAction>();
            for (int round = 0; round < _workActions.Length; round++)
            {
                result.Add(new GameplayAction { Action = "round", Index = round });
                result.AddRange(_workActions[round]);
            }
            return result.ToArray();
        }

        private void SaveWin()
        {
            _telemetry.End("completed");
            try
            {
                var account = _services.Account;
                if (account?.IsSignedIn == true)
                {
                    account.QueueCompletion(_attempt, _id, _assignmentId,
                        actions: Traversal ? _actions.ToArray() : WorkCompletionActions());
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
                ((_assignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attempt) : _services.Progress.IsCompleted(_id)) ? "Đã đồng bộ tiến độ." : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            int stars = _timeout ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            int score = Traversal ? _state.Output.Count * 100 : Mathf.Max(0, (_timeout ? 0 : 1000) - _mistakes * 25);
            string title = _timeout ? "Hết giờ!" : Traversal && !FinalRound ? $"Hoàn thành {_state.Title.Split('·')[0].Trim()}!" :
                FinalRound && (IsBasics || Traversal) ? $"Hoàn thành {(_lesson == TreeLessonKind.Bfs ? "Tree BFS" : IsBasics ? "Tree Basics" : "Tree DFS")}!" :
                $"Hoàn thành màn {_round + 1}!";
            string note = _timeout ? "Đã hết thời gian làm bài. Bạn nhận 0 sao." :
                Traversal ? string.Join(" → ", _state.Output) : _lesson == TreeLessonKind.Delete ? "Cây vẫn giữ đúng quy tắc BST." :
                IsBasics ? "Bạn đã hoàn thành màn này!" : "Bạn đã hoàn thành thao tác BST!";
            _view.ShowResult(title, _elapsed, score, _mistakes, stars, !_timeout && !FinalRound, _round + 1, _state.Output.Count, note);
        }

        internal void Restart()
        {
            if (_challengeStatus != null) { StartCourse(); return; }
            if (Paused) return;
            if (!_demo && (_state.Finished && FinalRound || _round == 0 && _issuedRounds != null)) StartCourse();
            else StartRound(_round, resetClock: true);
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
                _demo = false;
                StartCourse();
                return;
            }
            _autoplay = !_autoplay;
            _motionPaused = !_autoplay;
            if (_autoplay && _demoPosition == 0) StartDemoStep(1);
            else RenderDemo();
        }

        internal void Step(int direction)
        {
            if (!_demo || Paused) return;
            _audio.Stop();
            _autoplay = _motionPaused = false;
            if (direction > 0 && _demoPosition < _demoSteps.Count)
                StartDemoStep(_demoPosition + 1);
            else if (direction > 0 && _demoAnimating)
                FinishDemoStep();
            else
            {
                int target = direction > 0 ? 0 : Mathf.Max(0, _demoPosition - 1);
                RestoreDemo(target);
                _demoPosition = target;
                _demoTime = 1;
                Render();
            }
        }

        private void StartDemoStep(int target)
        {
            if (_demoAnimating) RestoreDemo(target - 1);
            _demoPosition = target;
            _demoAnimating = true;
            _demoTime = 0;
            var step = _demoSteps[target - 1];
            if (step.Cue == TreeDemoCue.Record)
                _transfer = new TreeLessonView.TraversalTransfer(_state, step.Move, false);
            Render();
        }

        private void RestoreDemo(int steps)
        {
            _demoAnimating = false;
            _transfer = null;
            _state = NewState();
            for (int i = 0; i < steps; i++)
                if (_demoSteps[i].Commits) _state.TryApply(_demoSteps[i].Move);
        }

        private void UpdateDemo(float delta)
        {
            if (!_demoAnimating)
            {
                if (_autoplay && !_state.Finished && (_demoWait -= delta) <= 0)
                    StartDemoStep(_demoPosition + 1);
                return;
            }

            var step = _demoSteps[_demoPosition - 1];
            float duration = _transfer?.Duration ?? (step.Cue == TreeDemoCue.Edit ? 1.05f : .78f);
            _demoTime = Mathf.Min(1, _demoTime + delta / duration);
            if (_demoTime < 1)
            {
                RenderDemoCue();
                return;
            }

            FinishDemoStep();
        }

        private void FinishDemoStep()
        {
            var step = _demoSteps[_demoPosition - 1];
            _demoTime = 1;
            if (step.Commits)
            {
                _state.TryApply(step.Move);
                Sound(_stepSound);
            }
            _demoAnimating = false;
            _transfer = null;
            _demoWait = .42f;
            if (_state.Finished) _autoplay = false;
            Render();
        }

        private void RenderDemoCue()
        {
            if (_demoPosition > 0)
                _view.DemoCue(_state, _demoSteps[_demoPosition - 1], _demoTime, _demoAnimating, _transfer);
        }

        internal void CycleSpeed()
        {
            if (!_demo || Paused) return;
            _speed = (_speed + 1) % Speeds.Length;
            RenderDemo();
        }

        private string DemoNarration()
        {
            if (_state.Finished)
            {
                return _lesson switch
                {
                    TreeLessonKind.Basics => "Đã dựng cây và gắn nhãn. Độ sâu là số cạnh tính từ gốc.",
                    TreeLessonKind.Dfs => "Đã ghi các nút theo thứ tự Preorder.",
                    TreeLessonKind.Bfs => "Đã ghi các nút từ tầng trên xuống tầng dưới.",
                    TreeLessonKind.Search => $"Đã tìm thấy {_state.Nodes[_state.Cursor]}. Dừng khi hai số bằng nhau.",
                    TreeLessonKind.Insert => $"Đã chèn {_state.Nodes[_state.Cursor]} vào nhánh trống.",
                    _ => "Đã thay nút cần xóa. Cây vẫn giữ đúng thứ tự BST."
                };
            }
            if (_demoPosition > 0) return _demoSteps[_demoPosition - 1].Caption;
            return _lesson switch
            {
                TreeLessonKind.Basics => "Dựng cây từ các thẻ số. Sau đó gắn nhãn gốc, cha, lá và độ sâu.",
                TreeLessonKind.Dfs => "Duyệt cây theo chiều sâu. Với Preorder, chọn gốc rồi đến nhánh trái, nhánh phải.",
                TreeLessonKind.Bfs => "Duyệt cây từ tầng trên xuống. Trong mỗi tầng, chọn nút từ trái sang phải.",
                TreeLessonKind.Search => $"Tìm nút {_state.ComparisonValue}. Từ gốc, nhỏ đi trái, lớn đi phải.",
                TreeLessonKind.Insert => $"Chèn {_state.ComparisonValue} vào cây. So sánh từ gốc để tìm nhánh trống.",
                _ => $"Xóa nút {_state.ComparisonValue} có hai con. Lấy nút nhỏ nhất ở cây con phải để thế chỗ."
            };
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _lastCanvasScale = _view.CanvasScale;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            CancelDrag();
            _view.Layout(_lastSize, _demo, _round);
            Render();
            if (_move.HasValue) RenderMotion();
        }

        private void Render()
        {
            bool removable = !_state.Finished && (_state.Expected.Kind == TreeMoveKind.Remove ||
                (IsBasics && _state.Expected.Kind == TreeMoveKind.Place && _state.Nodes.Count > 0 && !_demo));
            int? selection = _selectedItem;
            if (_demo && _demoPosition > 0 && _demoSteps[_demoPosition - 1] is { Cue: TreeDemoCue.Pick, To: < 0 } cue)
                selection = cue.Move.Item;
            _view.Render(_state, selection, _selectedNode, CanInteract, removable);
            string prompt = Traversal || IsBasics ? _state.Instruction : _state.Objective;
            string text = _demo ? DemoNarration() : _challengeStatus ?? _feedback ?? prompt;
            _view.Notice(text);
            if (_demo)
            {
                RenderDemoCue();
                RenderDemo();
            }
        }

        private void RenderDemo()
        {
            string complexity = IsBasics ? "O(nh)" : Traversal ? "O(n)" : "O(h)";
            int completed = _demoAnimating ? _demoPosition - 1 : _demoPosition;
            int operations = _demoSteps.Take(completed).Sum(step => step.Operations);
            _view.Demo(_demoPosition, _demoSteps.Count, operations, _autoplay, _state.Finished, SpeedNames[_speed], complexity);
        }

        private void Clock()
        {
            int seconds = Mathf.CeilToInt(_timeLimit - _elapsed);
            if (seconds == _seconds) return;
            _seconds = seconds;
            _view.Clock(seconds);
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
            var request = _challengeRequest;
            _challengeRequest = null;
            request?.Cancel();
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

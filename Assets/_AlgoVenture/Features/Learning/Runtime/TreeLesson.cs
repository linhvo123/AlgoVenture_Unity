using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.UI;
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
        private string _assignmentId;
        private int? _selectedStage;
        private LessonChallenge _challenge;
        private IMapCourseAccount _courseAccount;
        private readonly GameplayAction[][] _roundProof = new GameplayAction[3][];
        private AudioSource _audio;
        private AudioClip _stepSound, _retrySound, _winSound;
        private Guid _attempt;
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
        private float _elapsed, _previousElapsed, _motion, _demoTime, _demoWait, _wave = -1;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private string _feedback;

        internal bool IsBasics => _lesson == TreeLessonKind.Basics;
        internal TreeLessonKind Kind => _lesson;
        internal bool Traversal => _lesson is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
        internal bool GuideChildren => _round == 1;
        private bool FinalRound => _round + 1 == TreeLessonRound.RoundCount(_lesson, _demo);
        private bool IsMapCourse => _challenge?.MapStage > 0;
        private bool CourseStageAccepted => _courseAccount?.SyncStateFor(_attempt) == AttemptSyncState.Confirmed;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen || _view.ConfirmationOpen;
        private bool CanInteract => !_demo && !_ended && !_move.HasValue;
        private bool CanAct => CanInteract && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, TreeLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartRound(0, resetClock: true));
            _timeLimit = services.Progress.LessonTimeLimit(request.LessonId, 300);
            _lesson = lesson;
            _id = request.LessonId;
            _assignmentId = services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            if (request.AssignmentId == null && request.Preview == null && request.PracticeExercise == null)
                _courseAccount = services.Account as IMapCourseAccount;
            if (_courseAccount?.CanResumeMapCourse(_id) == true && request.DifficultyLevel.HasValue)
                _selectedStage = request.DifficultyLevel.Value + 1;
            _demo = request.Mode == LearningMode.Demo;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _stepSound = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _retrySound = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _winSound = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new TreeLessonView((RectTransform)transform, services, this, heading, body, happy, encouraging, back);
            _view.Configure(request.Title);

            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            GameLanguage.Changed += RefreshDemoLanguage;
            StartRound(0, resetClock: true);
        }

        private TreeLessonRound NewState() => !_demo && _challenge?.Rounds != null
            ? TreeLessonRound.FromChallenge(_lesson, _round, _challenge.Rounds[_round])
            : TreeLessonRound.Create(_lesson, _round, _demo, new System.Random(_seed));

        private object TelemetrySnapshot() => Traversal
            ? new { breadthFirst = _lesson == TreeLessonKind.Bfs, flexibleWithinLevel = false,
                sizes = _challenge?.Rounds?.Select(round => round.Nodes.Count).ToArray(),
                roundIndex = _round, nodes = _state.Nodes, rounds = _challenge?.Rounds }
            : new { rounds = _challenge?.Rounds, roundIndex = _round, currentRound = new { nodes = _state.Nodes, tasks = IsBasics ? Array.Empty<int>() : _state.Supply, layoutSlots = _state.LayoutSlots.ToArray() } };

        private void BeginTelemetry()
        {
            _telemetry.Begin(_id, 2, IsMapCourse ? _round + 1 : 1, _assignmentId, _attempt,
                TelemetrySnapshot(), _demo, serverIssued: _challenge != null);
            if (!Traversal) _telemetry.Action("round", _round, null, true);
        }

        private void StartRound(int round, bool resetClock)
        {
            if (!_demo && round == 0 && resetClock)
                LessonChallengeLoader.Run(this, _services.Account, _id, 0, _assignmentId, true, challenge =>
                {
                    _challenge = challenge;
                    _timeLimit = challenge?.TimeLimitSeconds > 0
                        ? challenge.TimeLimitSeconds : _services.Progress.LessonTimeLimit(_id, 300);
                    _attempt = challenge?.AttemptId ?? Guid.NewGuid();
                    Array.Clear(_roundProof, 0, _roundProof.Length);
                    if (IsMapCourse) _selectedStage = challenge.MapStage;
                    BeginRound(IsMapCourse ? challenge.MapStage - 1 : round, resetClock);
                }, _courseAccount?.CanResumeMapCourse(_id) == true ? token => _courseAccount.IssueMapCourseChallengeAsync(_id, token, _selectedStage) : null);
            else BeginRound(round, resetClock);
        }

        private void BeginRound(int round, bool resetClock)
        {
            _audio.Stop();
            _round = round;
            if (!_demo && _challenge?.StageTimeLimits != null) _timeLimit = _challenge.TimeLimitForStage(round);
            if (_demo || _challenge?.Rounds == null) _seed = UnityEngine.Random.Range(0, int.MaxValue);
            _state = NewState();
            _previousElapsed = resetClock ? 0 : _previousElapsed + _elapsed;
            _elapsed = 0;
            if (_attempt != Guid.Empty)
            {
                if (resetClock) BeginTelemetry();
                else
                {
                    _telemetry.Stage(TelemetrySnapshot(), _previousElapsed);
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
                if (LessonTiming.Expired(_elapsed, _timeLimit, _mistakes))
                {
                    _ended = _timeout = true;
                    _telemetry.End("timed_out", activeSeconds: _previousElapsed + _elapsed);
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
                float duration = _transfer?.Duration ?? (_move.Value.Kind == TreeMoveKind.AddChild
                    ? TreeLessonView.TraversalTransfer.PushDuration
                    : !_accepted ? .62f : _move.Value.Kind == TreeMoveKind.Expand ? .30f
                    : _dropPoint.HasValue ? .22f : Traversal ? .85f : .58f);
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
            var next = _state.Expected.Kind;
            if (_state.ManualTraversal)
            {
                if (!_state.Nodes.ContainsKey(slot)) return;
                var move = new TreeMove(next, slot);
                if (_lesson == TreeLessonKind.Dfs && next == TreeMoveKind.Expand && _state.Accepts(move) && IsLeaf(slot))
                {
                    // The server still verifies expand then visit. A leaf has no children for the player to push.
                    RecordTraversalPreparation(move, accepted: true);
                    _state.TryApply(move);
                    move = _state.Expected;
                }
                Attempt(move);
                return;
            }
            bool openInsertSlot = _lesson == TreeLessonKind.Insert && _state.OpenSlots.Contains(slot);
            if (_selectedItem.HasValue && (next != TreeMoveKind.Visit || openInsertSlot))
            {
                Attempt(Placement(slot, _selectedItem.Value));
                return;
            }
            if (!_state.Nodes.ContainsKey(slot))
            {
                if (next == TreeMoveKind.Visit && !openInsertSlot) return;
                if (_selectedNode >= 0) Attempt(new TreeMove(TreeMoveKind.Replace, slot, _selectedNode));
                else if (next != TreeMoveKind.Replace)
                {
                    _feedback = "Chọn thẻ hoặc nút trước khi đặt.";
                    Render();
                }
                return;
            }
            if (next == TreeMoveKind.Visit)
                Attempt(new TreeMove(TreeMoveKind.Visit, slot));
            else
            {
                _selectedNode = _selectedNode == slot ? -1 : slot;
                _feedback = null;
                _services.Audio.PlayTap();
                Render();
            }
        }

        internal void TakeStackTop()
        {
            if (!CanAct || _lesson != TreeLessonKind.Dfs || !_state.ManualTraversal ||
                _state.Expected.Kind == TreeMoveKind.AddChild || _state.Pending.Count == 0) return;
            int entry = _state.Pending[^1];
            Node(entry < 0 ? ~entry : entry);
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
            if (_state.ManualTraversal && _state.Expected.Kind != TreeMoveKind.Visit) return false;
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
            int index = move.Kind == TreeMoveKind.Replace ? move.Item : move.Slot;
            int? target = Traversal ? _round : move.Kind == TreeMoveKind.Replace ? move.Slot : move.Kind is TreeMoveKind.Place or TreeMoveKind.Label ? move.Item : (int?)null;
            if (move.Kind is TreeMoveKind.Expand or TreeMoveKind.AddChild)
                RecordTraversalPreparation(move, _accepted);
            else
            {
                string action = move.Kind switch { TreeMoveKind.Visit => "visit", TreeMoveKind.Place => IsBasics ? "node" : "insert",
                    TreeMoveKind.Label => "label", TreeMoveKind.Remove => "remove", _ => "replace" };
                _telemetry.Action(action, index, target, _accepted, new { roundIndex = _round });
            }
            _transfer = Traversal && _accepted && move.Kind == TreeMoveKind.Visit
                ? new TreeLessonView.TraversalTransfer(_state, move, dropPoint.HasValue) : null;
            _route = move.Kind is TreeMoveKind.Visit or TreeMoveKind.Expand
                ? BinaryTreeSlots.Route(Math.Max(0, _state.Cursor), move.Slot) : Array.Empty<int>();
            _feedback = null;
            if (IsBasics && _accepted && move.Kind == TreeMoveKind.Remove)
            {
                Land();
                return;
            }
            Render();
            RenderMotion();
        }

        private void RecordTraversalPreparation(TreeMove move, bool accepted)
        {
            string operation = move.Kind == TreeMoveKind.Expand ? "expand" : _lesson == TreeLessonKind.Bfs ? "enqueue" : "push";
            string action = _challenge?.TreeActionVersion == LessonChallenge.ManualTreeActionVersion ? operation : "inspect";
            _telemetry.Action(action, move.Slot, _round, accepted, new { roundIndex = _round, operation, parentSlot = _state.Cursor });
        }

        private void RenderMotion()
        {
            if (_transfer != null) _view.Transfer(_state, _transfer, _route, _motion, _dropPoint);
            else if (_move.Value.Kind == TreeMoveKind.AddChild) _view.AddChildMotion(_state, _move.Value.Slot, _accepted, _motion);
            else _view.Motion(_state, _move.Value, _route, _accepted, _motion, _dropPoint);
        }

        private void Land()
        {
            TreeMove move = _move.Value;
            _move = null;
            _transfer = null;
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
                if (_state.ManualTraversal) _feedback = "Chưa đúng. ";
                Sound(_retrySound);
            }
            if (_state.Finished)
            {
                _roundProof[_round] = _state.CopyActions(_round);
                _ended = true;
                _wave = 0;
                if (FinalRound || IsMapCourse) SaveWin();
                else
                {
                    Clock();
                    _telemetry.CompleteStage(_previousElapsed + _elapsed, _view.VisibleTimeScore);
                }
                Sound(_winSound);
            }
            Render();
        }

        private void SaveWin()
        {
            Clock();
            _telemetry.Complete(_previousElapsed + _elapsed, _view.VisibleTimeScore);
            try
            {
                var account = _services.Account;
                if (account?.IsSignedIn == true)
                {
                    if (IsMapCourse) _courseAccount.QueueMapCourseWin(_attempt, _id, _round + 1);
                    else account.QueueCompletion(_attempt, _id, _assignmentId,
                            actions: _roundProof.SelectMany(actions => actions ?? Array.Empty<GameplayAction>()).ToArray());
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
            if (IsMapCourse)
            {
                _view.SetNextInteractable(CourseStageAccepted);
                return;
            }
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ??
                ((_assignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attempt) : _services.Progress.IsCompleted(_id)) ? null : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            int stars = _timeout ? 0 : LessonTiming.Stars(_elapsed, _timeLimit, _mistakes);
            string title = _timeout ? "Hết giờ!" : Traversal && !FinalRound ? $"Hoàn thành {_state.Title.Split('·')[0].Trim()}!" :
                FinalRound && (IsBasics || Traversal) ? $"Hoàn thành {(_lesson == TreeLessonKind.Bfs ? "Tree BFS" : IsBasics ? "Tree Basics" : "Tree DFS")}!" :
                $"Hoàn thành màn {_round + 1}!";
            _view.ShowResult(title, LessonTiming.Used(_elapsed, _timeLimit, _mistakes), _mistakes,
                stars, !_timeout && !FinalRound, _round + 1);
            if (IsMapCourse) RenderSync();
        }

        internal void Restart()
        {
            if (Paused) return;
            StartRound(_demo ? _round : 0, resetClock: true);
        }

        internal void Advance()
        {
            if (_demo || !_state.Finished || FinalRound) return;
            if (!IsMapCourse) StartRound(_round + 1, resetClock: false);
            else if (CourseStageAccepted)
            {
                _selectedStage = _round + 2;
                StartRound(0, resetClock: true);
            }
        }

        internal void Play()
        {
            if (!_demo || Paused) return;
            if (_state.Finished)
            {
                if (!AtComplexity)
                {
                    StartDemoStep(_demoSteps.Count + 1);
                    return;
                }
                if (_services.Progress.OffersDifficultyChoice(_id))
                    LearningSceneEntry.StartDemoChallenge(this, _round, level =>
                    {
                        _selectedStage = level + 1;
                        _demo = false;
                        StartRound(0, resetClock: true);
                    });
                else
                {
                    _demo = false;
                    StartRound(0, resetClock: true);
                }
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
            if (direction > 0 && _demoAnimating && _demoPosition == _demoSteps.Count)
                FinishDemoStep();
            else if (direction > 0 && !AtComplexity)
                StartDemoStep(_demoPosition + 1);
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
            if (target > _demoSteps.Count)
            {
                _demoPosition = target;
                _autoplay = false;
                Render();
                return;
            }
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
                if (_autoplay && (_demoWait -= delta) <= 0)
                    StartDemoStep(_demoPosition + 1);
                return;
            }

            var step = _demoSteps[_demoPosition - 1];
            float duration = _transfer?.Duration ?? (step.Teaching ? 2.8f : step.Cue == TreeDemoCue.Edit ? 1.15f : .95f);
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
            _demoWait = _state.Finished ? 1.4f : step.Teaching ? .6f : .55f;
            Render();
        }

        private void RenderDemoCue()
        {
            if (_demoPosition > 0 && !AtComplexity)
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
            if (AtComplexity) return DemoComplexity.Text(_id);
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

        private void RefreshDemoLanguage()
        {
            if (_demo && _state != null) Layout();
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
            if (_demo && _demoPosition > 0 && !AtComplexity && _demoSteps[_demoPosition - 1] is { Cue: TreeDemoCue.Pick, To: < 0 } cue)
                selection = cue.Move.Item;
            string prompt = Traversal || IsBasics ? _state.Instruction : _state.Objective;
            if (_state.ManualTraversal && !_state.Finished) prompt = _feedback + prompt + " · " + ManualTraversalPrompt();
            string text = _demo ? DemoNarration() : _state.ManualTraversal ? prompt : _feedback ?? prompt;
            _view.Notice(text);
            _view.Render(_state, selection, _selectedNode, CanInteract, removable);
            if (_demo)
            {
                RenderDemoCue();
                RenderDemo();
            }
        }

        private bool IsLeaf(int slot) =>
            !_state.Nodes.ContainsKey(BinaryTreeSlots.Left(slot)) && !_state.Nodes.ContainsKey(BinaryTreeSlots.Right(slot));

        private string ManualTraversalPrompt()
        {
            var move = _state.Expected;
            if (_lesson == TreeLessonKind.Bfs)
                return move.Kind == TreeMoveKind.AddChild ? "Bấm từng nút con để thêm vào hàng đợi" : "Bấm nút đầu hàng đợi";

            if (move.Kind == TreeMoveKind.AddChild)
            {
                int parent = _state.Cursor;
                string side = move.Slot == BinaryTreeSlots.Right(parent) ? "phải" : "trái";
                return $"Bấm con {side} của {_state.Nodes[parent]} trên cây để đưa vào Stack";
            }

            string action = move.Kind == TreeMoveKind.Expand && !IsLeaf(move.Slot) ? "mở nhánh" : "đưa vào kết quả";
            return $"Bấm thẻ {_state.Nodes[move.Slot]} ngoài cùng bên phải Stack để {action}";
        }

        private bool AtComplexity => _demoPosition > _demoSteps.Count;

        private void RenderDemo()
        {
            string complexity = IsBasics ? "O(n × h)" : Traversal ? "O(n)" : "O(h)";
            int completed = _demoAnimating ? _demoPosition - 1 : _demoPosition;
            int operations = _demoSteps.Take(completed).Sum(step => step.Operations);
            _view.Demo(_demoPosition, _demoSteps.Count + 1, operations, _autoplay, AtComplexity, SpeedNames[_speed], complexity);
        }

        private void Clock()
        {
            int seconds = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _timeLimit, _mistakes));
            if (seconds == _seconds) return;
            _seconds = seconds;
            _view.Clock(seconds, _timeLimit);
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
            GameLanguage.Changed -= RefreshDemoLanguage;
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

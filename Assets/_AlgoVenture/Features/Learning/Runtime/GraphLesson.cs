using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlgoVenture.Features.Learning
{
    internal sealed class GraphLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private enum Activity { Idle, Visit, Reject, Relax, Celebrate }
        private float _timeLimit = 300;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedNames = { "1x", "1.5x", "2x" };
        private GraphLessonKind _lesson;
        private ApplicationServices _services;
        private GraphLessonView _view;
        private GraphRoadMission _roads;
        private GraphTraversalExercise _traversal;
        private DijkstraExercise _dijkstra;
        private GraphFrame _frame;
        private GraphFrame _visitBefore;
        private string _assignmentId;
        private IReadOnlyList<GraphFrame> _demoFrames;
        private AudioSource _audio;
        private AudioClip _moveClip, _updateClip, _retryClip, _finishClip;
        private Activity _activity;
        private GraphBeat _beat;
        private int _level, _cursor, _speed, _seconds, _pointer, _mistakes;
        private char _selected, _moving, _dragFrom;
        private char[] _route = Array.Empty<char>();
        private string _roadEdge;
        private float _roadElapsed;
        private Guid _attempt;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private float _elapsed, _motion, _demoElapsed;
        private bool _demo, _playing, _motionPaused, _won, _ended, _timeout, _syncQueued;
        private bool _focused = true, _background;

        internal bool IsBasics => _lesson == GraphLessonKind.Basics;
        internal bool IsDijkstra => _lesson == GraphLessonKind.Dijkstra;
        internal bool IsTraversal => !IsBasics && !IsDijkstra;
        internal bool DepthFirst => _lesson == GraphLessonKind.Dfs;
        private bool AutoDfsStep => DepthFirst && _level == 0;
        private bool GuideDfs => DepthFirst && _level < 2;
        internal int DfsStackCapacity => (_demo ? _demoFrames[0].Board : _traversal.Board).Vertices.Count;
        internal int RoadBudget => _roads.Budget;
        private int LaunchLevel => _assignmentId != null && IsBasics ? 0 :
            _services.Progress.LessonStartingDifficulty(GraphLessonData.LessonId(_lesson), _services.Progress.NextGraphLevel(_lesson));
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen || _view.ConfirmationOpen;
        private bool DemoFinished => _cursor == _demoFrames.Count - 1 && _demoElapsed >= DemoMotionTime;
        private float DemoMotionTime => _frame.Wave ? GraphLessonView.WaveDuration(_frame.Visited.Length) : IsTraversal && _cursor > 0
            ? GraphLessonView.MemoryDuration(_frame, _demoFrames[_cursor - 1]) : 0;
        private float RelaxDuration => _beat switch { GraphBeat.Travel => .58f, GraphBeat.Compare => .48f, _ => .42f };
        private bool Interactive => !_demo && !_ended && !_won && _activity == Activity.Idle;
        private bool CanAct => Interactive && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, GraphLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _lesson = lesson;
            _timeLimit = services.Progress.LessonTimeLimit(request.LessonId, 300);
            _assignmentId = services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _moveClip = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _updateClip = Resources.Load<AudioClip>("Queue/sfx-queue-land");
            _retryClip = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _finishClip = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new GraphLessonView((RectTransform)transform, services, this, heading, body, happy, encouraging, back);
            _view.SetTitle(request.Title);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
                _demoFrames = DemoComplexity.Append(GraphDemo.Create(lesson));
                Layout();
            }
            else StartChallenge(LaunchLevel);
        }

        internal void StartChallenge(int level)
            => LessonChallengeLoader.Run(this, _services.Account, GraphLessonData.LessonId(_lesson), level, _assignmentId,
                true, challenge => BeginChallenge(level, challenge));

        private void BeginChallenge(int level, LessonChallenge challenge)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _won = _ended = _timeout = _syncQueued = false;
            _activity = Activity.Idle;
            _beat = GraphBeat.None;
            _visitBefore = null;
            _roadEdge = null;
            _level = level;
            _timeLimit = challenge?.TimeLimitSeconds > 0 ? challenge.TimeLimitSeconds :
                _services.Progress.LessonTimeLimit(GraphLessonData.LessonId(_lesson), 300, level);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _elapsed = 0;
            _seconds = -1;
            _mistakes = 0;
            _selected = _moving = '\0';
            var issued = challenge == null ? null : GraphLessonData.FromChallenge(_lesson, level, challenge.Graph);
            if (IsBasics) _roads = issued == null ? new GraphRoadMission(level) : new GraphRoadMission(issued, challenge.Graph.Budget);
            else
            {
                var board = issued ?? GraphLessonData.Challenge(_lesson, level);
                if (IsDijkstra) _dijkstra = new DijkstraExercise(board);
                else
                {
                    bool manual = challenge?.Graph.ManualDiscovery ?? level > 0;
                    _traversal = new GraphTraversalExercise(board, DepthFirst, DepthFirst || manual);
                }
            }
            var snapshotBoard = IsBasics ? _roads.Board : IsDijkstra ? _dijkstra.Board : _traversal.Board;
            var edges = IsBasics
                ? snapshotBoard.Vertices.SelectMany(v => snapshotBoard.Vertices.Where(w => v.Id < w.Id).Select(w => new { from = v.Id - 'A', to = w.Id - 'A', weight = _roads.RoadCost(v.Id, w.Id) })).Where(edge => edge.weight > 0).ToArray()
                : snapshotBoard.Edges.Select(edge => new { from = edge.From - 'A', to = edge.To - 'A', weight = edge.Weight }).ToArray();
            object snapshot = DepthFirst
                ? new { edges, budget = 0, manualDiscovery = _level > 0, dfsStackVersion = IssuedGraphBoard.CurrentDfsStackVersion }
                : new { edges, budget = IsBasics ? _roads.Budget : 0, manualDiscovery = IsTraversal && _traversal.ManualDiscovery };
            _telemetry.Begin(GraphLessonData.LessonId(_lesson), level, 1, _assignmentId, _attempt, snapshot, serverIssued: challenge != null);
            ClearWire();
            _view.Sync("");
            _view.HideResult();
            Layout();
            Clock();
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _lastCanvasScale != _view.CanvasScale) Layout();
            if (_view.SettingsOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true) _view.Settings(false);
            if (Paused)
            {
                ClearWire();
                if (_audio.isPlaying) _audio.Stop();
                return;
            }
            if (_services.Navigation.IsLoading) return;
            if (_demo) { UpdateDemo(); return; }

            float delta = Time.unscaledDeltaTime;
            if (!_won && !_ended && !(_activity == Activity.Visit && _traversal.Finished))
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + delta);
                Clock();
                if (LessonTiming.Expired(_elapsed, _timeLimit, _mistakes))
                {
                    _activity = Activity.Idle;
                    _ended = _timeout = true;
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    ClearWire();
                    Render();
                    Sound(_retryClip);
                    ShowResult();
                    return;
                }
            }

            if (_activity == Activity.Idle)
            {
                if (_roadEdge != null)
                {
                    _roadElapsed += delta;
                    _view.RoadMotion(_roadEdge, _roadElapsed);
                    if (_roadElapsed >= .55f) _roadEdge = null;
                }
                return;
            }
            _motion += delta;
            float duration = _activity switch
            {
                Activity.Visit => GraphLessonView.MemoryDuration(_frame, _visitBefore),
                Activity.Reject => IsDijkstra ? 1.12f : .56f,
                Activity.Relax => RelaxDuration,
                _ => GraphLessonView.WaveDuration(_frame.Path.Length > 0 ? _frame.Path.Length : _frame.Visited.Length)
            };
            float progress = Mathf.Clamp01(_motion / duration);
            if (_activity == Activity.Visit) _view.Transfer(_frame, _visitBefore, _motion, _route);
            else if (_activity == Activity.Celebrate) _view.Wave(_frame, _motion);
            else _view.Motion(_frame, progress);
            if (progress < 1) return;

            switch (_activity)
            {
                case Activity.Visit:
                    _visitBefore = null;
                    Sound(_updateClip);
                    if (_traversal.Finished) StartWin();
                    else Idle();
                    break;
                case Activity.Reject:
                    Idle();
                    break;
                case Activity.Relax:
                    AdvanceRelaxation();
                    break;
                case Activity.Celebrate:
                    _activity = Activity.Idle;
                    _ended = true;
                    SaveWin();
                    ShowResult();
                    break;
            }
        }

        internal void Vertex(char id)
        {
            if (!CanAct || _dragFrom != '\0') return;
            if (IsBasics)
            {
                if (_selected == '\0') { _selected = id; Render(); }
                else if (_selected == id) { _selected = '\0'; Render(); }
                else Connect(_selected, id);
                return;
            }
            if (IsTraversal)
            {
                Traverse(id);
                return;
            }
            _moving = id;

            bool settled = _dijkstra.TrySettle(id);
            _telemetry.Action("settle", id - 'A', null, settled);
            if (!settled) Reject();
            else if (_dijkstra.Finished) StartWin();
            else if (_dijkstra.Pending.HasValue)
            {
                _beat = GraphBeat.Travel;
                Animate(Activity.Relax);
                Sound(_moveClip);
            }
            else Idle();
        }

        private void Traverse(char id)
        {
            bool discovering = _traversal.ManualDiscovery && _traversal.HasDiscovery;
            var before = ChallengeFrame();
            _moving = id;
            _route = discovering ? Array.Empty<char>() : _traversal.RouteTo(id);
            bool accepted = discovering ? _traversal.TryDiscover(id) : _traversal.BeginVisit(id);
            _telemetry.Action(discovering ? "enqueue" : "visit", id - 'A', null, accepted);
            if (!accepted) { Reject(); return; }

            _visitBefore = before;
            if (!_traversal.ManualDiscovery)
                while (_traversal.HasDiscovery) _traversal.DiscoverNext();
            Animate(Activity.Visit);
            Sound(_moveClip);
        }

        internal void DfsPathAction()
        {
            if (!CanAct || !DepthFirst) return;
            if (AutoDfsStep && _traversal.SuggestedDfsVisit is char next)
            {
                Traverse(next);
                return;
            }

            char from = _traversal.Current;
            if (_traversal.Waiting.Count < 2) return;
            var before = ChallengeFrame();
            bool accepted = _traversal.TryBacktrack();
            _telemetry.Action("backtrack", from - 'A', null, accepted);
            if (!accepted)
            {
                _moving = from;
                Reject();
                return;
            }

            _visitBefore = before;
            _route = new[] { from, _traversal.Current };
            Animate(Activity.Visit);
            Sound(_moveClip);
        }

        private void Reject()
        {
            _mistakes++;
            Animate(Activity.Reject);
            Sound(_retryClip);
        }

        private void AdvanceRelaxation()
        {
            if (_beat == GraphBeat.Travel) _beat = GraphBeat.Compare;
            else if (_beat == GraphBeat.Compare) _beat = GraphBeat.Land;
            else
            {
                _dijkstra.ApplyRelaxation();
                Sound(_updateClip);
                if (!_dijkstra.Pending.HasValue) { Idle(); return; }
                _beat = GraphBeat.Travel;
            }
            Animate(Activity.Relax);
        }

        private void Animate(Activity activity)
        {
            _activity = activity;
            _motion = 0;
            Render();
        }

        private void Idle() => Animate(Activity.Idle);

        internal void Edge(string id)
        {
            if (!IsBasics || !CanAct) return;
            bool removed = _roads.Remove(id);
            int from = Math.Min(id[0], id[1]) - 'A', to = Math.Max(id[0], id[1]) - 'A';
            _telemetry.Action("build", to * (to - 1) / 2 + from, null, removed ? "undone" : "rejected", new { gesture = "remove" });
            if (!removed) return;
            _selected = '\0';
            _roadEdge = null;
            if (_roads.Finished) StartWin();
            else Render();
        }

        private void Connect(char from, char to)
        {
            _selected = '\0';
            bool connected = _roads.Connect(from, to);
            int a = Math.Min(from, to) - 'A', b = Math.Max(from, to) - 'A';
            _telemetry.Action("build", b * (b - 1) / 2 + a, null, connected);
            if (connected)
            {
                _roadEdge = from < to ? string.Concat(from, to) : string.Concat(to, from);
                _roadElapsed = 0;
                _services.Audio.PlayTap();
            }
            if (_roads.Finished) StartWin();
            else Render();
        }

        internal bool BeginWire(char from, PointerEventData input)
        {
            if (!IsBasics || !CanAct || _dragFrom != '\0') return false;
            _dragFrom = from;
            _pointer = input.pointerId;
            DragWire(input);
            return true;
        }

        internal void DragWire(PointerEventData input)
        {
            if (_dragFrom == '\0' || _pointer != input.pointerId) return;
            var point = _view.Pointer(input.position, input.pressEventCamera);
            char target = _view.VertexAt(point);
            _view.Wire(_dragFrom, point, target, _roads.RoadCost(_dragFrom, target));
        }

        internal void DropWire(PointerEventData input)
        {
            if (_dragFrom == '\0' || _pointer != input.pointerId) return;
            char from = _dragFrom;
            char to = _view.VertexAt(_view.Pointer(input.position, input.pressEventCamera));
            ClearWire();
            if (CanAct && to != '\0' && to != from) Connect(from, to);
            else _view.Wallet(_roads.Cost, 0, true);
        }

        private void ClearWire()
        {
            if (_dragFrom == '\0') return;
            _dragFrom = '\0';
            _view.HideWire();
            _view.Wallet(_roads.Cost, 0, !_demo);
        }

        private void StartWin()
        {
            _telemetry.Complete(_elapsed, _view.VisibleTimeScore, _level == 2 || _assignmentId != null);
            _won = true;
            Animate(Activity.Celebrate);
            Sound(_finishClip);
        }

        private void SaveWin()
        {
            string id = GraphLessonData.LessonId(_lesson);
            try
            {
                if (_assignmentId == null && _level < 2)
                {
                    _services.Progress.CompleteGraphPractice(_lesson, _level);
                    return;
                }
                if (_services.Account?.IsSignedIn == true)
                {
                    _services.Account.QueueCompletion(_attempt, id, _assignmentId, actions:
                        IsBasics ? _roads.CopyActions() : IsDijkstra ? _dijkstra.CopyActions() : _traversal.CopyActions());
                    _syncQueued = true;
                    _view.Sync("Đang chờ đồng bộ.");
                    _ = SyncWin();
                }
                else _services.Progress.CompleteLesson(id, recordGuestPractice: true);
                if (IsBasics && _assignmentId == null) _services.Progress.CompleteGraphPractice(_lesson, _level);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save " + id + " progress (" + error.GetType().Name + ").");
                _view.Sync("Đã thắng màn. Chưa lưu được tiến độ.");
            }
        }

        private async System.Threading.Tasks.Task SyncWin()
        {
            await _services.Account.SyncAsync();
            if (this) RenderSync();
        }

        private void RenderSync()
        {
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ?? ((_assignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attempt) : _services.Progress.IsCompleted(GraphLessonData.LessonId(_lesson))) ? null : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            if (_timeout)
            {
                _view.ShowResult("Hết giờ!", LessonTiming.Used(_elapsed, _timeLimit, _mistakes), 0, _level,
                    "Đã hết thời gian làm bài. Bạn nhận 0 sao.", LessonResultView.MistakeStat(_mistakes));
                return;
            }
            int stars = LessonTiming.Stars(_elapsed, _timeLimit, _mistakes);
            bool next = _assignmentId == null && _level < 2;
            if (IsBasics)
                _view.ShowResult(next ? $"Hoàn thành chặng {_level + 1}!" : "Hoàn thành Graph Basics!", LessonTiming.Used(_elapsed, _timeLimit, _mistakes), stars, _level,
                    "Từ A đã đi được tới mọi đỉnh.", ("Đỉnh đã nối", _roads.Board.Vertices.Count.ToString()),
                    ("Số cạnh", _roads.Board.Edges.Count.ToString()), ("Chi phí", $"{_roads.Cost}/{RoadBudget} xu"),
                    LessonResultView.MistakeStat(_mistakes));
            else if (IsDijkstra)
            {
                _view.ShowResult("Đường ngắn nhất!", LessonTiming.Used(_elapsed, _timeLimit, _mistakes), stars, _level,
                    string.Join(" → ", _dijkstra.FinalPath()), ("Tổng trọng số", _dijkstra.Distance['G'].ToString()),
                    ("Đỉnh đã chốt", _dijkstra.Settled.Count.ToString()), ("Lần chọn sai", _mistakes.ToString()));
            }
            else
            {
                string summary = string.Join(" → ", _traversal.Visited);
                if (!DepthFirst && _level == 2)
                    summary += "\nĐường ít cạnh nhất: " + string.Join(" → ", _traversal.PathFromStart('G'));
                int visited = _traversal.Visited.Count;
                _view.ShowResult("Đã duyệt hết đồ thị!", LessonTiming.Used(_elapsed, _timeLimit, _mistakes), stars, _level, summary,
                    ("Đỉnh đã duyệt", visited.ToString()), ("Lần chọn sai", _mistakes.ToString()));
            }
        }

        internal void Restart()
        {
            if (Paused) return;
            if (!_demo) { StartChallenge(_level); return; }
            _playing = _motionPaused = false;
            ShowFrame(0);
        }

        private void UpdateDemo() => AdvanceDemo(Time.unscaledDeltaTime);

        private void AdvanceDemo(float delta)
        {
            if (_motionPaused) return;
            if (!_playing && _demoElapsed >= _frame.Seconds) return;
            bool wasFinished = DemoFinished;
            float speed = _frame.Teaching == GraphTeachingCue.Question ? 1 : Speeds[_speed];
            _demoElapsed = Mathf.Min(_frame.Seconds, _demoElapsed + delta * speed);
            RenderDemoMotion();
            if (!wasFinished && DemoFinished) RenderDemo();
            if (_playing && _demoElapsed >= _frame.Seconds && _cursor < _demoFrames.Count - 1)
                ShowFrame(_cursor + 1);
        }

        private void ShowFrame(int index)
        {
            _audio.Stop();
            _cursor = index;
            bool complexity = index == _demoFrames.Count - 1;
            _demoElapsed = complexity ? _demoFrames[index].Seconds : 0;
            if (complexity) _playing = false;
            Render();
            if (index > 0 && !complexity && _frame.Teaching != GraphTeachingCue.Question)
                Sound(_frame.Wave ? _finishClip : _frame.Beat == GraphBeat.Land ||
                    _frame.Waiting.Length > _demoFrames[index - 1].Waiting.Length ? _updateClip : _moveClip);
        }

        internal void Step(int direction)
        {
            if (!_demo || Paused) return;
            _playing = _motionPaused = false;
            if (direction > 0 && _cursor == _demoFrames.Count - 1 && !DemoFinished)
            {
                _demoElapsed = DemoMotionTime;
                RenderDemoMotion();
                RenderDemo();
                return;
            }
            int next = direction > 0 && DemoFinished ? 0 : Mathf.Clamp(_cursor + direction, 0, _demoFrames.Count - 1);
            ShowFrame(next);
        }

        internal void Play()
        {
            if (!_demo || Paused) return;
            if (DemoFinished)
            {
                StartChallenge(LaunchLevel);
                return;
            }
            _playing = !_playing;
            _motionPaused = !_playing;
            if (_motionPaused) _audio.Stop();
            RenderDemo();
        }

        internal void CycleSpeed()
        {
            if (!_demo || Paused) return;
            _speed = (_speed + 1) % Speeds.Length;
            RenderDemo();
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _lastCanvasScale = _view.CanvasScale;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            ClearWire();
            _view.Layout(_lastSize, _demo, _level);
            Render();
        }

        private void Render()
        {
            _frame = _demo ? _demoFrames[_cursor] : ChallengeFrame();
            _view.Board(_frame, Interactive, !_demo && IsBasics);
            bool showDfsAction = !_demo && DepthFirst && !_won && !_ended && (AutoDfsStep ||
                (GuideDfs ? _traversal.CanBacktrack : _traversal.Waiting.Count > 1));
            _view.DfsAction(showDfsAction, Interactive, showDfsAction && AutoDfsStep && !_traversal.CanBacktrack);
            _view.Notice(_demo && _cursor == _demoFrames.Count - 1
                ? DemoComplexity.Text(GraphLessonData.LessonId(_lesson)) : _frame.Narration);
            _view.Wallet(!_demo && IsBasics ? _roads.Cost : 0, 0, !_demo && IsBasics);
            if (_demo)
            {
                RenderDemo();
                RenderDemoMotion();
            }
            else if (_activity == Activity.Visit) _view.Transfer(_frame, _visitBefore, _motion, _route);
            else if (_activity == Activity.Celebrate) _view.Wave(_frame, _motion);
            else if (_activity == Activity.Idle && _roadEdge != null) _view.RoadMotion(_roadEdge, _roadElapsed);
            else if (_activity == Activity.Relax) _view.Motion(_frame, Mathf.Clamp01(_motion / RelaxDuration));
        }

        private GraphFrame ChallengeFrame()
        {
            if (IsBasics)
                return new GraphFrame { Board = _roads.Board, Focus = new[] { _selected },
                    Wave = _activity == Activity.Celebrate,
                    Visited = _won ? _roads.Board.Vertices.Select(vertex => vertex.Id).ToArray() : Array.Empty<char>(),
                    Narration = $"Nối A tới mọi đỉnh trong {RoadBudget} xu. Chạm cạnh hoặc ô chi phí để tháo." };

            char rejected = _activity == Activity.Reject ? _moving : '\0';
            if (IsTraversal)
            {
                bool discovering = _traversal.ManualDiscovery && _traversal.HasDiscovery;
                char[] focus = Array.Empty<char>();
                if (GuideDfs && _activity == Activity.Idle && !_traversal.Finished)
                {
                    if (AutoDfsStep && _traversal.SuggestedDfsVisit is char next) focus = new[] { next };
                    else if (!AutoDfsStep)
                        focus = _traversal.Current == '\0' ? new[] { 'A' } : _traversal.UnvisitedNeighbors.ToArray();
                }
                else if (discovering)
                    focus = new[] { _traversal.Current };
                return new GraphFrame { Board = _traversal.Board,
                    Waiting = _traversal.Waiting.ToArray(), Visited = _traversal.Visited.ToArray(), Rejected = rejected,
                    Focus = focus,
                    DfsStack = DepthFirst,
                    Highlight = _traversal.DiscoveryEdges(), From = _traversal.Current,
                    Narration = TraversalNotice(discovering) };
            }

            GraphRelaxation? update = _activity == Activity.Relax ? _dijkstra.Pending : null;
            return new GraphFrame { Board = _dijkstra.Board, Distance = _dijkstra.Distance, Visited = _dijkstra.Settled.ToArray(),
                Path = _dijkstra.FinalPath(), Wave = _activity == Activity.Celebrate,
                Relaxation = update, Beat = update.HasValue ? _beat : GraphBeat.None,
                From = update?.From ?? '\0', To = update?.To ?? '\0', Rejected = rejected,
                Narration = "Chốt đỉnh chưa xét có khoảng cách nhỏ nhất từ A." };
        }

        private string TraversalNotice(bool discovering)
        {
            if (DepthFirst)
            {
                if (_traversal.Finished) return "Đã thăm hết các đỉnh. Visited ghi thứ tự thăm lần đầu.";
                string feedback = _activity == Activity.Reject ? "Thao tác chưa hợp lệ. " : "";
                if (!GuideDfs) return feedback + "Duyệt từ A. Top chỉ đỉnh hiện tại.";
                if (_traversal.CanBacktrack)
                    return feedback + $"Top là {_traversal.Current}. Hết đỉnh kề chưa thăm, bấm Quay lui.";
                if (_traversal.Current == '\0')
                    return feedback + (AutoDfsStep ? "Bấm Đi tiếp để thăm A và đưa A lên Stack." : "Bấm A để bắt đầu.");
                return feedback + (AutoDfsStep
                    ? $"Top là {_traversal.Current}. Bấm Đi tiếp để thăm {_traversal.SuggestedDfsVisit}."
                    : $"Top là {_traversal.Current}. Bấm một đỉnh kề chưa thăm được tô sáng.");
            }
            if (discovering) return "Chọn các đỉnh kề chưa phát hiện để đưa vào cuối hàng đợi.";
            return "Chạm đỉnh ở đầu Queue để duyệt theo chiều rộng.";
        }

        private void RenderDemo() => _view.Demo(_cursor, _demoFrames.Count, _frame.Operations, _playing, DemoFinished, SpeedNames[_speed]);

        private void RenderDemoMotion() => _view.DemoMotion(_frame, _cursor > 0 ? _demoFrames[_cursor - 1] : null, _demoElapsed);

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
            ClearWire();
            if (_audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

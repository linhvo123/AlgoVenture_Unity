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
        private int _level, _cursor, _speed, _seconds, _pointer;
        private char _selected, _moving, _dragFrom;
        private char[] _route = Array.Empty<char>();
        private string _comparison = "";
        private string _roadEdge;
        private float _roadElapsed;
        private Guid _attempt;
        private CancellationTokenSource _challengeRequest;
        private string _challengeStatus;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private float _elapsed, _motion, _demoElapsed;
        private bool _demo, _playing, _motionPaused, _won, _ended, _timeout, _syncQueued;
        private bool _focused = true, _background;

        internal bool IsBasics => _lesson == GraphLessonKind.Basics;
        internal bool IsDijkstra => _lesson == GraphLessonKind.Dijkstra;
        internal bool IsTraversal => !IsBasics && !IsDijkstra;
        internal bool DepthFirst => _lesson == GraphLessonKind.Dfs;
        internal int RoadBudget => _roads.Budget;
        private int LaunchLevel => _assignmentId != null && IsBasics ? 0 :
            _services.Progress.LessonStartingDifficulty(GraphLessonData.LessonId(_lesson), _services.Progress.NextGraphLevel(_lesson));
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen;
        private bool DemoFinished => _cursor == _demoFrames.Count - 1 && _demoElapsed >= DemoMotionTime;
        private float DemoMotionTime => _frame.Wave ? GraphLessonView.WaveDuration(_frame.Visited.Length) : IsTraversal && _cursor > 0
            ? GraphLessonView.MemoryDuration(_frame, _demoFrames[_cursor - 1]) : 0;
        private float RelaxDuration => _beat switch { GraphBeat.Travel => .58f, GraphBeat.Compare => .48f, _ => .42f };
        private bool Interactive => !_demo && _challengeStatus == null && !_ended && !_won && _activity == Activity.Idle;
        private bool CanAct => Interactive && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, GraphLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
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
                _demoFrames = GraphDemo.Create(lesson);
                Layout();
            }
            else StartChallenge(LaunchLevel);
        }

        private async void StartChallenge(int level)
        {
            if (_challengeRequest != null) return;
            var account = _services.Account;
            if (account?.IsSignedIn != true || (_assignmentId == null && level < 2))
            {
                _challengeStatus = null;
                BeginChallenge(level, Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _challengeRequest = request;
            _challengeStatus = "Đang lấy đề từ máy chủ…";
            BeginChallenge(level, Guid.Empty);
            try
            {
                var attempt = await account.IssueGraphChallengeAsync(_lesson, level, _assignmentId, request.Token);
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = null;
                BeginChallenge(level, attempt);
            }
            catch (Exception exception)
            {
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = exception is GameServiceException ? exception.Message : "Chưa lấy được đề đồ thị.";
                _challengeStatus += " Nhấn Chơi lại để thử lại.";
                Render();
            }
            finally
            {
                if (ReferenceEquals(_challengeRequest, request)) _challengeRequest = null;
            }
        }

        private void BeginChallenge(int level, Guid attempt)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _won = _ended = _timeout = _syncQueued = false;
            _activity = Activity.Idle;
            _beat = GraphBeat.None;
            _visitBefore = null;
            _roadEdge = null;
            _level = level;
            _attempt = attempt;
            _elapsed = 0;
            _seconds = -1;
            _selected = _moving = '\0';
            _comparison = "";
            if (IsBasics) _roads = new GraphRoadMission(level);
            else
            {
                var board = GraphLessonData.Challenge(_lesson, level);
                if (IsDijkstra) _dijkstra = new DijkstraExercise(board);
                else _traversal = new GraphTraversalExercise(board, DepthFirst);
            }
            var snapshotBoard = IsBasics ? _roads.Board : IsDijkstra ? _dijkstra.Board : _traversal.Board;
            var edges = IsBasics
                ? snapshotBoard.Vertices.SelectMany(v => snapshotBoard.Vertices.Where(w => v.Id < w.Id).Select(w => new { from = v.Id - 'A', to = w.Id - 'A', weight = _roads.RoadCost(v.Id, w.Id) })).Where(edge => edge.weight > 0).ToArray()
                : snapshotBoard.Edges.Select(edge => new { from = edge.From - 'A', to = edge.To - 'A', weight = edge.Weight }).ToArray();
            _telemetry.Begin(GraphLessonData.LessonId(_lesson), level, 1, _assignmentId, attempt, new { edges, budget = IsBasics ? _roads.Budget : 0 },
                serverIssued: _services.Account?.IsSignedIn == true && (level == 2 || _assignmentId != null));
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
            if (_services.Navigation.IsLoading || _challengeStatus != null) return;
            if (_demo) { UpdateDemo(); return; }

            float delta = Time.unscaledDeltaTime;
            if (!_won && !_ended && !(_activity == Activity.Visit && _traversal.Finished))
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + delta);
                Clock();
                if (_elapsed >= _timeLimit)
                {
                    _activity = Activity.Idle;
                    _ended = _timeout = true;
                    _telemetry.End("timed_out");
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
            _moving = id;
            if (IsTraversal)
            {
                _telemetry.Action("visit", id - 'A', null, id == _traversal.Next);
                if (id != _traversal.Next) { Reject(""); return; }
                _route = _traversal.RouteTo(id);
                _visitBefore = ChallengeFrame();
                _traversal.BeginVisit(id);
                while (_traversal.HasDiscovery) _traversal.DiscoverNext();
                Animate(Activity.Visit);
                Sound(_moveClip);
                return;
            }

            bool settled = _dijkstra.TrySettle(id);
            _telemetry.Action("settle", id - 'A', null, settled);
            if (!settled)
            {
                string message = _dijkstra.Settled.Contains(id) ? "Đã chốt" :
                    _dijkstra.Distance.ContainsKey(id) ? "Thử lại" : "Chưa có đường";
                Reject(message);
            }
            else if (_dijkstra.Finished) StartWin();
            else if (_dijkstra.Pending.HasValue)
            {
                _beat = GraphBeat.Travel;
                Animate(Activity.Relax);
                Sound(_moveClip);
            }
            else Idle();
        }

        private void Reject(string comparison)
        {
            _comparison = comparison;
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
            _telemetry.End("completed");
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
                    _services.Account.QueueCompletion(_attempt, id, _assignmentId, actions: WinningActions());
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

        private GameplayAction[] WinningActions()
        {
            if (IsBasics)
                return _roads.Board.Edges.Select(edge =>
                {
                    int from = Math.Min(edge.From, edge.To) - 'A', to = Math.Max(edge.From, edge.To) - 'A';
                    return new GameplayAction { Action = "build", Index = to * (to - 1) / 2 + from };
                }).ToArray();
            var visited = IsDijkstra ? _dijkstra.Settled : _traversal.Visited;
            string action = IsDijkstra ? "settle" : "visit";
            return visited.Select(vertex => new GameplayAction { Action = action, Index = vertex - 'A' }).ToArray();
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
                    ? _services.Account.IsAssignmentAttemptAccepted(_attempt) : _services.Progress.IsCompleted(GraphLessonData.LessonId(_lesson))) ? "Đã đồng bộ tiến độ." : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            if (_timeout)
            {
                _view.ShowResult("Hết giờ!", _elapsed, 0, false, "Đã hết thời gian làm bài. Bạn nhận 0 sao.");
                return;
            }
            int stars = _elapsed <= _timeLimit * .4f ? 3 : _elapsed <= _timeLimit * .8f ? 2 : 1;
            bool next = _assignmentId == null && _level < 2;
            if (IsBasics)
                _view.ShowResult(next ? $"Hoàn thành chặng {_level + 1}!" : "Hoàn thành Graph Basics!", _elapsed, stars, next,
                    "Từ A đã đi được tới mọi đỉnh.", ("Đỉnh đã nối", _roads.Board.Vertices.Count.ToString()),
                    ("Số cạnh", _roads.Board.Edges.Count.ToString()), ("Chi phí", $"{_roads.Cost}/{RoadBudget} xu"));
            else if (IsDijkstra)
                _view.ShowResult("Đường ngắn nhất!", _elapsed, stars, next,
                    string.Join(" → ", _dijkstra.FinalPath()) + " = " + _dijkstra.Distance['G']);
            else
            {
                string summary = string.Join(" → ", _traversal.Visited);
                if (!DepthFirst && _level == 2)
                    summary += "\nĐường ít cạnh nhất: " + string.Join(" → ", _traversal.PathFromStart('G'));
                _view.ShowResult("Đã duyệt hết đồ thị!", _elapsed, stars, next, summary);
            }
        }

        internal void Restart()
        {
            if (!Paused && !_demo) StartChallenge(_level);
        }

        internal void Advance()
        {
            if (!_demo && _won && _ended && _assignmentId == null && _level < 2) StartChallenge(_level + 1);
        }

        private void UpdateDemo()
        {
            if (_motionPaused) return;
            if (!_playing && _demoElapsed >= _frame.Seconds) return;
            bool wasFinished = DemoFinished;
            _demoElapsed = Mathf.Min(_frame.Seconds, _demoElapsed + Time.unscaledDeltaTime * Speeds[_speed]);
            RenderDemoMotion();
            if (!wasFinished && DemoFinished) RenderDemo();
            if (_playing && _demoElapsed >= _frame.Seconds && _cursor < _demoFrames.Count - 1)
                ShowFrame(_cursor + 1);
        }

        private void ShowFrame(int index)
        {
            _audio.Stop();
            _cursor = index;
            _demoElapsed = 0;
            if (index == _demoFrames.Count - 1) _playing = false;
            Render();
            if (index > 0)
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
            if (_playing && _cursor == 0) ShowFrame(1);
            else RenderDemo();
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
            _view.Notice(_challengeStatus ?? _frame.Narration);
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
                return new GraphFrame { Board = _traversal.Board,
                    Waiting = _traversal.Waiting.ToArray(), Visited = _traversal.Visited.ToArray(), Rejected = rejected,
                    Highlight = _traversal.DiscoveryEdges(), From = _traversal.Current,
                    Narration = DepthFirst ? "Chạm đỉnh trên cùng của Stack để duyệt theo chiều sâu." :
                        "Chạm đỉnh ở đầu Queue để duyệt theo chiều rộng." };

            GraphRelaxation? update = _activity == Activity.Relax ? _dijkstra.Pending : null;
            return new GraphFrame { Board = _dijkstra.Board, Distance = _dijkstra.Distance, Visited = _dijkstra.Settled.ToArray(),
                Path = _dijkstra.FinalPath(), Wave = _activity == Activity.Celebrate,
                Relaxation = update, Beat = update.HasValue ? _beat : GraphBeat.None,
                From = update?.From ?? '\0', To = update?.To ?? '\0', Rejected = rejected, Comparison = _comparison,
                Narration = "Chốt đỉnh chưa xét có khoảng cách nhỏ nhất từ A." };
        }

        private void RenderDemo() => _view.Demo(_cursor, _demoFrames.Count, _frame.Operations, _playing, DemoFinished, SpeedNames[_speed]);

        private void RenderDemoMotion() => _view.DemoMotion(_frame, _cursor > 0 ? _demoFrames[_cursor - 1] : null, _demoElapsed);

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
            ClearWire();
            if (_audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            _challengeRequest?.Cancel();
            _challengeRequest = null;
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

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
        private enum Activity { Idle, Visit, Reject, Celebrate, RevealResult }
        private const float DijkstraZoomDuration = .36f;
        private const float ResultRevealDuration = .24f;
        private float _timeLimit = 300;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedNames = { "1x", "1.5x", "2x" };
        private GraphLessonKind _lesson;
        private ApplicationServices _services;
        private GraphLessonView _view;
        private GraphChallengeRound _round;
        private GraphRoadMission _roads => _round?.Roads;
        private GraphTraversalExercise _traversal => _round?.Traversal;
        private DijkstraExercise _dijkstra => _round?.Dijkstra;
        private int _mistakes => _round?.Mistakes ?? 0;
        private bool _won => _round?.Session.Won == true;
        private bool _ended => _round?.Session.Ended == true;
        private bool _timeout => _round?.Session.TimedOut == true;
        private float _elapsed { get => _round?.Session.Elapsed ?? 0; set => _round.Session.Elapsed = value; }
        private GraphFrame _frame;
        private GraphFrame _visitBefore;
        private string _assignmentId;
        private IReadOnlyList<GraphFrame> _demoFrames;
        private AudioSource _audio;
        private AudioClip _moveClip, _updateClip, _retryClip, _finishClip;
        private Activity _activity;
        private int _level, _cursor, _speed, _seconds, _pointer;
        private char _selected, _moving, _dragFrom, _dijkstraTarget;
        private string _dijkstraFeedback;
        private char[] _route = Array.Empty<char>();
        private string _roadEdge;
        private float _roadElapsed;
        private Guid _attempt;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private float _motion, _demoElapsed;
        private float _timeoutFeedbackUntil;
        private bool _demo, _playing, _motionPaused, _syncQueued;
        private bool _focused = true, _background;

        internal GraphLessonKind Kind => _lesson;
        internal bool IsBasics => _lesson == GraphLessonKind.Basics;
        internal bool IsDijkstra => _lesson == GraphLessonKind.Dijkstra;
        internal bool ExpandDijkstraResult => IsDijkstra && _level == 2 && _won;
        private float ResultZoomDuration => ExpandDijkstraResult ? DijkstraZoomDuration : 0;
        internal bool IsTraversal => !IsBasics && !IsDijkstra;
        internal bool DepthFirst => _lesson == GraphLessonKind.Dfs;
        internal int TraversalCapacity => (_demo ? _demoFrames[0].Board : _traversal.Board).Vertices.Count;
        internal int RoadBudget => _roads.Budget;
        private int LaunchLevel => _assignmentId != null && IsBasics ? 0 :
            _services.Progress.LessonStartingDifficulty(GraphLessonData.LessonId(_lesson), _services.Progress.NextGraphLevel(_lesson));
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen || _view.ConfirmationOpen;
        private bool DemoFinished => _cursor == _demoFrames.Count - 1 && _demoElapsed >= DemoMotionTime;
        private float DemoMotionTime => _frame.Wave ? GraphLessonView.WaveDuration(_frame.Visited.Length) : IsTraversal && _cursor > 0
            ? GraphLessonView.MemoryDuration(_frame, _demoFrames[_cursor - 1]) : 0;
        private bool Interactive => !_demo && !_ended && !_won && _activity == Activity.Idle;
        private bool CanAct => Interactive && !Paused && !_services.Navigation.IsLoading && _round.Session.CanAcceptInput();
        internal bool CanUseDijkstraNumberLine() => isActiveAndEnabled && CanAct && _dijkstraTarget != '\0';
        internal bool CanReviewEdge(string id) => _dijkstra.PendingEdges.Any(edge => edge.Id == id);
        internal bool CanSelectDijkstraVertex(char id) => _dijkstra.PendingEdges.Count == 0 || _dijkstra.PendingTo(id).HasValue;

        internal void Open(ApplicationServices services, GraphLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back, request);
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => StartChallenge(_level));
            _lesson = lesson;
            _timeLimit = services.Progress.LessonTimeLimit(request.LessonId, 300);
            _assignmentId = services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _moveClip = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _updateClip = Resources.Load<AudioClip>("Queue/sfx-queue-land");
            _retryClip = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _finishClip = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new GraphLessonView((RectTransform)transform, services, this, request.LessonId, heading, body, happy, encouraging, back);
            _view.SetTitle(request.Title);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
                _demoFrames = DemoComplexity.Append(GraphDemo.Create(lesson));
                Layout();
            }
            else StartChallenge(request.DifficultyLevel ?? LaunchLevel);
        }

        internal void StartChallenge(int level)
            => LessonChallengeLoader.Run(this, _services.Account, GraphLessonData.LessonId(_lesson), level, _assignmentId,
                true, challenge => BeginChallenge(level, challenge));

        private void BeginChallenge(int level, LessonChallenge challenge)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _syncQueued = false;
            _activity = Activity.Idle;
            _timeoutFeedbackUntil = 0;
            _visitBefore = null;
            _roadEdge = null;
            if (challenge?.Difficulty != null) level = LessonChallenge.LevelOr(challenge, level);
            _level = level;
            _timeLimit = LessonChallenge.TimeLimitOr(challenge,
                () => _services.Progress.LessonTimeLimit(GraphLessonData.LessonId(_lesson), 300, level));
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _seconds = -1;
            _selected = _moving = _dijkstraTarget = '\0';
            _dijkstraFeedback = null;
            _round = new GraphChallengeRound(_lesson, level, challenge?.Graph, _timeLimit);
            _round.Session.Elapsed = (challenge?.ElapsedSinceIssueMs ?? 0) / 1000f;
            if (_assignmentId != null) _telemetry.TrackAssignmentTime(_round.Session, challenge?.AttemptId ?? Guid.Empty);
            _telemetry.Begin(GraphLessonData.LessonId(_lesson), level, 1, _assignmentId, _attempt,
                _round.InputSnapshot(), serverIssued: challenge != null,
                elapsedSinceIssueMs: challenge?.ElapsedSinceIssueMs ?? 0);
            _telemetry.Replay(e => ClassroomReplay.Replay(_round, e));
            _round.Moved += _telemetry.Action;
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
                _view.CancelDijkstraDrag();
                if (_audio.isPlaying) _audio.Stop();
                return;
            }
            if (_services.Navigation.IsLoading) return;
            if (_demo) { UpdateDemo(); return; }

            if (_timeoutFeedbackUntil > 0)
            {
                if (Time.unscaledTime >= _timeoutFeedbackUntil)
                {
                    _timeoutFeedbackUntil = 0;
                    ShowTimeout(playSound: false);
                }
                return;
            }

            float delta = Time.unscaledDeltaTime;
            if (!_ended)
            {
                bool expired = _round.Session.Advance(delta);
                Clock();
                if (expired)
                {
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    if (IsDijkstra && (_activity == Activity.Reject || _view.DijkstraRetryVisible))
                        _timeoutFeedbackUntil = Time.unscaledTime + DijkstraNumberLine.RetryDuration;
                    else ShowTimeout(playSound: true);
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
            // The first frame after building the result can span the whole fade on
            // a busy device. Show intermediate frames before enabling its actions.
            // Only this post-win transition is bounded, never the gameplay clock.
            _motion += _activity == Activity.RevealResult ? Mathf.Min(delta, ResultRevealDuration / 3) : delta;
            float duration = _activity switch
            {
                Activity.Visit => GraphLessonView.MemoryDuration(_frame, _visitBefore),
                Activity.Reject => IsDijkstra ? 1.12f : .56f,
                Activity.RevealResult => ResultRevealDuration,
                _ => ResultZoomDuration + GraphLessonView.WaveDuration(_frame.Path.Length > 0 ? _frame.Path.Length : _frame.Visited.Length)
            };
            float progress = Mathf.Clamp01(_motion / duration);
            if (_activity == Activity.Visit) _view.Transfer(_frame, _visitBefore, _motion, _route);
            else if (_activity == Activity.Celebrate) RenderCelebration();
            else if (_activity == Activity.RevealResult) _view.RevealResult(progress);
            else _view.Motion(_frame, progress);
            if (progress < 1) return;

            switch (_activity)
            {
                case Activity.Visit:
                    _visitBefore = null;
                    Sound(_updateClip);
                    if (_won) Celebrate();
                    else Idle();
                    break;
                case Activity.Reject:
                    Idle();
                    break;
                case Activity.Celebrate:
                    _activity = Activity.Idle;
                    ShowResult();
                    if (ExpandDijkstraResult)
                    {
                        _activity = Activity.RevealResult;
                        _motion = 0;
                        _view.RevealResult(0);
                    }
                    break;
                case Activity.RevealResult:
                    _activity = Activity.Idle;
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
            if (_view.DijkstraInputBusy) return;
            _dijkstraFeedback = null;
            if (_dijkstra.PendingEdges.Count > 0) { SelectDijkstraEdge(id); return; }
            _moving = id;
            if (!_round.Settle(id)) Reject();
            else if (_won) StartWin();
            else
            {
                Sound(_moveClip);
                Render();
            }
        }

        private void Traverse(char id)
        {
            var before = ChallengeFrame();
            _moving = id;
            var route = _traversal.RouteTo(id);
            bool accepted = _round.Visit(id, out bool discovering);
            _route = discovering ? Array.Empty<char>() : route;
            if (!accepted) { Reject(); return; }

            _visitBefore = before;
            if (_won) SaveWin();
            Animate(Activity.Visit);
            Sound(_moveClip);
        }

        internal void DfsPathAction()
        {
            if (!CanAct || !DepthFirst || _traversal.Waiting.Count < 2) return;

            char from = _traversal.Current;
            var before = ChallengeFrame();
            bool accepted = _round.Backtrack();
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
            Animate(Activity.Reject);
            Sound(_retryClip);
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
            if (!CanAct) return;
            if (IsDijkstra)
            {
                if (!_view.DijkstraInputBusy)
                    SelectDijkstraEdge(_dijkstra.PendingEdges.FirstOrDefault(edge => edge.Id == id).Other(_dijkstra.Current));
                return;
            }
            if (!IsBasics) return;
            bool removed = _round.Remove(id);
            if (!removed) return;
            _selected = '\0';
            _roadEdge = null;
            if (_won) StartWin();
            else Render();
        }

        private void SelectDijkstraEdge(char target)
        {
            if (_dijkstraTarget == target || !_dijkstra.PendingTo(target).HasValue) return;
            _dijkstraTarget = target;
            _dijkstraFeedback = null;
            Sound(_moveClip);
            Render();
        }

        internal bool ConfirmDijkstraEdge(bool update)
        {
            if (!CanUseDijkstraNumberLine()) return false;
            if (!_round.ReviewDijkstraEdge(_dijkstraTarget, update))
            {
                _dijkstraFeedback = "Chỉ cập nhật khi đường vừa thử ngắn hơn.";
                Sound(_retryClip);
                _view.Notice(_dijkstraFeedback);
                return false;
            }
            _dijkstraTarget = '\0';
            _dijkstraFeedback = null;
            Sound(_updateClip);
            Render();
            return true;
        }

        internal bool DijkstraTokenPlaced(int candidate)
        {
            if (!CanAct) return false;
            bool accepted = _round.PlaceDijkstraDistance(_dijkstraTarget, candidate);
            _dijkstraFeedback = accepted ? "So sánh khoảng cách vừa thử với khoảng cách đang ghi."
                : "Đếm lại số bước theo trọng số cạnh.";
            if (!accepted) Sound(_retryClip);
            _view.Notice(_dijkstraFeedback);
            return accepted;
        }

        private void Connect(char from, char to)
        {
            _selected = '\0';
            bool connected = _round.Connect(from, to);
            if (connected)
            {
                _roadEdge = from < to ? string.Concat(from, to) : string.Concat(to, from);
                _roadElapsed = 0;
                _services.Audio.PlayTap();
            }
            if (_won) StartWin();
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
            SaveWin();
            Celebrate();
        }

        private void Celebrate()
        {
            Animate(Activity.Celebrate);
            Sound(_finishClip);
        }

        private void SaveWin()
        {
            bool official = ChallengeProgression.ExpectsOfficialResult(_level, _assignmentId);
            var proof = official ? _round.Roads?.CopyActions() ?? _round.Dijkstra?.CopyActions() ?? _round.Traversal.CopyActions() : null;
            _telemetry.Complete(_elapsed, _round.Session.TimeScore, official, proof);
            string id = GraphLessonData.LessonId(_lesson);
            try
            {
                _syncQueued = LessonCompletion.SaveGraph(_services, _attempt, _lesson, _level, _assignmentId, proof);
                if (_syncQueued)
                {
                    _view.Sync("Đang chờ đồng bộ.");
                    _ = SyncWin();
                }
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
            string title = _timeout ? "Hết giờ!" : IsBasics
                ? (_assignmentId == null && _level < 2 ? $"Hoàn thành chặng {_level + 1}!" : "Hoàn thành Graph Basics!")
                : IsDijkstra ? "Đường ngắn nhất!" : "Đã duyệt hết đồ thị!";
            int stars = _round.Session.Stars;
            _view.ShowResult(title, _round.Session.Used, stars, _level, _mistakes);
        }

        private void ShowTimeout(bool playSound)
        {
            _activity = Activity.Idle;
            ClearWire();
            Render();
            if (playSound) Sound(_retryClip);
            ShowResult();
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
                LearningSceneEntry.StartDemoChallenge(this, LaunchLevel, StartChallenge);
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
            if (IsDijkstra)
                _view.DijkstraInput(!_demo && !_ended ? _dijkstra.PendingTo(_dijkstraTarget) : null);
            bool showBacktrack = !_demo && DepthFirst && !_won && !_ended && _traversal.Waiting.Count > 1;
            _view.DfsAction(showBacktrack, Interactive);
            _view.Notice(_demo && _cursor == _demoFrames.Count - 1
                ? DemoComplexity.Text(GraphLessonData.LessonId(_lesson)) : _frame.Narration);
            _view.Wallet(!_demo && IsBasics ? _roads.Cost : 0, 0, !_demo && IsBasics);
            if (_demo)
            {
                RenderDemo();
                RenderDemoMotion();
            }
            else if (_activity == Activity.Visit) _view.Transfer(_frame, _visitBefore, _motion, _route);
            else if (_activity == Activity.Celebrate) RenderCelebration();
            else if (ExpandDijkstraResult) _view.ZoomDijkstraResult(1);
            else if (_activity == Activity.Idle && _roadEdge != null) _view.RoadMotion(_roadEdge, _roadElapsed);
        }

        private void RenderCelebration()
        {
            if (ExpandDijkstraResult)
                _view.ZoomDijkstraResult(_motion / DijkstraZoomDuration);
            _view.Wave(_frame, Mathf.Max(0, _motion - ResultZoomDuration));
        }

        private GraphFrame ChallengeFrame()
        {
            if (IsBasics)
                return new GraphFrame { Board = _roads.Board, Focus = new[] { _selected },
                    Wave = _activity == Activity.Celebrate,
                    Visited = _won ? _roads.Board.Vertices.Select(vertex => vertex.Id).ToArray() : Array.Empty<char>(),
                    Narration = $"Nối A tới mọi đỉnh trong {RoadBudget} xu." };

            char rejected = _activity == Activity.Reject ? _moving : '\0';
            if (IsTraversal)
            {
                return new GraphFrame { Board = _traversal.Board,
                    Waiting = _traversal.Waiting.ToArray(), Visited = _traversal.Visited.ToArray(), Rejected = rejected,
                    DfsStack = DepthFirst,
                    Highlight = _traversal.DiscoveryEdges(), From = _traversal.Current,
                    Narration = DepthFirst ? "Duyệt hết các đỉnh theo chiều sâu." : "Duyệt hết các đỉnh theo chiều rộng." };
            }

            var review = _dijkstra.PendingTo(_dijkstraTarget);
            var edges = _dijkstra.PendingEdges;
            string instruction = _dijkstraFeedback ?? (_won ? "Đã tìm thấy đường đi ngắn nhất." :
                review is GraphRelaxation edge ? $"Bấm ô cách vị trí đầu {edge.Weight} bước hoặc kéo quân tới đó." :
                edges.Count > 0 ? $"Chọn một cạnh chưa xét từ {_dijkstra.Current}." :
                "Chốt đỉnh chưa chốt có khoảng cách tạm nhỏ nhất.");
            return new GraphFrame { Board = _dijkstra.Board, Distance = _dijkstra.Distance, Visited = _dijkstra.Settled.ToArray(),
                Path = _won ? _dijkstra.FinalPath() : Array.Empty<char>(), Wave = _activity == Activity.Celebrate,
                Focus = edges.Count > 0 ? new[] { _dijkstra.Current } : Array.Empty<char>(),
                Highlight = _level == 0 && review == null ? edges.Select(edge => edge.Id).ToArray() : Array.Empty<string>(),
                From = review?.From ?? '\0', To = review?.To ?? '\0',
                ShowUnknownDistance = true, Rejected = rejected, Narration = instruction };
        }

        private void RenderDemo() => _view.Demo(_cursor, _demoFrames.Count, _frame.Operations, _playing, DemoFinished, SpeedNames[_speed]);

        private void RenderDemoMotion() => _view.DemoMotion(_frame, _cursor > 0 ? _demoFrames[_cursor - 1] : null, _demoElapsed);

        private void Clock()
        {
            int seconds = Mathf.CeilToInt(_round.Session.Remaining);
            if (seconds == _seconds) return;
            _seconds = seconds;
            _view.Clock(seconds, _timeLimit, _round.Session.TimeScore);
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
            _view?.CancelDijkstraDrag();
            if (_audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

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
        private enum Activity { Idle, Visit, Reject, Relax, Celebrate }
        private const float Limit = 300;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedNames = { "1x", "1.5x", "2x" };
        private GraphLessonKind _lesson;
        private ApplicationServices _services;
        private GraphLessonView _view;
        private GraphRoadMission _roads;
        private GraphTraversalExercise _traversal;
        private DijkstraExercise _dijkstra;
        private GraphFrame _frame;
        private IReadOnlyList<GraphFrame> _demoFrames;
        private AudioSource _audio;
        private AudioClip _moveClip, _updateClip, _retryClip, _finishClip;
        private Activity _activity;
        private GraphBeat _beat;
        private int _level, _cursor, _speed, _seconds, _pointer;
        private char _selected, _moving, _dragFrom;
        private char[] _route = Array.Empty<char>();
        private string _comparison = "";
        private Guid _attempt;
        private Vector2 _lastSize;
        private float _elapsed, _motion, _demoElapsed;
        private bool _demo, _playing, _motionPaused, _won, _ended, _timeout, _syncQueued;
        private bool _focused = true, _background;

        internal bool IsBasics => _lesson == GraphLessonKind.Basics;
        internal bool IsDijkstra => _lesson == GraphLessonKind.Dijkstra;
        internal bool IsTraversal => !IsBasics && !IsDijkstra;
        internal bool DepthFirst => _lesson == GraphLessonKind.Dfs;
        private bool Paused => !_focused || _background || _view.SettingsOpen;
        private bool Interactive => !_demo && !_ended && !_won && _activity == Activity.Idle;
        private bool CanAct => Interactive && !Paused && !_services.Navigation.IsLoading;

        internal void Open(ApplicationServices services, GraphLessonKind lesson, LessonLaunch request,
            TMP_FontAsset heading, TMP_FontAsset body, Action back)
        {
            _services = services;
            _lesson = lesson;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _moveClip = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _updateClip = Resources.Load<AudioClip>("Queue/sfx-queue-land");
            _retryClip = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _finishClip = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new GraphLessonView((RectTransform)transform, this, request.Title, heading, body, back);
            _view.SoundLabel(services.Progress.SoundEnabled);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
                _demoFrames = GraphDemo.Create(lesson);
                Layout();
            }
            else StartChallenge(services.Progress.NextGraphLevel(lesson));
        }

        private void StartChallenge(int level)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _won = _ended = _timeout = _syncQueued = false;
            _activity = Activity.Idle;
            _beat = GraphBeat.None;
            _level = level;
            _attempt = Guid.NewGuid();
            _elapsed = 0;
            _seconds = -1;
            _selected = _moving = '\0';
            _comparison = "";
            var board = GraphLessonData.Challenge(_lesson, level);
            if (IsBasics) _roads = new GraphRoadMission();
            else if (IsDijkstra) _dijkstra = new DijkstraExercise(board);
            else _traversal = new GraphTraversalExercise(board, DepthFirst);
            ClearWire();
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
                ClearWire();
                if (_audio.isPlaying) _audio.Stop();
                return;
            }
            if (_services.Navigation.IsLoading) return;
            if (_demo) { UpdateDemo(); return; }

            float delta = Time.unscaledDeltaTime;
            if (!_won && !_ended)
            {
                _elapsed = Mathf.Min(Limit, _elapsed + delta);
                Clock();
                if (_elapsed >= Limit)
                {
                    _activity = Activity.Idle;
                    _ended = _timeout = true;
                    ClearWire();
                    Render();
                    Sound(_retryClip);
                    ShowResult();
                    return;
                }
            }

            if (_activity == Activity.Idle) return;
            _motion += delta;
            float duration = _activity switch
            {
                Activity.Visit => .64f,
                Activity.Reject => IsDijkstra ? 1.12f : .56f,
                Activity.Relax => _beat == GraphBeat.Compare ? .40f : .34f,
                _ => .72f
            };
            float progress = Mathf.Clamp01(_motion / duration);
            if (_activity == Activity.Visit) _view.Transfer(_frame, _moving, _route, progress);
            else if (_activity == Activity.Celebrate) _view.Wave(_frame.Path.Length > 0 ? _frame.Path : _frame.Visited, _motion);
            else _view.Motion(_frame, progress);
            if (progress < 1) return;

            switch (_activity)
            {
                case Activity.Visit:
                    _traversal.BeginVisit(_moving);
                    while (_traversal.HasDiscovery) _traversal.DiscoverNext();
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
                if (id != _traversal.Next) { Reject(""); return; }
                _route = _traversal.RouteTo(id);
                Animate(Activity.Visit);
                Sound(_moveClip);
                return;
            }

            if (!_dijkstra.TrySettle(id))
            {
                string message = _dijkstra.Settled.Contains(id) ? "Đã chốt" :
                    _dijkstra.Distance.TryGetValue(id, out int value) ? $"{value} > {_dijkstra.Minimum}" : "Chưa có đường";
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
            if (!IsBasics || !CanAct || !_roads.Remove(id)) return;
            _selected = '\0';
            if (_roads.Finished) StartWin();
            else Render();
        }

        private void Connect(char from, char to)
        {
            _selected = '\0';
            if (_roads.Connect(from, to)) _services.Audio.PlayTap();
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
            _view.Wire(_dragFrom, point);
            _view.Wallet(_roads.Cost, GraphRoadMission.RoadCost(_dragFrom, _view.VertexAt(point)), true);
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
            _won = true;
            Animate(Activity.Celebrate);
            Sound(_finishClip);
        }

        private void SaveWin()
        {
            string id = GraphLessonData.LessonId(_lesson);
            try
            {
                if (!IsBasics && _level < 2) _services.Progress.CompleteGraphPractice(_lesson, _level);
                else if (_services.Account?.IsSignedIn == true)
                {
                    _services.Account.QueueCompletion(_attempt, id);
                    _syncQueued = true;
                    RenderSync();
                    _ = _services.Account.SyncAsync();
                }
                else _services.Progress.CompleteLesson(id, recordGuestPractice: true);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save " + id + " progress (" + error.GetType().Name + ").");
                _view.Sync("Đã thắng màn. Chưa lưu được tiến độ.");
            }
        }

        private void RenderSync()
        {
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ?? (_services.Progress.IsCompleted(GraphLessonData.LessonId(_lesson))
                ? "Đã đồng bộ tiến độ." : "Đang chờ đồng bộ."));
        }

        private void ShowResult()
        {
            int seconds = Mathf.FloorToInt(_elapsed);
            string summary = $"Thời gian: {seconds / 60:00}:{seconds % 60:00}";
            if (!_timeout)
            {
                if (IsBasics) summary += $"\nĐỉnh đã nối: 5  ·  Số cạnh: {_roads.Board.Edges.Count}\nChi phí: {_roads.Cost}/10 xu";
                else if (IsDijkstra) summary += $"\n{string.Join(" → ", _dijkstra.FinalPath())}\nKhoảng cách ngắn nhất: {_dijkstra.Distance['G']}";
                else summary += "\nThứ tự duyệt\n" + string.Join(" → ", _traversal.Visited);
            }
            int stars = _timeout ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            _view.ShowResult(_timeout ? "Hết thời gian" : "Hoàn thành!", summary, stars, !_timeout && !IsBasics && _level < 2);
        }

        internal void Restart()
        {
            if (!Paused && !_demo) StartChallenge(_level);
        }

        internal void Advance()
        {
            if (!_demo && _won && _ended && _level < 2 && !IsBasics) StartChallenge(_level + 1);
        }

        private void UpdateDemo()
        {
            if (_motionPaused) return;
            _demoElapsed += Time.unscaledDeltaTime * Speeds[_speed];
            _view.Motion(_frame, Mathf.Clamp01(_demoElapsed / Mathf.Min(.9f, _frame.Seconds)));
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
            if (index > 0) Sound(_frame.Beat == GraphBeat.Land ? _updateClip : _moveClip);
        }

        internal void Step(int direction)
        {
            if (!_demo || Paused) return;
            _playing = _motionPaused = false;
            int next = direction > 0 && _cursor == _demoFrames.Count - 1 ? 0 : Mathf.Clamp(_cursor + direction, 0, _demoFrames.Count - 1);
            ShowFrame(next);
        }

        internal void Play()
        {
            if (!_demo || Paused) return;
            if (_cursor == _demoFrames.Count - 1)
            {
                StartChallenge(_services.Progress.NextGraphLevel(_lesson));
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
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            ClearWire();
            _view.Layout(_lastSize, _demo, _level);
            Render();
        }

        private void Render()
        {
            _frame = _demo ? _demoFrames[_cursor] : ChallengeFrame();
            _view.Board(_frame, Interactive, !_demo && IsBasics);
            _view.Notice(_frame.Narration);
            _view.Wallet(!_demo && IsBasics ? _roads.Cost : 0, 0, !_demo && IsBasics);
            if (_demo)
            {
                RenderDemo();
                _view.Motion(_frame, Mathf.Clamp01(_demoElapsed / Mathf.Min(.9f, _frame.Seconds)));
            }
        }

        private GraphFrame ChallengeFrame()
        {
            if (IsBasics)
                return new GraphFrame { Board = _roads.Board, Focus = new[] { _selected },
                    Visited = _won ? _roads.Board.Vertices.Select(vertex => vertex.Id).ToArray() : Array.Empty<char>(),
                    Narration = "Nối A tới mọi đỉnh với tối đa 10 xu. Chạm cạnh để tháo." };

            char rejected = _activity == Activity.Reject ? _moving : '\0';
            if (IsTraversal)
                return new GraphFrame { Board = _traversal.Board, Focus = new[] { _traversal.Next },
                    Waiting = _traversal.Waiting.ToArray(), Visited = _traversal.Visited.ToArray(), Rejected = rejected,
                    Narration = DepthFirst ? "Chạm đỉnh trên cùng của Stack để duyệt theo chiều sâu." :
                        "Chạm đỉnh ở đầu Queue để duyệt theo chiều rộng." };

            GraphRelaxation? update = _activity == Activity.Relax ? _dijkstra.Pending : null;
            return new GraphFrame { Board = _dijkstra.Board, Distance = _dijkstra.Distance, Visited = _dijkstra.Settled.ToArray(),
                Path = _dijkstra.FinalPath(), Relaxation = update, Beat = update.HasValue ? _beat : GraphBeat.None,
                From = update?.From ?? '\0', To = update?.To ?? '\0', Rejected = rejected, Comparison = _comparison,
                Focus = rejected == '\0' ? new[] { _dijkstra.Current } : _dijkstra.Distance.Where(pair =>
                    !_dijkstra.Settled.Contains(pair.Key) && pair.Value == _dijkstra.Minimum).Select(pair => pair.Key).ToArray(),
                Narration = "Chốt đỉnh chưa xét có khoảng cách nhỏ nhất từ A." };
        }

        private void RenderDemo() => _view.Demo(_cursor, _demoFrames.Count, _playing, SpeedNames[_speed]);

        private void Clock()
        {
            int seconds = Mathf.CeilToInt(Limit - _elapsed);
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
            ClearWire();
            if (_audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

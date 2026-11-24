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
    internal sealed partial class QuickLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private enum Phase { Playing, Settling, Returning, Entering, Centering, Wave, Result }
        private readonly SortLessonChallenge _challenge = new();
        private float TimeLimit => _challenge.TimeLimit;
        private const float WaveStep = .15f, WavePulse = .52f;
        private static readonly int[] DemoInput = { 8, 3, 6, 2, 5 };
        private static readonly int[] LevelCounts = { 5, 7, 8 };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private ApplicationServices _services;
        private AudioSource _audio;
        private AudioClip _scan, _retryAudio, _finish, _waveAudio, _pivotAudio, _dropAudio;
        private QuickSort _model;
        private IReadOnlyList<QuickDemoFrame> _frames;
        private QuickDemoFrame Frame => _frames[_cursor];
        private bool _demo, _playing, _demoMotionPaused, _timeout, _focused = true, _background, _returningFinal;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool CanInteract => !_demo && !Paused && !_timeout && _phase == Phase.Playing;
        private bool CanMove => CanInteract && _motion <= 0;
        private bool DemoDone => _demo && _cursor == _frames.Count - 1;
        private Phase _phase;
        private Guid _attempt;
        private bool _reportSync;
        private int _level, _cursor, _speed, _mistakes, _waveCount;
        private int _hover = -1, _selected = -1, _drag = -1, _pointerId, _wrong = -1;
        private QuickLane? _over, _previewLane;
        private Rect _previewOriginHit;
        private Vector2 _grab;
        private float _elapsed, _frameTime, _phaseTime, _motion, _motionDuration, _errorTime;
        private ArrayTileLift _demoLift;
        private float _demoLiftTime;

        internal void Open(ApplicationServices services, LessonLaunch request, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _view = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Quick");
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _scan = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _retryAudio = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _finish = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _waveAudio = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _pivotAudio = Resources.Load<AudioClip>("Quick/sfx-pivot");
            _dropAudio = Resources.Load<AudioClip>("Quick/sfx-drop");
            Build(happy, encouraging, back);
            _title.text = request.Title;
            _challenge.TimeLimitForLevel = level => services.Progress.LessonTimeLimit(request.LessonId, 300, level);
            _challenge.DefaultSortOrder = services.Progress.LessonSortOrder(request.LessonId);
            _challenge.Preview = request.Preview?.Configuration(request.LessonId);
            if (_services.Account != null) _services.Account.SyncChanged += RenderSync;
            _challenge.AssignmentId = _services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
            _frames = DemoComplexity.Append(QuickSort.Demonstrate(DemoInput));
                _model = Frame.Board;
                BeginDemoLift();
                Layout();
            }
            else StartChallenge(request.DifficultyLevel ?? services.Progress.LessonStartingDifficulty("quick", _services.Progress.NextQuickLevel));
        }

        private void Restart()
        {
            if (!_demo) { StartChallenge(_level); return; }
            _playing = _demoMotionPaused = false;
            _audio.Stop();
            ShowFrame(0);
        }

        private void StartChallenge(int level) =>
            _challenge.Start(this, _services.Account, "quick", level, RandomInput, BeginChallenge);

        private static int[] RandomInput(int level)
        {
            var pool = Enumerable.Range(1, 19).ToArray();
            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            return pool.Take(LevelCounts[level]).ToArray();
        }

        private void BeginChallenge(int level, int[] input, Guid attempt)
        {
            _telemetry.Begin("quick", level, 1, _challenge.AssignmentId, attempt, new { input, sortOrder = _challenge.SortOrder },
                serverIssued: _challenge.ServerIssued);
            _level = level;
            _model = new QuickSort(input, _challenge.SortOrder);
            _title.text = _services.Progress.LessonName("quick", "Quick Sort") + " · " +
                (SortDirection.IsDescending(_challenge.SortOrder) ? "Lớn đến nhỏ" : "Nhỏ đến lớn");
            _attempt = attempt;
            _demo = _playing = _timeout = _returningFinal = _reportSync = false;
            _phase = Phase.Playing;
            _elapsed = _motion = _errorTime = 0;
            _mistakes = 0;
            _wrong = -1;
            Array.Clear(_settled, 0, _settled.Length);
            CancelPointer();
            _audio.Stop();
            _settings.gameObject.SetActive(false);
            _result.Hide();
            _result.Sync = "";
            Layout();
        }

        private void Update()
        {
            if (_model == null) return;
            if (((RectTransform)transform).rect.size != _lastSize) Layout();
            if (_focused && !_view.ConfirmationOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_settings.gameObject.activeSelf) HideSettings();
                else CancelPointer();
            }
            if (Paused || _timeout) return;
            float delta = Time.unscaledDeltaTime;
            if (!_demo && !_returningFinal && !_model.Finished)
            {
                _elapsed = Mathf.Min(TimeLimit, _elapsed + delta);
                RenderClock();
                if (LessonTiming.Expired(_elapsed, TimeLimit, _mistakes))
                {
                    _timeout = true;
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    _motion = _errorTime = 0;
                    CancelPointer();
                    RenderTiles();
                    Play(_retryAudio);
                    ShowResult();
                    return;
                }
            }
            if (_demo && _demoMotionPaused) return;
            float animationDelta = delta * (_demo ? Speeds[_speed] : 1);
            if (_motion > 0)
            {
                _motion = Mathf.Max(0, _motion - animationDelta);
                RenderTiles();
                RenderLines();
                RenderGuide();
                if (_motion > 0) return;
                if (!_demo && _phase == Phase.Returning)
                {
                    if (_returningFinal)
                    {
                        _phase = Phase.Centering;
                        PlanBoard(.40f);
                        return;
                    }
                    _phase = Phase.Entering;
                    _phaseTime = .28f;
                    PlanBoard(0);
                    return;
                }
                else if (!_demo && _phase == Phase.Centering)
                {
                    BeginWave();
                    return;
                }
            }
            if (_demo && _demoLiftTime < _demoLift.Duration)
            {
                _demoLiftTime = Mathf.Min(_demoLiftTime + animationDelta, _demoLift.Duration);
                RenderTiles();
            }
            if (_errorTime > 0)
            {
                _errorTime = Mathf.Max(0, _errorTime - delta);
                RenderTiles();
            }
            if (_phase == Phase.Settling && (_phaseTime -= delta) <= 0)
            {
                _model.CommitPartition();
                _phase = Phase.Returning;
                PlanBoard(.56f);
            }
            else if (_phase == Phase.Entering)
            {
                _phaseTime -= delta;
                if (_phaseTime <= 0) _phase = Phase.Playing;
                RenderLines();
                RenderTiles();
            }
            else if (_phase == Phase.Wave)
            {
                _phaseTime += animationDelta;
                PlayWaveTones();
                RenderTiles();
                if (_phaseTime >= WavePulse + (_model.Items.Count - 1) * WaveStep)
                {
                    _phase = Phase.Result;
                    Play(_finish);
                    RenderTiles();
                    if (_demo) RenderDemoControls();
                    else ShowResult();
                }
            }
            else if (_demo && DemoDone && _phase == Phase.Playing) BeginWave();
            else if (_demo && _playing && !DemoDone && (_frameTime -= animationDelta) <= 0) ShowFrame(_cursor + 1);
        }

        private void BeginWave()
        {
            _phase = Phase.Wave;
            _phaseTime = 0;
            _waveCount = 0;
            PlayWaveTones();
            RenderTiles();
        }

        private void PlayWaveTones()
        {
            int reached = Mathf.Min(_model.Items.Count, Mathf.FloorToInt(_phaseTime / WaveStep) + 1);
            if (reached == _waveCount) return;
            _waveCount = reached;
            if (_services.Progress.SoundEnabled && _waveAudio) _audio.PlayOneShot(_waveAudio);
        }

        private void ShowFrame(int index)
        {
            _cursor = Mathf.Clamp(index, 0, _frames.Count - 1);
            _model = Frame.Board;
            _phase = Phase.Playing;
            BeginDemoLift();
            if (DemoDone) _playing = false;
            else if (_cursor > 0)
            {
                if (Frame.Kind == QuickDemoStep.Compare) Play(_scan);
                else if (Frame.Kind is QuickDemoStep.Place or QuickDemoStep.Settled) Play(_dropAudio);
                else Tap();
            }
            PlanBoard(.50f);
            RenderDemoControls();
        }

        private void BeginDemoLift()
        {
            _demoLiftTime = 0;
            _frameTime = Frame.Kind switch
            {
                QuickDemoStep.Intro => 2.5f,
                QuickDemoStep.Compare => 1.6f,
                _ => 1.25f
            };
            _demoLift = Frame.Kind switch
            {
                QuickDemoStep.Intro => new ArrayTileLift(0, _model.Items.Count, stagger: .05f),
                QuickDemoStep.Pivot or QuickDemoStep.Compare => new ArrayTileLift(0, 1),
                _ => default
            };
        }

        private float DemoLiftOffset(int id)
        {
            if (!_demo || _motion > 0 || _demoLift.Duration == 0) return 0;
            if (Frame.Kind == QuickDemoStep.Intro) return _demoLift.Offset(id, _demoLiftTime, _tileHeight);
            bool focused = id == Frame.Focus || (Frame.Kind == QuickDemoStep.Compare && id == _model.Pivot);
            return focused ? _demoLift.Offset(0, _demoLiftTime, _tileHeight) : 0;
        }

        private void Step(int change)
        {
            _playing = _demoMotionPaused = false;
            ShowFrame(_cursor + change);
        }

        private void ActivateDemoMain()
        {
            if (DemoDone)
            {
                if (_phase == Phase.Result) LearningSceneEntry.StartDemoChallenge(this, _services.Progress.NextQuickLevel, StartChallenge);
                return;
            }
            _playing = !_playing;
            _demoMotionPaused = !_playing;
            RenderDemoControls();
        }

        private void Select(int id)
        {
            if (!CanMove || _drag >= 0) return;
            if (_selected >= 0 && _selected != id && _model.Location(id) != QuickLane.Source)
            {
                Place(_selected, _model.Location(id));
                return;
            }
            if (_model.CanSelect(id)) _selected = _selected == id ? -1 : id;
            RenderTiles();
        }

        private void Place(int id, QuickLane destination)
        {
            if (!CanInteract) return;
            _selected = -1;
            var from = _model.Location(id);
            string action = _model.Pivot < 0 && destination == QuickLane.Equal ? "pivot" : destination.ToString().ToLowerInvariant();
            string undoneAction = _model.Pivot == id ? "pivot" : from.ToString().ToLowerInvariant();
            var error = _model.MoveError(id, destination);
            if (error != null) _telemetry.Action(action, id, null, false, new { destination = (int)destination, reason = error });
            if (error != null)
            {
                _mistakes++;
                _wrong = id;
                _errorTime = .42f;
                Play(_retryAudio);
            }
            else if (_model.Move(id, destination))
            {
                _telemetry.Action(destination == QuickLane.Source ? undoneAction : action, id, null,
                    destination == QuickLane.Source ? "undone" : "accepted", new { destination = (int)destination, from = (int)from });
                _errorTime = 0;
                Play(_model.Pivot == id ? _pivotAudio : _dropAudio);
                if (_model.Ready)
                {
                    _phase = Phase.Settling;
                    _phaseTime = .65f;
                    _returningFinal = _model.WillFinish;
                    if (_returningFinal) SaveWin();
                }
                PlanBoard(.30f);
                return;
            }
            PlanBoard(.18f);
        }

        internal void SetHover(int id, bool hovered)
        {
            if (hovered && CanMove) _hover = id;
            else if (_hover == id) _hover = -1;
            RenderTiles();
        }

        internal void BeginDrag(int id, PointerEventData input)
        {
            if (!CanMove || _drag >= 0 || input.button != PointerEventData.InputButton.Left || !_model.CanSelect(id)) return;
            _drag = id;
            _pointerId = input.pointerId;
            _selected = -1;
            _grab = _shownPositions[id] - Pointer(input);
            Drag(id, input);
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId) return;
            var point = Pointer(input);
            _shownPositions[id] = point + _grab;
            _over = DropLane(point);
            QuickLane? preview = _over is QuickLane lane && lane != QuickLane.Source &&
                _model.Location(id) != lane && _model.Group(lane).Count > 0 ? lane : null;
            if (preview != _previewLane)
            {
                if (preview.HasValue) _previewOriginHit = _hits[(int)preview.Value];
                _previewLane = preview;
                PlanBoard(.18f);
                return;
            }
            RenderTiles();
            RenderLines();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId) return;
            Drag(id, input);
            var destination = _over;
            _drag = -1;
            _over = _previewLane = null;
            if (destination.HasValue && CanInteract) Place(id, destination.Value);
            else PlanBoard(.18f);
        }

        private Vector2 Pointer(PointerEventData input)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, input.position, input.pressEventCamera, out var point);
            return new Vector2(point.x - _board.rect.xMin, _board.rect.yMax - point.y);
        }

        private void CancelPointer()
        {
            int held = _drag;
            _selected = _hover = _drag = -1;
            _over = _previewLane = null;
            if (held >= 0)
            {
                PlanBoard(0);
                return;
            }
            RenderTiles();
            RenderLines();
        }

        private void Tap()
        {
            _audio.Stop();
            if (_services.Progress.SoundEnabled) _services.Audio.PlayTap();
        }

        private void Play(AudioClip clip)
        {
            _audio.Stop();
            if (_services.Progress.SoundEnabled && clip) _audio.PlayOneShot(clip);
        }

        private void SaveWin()
        {
            bool expectOfficialResult = _level == 2 || _challenge.AssignmentId != null;
            _telemetry.Complete(_elapsed, _view.VisibleTimeScore, expectOfficialResult);
            bool signedIn = _services.Account?.IsSignedIn == true;
            try
            {
                if (signedIn && expectOfficialResult)
                {
                    _services.Account.QueueCompletion(_attempt, "quick", _challenge.AssignmentId,
                        actions: _model.CopyCompletionActions());
                    _reportSync = true;
                    RenderSync();
                    _ = _services.Account.SyncAsync();
                }
                else _services.Progress.CompleteQuickLevel(_level, !signedIn);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Quick Sort progress (" + error.GetType().Name + ").");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused && _model != null) CancelPointer();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused && _model != null) CancelPointer();
        }

        private void OnDestroy()
        {
            if (_services == null) return;
            if (_services.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

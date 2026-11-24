using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class SelectionLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private readonly SortLessonChallenge _challenge = new();
        private float TimeLimit => _challenge.TimeLimit;
        private const float FlightDuration = .55f;
        private const float WrongHighlightDuration = .55f;
        private const float MinimumTransferTime = .43f;
        private static readonly int[] DemoInput = { 8, 3, 6, 2, 5 };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };

        private ApplicationServices _services;
        private ProgressService _progress;
        private BubbleLessonView _view;
        private AudioSource _audio;
        private readonly Dictionary<string, AudioClip> _sounds = new Dictionary<string, AudioClip>();
        private SelectionSort _model;
        private IReadOnlyList<SelectionStep> _frames;
        private IReadOnlyList<BubbleItem> _items;
        private SelectionStep Frame => _frames[_cursor];
        private Guid _attemptId;
        private Vector2 _lastSize, _grabOffset;
        private int _level, _cursor, _speedIndex, _landed, _mistakes, _clockSeconds;
        private int _selected = -1, _wrong = -1, _hover = -1, _drag = -1, _dragPointer, _over = -1;
        private int _movingA = -1, _movingB, _from, _to, _waveSound;
        private float _elapsed, _flight, _frameTime, _wave = -1;
        private float _wrongHighlightTime;
        private ArrayTileLift _demoLift;
        private float _demoLiftTime;
        private bool _demo, _playing, _motionPaused, _incorrect, _finished, _timedOut, _reportSync, _winSaved;
        private bool _focused = true, _background;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool CanAct => !_demo && !_finished && !Paused && _movingA < 0 && !_model.Finished;
        private bool DemoComplete => _cursor == _frames.Count - 1;
        private int DemoMinimum => _demoLiftTime < MinimumTransferTime ? Frame.MinimumBefore : Frame.MinimumAfter;

        internal void Open(ApplicationServices services, LessonLaunch request, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _progress = services.Progress;
            _view = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Selection");
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            foreach (string cue in new[] { "tap", "scan", "correct", "retry",
                         "bubble-swap", "bubble-wave", "finish", "ui-open", "ui-close" })
                _sounds.Add(cue, Resources.Load<AudioClip>("Bubble/sfx-" + cue));

            Build(foxHappy, foxEncouraging, back);
            _title.text = request.Title;
            _challenge.TimeLimitForLevel = level => services.Progress.LessonTimeLimit(request.LessonId, 300, level);
            _challenge.DefaultSortOrder = services.Progress.LessonSortOrder(request.LessonId);
            _challenge.Preview = request.Preview?.Configuration(request.LessonId);
            _progress.Changed += RenderLevelMarks;
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            _challenge.AssignmentId = _services.Account?.IsSignedIn == true ? request.AssignmentId : null;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
            _frames = DemoComplexity.Append(SelectionSort.Demonstrate(DemoInput));
                ShowFrame(0, animate: false);
                Layout();
            }
            else StartChallenge(request.DifficultyLevel ?? services.Progress.LessonStartingDifficulty("selection", _progress.NextSelectionLevel));
        }

        private void Restart()
        {
            if (!_demo) { LoadChallenge(_level, playStartSound: false); return; }
            _playing = _motionPaused = false;
            _audio.Stop();
            ShowFrame(0, animate: false);
        }

        private void StartChallenge(int level) => LoadChallenge(level, playStartSound: true);

        private void LoadChallenge(int level, bool playStartSound)
        {
            if (!_demo && _model?.Finished == true && !_finished) Win();
            _challenge.Start(this, _services.Account, "selection", level, CreateInput,
                (issuedLevel, input, attempt) => BeginChallenge(issuedLevel, input, attempt, playStartSound));
        }

        private void BeginChallenge(int level, int[] input, Guid attempt, bool playStartSound)
        {
            if (_challenge.AssignmentId == null && _challenge.Preview == null)
                _progress.MarkSelectionStarted();
            _telemetry.Begin("selection", level, 1, _challenge.AssignmentId, attempt, new { input, sortOrder = _challenge.SortOrder },
                serverIssued: _challenge.ServerIssued);
            _audio.Stop();
            _demo = _playing = _motionPaused = _finished = _timedOut = _reportSync = _winSaved = false;
            _level = level;
            _attemptId = attempt;
            _elapsed = 0;
            _mistakes = 0;
            _movingA = -1;
            _wave = -1;
            _model = new SelectionSort(input, _challenge.SortOrder);
            _items = _model.Items;
            _landed = _model.Finished ? _model.SettledCount : 0;
            _selected = _wrong = _hover = -1;
            ClearDrag();
            _result.Sync = "";
            _settings.gameObject.SetActive(false);
            _result.Hide();
            _guide.gameObject.SetActive(false);
            Layout();
            if (_model.Finished) Win();
            else if (playStartSound) Sound("tap");
        }

        private static int[] CreateInput(int level)
        {
            var pool = new int[19];
            for (int i = 0; i < pool.Length; i++) pool[i] = i + 1;
            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            Array.Resize(ref pool, level == 0 ? 5 : level == 1 ? 7 : 8);
            for (int i = 1; i < pool.Length; i++)
                if (pool[i - 1] > pool[i]) return pool;

            // A random challenge must offer at least one move.
            (pool[0], pool[1]) = (pool[1], pool[0]);
            return pool;
        }

        private void Update()
        {
            if (_items == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size ||
                _touchLayout != UnityEngine.Device.Application.isMobilePlatform ||
                (_touchLayout && (_canvasScale != _canvas.scaleFactor || _deviceDpi != UnityEngine.Device.Screen.dpi))) Layout();
            if (_focused && !_background && !_view.ConfirmationOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_settings.gameObject.activeSelf) HideSettings();
                else if (!_demo && !_finished) CancelSelection();
            }
            if (Paused) return;
            float delta = Time.unscaledDeltaTime;
            if (_demo)
            {
                if (_motionPaused) return;
                float demoDelta = delta * Speeds[_speedIndex];
                if (_movingA < 0 && _demoLiftTime < _demoLift.Duration)
                {
                    _demoLiftTime = Mathf.Min(_demoLiftTime + demoDelta, _demoLift.Duration);
                    RenderBoard();
                }
                delta = demoDelta * .45f;
                if (_playing && (_frameTime -= delta) <= 0 && _movingA < 0)
                    ShowFrame(_cursor + 1, animate: true);
            }
            else if (!_finished && !_model.Finished)
            {
                _elapsed = Mathf.Min(TimeLimit, _elapsed + delta);
                RenderClock();
                if (LessonTiming.Expired(_elapsed, TimeLimit, _mistakes)) Timeout();
            }
            UpdateFlight(delta);
            if (_wrong >= 0 && _movingA < 0 && (_wrongHighlightTime -= delta) <= 0)
            {
                _wrong = -1;
                RenderBoard();
            }
            UpdateWave(delta);
        }

        private void ShowFrame(int index, bool animate)
        {
            var previous = _items;
            _cursor = Mathf.Clamp(index, 0, _frames.Count - 1);
            _items = Frame.Items;
            _landed = Frame.SettledCount;
            _movingA = -1;
            _wave = -1;
            _frameTime = Frame.Seconds;
            _demoLiftTime = 0;
            _demoLift = Frame.Kind switch
            {
                SelectionStepKind.Introduction => new ArrayTileLift(0, _items.Count, stagger: .05f),
                SelectionStepKind.Scan => new ArrayTileLift(Frame.ScanSlot, 1),
                SelectionStepKind.RoundStart or SelectionStepKind.Choose => new ArrayTileLift(Frame.MinimumBefore, 1),
                _ => default
            };
            if (animate && previous != null)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (previous[i].Id == _items[i].Id) continue;
                    int from = i + 1;
                    while (from < previous.Count && previous[from].Id != _items[i].Id) from++;
                    if (from < previous.Count)
                    {
                        _landed = Mathf.Min(_landed, i);
                        StartFlight(previous[from].Id, previous[i].Id, from, i, false);
                    }
                    break;
                }
            }
            if (DemoComplete)
            {
                _playing = false;
                if (_movingA < 0) StartWave();
            }
            RenderBoard();
            RenderDemo();
            if (index > 0 && !DemoComplete) Sound(Frame.Cue);
        }

        private void Step(int direction)
        {
            _audio.Stop();
            _playing = _motionPaused = false;
            ShowFrame(DemoComplete && direction > 0 ? 0 : _cursor + direction, animate: true);
        }

        private void TogglePlayback()
        {
            if (DemoComplete) { LearningSceneEntry.StartDemoChallenge(this, 0, StartChallenge); return; }
            _playing = !_playing;
            _motionPaused = !_playing;
            if (_motionPaused) _audio.Stop();
            RenderDemo();
        }

        private void Click(int id)
        {
            if (!CanAct || _drag >= 0) return;
            int index = _model.IndexOf(id);
            if (index < _model.SettledCount) return;
            if (_selected == id) { CancelSelection(); return; }
            if (_selected >= 0 && index == _model.SettledCount)
            {
                Attempt(_selected, index, drag: false);
                return;
            }
            _selected = id;
            _wrong = -1;
            Sound("tap");
            RenderBoard();
        }

        internal void SetHover(int id, bool hovered)
        {
            if (hovered) _hover = id;
            else if (_hover == id) _hover = -1;
            RenderBoard();
        }

        internal void BeginDrag(int id, PointerEventData input)
        {
            if (!CanAct || _drag >= 0 || input.button != PointerEventData.InputButton.Left) return;
            int slot = _model.IndexOf(id);
            if (slot < 0) return;
            input.eligibleForClick = false;
            _drag = id;
            _dragPointer = input.pointerId;
            _wrong = -1;
            _grabOffset = SlotPosition(slot) + new Vector2(_tile / 2, _tileHeight / 2) -
                Pointer(input.pressPosition, input.pressEventCamera);
            _ghost.sprite = _tiles[id].sprite;
            _ghostNumber.text = _numbers[id].text;
            _ghostNumber.fontSize = _numbers[id].fontSize;
            _ghostNumber.rectTransform.offsetMin = _numbers[id].rectTransform.offsetMin;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            Sound("tap");
            Drag(id, input);
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || _dragPointer != input.pointerId || !CanAct) return;
            Vector2 point = Pointer(input.position, input.pressEventCamera);
            Vector2 center = point + _grabOffset;
            PlaceTile(_ghost, center.x - _tile / 2, center.y - _tileHeight / 2);
            _over = Target(point);
            RenderBoard();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id || _dragPointer != input.pointerId) return;
            int target = Target(Pointer(input.position, input.pressEventCamera));
            ClearDrag();
            if (!CanAct || target < 0 || target == _model.IndexOf(id)) { RenderBoard(); return; }
            _selected = id;
            Attempt(id, target, drag: true);
        }

        private Vector2 Pointer(Vector2 position, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, position, camera, out var point);
            return new Vector2(point.x + _boardWidth / 2, _board.rect.height / 2 - point.y);
        }

        private int Target(Vector2 point)
        {
            if (_wrappedBoard)
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    Vector2 slot = SlotPosition(i);
                    if (point.x >= slot.x && point.x <= slot.x + _tile &&
                        point.y >= slot.y && point.y <= slot.y + _tileHeight) return i;
                }
                return -1;
            }
            if (point.x < 0 || point.x > _boardWidth || point.y < 0 || point.y > _tileHeight) return -1;
            int index = Mathf.FloorToInt(point.x / _pitch);
            return index < _items.Count && point.x - index * _pitch <= _tile ? index : -1;
        }

        private void ClearDrag()
        {
            _drag = _over = -1;
            _ghost.gameObject.SetActive(false);
        }

        private void CancelSelection()
        {
            ClearDrag();
            _selected = _wrong = -1;
            RenderBoard();
        }

        private void Attempt(int id, int target, bool drag)
        {
            int from = _model.IndexOf(id);
            int other = _items[target].Id;
            int firstUnsorted = _model.SettledCount;
            SelectionPlacement result = _model.Place(id, target);
            if (result == SelectionPlacement.Ignored) return;
            bool correct = result == SelectionPlacement.Correct;
            // Replay records the chosen card and its destination, independent of drag direction.
            bool reversed = correct && from == firstUnsorted;
            int selected = reversed ? other : id;
            int destination = reversed ? from : target;
            _telemetry.Action("select", selected, destination, correct, new { target = destination, drag });
            if (correct)
            {
                _selected = _wrong = -1;
                if (_model.Finished) SaveWin();
            }
            else
            {
                _mistakes++;
                _wrong = id;
                _wrongHighlightTime = WrongHighlightDuration;
            }
            if (correct || drag) StartFlight(id, other, from, target, !correct);
            Sound(correct ? "bubble-swap" : "retry");
            RenderBoard();
        }

        private void StartFlight(int a, int b, int from, int to, bool incorrect)
        {
            _movingA = a;
            _movingB = b;
            _from = from;
            _to = to;
            _incorrect = incorrect;
            _flight = 0;
        }

        private void UpdateFlight(float delta)
        {
            if (_movingA < 0) return;
            _flight += delta;
            if (_flight < (_incorrect ? 1.32f : FlightDuration)) { RenderFlight(); return; }
            _movingA = -1;
            if (_demo) _landed = Frame.SettledCount;
            else if (_incorrect) _wrong = -1;
            else _landed = _model.SettledCount;
            RenderBoard();
            if (_demo && DemoComplete)
            {
                StartWave();
                RenderDemo();
            }
            if (!_demo && _model.Finished) Win();
        }

        private void RenderFlight()
        {
            if (_movingA < 0) return;
            float progress = _incorrect && _flight >= .77f ? 1 - Mathf.Clamp01((_flight - .77f) / FlightDuration)
                : Mathf.Clamp01(_flight / FlightDuration);
            if (_wrappedBoard)
            {
                ArraySwapPath.SampleWrapped(progress, _from, _to, _pitch, _rowPitch, _tile, _tileHeight,
                    out Vector2 a, out Vector2 b, out float wrappedScale);
                PlaceTile(_tiles[_movingA], a.x, a.y, wrappedScale);
                PlaceTile(_tiles[_movingB], b.x, b.y, wrappedScale);
                return;
            }
            ArraySwapPath.Sample(progress, Mathf.Abs(_to - _from), _tile, _tileHeight, _flightStageHeight,
                out float horizontal, out float arc, out float scale, _singleRowFlightHeight);
            float direction = _to > _from ? 1 : -1;
            PlaceTile(_tiles[_movingA], Mathf.Lerp(_from, _to, horizontal) * _pitch, -arc * direction, scale);
            PlaceTile(_tiles[_movingB], Mathf.Lerp(_to, _from, horizontal) * _pitch, arc * direction, scale);
        }

        private void Win()
        {
            if (_finished) return;
            _finished = true;
            StartWave();
            SaveWin();
        }

        private void SaveWin()
        {
            if (_winSaved) return;
            bool expectOfficialResult = _level == 2 || _challenge.AssignmentId != null;
            _telemetry.Complete(_elapsed, _view.VisibleTimeScore, expectOfficialResult);
            bool signedIn = _services.Account?.IsSignedIn == true;
            try
            {
                if (signedIn && expectOfficialResult)
                {
                    _services.Account.QueueCompletion(_attemptId, "selection", _challenge.AssignmentId,
                        actions: _model.CopyActions());
                    _winSaved = true;
                    _reportSync = true;
                    RenderSync();
                    _ = _services.Account.SyncAsync();
                }
                else
                {
                    _progress.CompleteSelectionLevel(_level, !signedIn);
                    _winSaved = true;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Selection Sort progress (" + error.GetType().Name + ").");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
        }

        private void RenderSync()
        {
            if (!_reportSync) return;
            _result.Sync = _services.Account.SyncStatus ??
                ((_challenge.AssignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attemptId) : _progress.IsSelectionLevelCompleted(2)) ? null : "Chưa đồng bộ được tiến độ.");
        }

        private void Timeout()
        {
            _telemetry.End("timed_out", activeSeconds: _elapsed);
            _finished = _timedOut = true;
            _movingA = -1;
            CancelSelection();
            _audio.Stop();
            Sound("retry");
            ShowResult();
        }

        private void StartWave()
        {
            _wave = 0;
            _waveSound = -1;
            if (_demo) RenderDemo();
        }

        private void UpdateWave(float delta)
        {
            if (_wave < 0) return;
            _wave += delta;
            for (int i = 0; i < _items.Count; i++)
            {
                float phase = Mathf.Clamp01((_wave - i * .085f) / .29f);
                _tiles[_items[i].Id].rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
            int sounding = Mathf.Min(_items.Count - 1, Mathf.FloorToInt(_wave / .085f));
            if (sounding > _waveSound) { _waveSound = sounding; Sound("bubble-wave"); }
            if (_wave < .31f + (_items.Count - 1) * .085f) return;
            _wave = -1;
            RenderBoard();
            Sound("finish");
            if (_demo) RenderDemo();
            else ShowResult();
        }

        private void ShowSettings()
        {
            ClearDrag();
            RenderBoard();
            _audio.Stop();
            Sound("ui-open");

            _settings.gameObject.SetActive(true);
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            Sound("ui-close");
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) PauseInput();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused) PauseInput();
        }

        private void PauseInput()
        {
            if (_view == null) return;
            _audio.Stop();
            ClearDrag();
            RenderBoard();
        }

        private void Sound(string cue)
        {
            if (_progress.SoundEnabled && _sounds.TryGetValue(cue, out var clip) && clip) _audio.PlayOneShot(clip);
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= RenderLevelMarks;
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

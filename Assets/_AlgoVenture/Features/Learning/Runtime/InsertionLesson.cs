using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class InsertionLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private readonly SortLessonChallenge _challenge = new();
        private float TimeLimit => _challenge.TimeLimit;
        private const float MoveTime = .34f;
        private const float CenterTime = .4f;
        private static readonly int[] DemoInput = { 8, 3, 6, 2, 5 };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private readonly Dictionary<string, AudioClip> _sounds = new();
        private readonly Vector2[] _origins = new Vector2[8];
        private readonly bool[] _green = new bool[8];
        private BubbleLessonView _view;
        private ProgressService _progress;
        private IAccountGame _account;
        private IAudioService _gameAudio;
        private AudioSource _audio;
        private InsertionSort _state;
        private IReadOnlyList<InsertionFrame> _frames;
        private InsertionFrame Frame => _frames[_cursor];
        private Guid _attempt;
        private int _level, _cursor, _speed, _mistakes, _lastSecond;
        private int _hover = -1, _drag = -1, _pointerId, _over = InsertionSort.Outside, _wrong = -1;
        private Vector2 _grab, _lastSize;
        private float _elapsed, _untilNext, _motion = -1, _centerProgress = -1, _wave = -1, _errorTime;
        private ArrayTileLift _demoLift;
        private float _demoLiftTime;
        private bool _demo, _playing, _pauseMotion, _finished, _timedOut, _focused = true, _background, _reportSync, _saved;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool CanMove => !_demo && !_finished && !Paused && _motion < 0 && !_state.Finished;
        private bool Centered => _centerProgress >= CenterTime;

        internal void Open(ApplicationServices services, LessonLaunch request, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _view = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Insertion");
            _progress = services.Progress;
            LessonChallengeLoader.Configure(this, body, back);
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _gameAudio = services.Audio;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            foreach (string cue in new[] { "tap", "scan", "retry", "bubble-swap", "ui-open", "ui-close", "finish" })
                _sounds[cue] = Resources.Load<AudioClip>("Bubble/sfx-" + cue);
            Build(services, foxHappy, foxEncouraging, back);
            _title.text = request.Title;
            _challenge.TimeLimitForLevel = level => services.Progress.LessonTimeLimit(request.LessonId, 300, level);
            _challenge.DefaultSortOrder = services.Progress.LessonSortOrder(request.LessonId);
            _challenge.Preview = request.Preview?.Configuration(request.LessonId);
            _progress.Changed += RenderLevels;
            if (_account != null) _account.SyncChanged += RenderSync;
            _challenge.AssignmentId = _account?.IsSignedIn == true ? request.AssignmentId : null;
            if (request.Mode == LearningMode.Demo)
            {
                _demo = true;
            _frames = DemoComplexity.Append(InsertionSort.Demonstrate(DemoInput));
                _state = Frame.State;
                Layout();
                ShowFrame(0, false);
            }
            else StartChallenge(request.DifficultyLevel ?? services.Progress.LessonStartingDifficulty("insertion", _progress.NextInsertionLevel));
        }

        private void Restart()
        {
            if (!_demo) { LoadChallenge(_level, playStartSound: false); return; }
            _playing = _pauseMotion = false;
            _audio.Stop();
            ShowFrame(0, false);
        }

        private void StartChallenge(int level) => LoadChallenge(level, playStartSound: true);

        private void LoadChallenge(int level, bool playStartSound) =>
            _challenge.Start(this, _account, "insertion", level, RandomInput,
                (issuedLevel, input, attempt) => BeginChallenge(issuedLevel, input, attempt, playStartSound));

        private void BeginChallenge(int level, int[] input, Guid attempt, bool playStartSound)
        {
            _telemetry.Begin("insertion", level, 1, _challenge.AssignmentId, attempt, new { input, sortOrder = _challenge.SortOrder },
                serverIssued: _challenge.ServerIssued);
            _audio.Stop();
            _demo = _playing = _pauseMotion = _finished = _timedOut = _reportSync = _saved = false;
            _level = level;
            _attempt = attempt;
            _elapsed = _errorTime = _mistakes = 0;
            _hover = _wrong = -1;
            _motion = _centerProgress = _wave = -1;
            _state = new InsertionSort(input, _challenge.SortOrder);
            ClearDrag();
            Array.Clear(_green, 0, _green.Length);
            _result.Sync = "";
            _settings.gameObject.SetActive(false);
            _result.Hide();
            Layout();
            if (_state.Finished) CompleteMotion();
            else if (playStartSound) Sound("tap");
        }

        private static int[] RandomInput(int level)
        {
            var pool = new int[19];
            for (int i = 0; i < pool.Length; i++) pool[i] = i + 1;
            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            Array.Resize(ref pool, level == 0 ? 5 : level == 1 ? 6 : 8);
            for (int i = 1; i < pool.Length; i++)
                if (pool[i - 1] > pool[i]) return pool;
            (pool[0], pool[1]) = (pool[1], pool[0]);
            return pool;
        }

        private void Update()
        {
            if (_state == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size ||
                _touchChallenge != (!_demo && UnityEngine.Device.Application.isMobilePlatform) ||
                (_touchChallenge && (_canvasScale != _canvas.scaleFactor || _deviceDpi != UnityEngine.Device.Screen.dpi))) Layout();
            if (_focused && !_background && !_view.ConfirmationOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_settings.gameObject.activeSelf) HideSettings();
                else if (_drag >= 0) { ClearDrag(); RenderBoard(); }
            }
            if (Paused) return;
            float delta = Time.unscaledDeltaTime;
            if (!_demo && !_finished && !_state.Finished)
            {
                _elapsed = Mathf.Min(_elapsed + delta, TimeLimit);
                RenderClock();
                if (LessonTiming.Expired(_elapsed, TimeLimit, _mistakes)) { Timeout(); return; }
            }
            if (_motion >= 0)
            {
                if (_demo && !_playing && _pauseMotion) return;
                _motion += delta * (_demo ? Speeds[_speed] : 1);
                if (_motion >= MoveTime) CompleteMotion();
                else RenderBoard();
            }
            else if (_centerProgress >= 0 && !Centered) UpdateCenter(delta);
            else if (_wave >= 0) UpdateWave(delta);
            else if (_demo && !_pauseMotion && _demoLiftTime < _demoLift.Duration)
            {
                _demoLiftTime = Mathf.Min(_demoLiftTime + delta * Speeds[_speed], _demoLift.Duration);
                RenderBoard();
            }
            if (!_demo && _errorTime > 0)
            {
                _errorTime -= delta;
                if (_errorTime <= 0) { _wrong = -1; RenderBoard(); }
            }
            if (_demo && _playing && _motion < 0 && (_untilNext -= delta * Speeds[_speed]) <= 0)
                ShowFrame(_cursor + 1, true);
        }

        private bool DemoDone => _cursor == _frames.Count - 1;

        private void ShowFrame(int index, bool animate)
        {
            CapturePositions();
            _cursor = Mathf.Clamp(index, 0, _frames.Count - 1);
            _state = Frame.State;
            _untilNext = Frame.Guide is InsertionGuide.ArrayOverview or InsertionGuide.SortedStart ? 4f : Frame.Moved ? 1.8f : 2.1f;
            _demoLiftTime = 0;
            _demoLift = Frame.Guide switch
            {
                InsertionGuide.ArrayOverview => new ArrayTileLift(0, _state.Items.Count, stagger: .05f),
                InsertionGuide.SortedStart => new ArrayTileLift(0, 1),
                InsertionGuide.Compare => _state.Key.HasValue ? new ArrayTileLift(_state.Hole - 1, 1) : new ArrayTileLift(_state.Cursor - 1, 2),
                InsertionGuide.Inserted => new ArrayTileLift(0, _state.Cursor),
                _ => default
            };
            _centerProgress = _wave = -1;
            if (DemoDone) _playing = false;
            if (animate && HasMovement()) _motion = 0;
            else CompleteMotion();
            RenderGuide();
            RenderDemoControls();
            RenderBoard();
            if (_cursor > 0 && !DemoDone) Sound(Frame.Moved ? "bubble-swap" : "scan");
        }

        private void Step(int delta)
        {
            _playing = _pauseMotion = false;
            _audio.Stop();
            ShowFrame(DemoDone && delta > 0 ? 0 : _cursor + delta, true);
        }

        private void TogglePlayback()
        {
            if (DemoDone) { LearningSceneEntry.StartDemoChallenge(this, _progress.NextInsertionLevel, StartChallenge); return; }
            _playing = !_playing;
            _pauseMotion = !_playing;
            if (!_playing) _audio.Stop();
            RenderDemoControls();
        }

        private void CapturePositions()
        {
            for (int i = 0; i < _state.Items.Count; i++)
            {
                var rect = i == _drag ? _ghost.rectTransform : _tiles[i].rectTransform;
                float lift = DemoLiftOffset(_state.Position(i));
                _origins[i] = new Vector2(rect.anchoredPosition.x, -rect.anchoredPosition.y + lift);
            }
        }

        private float DemoLiftOffset(int position)
        {
            if (!_demo || _motion >= 0) return 0;
            int slot = position == InsertionSort.Temp && Frame.Guide == InsertionGuide.Compare ? _state.Hole - 1 : position;
            return _demoLift.Offset(slot, _demoLiftTime, _tileHeight);
        }

        private bool HasMovement()
        {
            for (int i = 0; i < _state.Items.Count; i++)
                if ((_origins[i] - TilePoint(_state.Position(i))).sqrMagnitude > .1f) return true;
            return false;
        }

        private void CompleteMotion()
        {
            _motion = -1;
            CommitGreen();
            RenderBoard();
            if (_demo)
            {
                if (DemoDone) _centerProgress = 0;
                RenderDemoControls();
            }
            else if (_state.Finished && !_finished) Win();
        }

        private void CommitGreen()
        {
            for (int i = 0; i < _state.Items.Count; i++)
                _green[i] = (_demo || _state.Insertions > 0 || _state.Finished) && _state.IsSettled(_state.Position(i));
        }

        private void Act(int id, int? target = null)
        {
            if (!CanMove || (target == null && _drag >= 0)) return;
            CapturePositions();
            string action = !_state.Key.HasValue ? "lift" : _state.NeedsShift ? "shift" : "insert";
            var previous = _state.CopyActions().LastOrDefault();
            var outcome = _state.Move(id, target);
            if (outcome != InsertionMoveResult.Ignored)
                _telemetry.Action(outcome == InsertionMoveResult.Undone ? previous?.Action ?? action : action, id, target,
                    outcome == InsertionMoveResult.Undone ? "undone" : outcome == InsertionMoveResult.Applied ? "accepted" : "rejected", new { target });
            ClearDrag();
            if (outcome == InsertionMoveResult.Rejected)
            {
                _mistakes++;
                _wrong = id;
                _errorTime = .55f;
                Sound("retry");
            }
            else if (outcome != InsertionMoveResult.Ignored)
            {
                _wrong = -1;
                Sound("bubble-swap");
            }
            if (HasMovement()) _motion = 0;
            else CompleteMotion();
            if (_state.Finished && !_finished) SaveWin();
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
            if (!CanMove || _drag >= 0 || input.button != PointerEventData.InputButton.Left) return;
            input.eligibleForClick = false;
            _drag = id;
            _pointerId = input.pointerId;
            _wrong = -1;
            _grab = TilePoint(_state.Position(id)) - Pointer(input.pressPosition, input.pressEventCamera);
            _ghost.sprite = _tiles[id].sprite;
            _ghostNumber.text = _numbers[id].text;
            _ghostNumber.fontSize = _numbers[id].fontSize;
            _ghostNumber.rectTransform.offsetMin = _numbers[id].rectTransform.offsetMin;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            Drag(id, input);
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId || !CanMove) return;
            var point = Pointer(input.position, input.pressEventCamera);
            PositionTile(_ghost.rectTransform, point + _grab);
            _over = DropTarget(point);
            RenderBoard();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId) return;
            if (CanMove) Act(id, DropTarget(Pointer(input.position, input.pressEventCamera)));
            else { ClearDrag(); RenderBoard(); }
        }

        private Vector2 Pointer(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, screen, camera, out var point);
            return new Vector2(point.x, -point.y);
        }

        private int DropTarget(Vector2 point)
        {
            bool Inside(int position, float padding)
            {
                var p = TilePoint(position);
                return new Rect(p.x - padding, p.y - padding, _tile + 2 * padding, _tileHeight + 2 * padding).Contains(point);
            }
            if (Inside(InsertionSort.Temp, 0)) return InsertionSort.Temp;
            for (int i = 0; i < _state.Items.Count; i++)
                if (Inside(i, 0)) return i;
            return Inside(_state.NextTarget, 10) ? _state.NextTarget : InsertionSort.Outside;
        }

        private void ClearDrag()
        {
            _drag = -1;
            _over = InsertionSort.Outside;
            _ghost.gameObject.SetActive(false);
        }

        private void SaveWin()
        {
            bool expectOfficialResult = _level == 2 || _challenge.AssignmentId != null;
            RenderClock();
            _telemetry.Complete(_elapsed, _view.VisibleTimeScore, expectOfficialResult);
            if (_saved) return;
            bool signedIn = _account?.IsSignedIn == true;
            try
            {
                if (signedIn && expectOfficialResult)
                {
                    _account.QueueCompletion(_attempt, "insertion", _challenge.AssignmentId,
                        actions: _state.CopyActions());
                    _saved = true;
                    _reportSync = true;
                    RenderSync();
                    _ = _account.SyncAsync();
                }
                else
                {
                    _progress.CompleteInsertionLevel(_level, !signedIn);
                    _saved = true;
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Insertion Sort progress (" + error.GetType().Name + ").");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
        }

        private void Win()
        {
            _finished = true;
            SaveWin();
            _centerProgress = 0;
        }

        private void Timeout()
        {
            _telemetry.End("timed_out", activeSeconds: _elapsed);
            _finished = _timedOut = true;
            _motion = -1;
            _wrong = -1;
            ClearDrag();
            RenderBoard();
            Sound("retry");
            ShowResult();
        }

        private void UpdateCenter(float delta)
        {
            _centerProgress = Mathf.Min(CenterTime, _centerProgress + delta);
            RenderBoard();
            if (Centered)
            {
                _wave = 0;
                Sound("finish");
            }
        }

        private void UpdateWave(float delta)
        {
            _wave += delta;
            for (int i = 0; i < _state.Items.Count; i++)
            {
                int id = _state.Items[i].Value.Id;
                float phase = Mathf.Clamp01((_wave - i * .07f) / .35f);
                _tiles[id].rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
            if (_wave < .35f + _state.Items.Count * .07f) return;
            _wave = -1;
            if (_demo) RenderDemoControls();
            else ShowResult();
        }

        private void ShowSettings()
        {
            _hover = -1;
            ClearDrag();
            _settings.gameObject.SetActive(true);

            RenderBoard();
            Sound("ui-open");
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            Sound("ui-close");
        }

        private void Sound(string cue)
        {
            _audio.Stop();
            if (!_progress.SoundEnabled || !_sounds[cue]) return;
            _audio.pitch = cue == "bubble-swap" ? 2 : 1;
            _audio.PlayOneShot(_sounds[cue]);
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) CancelPointer();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused) CancelPointer();
        }

        private void CancelPointer()
        {
            if (_state == null) return;
            _audio.Stop();
            _hover = -1;
            ClearDrag();
            RenderBoard();
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= RenderLevels;
            if (_account != null) _account.SyncChanged -= RenderSync;
        }
    }
}

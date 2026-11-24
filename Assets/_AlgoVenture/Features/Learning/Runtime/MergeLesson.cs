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
    internal sealed partial class MergeLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private readonly SortLessonChallenge _challenge = new();
        private float TimeLimit => _challenge.TimeLimit;
        private const float MoveTime = .36f;
        private const float LayerPanTime = .3f;
        private const float IntroTime = 2.5f;
        private static readonly int[] DemoInput = { 7, 4, 2, 1, 3, 6, 5 };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private readonly Dictionary<string, AudioClip> _sounds = new();
        private BubbleLessonView _view;
        private ProgressService _progress;
        private IAccountGame _account;
        private IAudioService _gameAudio;
        private AudioSource _audio;
        private MergeSort _model;
        private IReadOnlyList<MergeFrame> _frames;
        private MergeFrame Frame => _frames[_cursor];
        private Guid _attempt;
        private Vector2 _lastSize, _grab;
        private int _level, _cursor, _speed, _clockSeconds;
        private int _hover = -1, _drag = -1, _pointerId, _selected = -1, _wrong = -1;
        private int _pendingSplit = -1;
        private (int Group, int Slot) _over = (-1, -1);
        private float _elapsed, _frameTime, _motion = -1, _wave = -1, _errorTime;
        private readonly int[] _demoLiftSlots = new int[MaxTiles];
        private ArrayTileLift _demoLift;
        private float _demoLiftTime;
        private bool _demo, _playing, _pauseMotion, _timedOut, _celebrated, _reportSync, _focused = true, _background;
        private bool _rebuildAfterLanding, _movingLayers;
        private float MotionTime => _movingLayers ? LayerPanTime : MoveTime;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool CanMove => !_demo && !_timedOut && !_model.Finished && !Paused && _motion < 0;
        private bool Done => _demo ? _cursor == _frames.Count - 1 : _model.Finished;

        internal void Open(ApplicationServices services, LessonLaunch request, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _view = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Merge");
            _progress = services.Progress;
            LessonChallengeLoader.Configure(this, body, back);
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _gameAudio = services.Audio;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            foreach (string cue in new[] { "tap", "scan", "bubble-swap", "retry", "correct", "ui-open", "ui-close", "finish" })
                _sounds[cue] = Resources.Load<AudioClip>("Bubble/sfx-" + cue);
            Build(services, happy, encouraging, back);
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
                _model = new MergeSort(DemoInput);
            _frames = DemoComplexity.Append(MergeSort.Demonstrate(DemoInput));
                _frameTime = IntroTime;
                BeginDemoLift();
                Layout();
            }
            else StartChallenge(request.DifficultyLevel ?? services.Progress.LessonStartingDifficulty("merge", _progress.NextMergeLevel));
        }

        private static int[] RandomInput(int level)
        {
            var values = new int[19];
            for (int i = 0; i < values.Length; i++) values[i] = i + 1;
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
            Array.Resize(ref values, level == 0 ? 7 : level == 1 ? 8 : 10);
            return values;
        }

        private void Restart()
        {
            if (!_demo) { StartChallenge(_level); return; }
            _playing = _pauseMotion = false;
            _audio.Stop();
            ShowFrame(0);
        }

        private void StartChallenge(int level) =>
            _challenge.Start(this, _account, "merge", level, RandomInput, BeginChallenge);

        private void BeginChallenge(int level, int[] input, Guid attempt)
        {
            _telemetry.Begin("merge", level, 1, _challenge.AssignmentId, attempt, new { input, sortOrder = _challenge.SortOrder },
                serverIssued: _challenge.ServerIssued);
            _audio.Stop();
            _demo = _playing = _pauseMotion = _timedOut = _celebrated = _reportSync = false;
            _level = level;
            _attempt = attempt;
            _model = new MergeSort(input, _challenge.SortOrder);
            _elapsed = _errorTime = 0;
            _motion = _wave = -1;
            _pendingSplit = -1;
            _rebuildAfterLanding = _movingLayers = false;
            _hover = _selected = _wrong = -1;
            ClearDrag();
            _result.Sync = "";
            _settings.gameObject.SetActive(false);
            _result.Hide();
            BuildChallengeGroups();
            Layout();
        }

        private void Update()
        {
            if (_model == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size) Layout();
            if (_focused && !_background && !_view.ConfirmationOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (_settings.gameObject.activeSelf) HideSettings();
                else if (_drag >= 0 || _selected >= 0) CancelPointer();
            }
            if (Paused) return;
            float delta = Time.unscaledDeltaTime;
            if (!_demo && !_timedOut && !_model.Finished)
            {
                _elapsed = Mathf.Min(_elapsed + delta, TimeLimit);
                RenderClock();
                if (LessonTiming.Expired(_elapsed, TimeLimit, _model.Mistakes)) { Timeout(); return; }
            }
            if (_motion >= 0)
            {
                if (_demo && _pauseMotion) return;
                _motion += delta * (_demo ? Speeds[_speed] : 1);
                if (_motion >= MotionTime) EndMotion();
                else RenderTiles();
            }
            else if (_wave >= 0) UpdateWave(delta);
            else if (_demo && !_pauseMotion && _demoLiftTime < _demoLift.Duration)
            {
                _demoLiftTime = Mathf.Min(_demoLiftTime + delta * Speeds[_speed], _demoLift.Duration);
                RenderTiles();
            }
            if (_errorTime > 0 && (_errorTime -= delta) <= 0)
            {
                _wrong = -1;
                RenderTiles();
            }
            if (_demo && _playing && _motion < 0 && (_frameTime -= delta * Speeds[_speed]) <= 0)
                ShowFrame(_cursor + 1);
        }

        private void ShowFrame(int index)
        {
            _cursor = Mathf.Clamp(index, 0, _frames.Count - 1);
            _frameTime = Frame.Kind == MergeFrameKind.Intro ? IntroTime : 1.4f;
            _wave = -1;
            _celebrated = false;
            if (Done) _playing = false;
            else if (_cursor > 0)
                Sound(Frame.Kind == MergeFrameKind.Place ? "bubble-swap" : "scan");
            RebuildBoard(true);
        }

        private void BeginDemoLift()
        {
            Array.Fill(_demoLiftSlots, -1);
            _demoLiftTime = 0;
            IEnumerable<BubbleItem> items = Frame.Kind switch
            {
                MergeFrameKind.Intro => _model.Input,
                MergeFrameKind.Split => Frame.Groups.Where(group => Frame.PreviousGroups.Contains(group.Parent))
                    .SelectMany(group => group.Items),
                MergeFrameKind.Compare => new[] { Frame.Left[Frame.LeftTaken], Frame.Right[Frame.RightTaken] },
                MergeFrameKind.Direct => new[] { _model.Input[Frame.Chosen] },
                _ => Array.Empty<BubbleItem>()
            };
            int count = 0;
            foreach (var item in items) _demoLiftSlots[item.Id] = count++;
            float stagger = Frame.Kind is MergeFrameKind.Intro or MergeFrameKind.Split ? .05f : 0;
            _demoLift = new ArrayTileLift(0, count, stagger: stagger);
        }

        private float DemoLiftOffset(int id) =>
            _demo && _motion < 0 ? _demoLift.Offset(_demoLiftSlots[id], _demoLiftTime, _tileHeight) : 0;

        private void Step(int delta)
        {
            _playing = _pauseMotion = false;
            _audio.Stop();
            ShowFrame(Done && delta > 0 ? 0 : _cursor + delta);
        }

        private void TogglePlayback()
        {
            if (Done) { LearningSceneEntry.StartDemoChallenge(this, _progress.NextMergeLevel, StartChallenge); return; }
            _playing = !_playing;
            _pauseMotion = !_playing;
            if (!_playing) _audio.Stop();
            RenderDemoControls();
        }

        private void EndMotion()
        {
            _motion = -1;
            if (_pendingSplit >= 0 || _rebuildAfterLanding)
            {
                RenderTiles();
                CommitPendingSplit();
                if (_rebuildAfterLanding) PlayPlacementSound();
                _rebuildAfterLanding = false;
                RebuildBoard(true);
                return;
            }
            if (Done && !_celebrated)
            {
                _celebrated = true;
                _wave = 0;
                Sound("finish");
            }
            RenderTiles();
            _movingLayers = false;
            if (_demo) RenderDemoControls();
        }

        private void UpdateWave(float delta)
        {
            _wave += delta;
            var output = _demo ? Frame.Output : _model.Root.Items;
            for (int i = 0; i < output.Count; i++)
            {
                float phase = Mathf.Clamp01((_wave - i * .06f) / .35f);
                _tiles[output[i].Id].rectTransform.localScale = Vector3.one * (1 + .08f * Mathf.Sin(phase * Mathf.PI));
            }
            if (_wave < .35f + output.Count * .06f) return;
            _wave = -1;
            if (_demo) RenderDemoControls();
            else ShowResult();
        }

        private void Split(int groupId)
        {
            var group = _model.Groups[groupId];
            if (!CanMove || _drag >= 0 || !_model.CanSplit(group)) return;
            _selected = _wrong = -1;
            _pendingSplit = groupId;
            foreach (var item in _model.Input) _origins[item.Id] = _positions[item.Id];
            foreach (var item in group.Items)
            {
                if (_model.Owner(item.Id) != group) continue;
                var child = item.Id < group.Right.Start ? group.Left : group.Right;
                _positions[item.Id] = SlotPosition(child.Id, item.Id - child.Start);
            }
            _motion = 0;
            RenderTiles();
        }

        private void CommitPendingSplit()
        {
            if (_pendingSplit < 0) return;
            int group = _pendingSplit;
            _pendingSplit = -1;
            int before = _model.Actions.Count;
            if (_model.Split(_model.Groups[group]))
            {
                foreach (var action in _model.Actions.Skip(before)) _telemetry.Action(action.Action, action.Index, action.Target, true, new { gesture = "split-group", group });
                Sound("correct");
            }
            else _telemetry.Action("split-group", group, null, false);
        }

        private void SelectTile(int id)
        {
            if (!CanMove || _drag >= 0) return;
            _selected = _selected == id ? -1 : id;
            RenderTiles();
        }

        private void Place(int id, (int Group, int Slot) target)
        {
            var from = _drag == id ? Position(_ghost.rectTransform) : Position(_tiles[id].rectTransform);
            ClearDrag();
            string action = _model.Phase == MergePhase.Split ? "split" : "merge";
            int previousOwner = _model.Owner(id).Id;
            var outcome = _model.Place(id, target.Group, target.Slot);
            if (outcome != MergeMove.Ignored) _telemetry.Action(action, id, outcome == MergeMove.Undone ? previousOwner : target.Group,
                outcome == MergeMove.Undone ? "undone" : outcome == MergeMove.Placed ? "accepted" : "rejected", new { slot = target.Slot, destination = target.Group });
            _selected = -1;
            if (outcome == MergeMove.Rejected)
            {
                _wrong = id;
                _errorTime = .55f;
                Sound("retry");
            }
            else if (outcome != MergeMove.Ignored) _wrong = -1;
            if (_model.Finished) SaveWin();
            if (outcome is MergeMove.Placed or MergeMove.Undone)
            {
                Vector2 landing = SlotPosition(target.Group, target.Slot);
                if ((from - landing).sqrMagnitude > .1f)
                {
                    foreach (var item in _model.Input) _origins[item.Id] = _positions[item.Id];
                    _origins[id] = from;
                    _positions[id] = landing;
                    _rebuildAfterLanding = true;
                    _motion = 0;
                    RenderTiles();
                    return;
                }
                PlayPlacementSound();
                from = landing;
            }
            RebuildBoard(true, id, from);
        }

        internal void SetHover(int id, bool hovered)
        {
            if (hovered) _hover = id;
            else if (_hover == id) _hover = -1;
            RenderHighlights();
        }

        internal void BeginDrag(int id, PointerEventData input)
        {
            if (!CanMove || _drag >= 0 || input.button != PointerEventData.InputButton.Left) return;
            input.eligibleForClick = false;
            _drag = id;
            _selected = _wrong = -1;
            _pointerId = input.pointerId;
            _grab = Position(_tiles[id].rectTransform) - Pointer(input.pressPosition, input.pressEventCamera);
            _ghost.sprite = _tiles[id].sprite;
            _ghostNumber.text = _numbers[id].text;
            _ghostNumber.fontSize = _numbers[id].fontSize;
            _ghostNumber.rectTransform.offsetMin = _numbers[id].rectTransform.offsetMin;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            Drag(id, input);
            RenderTiles();
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId || !CanMove) return;
            var point = Pointer(input.position, input.pressEventCamera);
            var position = point + _grab;
            Box(_ghost.rectTransform, position.x, position.y, _tile, _tileHeight);
            _over = DropTarget(id, point);
            RenderHighlights();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id || _pointerId != input.pointerId) return;
            if (!CanMove) { CancelPointer(); return; }
            Drag(id, input);
            if (_over.Group >= 0) Place(id, _over);
            else CancelPointer();
        }

        private Vector2 Pointer(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, screen, camera, out var point);
            return new Vector2(point.x - _board.rect.xMin, _board.rect.yMax - point.y);
        }

        private void ClearDrag()
        {
            _drag = -1;
            _over = (-1, -1);
            _ghost.gameObject.SetActive(false);
        }

        private void SaveWin()
        {
            bool expectOfficialResult = _level == 2 || _challenge.AssignmentId != null;
            _telemetry.Complete(_elapsed, _view.VisibleTimeScore, expectOfficialResult);
            bool signedIn = _account?.IsSignedIn == true;
            try
            {
                if (signedIn && expectOfficialResult)
                {
                    _account.QueueCompletion(_attempt, "merge", _challenge.AssignmentId,
                        actions: _model.CopyActions());
                    _reportSync = true;
                    RenderSync();
                    _ = _account.SyncAsync();
                }
                else _progress.CompleteMergeLevel(_level, !signedIn);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Merge Sort progress (" + error.GetType().Name + ").");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
        }

        private void Timeout()
        {
            _telemetry.End("timed_out", activeSeconds: _elapsed);
            _timedOut = true;
            _motion = -1;
            _pendingSplit = -1;
            _rebuildAfterLanding = _movingLayers = false;
            CancelPointer();
            RebuildBoard(false);
            Sound("retry");
            ShowResult();
        }

        private void ShowSettings()
        {
            _settings.gameObject.SetActive(true);
            CancelPointer();

            Sound("ui-open");
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            RenderTiles();
            Sound("ui-close");
        }

        private void Sound(string cue)
        {
            _audio.Stop();
            if (_progress.SoundEnabled && _sounds[cue]) _audio.PlayOneShot(_sounds[cue]);
        }

        private void PlayPlacementSound()
        {
            _audio.Stop();
            if (_progress.SoundEnabled) _gameAudio.PlayTap();
        }

        private void CancelPointer()
        {
            if (_model == null) return;
            _audio.Stop();
            _hover = _selected = -1;
            ClearDrag();
            RenderTiles();
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused) CancelPointer();
            else if (_model != null) RenderTiles();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused) CancelPointer();
            else if (_model != null) RenderTiles();
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= RenderLevels;
            if (_account != null) _account.SyncChanged -= RenderSync;
        }
    }
}

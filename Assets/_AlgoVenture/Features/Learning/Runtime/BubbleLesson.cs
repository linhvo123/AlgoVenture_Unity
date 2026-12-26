using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using DeviceScreen = UnityEngine.Device.Screen;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleLesson : MonoBehaviour
    {
        private string _sortOrder = SortDirection.Ascending;
        private string _lessonId;
        private float _timeLimit = 300;
        private string _assignmentId;
        private PreviewLessonConfiguration _preview;
        private PracticeExercise _practice;
        private string _recommendationId;
        private LessonLaunch _launch;
        private const float FlightDuration = .5f;
        private const float IncorrectHold = .09f;
        private const float IncorrectReturn = .38f;
        private const float ArrayIntroductionDuration = 3.8f;
        private const float IndexRevealDuration = .28f;
        private const float IndexRevealDelay = .12f;
        private const float IndexLiftDelay = .1f;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private readonly Dictionary<string, AudioClip> _sounds = new Dictionary<string, AudioClip>();
        private readonly Image[] _tiles = new Image[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI[] _slotLabels = new TextMeshProUGUI[8];
        private Image[] _levelMarks;
        private LessonProgressMarks _headerProgress;
        private ApplicationServices _services;
        private BubbleLessonView _view;
        private AudioSource _audio;
        private Canvas _canvas;
        private RectTransform _host, _board, _guide, _footer, _settings;
        private LessonResultView _result;
        private Button _back, _restart, _gear, _previous, _play, _next, _speed;
        private TextMeshProUGUI _title, _narration, _clock, _stats, _complexity, _steps, _relation, _ghostNumber;
        private TextMeshProUGUI _instruction;
        private FoxLoadingScreen.LessonLoading _loadingScreen;
        private Image _badge, _compareArrow, _swapUp, _swapDown, _track, _fill, _ghost, _playIcon;
        private Image _focusCorners, _dropOutline;
        private BubbleLessonRound _round;
        private float _retryWriteAt;
        private BubbleSort _model => _round?.Model;
        private BubbleAttempt _attempt => _round?.Attempt;
        private Guid _officialResultAttempt => _round?.OfficialResultAttempt ?? Guid.Empty;
        private BubbleLessonDemo _demoSequence;
        private IReadOnlyList<BubbleItem> _items;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private float _width, _height, _tile, _pitch, _boardWidth;
        private bool _touchChallenge, _wrappedBoard;
        private float _rowPitch, _singleRowFlightHeight;
        private int _cursor, _speedIndex, _level, _clockSeconds;
        private int? _demoTargetLevel;
        private BubbleReplay _demoReplay;
        private Task _resultSync => _round?.ResultSync;
        private bool UsesNextActions => BubbleLessonSetup.OffersNextAction(_assignmentId, _practice, _preview);
        private bool JourneyComplete => _services.IsSignedIn && _services.IsCurriculumComplete?.Invoke(_services.Progress) == true;
        private LessonRoundSession _session => _round?.Session;
        private float _elapsed { get => _session?.Elapsed ?? 0; set => _session.Elapsed = value; }
        private bool _timedOut => _session?.TimedOut == true;
        private float _nextFrame, _indexRevealTime, _demoLiftTime, _flight, _wave;
        private ArrayTileLift _demoLift;
        private int _movingA = -1, _movingB = -1, _from, _to, _drag = -1, _hoveredTile = -1, _dropSlot = -1;
        private bool _demo, _demoWave, _playing, _motionPaused, _incorrect, _focused = true, _applicationPaused, _finished;
        private bool _waitingForChallenge, _requestingChallenge, _reportAccountWin;
        private bool _adaptiveWarmup;
        private int _waveSound;
        private Sprite _foxHappy, _foxEncouraging;

        internal bool CanMove => _session?.Ended == false && !_demo && !_waitingForChallenge && !_finished && !Paused && _movingA < 0;
        private bool Paused => !_focused || _applicationPaused || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool InArrayIntroduction => _demoSequence.IsIntroduction(_cursor);
        private int LastDemoStep => _demoSequence.Count - 1;
        private BubbleStep DemoFrame => _demoSequence.Frame(_cursor);
        private int VisibleDemoIndices => _cursor == 1 ? 1 : _cursor == 2 ? _items.Count : 0;
        private float IndexRevealEnd => IndexRevealDuration + Mathf.Max(0, VisibleDemoIndices - 2) * IndexRevealDelay;

        internal void Open(ApplicationServices services, LessonLaunch request, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _services = services;
            _lessonId = request.LessonId;
            _assignmentId = request.AssignmentId;
            _preview = request.Preview?.Configuration(request.LessonId);
            _practice = request.PracticeExercise;
            _recommendationId = request.RecommendationId;
            _launch = request;
            _adaptiveWarmup = request.AdaptiveBubbleWarmup;
            _foxHappy = foxHappy;
            _foxEncouraging = foxEncouraging;
            _host = (RectTransform)transform;
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _view = new BubbleLessonView(_host, heading, body, services.Audio);
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            foreach (string cue in new[] { "tap", "bubble-swap", "retry", "scan", "keep", "correct", "finish", "bubble-wave", "ui-open", "ui-close" })
                _sounds.Add(cue, Resources.Load<AudioClip>("Bubble/sfx-" + cue));
            Build(back);
            _title.text = request.Title;
            _services.Progress.Changed += RenderRecommendation;
            if (_services.Account != null) _services.Account.SyncChanged += RenderAccountResult;
            if (request.Mode == LearningMode.Demo) StartDemo(request.BubbleLevel);
            else StartChallenge(request.BubbleLevel ?? services.Progress.NextBubbleLevel);
        }

        private void Build(Action back)
        {
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Bubble Sort", 32, true);
            _title.color = Color.black;
            _back = _view.HeaderButton("Back to map", "icon-back", () =>
            {
                EndPreviousChallenge("leave");
                back();
            });
            _restart = _view.HeaderButton("Restart lesson", "icon-replay", Restart);
            _gear = _view.HeaderButton("Settings", "icon-settings", ShowSettings);
            _narration = _view.Text(stage, "Narration", "", 21);
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _instruction = _view.Text(stage, "Challenge instruction", ChallengeInstruction, 16);
            _headerProgress = LessonProgressMarks.Create(stage, _services, _lessonId);
            _levelMarks = _headerProgress.Marks;

            _board = Rect(stage, "Bubble board");
            _guide = Rect(_board, "Comparison guide");
            Stretch(_guide);
            _badge = _view.Art(_guide, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 24, true);
            Stretch(_relation.rectTransform);
            _compareArrow = _view.Art(_guide, "Compare arrow", "compare");
            _swapUp = _view.Art(_guide, "Upper swap arc", "arrow");
            _swapDown = _view.Art(_guide, "Lower swap arc", "arrow");
            _swapDown.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = _view.Art(_board, "Bubble " + i, "tile");
                var input = _tiles[i].gameObject.AddComponent<BubbleTileInput>();
                input.Lesson = this;
                input.Id = i;
                _numbers[i] = _view.Text(_tiles[i].transform, "Value", "", 42, true);
                _numbers[i].color = Color.black;
                Stretch(_numbers[i].rectTransform);
            }
            _focusCorners = FocusCorners(_board, Resources.Load<Sprite>("Selection/focus-corners"), 14);
            _dropOutline = TileDecoration(_board, "Drop outline", Resources.Load<Sprite>("Selection/tile-outline"));
            _dropOutline.color = DropHighlight;
            _focusCorners.gameObject.SetActive(false);
            _dropOutline.gameObject.SetActive(false);
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = _view.Text(_ghost.transform, "Value", "", 42, true);
            _ghostNumber.color = Color.black;
            Stretch(_ghostNumber.rectTransform);
            _ghost.gameObject.SetActive(false);

            _footer = Rect(stage, "Demo controls");
            _stats = _view.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _view.Text(_footer, "Complexity", "Độ phức tạp: <b>O(n²)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _previous = _view.Action(_footer, "Previous step", null, "icon-previous", () => Step(-1));
            _play = _view.Action(_footer, "Play demo", "Bắt đầu", null, TogglePlayback);
            _playIcon = _view.Art(_play.transform, "Playback icon", "icon-play");
            _next = _view.Action(_footer, "Next step", null, "icon-next", () => Step(1));
            _steps = _view.Text(_footer, "Demo progress count", "", 14, true);
            _steps.alignment = TextAlignmentOptions.Left;
            _track = _view.Art(_footer, "Progress track", "track", true);
            _fill = _view.Art(_footer, "Progress fill", "fill", true);
            _speed = _view.Action(_footer, "Demo speed", "1x", null, () =>
            {
                _speedIndex = (_speedIndex + 1) % Speeds.Length;
                Label(_speed).text = Speeds[_speedIndex].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x";
                Sound("tap");
            });

            _settings = _view.CreateSettings(_services, HideSettings);

            _result = new LessonResultView(_view, _foxHappy, _foxEncouraging,
                ReplayResult, null, back, playDifficulty: StartChallenge);
        }

        private void StartDemo(int? level = null, BubbleReplay replay = null)
        {
            if (_round?.NeedsSaveRetry == true) RetrySave();
            _round = null;
            _demoTargetLevel = level;
            _demoReplay = replay;
            _demo = true;
            _sortOrder = SortDirection.Ascending;
            _demoSequence = new BubbleLessonDemo();
            _cursor = 0;
            _playing = false;
            _motionPaused = false;
            _items = DemoFrame.Items;
            BeginDemoMotion(DemoFrame);
            _nextFrame = ArrayIntroductionDuration;
            ResetPresentation();
            RenderDemo();
        }

        private void Restart()
        {
            if (_demo) StartDemo(_demoTargetLevel, _demoReplay);
            else LoadChallenge(_level, playStartSound: false);
        }

        private void StartChallenge(int level) => LoadChallenge(level, playStartSound: true);

        private async void LoadChallenge(int level, bool playStartSound)
        {
            if (_requestingChallenge) return;
            if (UsesNextActions && !_services.Progress.CanSelectDifficulty("bubble", level))
                level = _services.Progress.NextBubbleLevel;
            var setup = new BubbleLessonSetup(level, _preview, _practice, _assignmentId,
                difficulty => _services.Progress.LessonTimeLimit(_lessonId, 300, difficulty));
            level = setup.Level;
            EndPreviousChallenge(level == _level ? "restart" : "harder");
            _demo = false;
            _level = level;
            _round = null;
            _timeLimit = setup.TimeLimit;
            _reportAccountWin = false;
            var account = _services.Account;
            bool signedIn = account?.IsSignedIn == true;
            BubbleChallenge challenge = null;
            var difficultyChallenges = UsesNextActions ? account as IBubbleDifficultyChallenges : null;
            if (setup.NeedsChallenge(signedIn, difficultyChallenges != null))
            {
                _waitingForChallenge = _requestingChallenge = true;
                _items = Array.Empty<BubbleItem>();
                ResetPresentation();
                RenderLevelMarks();
                _loadingScreen ??= new FoxLoadingScreen.LessonLoading(_host, () => _back.onClick.Invoke());
                _loadingScreen.Show(FoxLoadingScreen.LessonMessage);
                _restart.interactable = false;
                try
                {
                    challenge = difficultyChallenges != null
                        ? await difficultyChallenges.IssueMapBubbleChallengeAsync(level, destroyCancellationToken, _adaptiveWarmup)
                        : await account.IssueBubbleChallengeAsync(destroyCancellationToken, _assignmentId);
                }
                catch (OperationCanceledException)
                {
                    _loadingScreen.Hide();
                    return;
                }
                catch (GameServiceException error)
                {
                    bool retryable = setup.CanRetry(error.StatusCode);
                    _loadingScreen.ShowError(error.Message, retryable ? () => StartChallenge(_level) : null);
                    return;
                }
                catch (Exception error)
                {
                    Debug.LogWarning("Could not load Bubble challenge (" + error.GetType().Name + ").");
                    _loadingScreen.ShowError("Chưa tải được lượt chơi.", () => StartChallenge(_level));
                    return;
                }
                finally
                {
                    if (this) { _requestingChallenge = false; _restart.interactable = true; }
                }
                if (!this) return;
            }
            setup.Resolve(challenge, () => _services.Progress.LessonSortOrder("bubble"));
            _level = setup.Level;
            _timeLimit = setup.TimeLimit;
            _waitingForChallenge = false;
            _sortOrder = setup.SortOrder;
            _round = new BubbleLessonRound(setup, _services);
            _items = _model.Items;
            if (UsesNextActions && !_adaptiveWarmup)
                _services.SelectLesson("bubble", _title.text, LearningMode.Challenge, bubbleLevel: level);
            ResetPresentation();
            try { _round.StartAttempt(challenge, difficultyChallenges != null, _recommendationId, _launch, Time.realtimeSinceStartup); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not save guest Bubble trial (" + error.GetType().Name + ").");
            }
            UpdateAttemptPause();
            RenderLevelMarks();
            if (playStartSound) Sound("tap");
            if (_model.Finished) Finish();
            _loadingScreen?.Hide();
        }

        private void ResetPresentation()
        {
            _audio.Stop();
            _movingA = _movingB = -1;
            _guide.gameObject.SetActive(false);
            _demoWave = false;
            _finished = false;
            _result.Hide();
            _result.SetRetryInteractable(true);
            _result.SetRecommendation(null);
            _settings.gameObject.SetActive(false);
            _hoveredTile = -1;
            CancelDrag();
            _lastSize = Vector2.zero;
            Layout();
            RenderTiles();
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != _host.rect.size || _lastCanvasScale != _canvas.scaleFactor ||
                _touchChallenge != (!_demo && DeviceApplication.isMobilePlatform)) Layout();
            UpdateAttemptPause();
            if (_round?.NeedsSaveRetry == true && Time.realtimeSinceStartup >= _retryWriteAt) RetrySave();
            if (Paused || _waitingForChallenge) return;
            float delta = Time.unscaledDeltaTime;
            if (_demo)
            {
                float demoDelta = delta * Speeds[_speedIndex];
                if (!_motionPaused) UpdateDemoMotion(demoDelta);
                if (_playing && _cursor < LastDemoStep)
                {
                    _nextFrame -= demoDelta;
                    if (_nextFrame <= 0) ShowFrame(_cursor + 1, true);
                }
            }
            else if (!_finished && _session?.Ended == false)
            {
                if (_session.Advance(delta)) Timeout();
                RenderClock();
            }
            if (!_demo || !_motionPaused) UpdateFlight(delta);
            if (_demoWave || (_finished && !_timedOut && !_result.IsOpen)) UpdateWave(delta);
        }

        private void Layout()
        {
            _lastSize = _host.rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _lastCanvasScale = _canvas.scaleFactor;
            var (width, scale, compact) = MeasureBubbleStage(_lastSize, _lastCanvasScale);
            _touchChallenge = !_demo && DeviceApplication.isMobilePlatform;
            if (_touchChallenge)
            {
                float density = DeviceScreen.dpi > 0 ? DeviceScreen.dpi / 160f : 1;
                scale = density / _lastCanvasScale;
                width = _lastSize.x / scale;
                compact = width < 480;
            }
            _width = width;
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = compact ? 43 : _height < 620 ? 44 : 50;
            float margin = compact ? 12 : 28;
            float top = compact ? 11 : _height < 620 ? 6 : 16;
            float demoHeader = _demo ? _view.LayoutLessonHeader(_title, _back, _restart, _gear) : 0;
            if (!_demo && !_touchChallenge)
                _view.LayoutChallengeHeader(_lastSize, _lastCanvasScale, _title, _back, _restart, _gear, _levelMarks, _clock, _instruction);
            float boardTop = _touchChallenge
                ? _view.LayoutTouchChallengeHeader(_title, _back, _restart, _gear, _levelMarks, _clock, _instruction) : 0;
            float narrationBottom = _view.LayoutLessonCopy(_narration, margin, Mathf.Max(demoHeader + 4, top + button + (compact ? 30 : 18)), _width - margin * 2, compact ? 53 : 48);
            if (_demo && DeviceApplication.isMobilePlatform)
            {
                narrationBottom = _view.LayoutLessonCopy(_narration, margin, demoHeader + 4, _width - margin * 2, compact ? 53 : 48);
            }
            _narration.gameObject.SetActive(_demo);
            bool showChallengeHeader = !_demo && !_waitingForChallenge;
            _clock.gameObject.SetActive(showChallengeHeader);
            _instruction.gameObject.SetActive(showChallengeHeader);
            _clockSeconds = -1;
            if (!_demo) RenderClock();
            RenderLevelMarks();

            if (_demo) _view.LayoutDemoFooter(_footer, _stats, _complexity, _steps, _track, _previous, _play, _next, _speed);
            int count = _items.Count;
            _singleRowFlightHeight = 0;
            _wrappedBoard = false;
            float availableHeight = _height - boardTop - 32;
            float gap;
            if (_touchChallenge)
                _wrappedBoard = ArraySwapPath.LayoutTouchBoard(count, _width, availableHeight, out _tile, out gap, out _singleRowFlightHeight);
            else _tile = TileSize(_width, _height, count, compact, _demo, out gap);
            _instruction.text = SortDirection.Instruction(_demo ? SortDirection.Ascending : _sortOrder, _wrappedBoard);
            int columns = _wrappedBoard ? 4 : count;
            _pitch = _tile + gap;
            _boardWidth = Mathf.Max(0, columns * _pitch - gap);
            float tileHeight = _tile * 104 / 96;
            _rowPitch = _wrappedBoard ? ArraySwapPath.WrappedRowPitch(tileHeight, availableHeight) : tileHeight;
            float boardHeight = tileHeight + (_wrappedBoard ? _rowPitch : 0);
            float boardCenter = _height / 2;
            if (_touchChallenge)
                boardCenter = Mathf.Max(boardTop + boardHeight / 2 + (_wrappedBoard ? 20 : 0), (boardTop + _height) / 2);
            if (_singleRowFlightHeight > 0) boardCenter = boardTop + 20 + _singleRowFlightHeight / 2;
            float boardScale = 1;
            if (_demo)
            {
                float arc = Mathf.Clamp(_tile * .64f, 30, 64);
                float above = tileHeight / 2 + arc + (compact ? 34 : 46) + 15;
                float below = tileHeight / 2 + arc + 6;
                float ceiling = Mathf.Max(narrationBottom + 2, top + button + (compact ? 83 : 66));
                float floor = -_footer.anchoredPosition.y - 4;
                if (DeviceApplication.isMobilePlatform)
                {
                    ceiling = Mathf.Max(ceiling, -_narration.rectTransform.anchoredPosition.y + _narration.rectTransform.rect.height + 8);
                    floor -= 4;
                }
                boardScale = Mathf.Min(1, (floor - ceiling) / (above + below));
                boardCenter = Mathf.Clamp(_height * (compact ? .542f : .525f), ceiling + above * boardScale, floor - below * boardScale);
            }
            Center(_board, 0, _height / 2 - boardCenter, _boardWidth, boardHeight);
            _board.localScale = Vector3.one * boardScale;
            LayoutSlotLabels();
            CancelDrag();
            _footer.gameObject.SetActive(_demo);
            _result.Layout();
            RenderTiles();
            if (_demo) RenderDemo();
        }

        private Vector2 SlotPosition(int slot)
        {
            return _wrappedBoard ? ArraySlotPoint(slot, 4, _pitch, -_rowPitch) : new Vector2(slot * _pitch, 0);
        }

        private void LayoutSlotLabels()
        {
            int demoIndices = _demo ? VisibleDemoIndices : 0;
            for (int i = 0; i < _slotLabels.Length; i++)
            {
                bool visible = _touchChallenge ? i < _items.Count : i < demoIndices;
                if (visible && !_slotLabels[i])
                    _slotLabels[i] = _view.Text(_board, "Index " + i, i.ToString(), 13, true);
                var label = _slotLabels[i];
                if (!label) continue;
                label.gameObject.SetActive(visible);
                if (!visible) continue;
                Vector2 slot = SlotPosition(i);
                if (_touchChallenge)
                {
                    label.fontSize = 13;
                    label.alpha = 1;
                    float flightRoom = Mathf.Max(0, (_singleRowFlightHeight - _tile * 104 / 96) / 2);
                    Box(label.rectTransform, slot.x, -slot.y - ArraySwapPath.LabelSpace - flightRoom, _tile, 18);
                    continue;
                }
                float delay = Mathf.Max(0, i - 1) * IndexRevealDelay;
                float reveal = _cursor == 2 && i == 0 ? 1 : Mathf.Clamp01((_indexRevealTime - delay) / IndexRevealDuration);
                label.alpha = Mathf.SmoothStep(0, 1, reveal);
                label.fontSize = Mathf.Clamp(_tile * .28f, 14, 24);
                Box(label.rectTransform, slot.x, -slot.y + _tile * 104 / 96 + 4, _tile, 28);
            }
        }

        private void BeginDemoMotion(BubbleStep frame)
        {
            _indexRevealTime = _demoLiftTime = 0;
            _demoLift = _cursor switch
            {
                0 => new ArrayTileLift(0, _items.Count, stagger: .05f),
                1 => new ArrayTileLift(0, 1, IndexRevealEnd + IndexLiftDelay),
                2 => new ArrayTileLift(1, 1, IndexRevealEnd + IndexLiftDelay),
                _ when frame.Kind == BubbleStepKind.Compare && _movingA < 0 => new ArrayTileLift(frame.Pair, 2),
                _ => default
            };
        }

        private void UpdateDemoMotion(float delta)
        {
            if (VisibleDemoIndices > 0 && _indexRevealTime < IndexRevealEnd)
            {
                _indexRevealTime += delta;
                LayoutSlotLabels();
            }
            if (_demoLiftTime >= _demoLift.Duration || _tile <= 0) return;
            _demoLiftTime = Mathf.Min(_demoLiftTime + delta, _demoLift.Duration);
            int end = _demoLift.FirstSlot + _demoLift.SlotCount;
            for (int slot = _demoLift.FirstSlot; slot < end; slot++)
                PlaceRestingTile(_tiles[_items[slot].Id], slot);
        }

        private void PlaceRestingTile(Image tile, int slot)
        {
            Vector2 position = SlotPosition(slot);
            float lift = _demo ? _demoLift.Offset(slot, _demoLiftTime, _tile * 104 / 96) : 0;
            PlaceTile(tile, position.x, position.y + lift);
        }

        private void RenderTiles()
        {
            if (_items == null || _tile <= 0) return;
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i].gameObject.SetActive(i < _items.Count);
                _tiles[i].raycastTarget = !_demo && i < _items.Count;
                _tiles[i].rectTransform.localScale = Vector3.one;
            }
            RenderTileHighlights();
            if (_items.Count == 0) return;
            var frame = _demo ? DemoFrame : null;
            int settled = _demo ? frame.SettledFrom : _model.SettledFrom;
            int pair = _demo ? frame.Pair : -1;
            for (int slot = 0; slot < _items.Count; slot++)
            {
                BubbleItem item = _items[slot];
                var tile = _tiles[item.Id];
                var number = _numbers[item.Id];
                string art = slot >= settled ? (_demo ? "tile-settled" : "tile-correct")
                    : pair >= 0 && (slot == pair || slot == pair + 1) ? "tile-active" : "tile";
                if (_incorrect && (item.Id == _movingA || item.Id == _movingB)) art = "tile-retry";
                tile.sprite = _view.Sprite(art);
                // Giữ GameObject hoạt động để nó vẫn nhận sự kiện kết thúc kéo.
                tile.enabled = number.enabled = item.Id != _drag;
                number.text = item.Value.ToString();
                number.fontSize = Mathf.Clamp(_tile * .43f, 16, _demo ? DemoNumberSize : 64);
                number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                PlaceRestingTile(tile, slot);
            }
            if (_movingA >= 0) AnimateFlight(_flight);
        }

        private void RenderTileHighlights()
        {
            Transform focusTile = null;
            Transform dropTile = null;
            if (CanMove)
            {
                if (_drag >= 0) focusTile = _ghost.transform;
                if (_drag < 0 && _hoveredTile >= 0)
                {
                    int slot = _model.IndexOf(_hoveredTile);
                    if (slot >= 0 && slot < _model.SettledFrom) focusTile = _tiles[_hoveredTile].transform;
                }
                if (_drag >= 0 && _dropSlot >= 0 && _dropSlot < _model.SettledFrom)
                {
                    int id = _items[_dropSlot].Id;
                    if (id != _drag) dropTile = _tiles[id].transform;
                }
            }
            float gap = _pitch - _tile;
            PlaceHighlight(_focusCorners, focusTile, Mathf.Min(8, gap * .4f));
            PlaceHighlight(_dropOutline, dropTile, Mathf.Min(5, gap * .33f));
        }

        private void RenderDemo()
        {
            var frame = DemoFrame;
            _narration.text = _demoSequence.Caption(_cursor);
            _stats.text = "Tổng số bước: <b>" + (frame.Comparisons + frame.Swaps) + "</b> bước";
            _steps.text = (_cursor + 1) + " / " + (LastDemoStep + 1);
            RenderDemoProgress(_track, _fill, _cursor / (float)LastDemoStep);
            _previous.interactable = _cursor > 0;
            Label(_play).text = _cursor == LastDemoStep ? _view.DemoChallengeLabel("Thử ngay") :
                _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, DemoPlayIconSize);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(_cursor == LastDemoStep ? "icon-replay" : "icon-next");
            _guide.gameObject.SetActive(frame.Pair >= 0);
            if (frame.Pair < 0) return;
            bool swap = frame.Kind != BubbleStepKind.Compare && frame.Left > frame.Right;
            string sign = frame.Kind == BubbleStepKind.Compare ? "?" : frame.Left > frame.Right ? ">" : frame.Left < frame.Right ? "<" : "=";
            _relation.text = frame.Left + " " + sign + " " + frame.Right;
            float center = frame.Pair * _pitch + (_pitch + _tile) / 2;
            float arcHeight = Mathf.Clamp(_tile * .64f, 30, 64);
            float arcWidth = _pitch + 20;
            float badgeWidth = _width <= 390 ? 65 : 92;
            float badgeHeight = _width <= 390 ? 34 : 46;
            _relation.fontSize = _width <= 390 ? 17 : 24;
            Box(_badge.rectTransform, center - badgeWidth / 2, -arcHeight - badgeHeight - 15, badgeWidth, badgeHeight);
            Box(_compareArrow.rectTransform, center - arcWidth / 2, -arcHeight - 6, arcWidth, arcHeight);
            Box(_swapUp.rectTransform, center - arcWidth / 2, -arcHeight - 6, arcWidth, arcHeight);
            Center(_swapDown.rectTransform, center - _boardWidth / 2, -_board.rect.height / 2 - 6 - arcHeight / 2, arcWidth, arcHeight);
            _compareArrow.gameObject.SetActive(!swap);
            _swapUp.gameObject.SetActive(swap);
            _swapDown.gameObject.SetActive(swap);
        }

        private void TogglePlayback()
        {
            if (_cursor == LastDemoStep)
            {
                if (LearningSceneEntry.StartProgressionChallenge(this)) return;
                if (_demoReplay != null || _demoTargetLevel.HasValue)
                    PlayReplay(_demoReplay, _demoTargetLevel ?? _services.Progress.NextBubbleLevel);
                else
                    LearningSceneEntry.StartDemoChallenge(this, _services.Progress.NextBubbleLevel, StartChallenge);
                return;
            }
            _playing = !_playing;
            _motionPaused = !_playing;
            Sound("tap");
            RenderDemo();
        }

        private void Step(int delta)
        {
            _playing = false;
            _motionPaused = false;
            int next = _cursor == LastDemoStep && delta > 0 ? 0 : Mathf.Clamp(_cursor + delta, 0, LastDemoStep);
            ShowFrame(next, next != 0);
        }

        private void ShowFrame(int index, bool animate)
        {
            var previous = DemoFrame;
            _cursor = index;
            var frame = DemoFrame;
            _items = frame.Items;
            _movingA = _movingB = -1;
            int swapPair = frame.Kind == BubbleStepKind.Swap ? frame.Pair : previous.Kind == BubbleStepKind.Swap ? previous.Pair : -1;
            if (animate && swapPair >= 0 && previous.Items[swapPair].Id != frame.Items[swapPair].Id)
                StartFlight(previous.Items[swapPair].Id, previous.Items[swapPair + 1].Id, swapPair, swapPair + 1, false);
            BeginDemoMotion(frame);
            _nextFrame = InArrayIntroduction ? ArrayIntroductionDuration :
                frame.Kind == BubbleStepKind.Compare ? 1.1f : frame.Kind == BubbleStepKind.Explain ? 1.2f : 1.3f;
            _demoWave = _cursor == LastDemoStep;
            if (_demoWave)
            {
                _playing = false;
                ResetWave();
            }
            RenderTiles();
            LayoutSlotLabels();
            RenderDemo();
            if (!_demoWave)
                Sound(frame.Kind == BubbleStepKind.Introduction ? "tap" : frame.Kind == BubbleStepKind.Swap ? "bubble-swap" :
                    frame.Kind == BubbleStepKind.Keep ? "keep" : frame.Kind == BubbleStepKind.PassFinished ? "correct" : "scan");
        }

        internal void Pick(int id)
        {
            if (CanMove && _model.IndexOf(id) >= 0) Sound("tap");
        }

        internal void SetHover(int id, bool hovered)
        {
            if (hovered) _hoveredTile = id;
            else if (_hoveredTile == id) _hoveredTile = -1;
            RenderTileHighlights();
        }

        internal void BeginDrag(int id, PointerEventData input)
        {
            if (!CanMove || _drag >= 0) return;
            _drag = id;
            _ghost.sprite = _tiles[id].sprite;
            _ghostNumber.text = _numbers[id].text;
            _ghostNumber.fontSize = _numbers[id].fontSize;
            _ghostNumber.rectTransform.offsetMin = _numbers[id].rectTransform.offsetMin;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            RenderTiles();
            Drag(id, input);
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || !CanMove) return;
            Vector2 point = Pointer(input);
            PlaceTile(_ghost, point.x - _tile / 2, point.y + _tile * 104 / 192);
            int dropSlot = Target(point);
            if (dropSlot == _dropSlot) return;
            _dropSlot = dropSlot;
            RenderTileHighlights();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id) return;
            int target = Target(Pointer(input));
            CancelDrag();
            RenderTiles();
            if (target < 0) return;
            string method = input is ExtendedPointerEventData extended
                ? extended.pointerType == UIPointerType.Touch ? "touch" : extended.device is Pen ? "pen" : "mouse"
                : "mouse";
            Move(id, target, method);
        }

        internal void MoveAdjacent(int id, int direction)
        {
            if (CanMove && _drag < 0) Move(id, _model.IndexOf(id) + direction, "keyboard");
        }

        private Vector2 Pointer(PointerEventData input)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, input.position, input.pressEventCamera, out var point);
            return point + new Vector2(_boardWidth / 2, -_board.rect.height / 2);
        }

        private int Target(Vector2 point)
        {
            float tileHeight = _tile * 104 / 96;
            for (int i = 0; i < _items.Count; i++)
            {
                Vector2 slot = SlotPosition(i);
                if (point.x >= slot.x && point.x <= slot.x + _tile &&
                    point.y <= slot.y && point.y >= slot.y - tileHeight) return i;
            }
            return -1;
        }

        private void CancelDrag()
        {
            _drag = _dropSlot = -1;
            _ghost.gameObject.SetActive(false);
        }

        private void Move(int id, int target, string inputMethod)
        {
            if (!CanMove || target < 0 || target >= _items.Count) return;
            int from = _model.IndexOf(id);
            int other = _items[target].Id;
            var outcome = _round.Move(id, target, inputMethod);
            if (outcome == BubbleMoveResult.Ignored) return;
            if (_model.Finished) SaveWin();
            else CheckpointAttempt();
            bool wrong = outcome == BubbleMoveResult.Incorrect;
            if (wrong && _session.CheckDeadline())
            {
                Timeout();
                return;
            }
            StartFlight(id, other, from, target, wrong);
            RenderTiles();
            Sound(wrong ? "retry" : "bubble-swap");
        }

        private void StartFlight(int a, int b, int from, int to, bool incorrect)
        {
            _movingA = a;
            _movingB = b;
            _from = from;
            _to = to;
            _incorrect = incorrect;
            _flight = 0;
            AnimateFlight(0);
        }

        private void UpdateFlight(float delta)
        {
            if (_movingA < 0) return;
            _flight += delta * (_demo ? Speeds[_speedIndex] : 1);
            float duration = FlightDuration + (_incorrect ? IncorrectHold + IncorrectReturn : 0);
            if (_flight < duration) { AnimateFlight(_flight); return; }
            _movingA = _movingB = -1;
            RenderTiles();
            if (!_demo && _model.Finished) Finish();
        }

        private void AnimateFlight(float time)
        {
            float returnAt = FlightDuration + IncorrectHold;
            float progress = _incorrect && time > returnAt
                ? 1 - Mathf.Clamp01((time - returnAt) / IncorrectReturn)
                : Mathf.Clamp01(time / FlightDuration);
            if (_wrappedBoard)
            {
                ArraySwapPath.SampleWrapped(progress, _from, _to, _pitch, _rowPitch, _tile, _tile * 104 / 96,
                    out Vector2 a, out Vector2 b, out float wrappedScale);
                PlaceTile(_tiles[_movingA], a.x, -a.y, wrappedScale);
                PlaceTile(_tiles[_movingB], b.x, -b.y, wrappedScale);
                return;
            }
            ArraySwapPath.Sample(progress, Mathf.Abs(_to - _from), _tile, _board.rect.height, _height,
                out float eased, out float arc, out float scale, _singleRowFlightHeight);
            float direction = _to > _from ? 1 : -1;
            PlaceTile(_tiles[_movingA], Mathf.Lerp(_from, _to, eased) * _pitch, arc * direction, scale);
            PlaceTile(_tiles[_movingB], Mathf.Lerp(_to, _from, eased) * _pitch, -arc * direction, scale);
        }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            ResetWave();
            SaveWin();
        }

        private void SaveWin()
        {
            BubbleLessonSetup.Completion? completion;
            _retryWriteAt = Time.realtimeSinceStartup + 5f;
            try { completion = _round.SaveWin(ReportQueueError); }
            catch (Exception error)
            {
                Debug.LogException(error);
                _result.Note = "Đã thắng màn. Chưa lưu được tiến độ.";
                RenderLevelMarks();
                return;
            }
            if (!completion.HasValue)
            {
                if (_round.NeedsSaveRetry) _result.Note = "Đã thắng màn. Game đang thử lưu lại tiến độ.";
                return;
            }
            _result.Note = null;
            if (_resultSync != null) _ = RefreshReplayAfterSyncAsync(_resultSync);
            bool queued = _round.AttemptQueued;
            if (completion == BubbleLessonSetup.Completion.Practice)
            {
                _result.Note = queued ? "Đã lưu bài luyện, đang đồng bộ nhật ký." :
                    "Đã luyện xong nhưng chưa lưu được nhật ký.";
                return;
            }
            if (completion == BubbleLessonSetup.Completion.OfficialResult)
            {
                _reportAccountWin = queued;
                if (queued) RenderAccountResult();
                else _result.Note = "Đã thắng màn. Chưa lưu được lượt chơi để đồng bộ.";
                return;
            }
            RenderLevelMarks();
        }

        private void RenderAccountResult()
        {
            RenderRecommendation();
            _result.RefreshOfficialResult();
            if (!_reportAccountWin) return;
            string status = _services.Account.SyncStatus;
            bool accepted = _assignmentId == null ? _services.Progress.IsBubbleLevelCompleted(_level)
                : _services.Account.IsAssignmentAttemptAccepted(_officialResultAttempt);
            _result.Note = string.IsNullOrEmpty(status) && accepted
                ? null
                : status ?? "Chưa đồng bộ được tiến độ.";
        }

        private void EndPreviousChallenge(string reason)
        {
            if (!_demo && !_waitingForChallenge && !_finished && _model?.Finished == true) Finish();
            EndAttempt("abandoned", reason);
        }

        private bool EndAttempt(string kind, string reason = null)
        {
            if (_round?.NeedsSaveRetry == true && _session.Won)
            {
                SaveWin();
                return _round.AttemptQueued;
            }
            _retryWriteAt = Time.realtimeSinceStartup + 5f;
            try
            {
                bool queued = (kind == "leave" ? _round?.Leave() : _round?.End(kind, reason)) == true;
                if (queued && _resultSync != null) _ = RefreshReplayAfterSyncAsync(_resultSync);
                return queued;
            }
            catch (Exception error) { ReportQueueError(error); return false; }
        }

        private static void ReportQueueError(Exception error) =>
            Debug.LogWarning("Could not queue Bubble attempt (" + error.GetType().Name + ").");

        private void UpdateAttemptPause()
        {
            if (_round?.SetPaused(Paused, !_focused || _applicationPaused) == true) CheckpointAttempt();
            _round?.UpdateSync(Time.realtimeSinceStartup);
        }

        private void RetrySave()
        {
            if (_session.Won) SaveWin();
            else if (_round.Ending) EndAttempt("leave");
            else CheckpointAttempt();
        }

        private void CheckpointAttempt()
        {
            _retryWriteAt = Time.realtimeSinceStartup + 5f;
            try
            {
                if (_round?.Checkpoint() == true)
                {
                    _finished = true;
                    EndAttempt("abandoned", "restart");
                    _result.Show("Bắt đầu lượt mới", _session.Used, 0, false, _model?.Mistakes ?? 0,
                        note: _assignmentId == null ? "Lượt chơi quá dài. Nhật ký đã được giữ lại. Bấm Chơi lại để tiếp tục."
                            : "Lượt chơi quá dài. Nhật ký đã được giữ lại.");
                }
            }
            catch (Exception error) { Debug.LogWarning("Could not checkpoint Bubble attempt (" + error.GetType().Name + ")."); }
        }

        private void RenderLevelMarks() => _headerProgress.Render(_demo || _waitingForChallenge, _level);

        private void ResetWave()
        {
            _wave = 0;
            _waveSound = -1;
        }

        private void UpdateWave(float delta)
        {
            _wave += delta;
            for (int slot = 0; slot < _items.Count; slot++)
            {
                float phase = Mathf.Clamp01((_wave - slot * .085f) / .29f);
                _tiles[_items[slot].Id].rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
            int sounding = Mathf.Min(_items.Count - 1, Mathf.FloorToInt(_wave / .085f));
            if (sounding > _waveSound) { _waveSound = sounding; Sound("bubble-wave"); }
            if (_wave < .31f + (_items.Count - 1) * .085f) return;
            RenderTiles();
            Sound("finish");
            _demoWave = false;
            if (!_demo) ShowResult();
        }

        private void Timeout()
        {
            EndAttempt("timed_out", "timeout");
            _finished = true;
            _movingA = _movingB = -1;
            CancelDrag();
            RenderTiles();
            _audio.Stop();
            Sound("retry");
            _result.Note = null;
            ShowResult();
        }

        private void ShowResult()
        {
            int stars = _session.Stars;
            _result.SetChallenge(_level);
            _result.Show(_timedOut ? "Hết thời gian!" : "Mảng đã được sắp xếp!",
                _session.Used, stars, false, _model.Mistakes, _result.Note);
            if (!_timedOut) _result.WatchOfficialResult(_services.Account, _officialResultAttempt);
            if (!_timedOut && _level == 0 && UsesNextActions && !_adaptiveWarmup && _services.IsSignedIn)
                _result.RequestLevelRecommendation(_round.ResultLogId);
            RenderRecommendation();
        }

        private BubbleNextAction CurrentResultAction() => _round?.ResultAdvice(JourneyComplete);

        private bool CanPlayReplay(BubbleReplay replay) =>
            replay?.IsPlayable == true && BubbleLessonSetup.CanUseAdaptiveReplay(_services.Account);

        private static string ReplayExplanation(BubbleReplay replay)
        {
            string message = GameLanguage.Text($"Chơi lại với đề Bubble mức {BubbleNextAction.DifficultyName(replay.difficulty)} do AI thử nghiệm chọn.");
            var focus = replay.FocusExplanation(GameLanguage.IsEnglish);
            return focus == null ? message : message + "\n" + focus;
        }

        private void PlayReplay(BubbleReplay replay, int fallbackLevel, bool playStartSound = true)
        {
            if (CanPlayReplay(replay))
            {
                var launch = replay.ToLaunch(_title.text);
                _services.SelectPracticeLesson(launch.PracticeExercise, launch.RecommendationId);
                _practice = launch.PracticeExercise;
                _recommendationId = launch.RecommendationId;
            }
            LoadChallenge(fallbackLevel, playStartSound);
        }

        private void ReplayResult()
        {
            if (!_adaptiveWarmup)
            {
                LoadChallenge(_level, playStartSound: false);
                return;
            }
            var advice = CurrentResultAction();
            if (WaitingForReplay(advice)) return;
            PlayReplay(advice?.replay, advice?.IsDemo == true ? advice.TargetLevel : _level, playStartSound: false);
        }

        private bool WaitingForReplay(BubbleNextAction advice) => _round?.WaitingForReplay(advice, JourneyComplete) == true;

        private async Task RefreshReplayAfterSyncAsync(Task sync)
        {
            try { await sync; }
            catch (Exception error) { Debug.LogWarning("Could not sync Bubble result (" + error.GetType().Name + ")."); }
            if (this && ReferenceEquals(sync, _resultSync)) RenderRecommendation();
        }

        private void RenderRecommendation()
        {
            if (!_result.IsOpen || !UsesNextActions) return;
            var advice = CurrentResultAction();
            if (advice?.replay is { } recommendation && CanPlayReplay(recommendation) &&
                _adaptiveWarmup &&
                _services.Notifications.ObserveAi(_services.Account?.AccountId, recommendation.recommendationId))
                _result.AnnounceAiRecommendation();
            bool waiting = WaitingForReplay(advice);
            _result.SetRetryInteractable(!_adaptiveWarmup || !waiting);
            if (!_timedOut)
            {
                if (_adaptiveWarmup)
                {
                    var replay = advice?.replay;
                    _result.SetRecommendation(CanPlayReplay(replay)
                        ? ReplayExplanation(replay)
                        : waiting ? "Đang đồng bộ kết quả để chọn đề chơi lại…" : null);
                }
                else if (_level is 1 or 2 && !_services.IsSignedIn && _services.Progress.HasClearedAllLessonRounds(_lessonId))
                    _result.SetRecommendation("Bạn đã vượt qua cả ba mức Bubble Sort. Đăng nhập để mở các bài khác.",
                        "Đăng nhập", () => _ = OpenGuestLoginAsync());
                else
                    _result.SetRecommendation(null);
                return;
            }
            if (advice == null)
            {
                _result.SetRecommendation(waiting ? "Đang đồng bộ kết quả để chọn đề chơi lại…" : null);
                return;
            }
            if (!advice.IsActionable)
            {
                _result.SetRecommendation(null);
                return;
            }
            int level = advice.TargetLevel;
            bool hasReplay = CanPlayReplay(advice.replay);
            Action openReplay = hasReplay && !_adaptiveWarmup ? () => PlayReplay(advice.replay, level) : null;
            string message = hasReplay
                ? ReplayExplanation(advice.replay)
                : advice.Advice;
            if (advice.IsDemo)
                _result.SetRecommendation(message, advice.ActionLabel, () => StartDemo(level, advice.replay),
                    "Luyện theo gợi ý", openReplay);
            else if (advice.kind == "play")
                _result.SetRecommendation(message, advice.ActionLabel, () => StartChallenge(level),
                    "Luyện theo gợi ý", openReplay);
            else
                _result.SetRecommendation(hasReplay ? message : null, "Luyện theo gợi ý", openReplay);
        }

        private async Task OpenGuestLoginAsync()
        {
            try { await _services.OpenLoginAsync(); }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this) _result.Note = "Chưa mở được trang đăng nhập. Hãy thử lại.";
            }
        }

        private void ShowSettings()
        {
            _playing = false;
            _hoveredTile = -1;
            CancelDrag();
            RenderTiles();
            if (_demo) RenderDemo();
            _audio.Stop();
            Sound("ui-open");
            _settings.gameObject.SetActive(true);
            UpdateAttemptPause();
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            UpdateAttemptPause();
            Sound("ui-close");
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            UpdateAttemptPause();
            if (!focused) PauseInput();
        }

        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            UpdateAttemptPause();
            if (paused) PauseInput();
        }

        private void PauseInput()
        {
            if (_view == null) return;
            _audio.Stop();
            _hoveredTile = -1;
            CancelDrag();
            RenderTiles();
        }

        private void OnApplicationQuit()
        {
            if (_services != null) EndAttempt("leave");
        }

        private void OnDestroy()
        {
            _loadingScreen?.Hide();
            if (_services == null) return;
            EndAttempt("leave");
            _services.Progress.Changed -= RenderRecommendation;
            if (_services.Account != null) _services.Account.SyncChanged -= RenderAccountResult;
        }

        private void Sound(string cue)
        {
            if (_services.Progress.SoundEnabled && _sounds.TryGetValue(cue, out var clip) && clip) _audio.PlayOneShot(clip);
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(_session?.Remaining ?? _timeLimit);
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _view.UpdateChallengeClock(_clock, seconds, _timeLimit);
        }

        private void PlaceTile(Image image, float x, float y, float scale = 1)
        {
            float height = _tile * 104 / 96;
            float inset = (1 - scale) / 2;
            var rect = image.rectTransform;
            rect.localScale = Vector3.one * scale;
            Box(rect, x + _tile * inset, -y + height * inset, _tile, height);
        }
    }
}

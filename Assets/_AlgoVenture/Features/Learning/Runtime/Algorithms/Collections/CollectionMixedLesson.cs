using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson : MonoBehaviour
    {
        private const float CardGap = 6, ButtonGap = 7, MaxTrayLift = 7;
        private const float TrayChromeHeight = 18;
        private const float CalloutDuration = .72f;
        private static readonly int CardSlots = CollectionMixedExercise.InputSize(2);
        private Image[] _levels;
        private LessonProgressMarks _headerProgress;
        private readonly Button[] _actions = new Button[3];
        private readonly Image[] _cards = new Image[CardSlots];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[CardSlots];
        private readonly Image[] _trayCards = new Image[CardSlots];
        private readonly TextMeshProUGUI[] _trayNumbers = new TextMeshProUGUI[CardSlots];
        private ApplicationServices _services;
        private CollectionLessonRound _round;
        private CollectionMixedExercise _board => _round?.Mixed;
        private GameplayTelemetry _telemetry;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private RectTransform _settings;
        private Canvas _canvas;
        private CanvasGroup _controls;
        private Button _back, _restart, _gear;
        private TextMeshProUGUI _title, _goal, _status, _supply, _callout, _rejectionNumber;
        private Image _trayRail, _rejectionTile, _rejectedCard;
        private string _lesson, _assignment;
        private PreviewLessonConfiguration _preview;
        private Guid _attempt;
        private CollectionOperation _calloutOperation;
        private Vector2 _lastSize, _trayCenter;
        private LessonRoundSession _session => _round?.Session;
        private float _elapsed { get => _session?.Elapsed ?? 0; set => _session.Elapsed = value; }
        private bool _ended => _session?.Ended == true;
        private bool _won => _session?.Won == true;
        private float _scale, _cardTile, _calloutElapsed;
        private int _level, _limit, _seconds, _minimum, _trayColumns;
        private int? _selectedTray;
        private bool _queue, _demo, _focused = true, _background;
        private bool IsMapChallenge => !_demo && _assignment == null && _preview == null;
        private int LaunchLevel => IsMapChallenge ? _services.Progress.NextMixedCollectionLevel(_lesson, _minimum) : _minimum;
        private bool ReadyForNextLevel => _services.Account is not IAttemptResults results ||
            results.SyncStateFor(_attempt) == AttemptSyncState.Confirmed;

        private bool Paused => _telemetry.LimitReached || _settings.gameObject.activeSelf || !_focused || _background
            || _ui.ConfirmationOpen || GetComponent<LessonChallengeLoader>().Loading;

        internal void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _lesson = launch.LessonId;
            _assignment = launch.AssignmentId;
            _preview = launch.Preview?.Configuration(_lesson);
            _queue = _lesson == "queue-mixed";
            _demo = launch.Mode == LearningMode.Demo;
            _minimum = services.Progress.LessonDifficulty(_lesson, 0);
            LessonChallengeLoader.Configure(this, body, back, launch);
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => StartRound(_level));
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, _queue ? "Queue" : "Stack");
            var stage = _ui.Stage;
            _controls = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", launch.Title, 26, true);
            _goal = _ui.Text(stage, "Round goal", "", 16);
            _status = _ui.Text(stage, "Progress and time", "", 15);
            _status.enableAutoSizing = true;
            _status.fontSizeMin = 11;
            _status.fontSizeMax = 15;
            _status.textWrappingMode = TextWrappingModes.NoWrap;
            _supply = _ui.Text(stage, "Incoming cards", "", 15);
            _supply.fontWeight = FontWeight.SemiBold;
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _restart = _ui.HeaderButton("Restart round", "icon-replay", () => StartRound(_level));
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => ShowSettings(true));
            _headerProgress = LessonProgressMarks.Create(stage, services, _lesson);
            _levels = _headerProgress.Marks;
            var operations = _queue
                ? new[] { CollectionOperation.Enqueue, CollectionOperation.Dequeue, CollectionOperation.PeekFront }
                : new[] { CollectionOperation.Push, CollectionOperation.Pop, CollectionOperation.Peek };
            for (int i = 0; i < operations.Length; i++)
            {
                var operation = operations[i];
                string label = Name(operation);
                var button = _actions[i] = _ui.Action(stage, label, label, null, () => Act(operation));
                BindHover(button);
                var caption = Label(button);
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 12;
                caption.fontSizeMax = 19;
                caption.textWrappingMode = TextWrappingModes.Normal;
            }
            BuildDemoControls(stage);
            BuildTray(stage);
            if (_queue) BuildQueue(stage);
            else BuildStack(stage);
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i] = _ui.Art(stage, "Card " + (i + 1), "tile");
                _numbers[i] = _ui.Text(_cards[i].transform, "Value", "", 24, true);
                Stretch(_numbers[i].rectTransform);
            }
            _rejectionTile = _ui.Art(stage, "Rejected card", "tile-retry");
            _rejectionNumber = _ui.Text(_rejectionTile.transform, "Value", "", 24, true);
            Stretch(_rejectionNumber.rectTransform);
            _callout = CollectionLessonView.CreateOperationCallout(_ui);
            BuildChallengeFeedback(stage);
            _settings = _ui.CreateSettings(services, () => ShowSettings(false));
            _result = new LessonResultView(_ui, happy, encouraging, () => StartRound(_level), Next, back,
                "Tăng độ khó", playDifficulty: PlayDifficulty);
            if (services.Account != null) services.Account.SyncChanged += RefreshNextLevel;
            StartRound(_preview?.Level ?? launch.DifficultyLevel ?? LaunchLevel);
        }

        private void Next()
        {
            if (!_won || !_demo) return;
            LearningSceneEntry.StartDemoChallenge(this, _minimum, level =>
            {
                _demo = false;
                StartRound(level);
            });
        }

        private void PlayDifficulty(int level)
        {
            if (ReadyForNextLevel) StartRound(level);
        }

        private void RefreshNextLevel()
        {
            if (_result.IsOpen && _won && IsMapChallenge) _result.SetNextInteractable(ReadyForNextLevel);
        }

        private static string Name(CollectionOperation operation) => CollectionExercise.ActionName(operation).ToUpperInvariant();

        private void StartRound(int level)
        {
            ClearFeedback();
            ResetChallengeFeedback();
            _telemetry.End("abandoned", "restart");
            LessonChallengeLoader.Run(this, _services.Account, _lesson, level, _assignment, !_demo && _preview == null,
                challenge => Begin(level, challenge));
        }

        private void Begin(int requestedLevel, LessonChallenge challenge)
        {
            _round = CollectionLessonRound.ForMixed(_queue, _demo, requestedLevel, _preview, challenge,
                level => _services.Progress.LessonTimeLimit(_lesson, 300, level));
            _level = _board.Level;
            _limit = (int)_session.TimeLimit;
            if (IsMapChallenge && _level > requestedLevel) _minimum = _level;
            _selectedTray = null;
            _demoStep = 0;
            _demoDelay = 0;
            _demoPlaying = false;
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _session.Elapsed = (challenge?.ElapsedSinceIssueMs ?? 0) / 1000f;
            if (_assignment != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
            _telemetry.Begin(_lesson, _level, 1, _assignment, _attempt,
                _round.InputSnapshot(),
                demo: _demo, serverIssued: challenge != null,
                elapsedSinceIssueMs: challenge?.ElapsedSinceIssueMs ?? 0);
            _telemetry.Replay(e => ClassroomReplay.Replay(_round, e));
            _seconds = Mathf.CeilToInt(_session.Remaining);
            _result.Hide();
            _result.Sync = "";
            ConfigureModeControls();
            UpdateControls();
            Render();
            Layout();
        }

        private void Act(CollectionOperation operation)
        {
            if (_board == null || _demo || _ended || Paused || !_session.CanAcceptInput()) return;
            ClearFeedback();
            LandCard();
            int index = _board.CardIndex(operation, _selectedTray);
            bool adding = operation == _board.Add;
            int traySlot = adding ? FindTraySlot(index) : -1;
            float departureLift = traySlot >= 0 ? TrayLift(index) : 0;
            bool accepted = _round.Play(operation, _selectedTray, out var move);
            _telemetry.Action(move);
            if (accepted && adding)
            {
                _trayLift[index] = 0;
                _selectedTray = _board.Tray.Count == 1 ? _board.Tray[0] : null;
            }
            if (accepted && !CollectionExercise.IsPeek(operation))
                _vacatedTraySlot = traySlot;

            _seconds = Mathf.CeilToInt(_session.Remaining);
            Render();
            PulseAction(adding ? 0 : operation == _board.Remove ? 1 : 2);
            if (!accepted) Sound(_wrongSound);
            else if (CollectionExercise.IsPeek(operation)) Sound(_peekSound);
            else StartCardMotion(adding, departureLift);
            StartFeedback(operation, index, accepted);
            if (_session.Ended) Finish();
        }

        private void StartFeedback(CollectionOperation operation, int index, bool accepted)
        {
            string call = CollectionExercise.ActionName(operation) + "()";
            _callout.text = !accepted ? "Chưa đúng." : CollectionExercise.IsPeek(operation)
                ? $"{call} → {_board.Values[index]}" : call;
            _callout.color = accepted ? CollectionLessonView.OperationCalloutColor : new Color32(255, 156, 153, 255);
            _calloutOperation = operation;
            _calloutElapsed = 0;
            if (!accepted)
            {
                bool fromTray = CollectionExercise.IsAddition(operation);
                var card = fromTray ? _trayCards[0] : _cards[0];
                if (card.gameObject.activeSelf)
                {
                    _rejectedCard = card;
                    _rejectionNumber.text = (fromTray ? _trayNumbers[0] : _numbers[0]).text;
                    card.gameObject.SetActive(false);
                    _rejectionTile.gameObject.SetActive(true);
                }
            }
            _callout.gameObject.SetActive(true);
            LayoutFeedback(0);
        }

        private void ClearFeedback()
        {
            if (_rejectedCard) _rejectedCard.gameObject.SetActive(true);
            _rejectedCard = null;
            _rejectionTile.gameObject.SetActive(false);
            _callout.gameObject.SetActive(false);
        }

        private void LayoutFeedback(float progress)
        {
            var tube = _queue ? _queueBounds : _stackBounds;
            float width = _ui.Stage.rect.width;
            CollectionLessonView.PlaceOperationCallout(_callout, tube, width, _queue,
                _calloutOperation == _board.Add, progress, CollectionLessonView.UsesQueueFeedbackRow(width, _demo));
            bool obscuresCard = _movingCard.gameObject.activeSelf &&
                CardBounds(_movingCard.rectTransform).Overlaps(CardBounds(_callout.rectTransform));
            _callout.alpha = obscuresCard ? 0 : CollectionLessonView.OperationCalloutAlpha(progress);

            if (!_rejectedCard) return;
            BoxCard(_rejectionTile, _rejectionNumber, CardBounds(_rejectedCard.rectTransform).center);
        }

        private void Finish()
        {
            bool won = _session.Won;
            if (won)
            {
                _telemetry.Complete(_elapsed, _session.TimeScore);
                try
                {
                    if (LessonCompletion.SaveCollection(_services, _attempt, _lesson, _assignment, _level))
                        _ = _services.Account.SyncAsync();
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"Could not save {_lesson} progress ({error.GetType().Name}).");
                    _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
                }
            }
            else _telemetry.End("timed_out", activeSeconds: _elapsed);
            if (!won && !_callout.gameObject.activeSelf) ShowResult();
        }

        private void ShowResult()
        {
            int stars = _session.Stars;
            _result.SetChallenge(_level);
            _result.Show(_won ? "Hoàn thành!" : "Hết giờ!", _session.Used,
                _won ? stars : 0, false, _board.Mistakes);
            RefreshNextLevel();
            UpdateControls();
        }

        private void Render()
        {
            _goal.text = _demo ? DemoCaption() : GoalText();
            RenderTray();
            RenderStatus();
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].gameObject.SetActive(i < _board.Cards.Count);
                if (i >= _board.Cards.Count) continue;
                int id = _board.Cards[_queue ? i : _board.Cards.Count - i - 1];
                bool inspected = _board.InspectedIndex == id;
                _cards[i].sprite = _ui.Sprite(inspected ? "tile-active" : "tile");
                _numbers[i].text = CardValueLabel(id);
            }
            _headerProgress.Render(_demo, _level);
            LayoutCards();
            if (_demo)
            {
                RenderDemoControls();
                LayoutDemoHand();
            }
        }

        private string GoalText()
        {
            string direction = SortDirection.IsDescending(_board.Order) ? "từ lớn đến nhỏ" : "từ nhỏ đến lớn";
            string goal = _queue ? $"Xếp đủ {_board.Values.Count} thẻ {direction}, đọc từ đầu đến cuối hàng."
                : $"Xếp đủ {_board.Values.Count} thẻ {direction}, đọc từ đỉnh xuống đáy.";
            return _demo ? goal : goal + " Bấm PEEK để xem số.";
        }

        private string CardValueLabel(int id) => _board.IsRevealed(id) ? _board.Values[id].ToString() : "?";

        private void RenderStatus()
        {
            if (_demo) return;
            _ui.UpdateChallengeClock(_status, _seconds, _limit, $"{_board.Steps} thao tác  ·  ", timeScore: _session.TimeScore);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _scale = _canvas.scaleFactor;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _ui.FitWebStage(_lastSize, _scale);
            var size = _ui.Stage.rect.size;
            float top = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
            float width = size.x - 20;
            float left = (size.x - width) / 2;
            float bottom = size.y - 12;
            if (_demo)
            {
                float noticeWidth = Mathf.Min(size.x - 24, 680);
                top = _ui.LayoutLessonCopy(_goal, (size.x - noticeWidth) / 2, top, noticeWidth, size.x <= 440 ? 58 : 44) + 2;
                _demoControls.Layout();
                bottom = _demoControls.Top - 8;
            }
            else
            {
                for (int i = 0; i < _levels.Length; i++)
                    Box(_levels[i].rectTransform, _headerProgress.CenteredX(size.x, i), top + 4, 44, 12);
                top += 24;
                float goalHeight = width < 680 ? 47 : 24;
                if (width >= 720)
                {
                    const float statusWidth = 236;
                    Box(_status.rectTransform, left + width - statusWidth, top, statusWidth, 48);
                    top = _ui.LayoutLessonCopy(_goal, left, top, width - statusWidth - 8, goalHeight) + 4;
                }
                else
                {
                    Box(_status.rectTransform, left, top, width, 24);
                    top = _ui.LayoutLessonCopy(_goal, left, top + 24, width, goalHeight) + 4;
                }
            }

            var area = new Rect(left, top, width, bottom - top);
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            float buttonHeight = _demo ? (touch ? 48 : 40) : size.y < 450 ? 38 : touch ? 52 : 45;
            if (_queue) LayoutQueue(area, buttonHeight);
            else LayoutStack(area, buttonHeight);
            if (_destination) LayoutMovingCard();
            else LayoutCards();
            if (_demo) LayoutDemoHand();
            if (_callout.gameObject.activeSelf) LayoutFeedback(_calloutElapsed / CalloutDuration);
            _result.Layout();
        }

        private void LayoutCards()
        {
            if (_queue) LayoutQueueCards();
            else LayoutStackCards();
            LayoutTrayCards();
        }

        private void BuildTray(Transform stage)
        {
            _trayRail = CollectionLessonView.Block(stage, "Tray rail", CollectionLessonView.Ink);
            for (int i = 0; i < _trayCards.Length; i++)
            {
                _trayCards[i] = _ui.Art(stage, "Incoming card " + (i + 1), "tile");
                int slot = i;
                var button = _trayCards[i].gameObject.AddComponent<Button>();
                button.targetGraphic = _trayCards[i];
                button.transition = Selectable.Transition.None;
                BindHover(button);
                button.onClick.AddListener(() => SelectTray(slot));
                _trayNumbers[i] = _ui.Text(_trayCards[i].transform, "Value", "", 22, true);
                Stretch(_trayNumbers[i].rectTransform);
            }
        }

        private void RenderTray()
        {
            int remaining = _board.Tray.Count;
            _supply.gameObject.SetActive(!_demo && remaining > 1 && !_selectedTray.HasValue);
            _supply.text = "Chạm để chọn";
            for (int i = 0; i < _trayCards.Length; i++)
            {
                _trayCards[i].gameObject.SetActive(i < remaining);
                if (i >= remaining) continue;
                int id = _board.Tray[i];
                _trayCards[i].raycastTarget = !_demo;
                _trayCards[i].sprite = _ui.Sprite(_selectedTray == id ? "tile-active" : "tile");
                _trayNumbers[i].text = CardValueLabel(id);
            }
        }

        private void SelectTray(int slot)
        {
            if (_demo || _ended || Paused || slot >= _board.Tray.Count) return;
            ClearFeedback();
            _selectedTray = _board.Tray[slot];
            _services.Audio.PlayTap();
            RenderTray();
        }

        private float CardHeight => _queue ? _cardTile : _cardTile * CollectionLessonView.StackCardAspect;
        private float TrayRowPitch => _queue ? CardHeight + CardGap : 2 * (CardHeight + CardGap);
        private float TrayLift(int id) => Mathf.Min(_trayColumns < _board.Capacity ? CardGap - 1 : MaxTrayLift,
            _cardTile * .16f) * _trayLift[id];

        private float LayoutTray(float left, float top, float width, int columns)
        {
            _trayCenter = new Vector2(left + width / 2, top + CardHeight / 2);
            _trayColumns = columns;
            float cardsHeight = CardHeight + (_board.Capacity - 1) / columns * TrayRowPitch;
            Box(_trayRail.rectTransform, left, top + cardsHeight + 3, width, 3);
            float labelTop = top + cardsHeight + 7;
            Box(_supply.rectTransform, left, labelTop, width, 15);
            return top + cardsHeight + TrayChromeHeight;
        }

        private Vector2 TrayCardCenter(int slot, int count)
        {
            int row = slot / _trayColumns;
            int length = Mathf.Min(_trayColumns, count - row * _trayColumns);
            float x = (slot % _trayColumns - (length - 1) * .5f) * (_cardTile + CardGap);
            if (!_queue) row += (_board.Capacity - 1) / _trayColumns - (count - 1) / _trayColumns;
            return _trayCenter + new Vector2(x, row * TrayRowPitch);
        }

        private Vector2 MovingTrayCenter(int slot)
        {
            int count = _board.Tray.Count;
            Vector2 end = TrayCardCenter(slot, count);
            if (!_destination || _trayCards[slot] == _destination) return end;
            if (!_addingCard)
            {
                // Chừa sẵn vị trí trước khi thẻ đi xuống khay.
                return CollectionLessonView.Ease(TrayCardCenter(slot, count - 1), end,
                    Mathf.InverseLerp(.05f, .55f, TravelProgress));
            }

            int oldSlot = slot >= _vacatedTraySlot ? slot + 1 : slot;
            Vector2 start = TrayCardCenter(oldSlot, count + 1);
            if (count < _trayColumns)
                return CollectionLessonView.Ease(start, end, Mathf.InverseLerp(.27f, .83f, TravelProgress));

            // Chờ thẻ rời khay qua khỏi hành lang. Thẻ đổi hàng đi qua khe trống ở giữa,
            // còn các thẻ cùng hàng dồn ngang đồng thời để không cắt qua nhau.
            float midY = (start.y + end.y) * .5f;
            float t = TravelProgress;
            if (t < .55f) return CollectionLessonView.Ease(start, new Vector2(start.x, midY), Mathf.InverseLerp(.4f, .55f, t));
            if (t < .85f) return CollectionLessonView.Ease(new Vector2(start.x, midY), new Vector2(end.x, midY),
                Mathf.InverseLerp(.55f, .85f, t));
            return CollectionLessonView.Ease(new Vector2(end.x, midY), end, Mathf.InverseLerp(.85f, 1, t));
        }

        private void LayoutTrayCards()
        {
            if (_cardTile <= 0 || _trayColumns == 0) return;
            for (int i = 0; i < _board.Tray.Count; i++)
            {
                Vector2 center = MovingTrayCenter(i) - new Vector2(0, TrayLift(_board.Tray[i]));
                BoxCard(_trayCards[i], _trayNumbers[i], center);
            }
        }

        private void BoxCard(Image card, TextMeshProUGUI number, Vector2 center)
        {
            Box(card.rectTransform, center.x - _cardTile / 2, center.y - CardHeight / 2, _cardTile, CardHeight);
            number.fontSize = Mathf.Min(54, CardHeight * .57f);
        }

        private void LayoutActions(float left, float top, float width, float buttonHeight)
        {
            int count = _actions.Length;
            float buttonWidth = (width - (count - 1) * ButtonGap) / count;
            // Chừa chỗ cho dấu tiếng Việt khi nút đủ cao cho hai dòng.
            float topMargin = Mathf.Clamp(buttonHeight - 38, 0, 3);
            for (int i = 0; i < count; i++)
            {
                var button = _actions[i];
                Label(button).margin = new Vector4(0, topMargin, 0, 0);
                Box(RectOf(button), left + i * (buttonWidth + ButtonGap), top, buttonWidth, buttonHeight);
            }
        }

        private void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            UpdateControls();
        }

        private void UpdateControls() => _controls.interactable = _controls.blocksRaycasts = !_result.IsOpen && !_settings.gameObject.activeSelf;

        private void Update() => Tick(Time.unscaledDeltaTime);

        private void Tick(float delta)
        {
            if (_board == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _scale != _canvas.scaleFactor) Layout();
            if (_settings.gameObject.activeSelf && Keyboard.current?.escapeKey.wasPressedThisFrame == true) ShowSettings(false);
            LayoutHighlights();
            if (Paused) return;
            if (_demo)
            {
                if (_demoPlaying) delta *= DemoSpeeds[_demoSpeed];
                AnimateChallengeFeedback(delta);
                if (_demoPlaying && (_demoDelay -= delta) <= 0) SeekDemoStep(1, true);
                return;
            }
            AnimateChallengeFeedback(delta);
            if (_callout.gameObject.activeSelf)
            {
                _calloutElapsed += delta;
                if (_calloutElapsed < CalloutDuration) LayoutFeedback(_calloutElapsed / CalloutDuration);
                else
                {
                    ClearFeedback();
                    if (_ended && !_won) ShowResult();
                }
            }
            if (_ended) return;
            bool expired = _session.Advance(delta);
            int remaining = Mathf.CeilToInt(_session.Remaining);
            if (_seconds != remaining) { _seconds = remaining; RenderStatus(); }
            if (expired) Finish();
        }

        private void OnApplicationFocus(bool focused) => _focused = focused;
        private void OnApplicationPause(bool background) => _background = background;

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RefreshNextLevel;
        }
    }
}

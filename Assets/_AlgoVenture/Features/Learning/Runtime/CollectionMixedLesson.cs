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
        private const float CardGap = 7, ButtonGap = 7, TrayChromeHeight = 40;
        private const float CalloutDuration = .72f, CalloutHeadroom = 28;
        private static readonly int CardSlots = CollectionMixedExercise.InputSize(2);
        private readonly Image[] _levels = new Image[3];
        private readonly Button[] _actions = new Button[3];
        private readonly Image[] _cards = new Image[CardSlots];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[CardSlots];
        private readonly Image[] _trayCards = new Image[CardSlots];
        private readonly TextMeshProUGUI[] _trayNumbers = new TextMeshProUGUI[CardSlots];
        private ApplicationServices _services;
        private CollectionMixedExercise _board;
        private GameplayTelemetry _telemetry;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private RectTransform _settings;
        private Canvas _canvas;
        private CanvasGroup _controls;
        private Button _back, _restart, _gear;
        private TextMeshProUGUI _title, _goal, _status, _supply, _feedback, _callout, _rejectionNumber;
        private Sprite _levelOn, _levelOff;
        private Image _trayRail, _rejectionTile, _rejectedCard;
        private string _lesson, _assignment;
        private PreviewLessonConfiguration _preview;
        private Guid _attempt;
        private CollectionOperation _calloutOperation;
        private Vector2 _lastSize, _trayCenter;
        private float _elapsed, _scale, _trayTile, _calloutElapsed;
        private int _level, _limit, _seconds, _minimum, _trayColumns;
        private int? _selectedTray;
        private bool _queue, _demo, _ended, _won, _focused = true, _background;
        private bool IsMapChallenge => !_demo && _assignment == null && _preview == null;
        private bool CanAdvance => IsMapChallenge && _level < _levels.Length - 1;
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
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartRound(_level));
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, _queue ? "Queue" : "Stack");
            var stage = _ui.Stage;
            _controls = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", launch.Title, 26, true);
            _goal = _ui.Text(stage, "Round goal", "", 16);
            _goal.enableAutoSizing = true;
            _goal.fontSizeMin = 13;
            _goal.fontSizeMax = 16;
            _status = _ui.Text(stage, "Progress and time", "", 15);
            _status.enableAutoSizing = true;
            _status.fontSizeMin = 11;
            _status.fontSizeMax = 15;
            _status.textWrappingMode = TextWrappingModes.NoWrap;
            _supply = _ui.Text(stage, "Incoming cards", "", 15);
            _supply.fontWeight = FontWeight.SemiBold;
            _feedback = _ui.Text(stage, "Demo instruction", "", 16, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _restart = _ui.HeaderButton("Restart round", "icon-replay", () => StartRound(_level));
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => ShowSettings(true));
            BuildDifficultyMarks(stage);
            var operations = _queue
                ? new[] { CollectionOperation.Enqueue, CollectionOperation.Dequeue, CollectionOperation.PeekFront }
                : new[] { CollectionOperation.Push, CollectionOperation.Pop, CollectionOperation.Peek };
            for (int i = 0; i < operations.Length; i++)
            {
                var operation = operations[i];
                string label = Name(operation);
                var button = _actions[i] = _ui.Action(stage, label, label, null, () => Act(operation), literal: true);
                BindHover(button);
                var caption = Label(button);
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 10;
                caption.fontSizeMax = 16;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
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
                _demo ? "Tự mình thử" : "Tăng độ khó", fitContent: true);
            if (services.Account != null) services.Account.SyncChanged += RefreshNextLevel;
            StartRound(_preview?.Level ?? LaunchLevel);
        }

        private void Next()
        {
            if (!_won) return;
            if (_demo)
            {
                _demo = false;
                _result.SetNextLabel("Tăng độ khó");
                StartRound(LaunchLevel);
            }
            else if (CanAdvance && ReadyForNextLevel) StartRound(_level + 1);
        }

        private void RefreshNextLevel()
        {
            if (_result.IsOpen && _won && CanAdvance) _result.SetNextInteractable(ReadyForNextLevel);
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
            _level = _demo ? 0 : _preview?.Level ?? (challenge?.Difficulty switch
            {
                "easy" => 0, "medium" => 1, "hard" => 2, _ => requestedLevel
            });
            if (IsMapChallenge && _level > requestedLevel) _minimum = _level;
            _limit = _preview?.TimeLimitSeconds ?? (challenge?.TimeLimitSeconds > 0
                ? challenge.TimeLimitSeconds : _services.Progress.LessonTimeLimit(_lesson, 300, _level));
            int[] values = _demo ? DemoValues : _preview?.Input ?? challenge?.Input
                ?? CollectionLesson.CreateDeck(CollectionMixedExercise.InputSize(_level));
            string order = _demo ? DemoOrder : challenge?.SortOrder;
            if (!_demo && challenge == null)
            {
                order = SortDirection.Resolve(_preview?.SortOrder, UnityEngine.Random.Range(0, 2) == 0);
                if (CollectionMixedExercise.InOrder(_queue, order, values))
                {
                    values = (int[])values.Clone();
                    (values[0], values[1]) = (values[1], values[0]);
                }
            }
            _board = new CollectionMixedExercise(_queue, _level, values, order);
            _selectedTray = null;
            _demoStep = 0;
            _demoPlaying = false;
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _telemetry.Begin(_lesson, _level, 1, _assignment, _attempt,
                new { input = values, difficulty = CollectionMixedExercise.Difficulty(_level), sortOrder = order },
                demo: _demo, serverIssued: challenge != null);
            _elapsed = 0;
            _seconds = _limit;
            _ended = _won = false;
            _result.Hide();
            _result.Sync = "";
            ConfigureModeControls();
            UpdateControls();
            Render();
            Layout();
        }

        private void Act(CollectionOperation operation)
        {
            if (_board == null || _demo || _ended || Paused) return;
            ClearFeedback();
            LandCard();
            int index = _board.CardIndex(operation, _selectedTray);
            bool adding = operation == _board.Add;
            Image source = adding ? FindTrayCard(index) : _cards[0];
            Rect from = source ? CardBounds(source.rectTransform) : default;
            bool accepted = _board.Apply(operation, _selectedTray);
            _telemetry.Action(CollectionExercise.ActionName(operation), index, null, accepted);
            if (accepted && adding)
            {
                _trayLift[index] = 0;
                _selectedTray = _board.Tray.Count == 1 ? _board.Tray[0] : null;
            }

            _seconds = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _limit, _board.Mistakes));
            Render();
            PulseAction(adding ? 0 : operation == _board.Remove ? 1 : 2);
            if (!accepted) Sound(_wrongSound);
            else if (CollectionExercise.IsPeek(operation)) Sound(_peekSound);
            else StartCardMotion(from, index, adding);
            StartFeedback(operation, index, accepted);
            if (LessonTiming.Expired(_elapsed, _limit, _board.Mistakes)) Finish(false);
            else if (_board.Finished) Finish(true);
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
            float x = tube.center.x;
            float y = tube.y;
            if (_queue)
            {
                x = _calloutOperation == _board.Add ? tube.xMax - _queueTile / 2 : tube.xMin + _queueTile / 2;
                y -= QueueLabelHeight;
            }
            const float height = 30;
            float stageWidth = _ui.Stage.rect.width;
            float width = Mathf.Min(180, Mathf.Max(0, stageWidth - 16));
            float left = Mathf.Clamp(x - width / 2, 8, Mathf.Max(8, stageWidth - width - 8));
            Box(_callout.rectTransform, left, y - height / 2 - 24 * progress, width, height);
            _callout.alpha = CollectionLessonView.OperationCalloutAlpha(progress);

            if (!_rejectedCard) return;
            var rect = _rejectedCard.rectTransform;
            float size = rect.rect.width;
            var origin = new Vector2(rect.anchoredPosition.x + size / 2, -rect.anchoredPosition.y + size / 2);
            Vector2 turn = CollectionExercise.IsAddition(_calloutOperation)
                ? _queue ? new Vector2(tube.xMax - size / 4, tube.center.y) : new Vector2(tube.center.x, tube.y + size / 4)
                : origin - Vector2.up * Mathf.Min(20, size * .3f);
            float travel = Mathf.SmoothStep(0, 1, Mathf.Min(progress / .45f, (1 - progress) / .55f));
            Vector2 center = Vector2.Lerp(origin, turn, travel);
            Box(_rejectionTile.rectTransform, center.x - size / 2, center.y - size / 2, size, size);
            _rejectionNumber.fontSize = Mathf.Min(38, size * .5f);
        }

        private void Finish(bool won)
        {
            _ended = true;
            _won = won;
            if (won && !_demo)
            {
                try
                {
                    if (_services.Account?.IsSignedIn == true)
                        _services.Account.QueueCompletion(_attempt, _lesson, _assignment);
                    else if (_level == 2 && _assignment == null)
                        _services.Progress.CompleteLesson(_lesson, recordGuestPractice: true);
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"Could not save {_lesson} progress ({error.GetType().Name}).");
                    _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
                }
            }
            if (won) _telemetry.Complete(_elapsed, _ui.VisibleTimeScore);
            else _telemetry.End("timed_out", activeSeconds: _elapsed);
            if (_demo || (!won && !_callout.gameObject.activeSelf)) ShowResult();
        }

        private void ShowResult()
        {
            int stars = LessonTiming.Stars(_elapsed, _limit, _board.Mistakes);
            _result.Show(_won ? "Hoàn thành!" : "Hết giờ!", LessonTiming.Used(_elapsed, _limit, _board.Mistakes), _won ? stars : 0,
                _won && (_demo || CanAdvance), _won && !_demo ? $"{_board.Score} điểm" : null,
                note: _won && _demo ? DemoComplexity.Text(_lesson) : null,
                statistics: new[] { ("Bước hợp lệ", _board.Steps.ToString()), ("Lần thử sai", _board.Mistakes.ToString()) });
            RefreshNextLevel();
            UpdateControls();
        }

        private void Render()
        {
            _goal.text = GoalText();
            RenderTray();
            RenderStatus();
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].gameObject.SetActive(i < _board.Cards.Count);
                if (i >= _board.Cards.Count) continue;
                int id = _board.Cards[_queue ? i : _board.Cards.Count - i - 1];
                bool inspected = _board.InspectedIndex == id;
                _cards[i].sprite = _ui.Sprite(inspected ? "tile-active" : "tile");
                _numbers[i].text = _board.Values[id].ToString();
            }
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i <= _level ? _levelOn : _levelOff;
            }
            LayoutCards();
        }

        private string GoalText()
        {
            string direction = GameLanguage.Text(SortDirection.IsDescending(_board.Order) ? "từ lớn đến nhỏ" : "từ nhỏ đến lớn");
            return _queue ? $"Xếp đủ {_board.Values.Count} thẻ {direction}, đọc từ đầu đến cuối hàng."
                : $"Xếp đủ {_board.Values.Count} thẻ {direction}, đọc từ đỉnh xuống đáy.";
        }

        private void RenderStatus()
        {
            if (_demo)
            {
                _status.text = $"Bước {_demoStep}/{DemoMoves.Length}";
                return;
            }
            string progress = GameLanguage.Text($"{_board.Steps} thao tác");
            _ui.UpdateChallengeClock(_status, _seconds, _limit, progress + "  ·  ");
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _scale = _canvas.scaleFactor;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _ui.FitWebStage(_lastSize, _scale);
            var size = _ui.Stage.rect.size;
            float top = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
            float width = Mathf.Min(896, size.x - 24);
            float left = (size.x - width) / 2;
            if (!_demo)
            {
                for (int i = 0; i < _levels.Length; i++)
                    Box(_levels[i].rectTransform, size.x / 2 - 74 + i * 52, top + 4, 44, 12);
                top += 24;
            }
            float goalHeight = width < 560 ? 47 : 34;
            Box(_status.rectTransform, left, top, width, 24);
            Box(_goal.rectTransform, left, top + 24, width, goalHeight);
            top += goalHeight + 34 + CalloutHeadroom;

            var area = new Rect(left, top, width, size.y - 16 - top);
            float buttonHeight = size.y < 450 ? 38 : 45;
            if (_queue) LayoutQueue(area, buttonHeight);
            else LayoutStack(area, buttonHeight);
            if (_demo && !_ended) RenderDemoCue();
            LayoutCards();
            if (_callout.gameObject.activeSelf) LayoutFeedback(_calloutElapsed / CalloutDuration);
            LayoutMovingCard();
            _result.Layout();
        }

        private void LayoutCards()
        {
            if (_queue) LayoutQueueCards();
            else LayoutStackCards();
            LayoutTrayCards();
        }

        private void BuildDifficultyMarks(Transform stage)
        {
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            for (int i = 0; i < _levels.Length; i++)
            {
                var mark = _levels[i] = CollectionLessonView.Block(stage, "Chặng " + (i + 1), Color.white);
                mark.sprite = _levelOff;
            }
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
            _supply.text = remaining == 0 ? "Khay trống" : _demo ? "Khay thẻ" : "Khay thẻ · Chạm để chọn";
            for (int i = 0; i < _trayCards.Length; i++)
            {
                _trayCards[i].gameObject.SetActive(i < remaining);
                if (i >= remaining) continue;
                int id = _board.Tray[i];
                _trayCards[i].raycastTarget = !_demo;
                _trayCards[i].sprite = _ui.Sprite(_selectedTray == id ? "tile-active" : "tile");
                _trayNumbers[i].text = _board.Values[id].ToString();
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

        private static float TrayTile(float width, float boardTile, int columns) =>
            Mathf.Min(58, boardTile, (width - (columns - 1) * CardGap) / columns);

        private float TrayCardsHeight(float tile, int columns)
        {
            int rows = Mathf.CeilToInt((float)_board.Capacity / columns);
            return rows * tile + (rows - 1) * CardGap;
        }

        private float LayoutTray(float left, float top, float width, float tile, int columns)
        {
            Box(_supply.rectTransform, left, top, width, 22);
            _trayCenter = new Vector2(left + width / 2, top + 24);
            _trayTile = tile;
            _trayColumns = columns;
            float cardsHeight = TrayCardsHeight(tile, columns);
            Box(_trayRail.rectTransform, left, _trayCenter.y + cardsHeight + 3, width, 3);
            return top + cardsHeight + TrayChromeHeight;
        }

        private void LayoutTrayCards()
        {
            if (_trayTile <= 0 || _trayColumns == 0) return;
            int incoming = _board.Tray.Count;
            float pitch = _trayTile + CardGap;
            for (int rowStart = 0; rowStart < incoming; rowStart += _trayColumns)
            {
                int length = Mathf.Min(_trayColumns, incoming - rowStart);
                float left = _trayCenter.x - (length * pitch - CardGap) / 2;
                float top = _trayCenter.y + rowStart / _trayColumns * pitch;
                for (int column = 0; column < length; column++)
                {
                    int i = rowStart + column;
                    float lift = Mathf.Min(7, _trayTile * .16f) * _trayLift[_board.Tray[i]];
                    Box(_trayCards[i].rectTransform, left + column * pitch, top - lift, _trayTile, _trayTile);
                    _trayNumbers[i].fontSize = Mathf.Min(27, _trayTile * .5f);
                }
            }
        }

        private void LayoutActions(float left, float top, float width, float buttonHeight, bool column = false)
        {
            int count = _actions.Length;
            float buttonWidth = column ? width : (width - (count - 1) * ButtonGap) / count;
            for (int i = 0; i < count; i++)
            {
                var button = _demo ? _demoActions[i] : _actions[i];
                Box(RectOf(button), column ? left : left + i * (buttonWidth + ButtonGap),
                    column ? top + i * (buttonHeight + ButtonGap) : top, buttonWidth, buttonHeight);
            }
        }

        private void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            UpdateControls();
        }

        private void UpdateControls() => _controls.interactable = _controls.blocksRaycasts = !_result.IsOpen && !_settings.gameObject.activeSelf;

        private void Update()
        {
            if (_board == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _scale != _canvas.scaleFactor) Layout();
            if (_settings.gameObject.activeSelf && Keyboard.current?.escapeKey.wasPressedThisFrame == true) ShowSettings(false);
            LayoutHighlights();
            if (Paused) return;
            float delta = Time.unscaledDeltaTime;
            if (!_demo) AnimateChallengeFeedback(delta);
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
            if (_demo)
            {
                if (_demoPlaying && (_demoDelay -= delta) <= 0) StepDemo(1);
                return;
            }
            _elapsed = Mathf.Min(_limit, _elapsed + delta);
            int remaining = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _limit, _board.Mistakes));
            if (_seconds != remaining) { _seconds = remaining; RenderStatus(); }
            if (LessonTiming.Expired(_elapsed, _limit, _board.Mistakes)) Finish(false);
        }

        private void OnApplicationFocus(bool focused) => _focused = focused;
        private void OnApplicationPause(bool background) => _background = background;

        private void OnDestroy()
        {
            if (_services?.Account != null) _services.Account.SyncChanged -= RefreshNextLevel;
        }
    }
}

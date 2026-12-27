using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class LessonResultView
    {
        private static readonly Sprite OneStarFox = Resources.Load<Sprite>("LessonResults/fox-one-star");
        private static readonly Sprite TwoStarFox = Resources.Load<Sprite>("LessonResults/fox-two-stars");
        private static readonly Sprite ThreeStarFox = Resources.Load<Sprite>("LessonResults/fox-three-stars");

        private readonly BubbleLessonView _ui;
        private readonly RectTransform _canvasRect, _overlay, _backdrop, _panel;
        private CanvasGroup _reveal;
        private readonly TextMeshProUGUI _title, _time, _timeScore, _mistakes, _note, _sync;
        private readonly Image _fox;
        private readonly LessonStars _stars;
        private readonly Button _retry, _next, _algorithm, _map;
        private readonly Action<int> _playDifficulty;
        private readonly string _nextLabel;
        private int _playedLevel;
        private bool _challenge, _nextStage;
        private TextMeshProUGUI _nextActionMessage;
        private Button _nextActionPrimary, _nextActionSecondary;
        private Button _topicDemo;
        private readonly LearningSceneEntry _entry;
        private readonly Sprite _happy, _encouraging;
        private bool _completed;
        private GameplayTelemetry _telemetry;
        private IAttemptResults _officialResults;
        private Guid _officialAttempt;
        private AttemptSyncState? _officialState;
        private LevelRecommendation _levelAdvice;
        private Guid _requestedAdvice;
        private Guid _resultLogId;
        private bool _loadingLevelAdvice;

        internal bool IsOpen => _overlay && _overlay.gameObject.activeSelf;
        private bool CanContinue => IsOpen && _completed && (_officialState is null or AttemptSyncState.Confirmed);
        internal LessonLaunch NextAlgorithm => CanContinue && _challenge && _entry
            ? _entry.FindNextAlgorithm(_playedLevel) : null;
        private bool MediumMapWin => CanContinue && _challenge && _playedLevel == 1 && _entry && _entry.IsSelectableMapChallenge;

        internal (string TopicTitle, LessonLaunch Demo, bool NewTopic, bool NewlyUnlocked)? MapDemo
        {
            get
            {
                if (!IsOpen || !_completed || !_challenge || _officialState == AttemptSyncState.Rejected || !_entry) return null;
                if (_playedLevel == 0)
                {
                    var unlocked = _entry.FindNewTopicDemo(_resultLogId == Guid.Empty ? _requestedAdvice : _resultLogId, _officialAttempt);
                    if (unlocked.HasValue) return (unlocked.Value.TopicTitle, unlocked.Value.Demo, unlocked.Value.NewTopic, true);
                }
                var demo = CanContinue ? _entry.FindNextJourneyDemo(_playedLevel) : null;
                return demo == null ? null : (null, demo, false, false);
            }
        }

        private (int? Difficulty, bool AdvanceStage) NextWithinLesson
        {
            get
            {
                if (!CanContinue || NextAlgorithm != null) return default;
                if (!_challenge) return (null, _nextStage);
                int? difficulty = _entry ? _entry.SuggestedDifficulty(_playedLevel, _nextStage) : null;
                return (difficulty, _nextStage && _playDifficulty == null && difficulty.HasValue);
            }
        }
        internal string Note
        {
            get => _note.text;
            set
            {
                _note.text = value ?? "";
                if (IsOpen) Layout();
            }
        }

        internal string Sync
        {
            set
            {
                if (_officialResults != null) { RefreshOfficialResult(); return; }
                _sync.text = value ?? "";
                if (IsOpen) Layout();
            }
        }

        internal LessonResultView(BubbleLessonView ui, Sprite happy, Sprite encouraging,
            Action retry, Action next, Action back, string nextLabel = "Tăng độ khó",
            Action<int> playDifficulty = null)
        {
            _ui = ui;
            _entry = ui.Stage.GetComponentInParent<LearningSceneEntry>();
            _happy = happy;
            _encouraging = encouraging;
            _playDifficulty = playDifficulty;
            _nextLabel = nextLabel;
            _canvasRect = (RectTransform)ui.Stage.GetComponentInParent<Canvas>().rootCanvas.transform;
            _overlay = Rect(ui.Stage.parent, "Kết quả");
            Stretch(_overlay);
            _backdrop = Rect(_overlay, "Nền kết quả");
            Stretch(_backdrop);
            _backdrop.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(65, 60, 100, 220);
            _panel = ui.Art(_overlay, "Khung kết quả", "panel", true).rectTransform;
            _title = Text("Tiêu đề kết quả", 28, bold: true);
            _title.alignment = TextAlignmentOptions.Center;
            _stars = new LessonStars(_panel, "Result stars", 9);
            _time = Text("Thời gian", 20);
            _timeScore = Text("Điểm thời gian", 20, bold: true);
            _mistakes = Text("Số lỗi", 20);
            _note = Text("Thông báo", 15);
            _note.textWrappingMode = TextWrappingModes.Normal;
            _sync = Text("Đồng bộ", 13);
            _sync.alignment = TextAlignmentOptions.Center;
            _fox = Rect(_panel, "Cáo").gameObject.AddComponent<Image>();
            _fox.raycastTarget = false;
            _fox.preserveAspect = true;
            _retry = ui.Action(_panel, "Chơi lại", "Chơi lại", "icon-replay", () => ui.ConfirmAction(true, retry));
            _next = ui.Action(_panel, nextLabel, nextLabel, "icon-next", () =>
            {
                if (!_next.interactable) return;
                var continuation = NextWithinLesson;
                if (continuation.AdvanceStage) next?.Invoke();
                else if (continuation.Difficulty is int level) _playDifficulty?.Invoke(level);
            });
            if (_entry)
                _algorithm = ui.Action(_panel, "Thuật toán tiếp theo", "Thuật toán tiếp theo", "icon-next",
                    () => _entry.OpenNextAlgorithm(this));
            _map = ui.Action(_panel, "Về bản đồ", "Về bản đồ", "icon-back", () => ui.ConfirmAction(false, back));
            Hide();
        }

        private TextMeshProUGUI Text(string name, float size, bool bold = false)
        {
            var label = _ui.Text(_panel, name, "", size, bold);
            label.color = Color.black;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            return label;
        }

        internal void Show(string title, float elapsed, int stars, bool next, int mistakes, string note = null)
        {
            Render(title, elapsed, stars, next, stars > 0, mistakes, note, stars > 0 ? _ui.VisibleTimeScore : 0);
            WatchTelemetryResult();
        }

        internal void ShowLinkedWin(string title, LessonRoundSession round, int stage, int mistakes, LinkedStageSave? saved)
        {
            string note = saved switch
            {
                LinkedStageSave.Failed => "Đã thắng màn. Chưa lưu được tiến độ.",
                LinkedStageSave.NeedsSignIn => "Đăng nhập lại để gửi kết quả bài được giao.",
                _ => null
            };
            SetChallenge(stage - 1);
            Show(title, round.Used, round.Stars, LinkedLessonProgress.HasNext(stage), mistakes, note);
        }

        internal void ShowLoadError(string title, string note) =>
            Render(title, 0, 0, false, false, null, note, null);

        internal void ShowOfficial(string title, float elapsed, OfficialAttemptScore score, AttemptSyncState state, string note, int mistakes)
        {
            _note.richText = false;
            _officialState = state;
            int? points = score?.TimeScore ?? _ui.VisibleTimeScore;
            Render(title, elapsed, score?.Stars ?? (points is int value ? LessonTiming.StarsForScore(value) : 0),
                false, state != AttemptSyncState.Rejected, mistakes, note, points);
        }

        private void Render(string title, float elapsed, int stars, bool next, bool completed, int? mistakes,
            string note, int? points)
        {
            _title.text = title;
            _time.enabled = _timeScore.enabled = _mistakes.enabled = mistakes.HasValue;
            int seconds = Mathf.FloorToInt(elapsed);
            _time.text = $"Thời gian: {seconds / 60:00}:{seconds % 60:00}";
            _timeScore.text = points.HasValue ? $"Điểm: {points.Value}" : "Điểm: —";
            _mistakes.text = $"Số lỗi: {mistakes}";
            _note.text = note ?? "";
            DrawFox(stars, completed);
            _stars.Set(stars);

            _nextStage = next;
            _next.interactable = true;
            _completed = completed;
            _resultLogId = _ui.Stage.GetComponentInParent<GameplayTelemetry>()?.CompletedLogId ?? Guid.Empty;
            _overlay.gameObject.SetActive(true);
            if (_entry) _entry.TrackResult(this);
            Layout();
            if (_challenge && _completed && _playedLevel == 0)
                RequestLevelRecommendation(_resultLogId);
        }

        internal void RequestLevelRecommendation(Guid attempt)
        {
            if (!_entry || !_challenge || !_completed || _playedLevel != 0 || _officialState == AttemptSyncState.Rejected ||
                attempt == Guid.Empty || attempt == _requestedAdvice) return;
            _requestedAdvice = attempt;
            if (_resultLogId != attempt) Layout();
            _entry.LoadLevelRecommendation(this, attempt);
        }

        internal void ApplyLevelRecommendation(Guid attempt, LevelRecommendation advice)
        {
            if (!IsOpen || attempt != _requestedAdvice || !_completed || _playedLevel != 0 || advice?.IsPlayable != true) return;
            bool receivedAi = advice.Source == "ai" && _levelAdvice?.Id != advice.Id;
            _levelAdvice = advice;
            SetRecommendation(null);
            if (receivedAi) AnnounceAiRecommendation();
        }

        internal void AnnounceAiRecommendation()
        {
            if (IsOpen) _ui.AnnounceAiRecommendation(_overlay);
        }

        internal void ClearLevelAdvice()
        {
            if (!IsOpen || (_levelAdvice == null && !_loadingLevelAdvice)) return;
            _levelAdvice = null;
            _loadingLevelAdvice = false;
            SetRecommendation(null);
        }

        internal void SetLevelAdviceLoading(Guid attempt, bool loading)
        {
            if (!IsOpen || _requestedAdvice != attempt) return;
            _loadingLevelAdvice = loading;
            SetRecommendation(null);
        }

        private void DrawFox(int stars, bool completed)
        {
            Sprite expression = stars switch
            {
                >= 3 => ThreeStarFox,
                2 => TwoStarFox,
                1 => OneStarFox,
                _ => completed ? _happy : _encouraging
            };
            _fox.sprite = expression ? expression : _happy;
            _fox.enabled = _fox.sprite;
        }

        private void WatchTelemetryResult()
        {
            var telemetry = _ui.Stage.GetComponentInParent<GameplayTelemetry>();
            if (!telemetry || telemetry.CompletedAttempt == Guid.Empty) return;
            _telemetry = telemetry;
            WatchOfficialResult(telemetry.Account, telemetry.CompletedAttempt);
            telemetry.WatchResult(RefreshOfficialResult);
        }

        internal void WatchOfficialResult(IAccountGame account, Guid id)
        {
            if (id == Guid.Empty || account is not IAttemptResults results) return;
            _officialResults = results;
            _officialAttempt = id;
            RefreshOfficialResult();
        }

        internal void RefreshOfficialResult()
        {
            if (_officialResults == null || !IsOpen) return;
            var result = _officialResults.ResultFor(_officialAttempt);
            var score = result?.AttemptScore;
            if (score != null)
            {
                if (score.TimeScore is int points) _timeScore.text = $"Điểm: {points}";
                DrawFox(score.Stars, completed: true);
                _stars.Set(score.Stars);
            }
            _officialState = _officialResults.SyncStateFor(_officialAttempt);
            if (_officialState == AttemptSyncState.Rejected && _requestedAdvice != Guid.Empty)
            {
                _requestedAdvice = Guid.Empty;
                _levelAdvice = null;
                _loadingLevelAdvice = false;
                SetRecommendation(null);
            }
            _sync.text = _officialState switch
            {
                AttemptSyncState.Confirmed => score != null ? "" : "Đã lưu tiến độ. Chưa có kết quả chính thức.",
                AttemptSyncState.Syncing => "Đang đồng bộ kết quả…",
                AttemptSyncState.Rejected => "Máy chủ từ chối xác nhận lượt này.",
                AttemptSyncState.RetryRequired => "Sẽ gửi lại khi có kết nối.",
                _ => "Đang chờ đồng bộ kết quả…"
            };
            Layout();
        }

        internal void Reveal(float progress)
        {
            if (!_reveal) _reveal = _overlay.gameObject.AddComponent<CanvasGroup>();
            _reveal.alpha = Mathf.SmoothStep(0, 1, progress);
            _reveal.interactable = progress >= 1;
        }

        internal void Hide()
        {
            if (IsOpen && _entry) _entry.FinishTopicUnlockResult(this);
            if (_levelAdvice != null || _loadingLevelAdvice)
            {
                _levelAdvice = null;
                _loadingLevelAdvice = false;
                SetRecommendation(null);
            }
            _requestedAdvice = Guid.Empty;
            _resultLogId = Guid.Empty;
            if (_telemetry) _telemetry.WatchResult(null);
            _telemetry = null;
            _officialResults = null;
            _officialState = null;
            _challenge = false;
            _sync.text = "";
            _note.text = "";
            _overlay.gameObject.SetActive(false);
            if (_reveal) Reveal(1);
        }
        internal void SetNextInteractable(bool enabled) => _next.interactable = enabled;
        internal void SetChallenge(int level = 0)
        {
            _challenge = true;
            _playedLevel = level;
        }
        internal void SetRetryInteractable(bool enabled) => _retry.interactable = enabled;

        private static string DifficultyLabel(int level) => $"Chơi mức {BubbleNextAction.DifficultyName(BubbleNextAction.DifficultyKey(level))}";

        internal void SetRecommendation(string message, string primary = null, Action open = null,
            string secondary = null, Action alternate = null)
        {
            if (_levelAdvice != null)
            {
                bool hard = _levelAdvice.RecommendedDifficulty == "hard";
                message = null;
                primary = hard ? "Thử mức Khó" : "Chơi tiếp mức Thường";
                open = () => _entry.OpenLevelRecommendation(this, _levelAdvice);
                secondary = null;
                alternate = null;
            }
            else if (_loadingLevelAdvice)
            {
                message = AlgoVenture.UI.GameLanguage.IsEnglish ? "Checking the next difficulty…" : "Đang lấy gợi ý cho mức tiếp theo…";
                open = alternate = null;
            }
            if (_nextActionMessage == null && string.IsNullOrEmpty(message) && open == null && alternate == null) return;
            if (!_nextActionMessage)
            {
                _nextActionMessage = Text("Tiếp theo bạn nên làm gì?", 15);
                _nextActionMessage.textWrappingMode = TextWrappingModes.Normal;
            }
            _nextActionPrimary ??= _ui.Action(_panel, "Gợi ý", "", "icon-next", null);
            _nextActionSecondary ??= _ui.Action(_panel, "Thử mức này", "", "icon-replay", null);
            _nextActionMessage.text = message ?? "";
            Bind(_nextActionPrimary, primary, open);
            Bind(_nextActionSecondary, secondary, alternate);
            Layout();

            static void Bind(Button button, string title, Action callback)
            {
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(callback != null);
                if (callback == null) return;
                Label(button).text = title;
                button.onClick.AddListener(() => callback());
            }
        }

        internal void Layout()
        {
            if (!IsOpen) return;
            StretchBackdrop(_backdrop, _canvasRect);
            Vector2 available = _overlay.rect.size;
            if (available.x <= 0 || available.y <= 24) return;
            bool portrait = available.x / available.y < .95f;
            float layoutWidth = portrait ? 390 : Mathf.Clamp(available.x, 740, 1440);
            float scale = Mathf.Min(available.x / layoutWidth, available.y / (portrait ? 565 : 440));
            float layoutHeight = available.y / scale;
            float width = Mathf.Min(620, layoutWidth - 28);
            bool compact = width < 400;
            float edge = compact ? 18 : 27;
            float bodyTop = compact ? 78 : 84;
            float detailX = compact ? 99 : 142;
            float detailWidth = width - detailX - edge;
            _title.fontSize = compact ? 22 : 28;
            Box(_title.rectTransform, 16, 18, width - 32, 48);
            bool showStars = _completed && _officialState != AttemptSyncState.Rejected && _stars.Earned > 0;
            _stars.Rect.gameObject.SetActive(showStars);
            if (showStars)
            {
                float starWidth = compact ? 144 : 174;
                float starHeight = compact ? 40 : 48;
                Box(_stars.Rect, (width - starWidth) / 2, bodyTop - 12, starWidth, starHeight);
                bodyTop += starHeight + 3;
            }
            Box(_fox.rectTransform, edge, bodyTop, compact ? 66 : 86, compact ? 90 : 102);
            float y = bodyTop;
            if (_time.enabled)
            {
                y += LayoutMessage(_timeScore, detailX, y, detailWidth, 32);
                y += LayoutMessage(_time, detailX, y, detailWidth, 32);
                y += LayoutMessage(_mistakes, detailX, y, detailWidth, 32);
            }
            if (_fox.enabled) y = Mathf.Max(y, bodyTop + _fox.rectTransform.rect.height);
            if (!string.IsNullOrEmpty(_note.text))
            {
                y += 8;
                y += LayoutMessage(_note, edge, y, width - 2 * edge);
            }
            if (!string.IsNullOrEmpty(_sync.text))
            {
                y += 8;
                y += LayoutMessage(_sync, edge, y, width - 2 * edge);
            }
            float buttonsTop = y + 18;

            bool won = _completed && _officialState != AttemptSyncState.Rejected;
            bool challengeWin = won && _challenge;
            var topic = MapDemo;
            if (topic.HasValue)
            {
                _topicDemo ??= _ui.Action(_panel, "Xem demo chủ đề mới", "", "icon-play",
                    () => _entry.OpenResultDemo(this));
                var demo = topic.Value.Demo;
                Label(_topicDemo).text = demo.DifficultyLevel.GetValueOrDefault() > 0
                    ? $"Xem demo {demo.Title} ({LearningSceneEntry.ProgressionLevelLabel(demo)})"
                    : $"Xem demo {demo.Title}";
                LayoutButton(_topicDemo, edge, buttonsTop, width - 2 * edge, 51, allowWrapping: true);
                buttonsTop += 63;
            }
            if (_topicDemo) _topicDemo.gameObject.SetActive(topic.HasValue);
            bool showAlgorithm = !topic.HasValue && _levelAdvice == null && _algorithm && NextAlgorithm != null;
            var (difficulty, advanceStage) = showAlgorithm || _levelAdvice != null ? default : NextWithinLesson;
            bool showNext = difficulty.HasValue || advanceStage;
            bool showRecommendation = _nextActionPrimary && _nextActionPrimary.gameObject.activeSelf;
            bool showSecondary = _nextActionSecondary && _nextActionSecondary.gameObject.activeSelf;
            bool recommendationInRow = challengeWin && showRecommendation && !showAlgorithm && !showNext && !showSecondary;
            float actionWidth = width - 2 * edge;
            if (_nextActionMessage)
            {
                bool visible = !string.IsNullOrEmpty(_nextActionMessage.text);
                _nextActionMessage.gameObject.SetActive(visible);
                if (visible) buttonsTop += LayoutMessage(_nextActionMessage, edge, buttonsTop, actionWidth) + 8;
            }
            if ((showRecommendation || showSecondary) && !recommendationInRow)
            {
                float actionHalf = (actionWidth - 12) / 2;
                if (showRecommendation)
                    LayoutButton(_nextActionPrimary, edge, buttonsTop, showSecondary ? actionHalf : actionWidth, 47);
                if (showSecondary)
                    LayoutButton(_nextActionSecondary, showRecommendation ? edge + actionHalf + 12 : edge, buttonsTop,
                        showRecommendation ? actionHalf : actionWidth, 47);
                buttonsTop += 57;
            }
            bool showRetry = _ui.AllowsRestart;
            bool offerAnotherRound = MediumMapWin && showRetry;
            bool showActionRow = showRetry || showAlgorithm || showNext || recommendationInRow;
            float backTop = buttonsTop + (showActionRow ? 63 : 0);
            float heightWithActions = backTop + 91;
            Center(_panel, 0, 0, width, heightWithActions);
            _panel.localScale = Vector3.one * (scale * Mathf.Min(1, (layoutHeight - 24) / heightWithActions));
            float buttonWidth = width - 2 * edge;
            float half = (buttonWidth - 12) / 2;
            float right = edge + half + 12;
            if (_algorithm) _algorithm.gameObject.SetActive(showAlgorithm);
            _next.gameObject.SetActive(showNext);
            _retry.gameObject.SetActive(showRetry);
            if (showRetry)
            {
                Label(_retry).text = offerAnotherRound ? "Chơi thêm một vòng" : won ? "Chơi lại" : "Thử lại";
                LayoutButton(_retry, edge, buttonsTop, showAlgorithm || showNext || recommendationInRow ? half : buttonWidth, 51,
                    allowWrapping: offerAnotherRound);
            }
            float nextX = showRetry ? right : edge;
            float nextWidth = showRetry ? half : buttonWidth;
            if (showAlgorithm)
                LayoutButton(_algorithm, nextX, buttonsTop, nextWidth, 51, allowWrapping: true);
            if (showNext)
            {
                Label(_next).text = difficulty is int level ? DifficultyLabel(level) : _nextLabel;
                LayoutButton(_next, nextX, buttonsTop, nextWidth, 51);
            }
            if (recommendationInRow)
                LayoutButton(_nextActionPrimary, nextX, buttonsTop, nextWidth, 51);
            Label(_map).text = !showRetry ? "Về lớp học" : challengeWin || showRecommendation ? "Để sau" : "Về bản đồ";
            LayoutButton(_map, edge, backTop, buttonWidth, 56, leftAligned: true);
        }

        private static float LayoutMessage(TextMeshProUGUI label, float x, float y, float width, float minimumHeight = 24)
        {
            float height = Mathf.Max(minimumHeight, label.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(label.text), width, float.PositiveInfinity).y + 4);
            Box(label.rectTransform, x, y, width, height);
            return height;
        }

        private static void LayoutButton(Button button, float x, float y, float width, float height, bool leftAligned = false,
            bool allowWrapping = false)
        {
            const float iconSize = 20, gap = 8, fontSize = 16;
            float padding = width < 180 ? 6 : 14;
            Box(RectOf(button), x, y, width, height);
            var label = Label(button);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.fontSize = fontSize;
            float available = width - padding * 2 - iconSize - gap;
            float preferred = label.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(label.text)).x;
            if (!allowWrapping && preferred + 2 > available)
                label.fontSize = Mathf.Max(12, fontSize * (available - 2) / preferred);
            if (allowWrapping) label.textWrappingMode = TextWrappingModes.Normal;
            float textWidth = Mathf.Min(label.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(label.text)).x + 2, available);
            float left = leftAligned ? padding + 6 : (width - iconSize - gap - textWidth) / 2;
            Box((RectTransform)button.transform.Find("Icon"), left, (height - iconSize) / 2 - 2, iconSize, iconSize);
            Box(label.rectTransform, left + iconSize + gap, 0, textWidth, height - 4);
        }
    }
}


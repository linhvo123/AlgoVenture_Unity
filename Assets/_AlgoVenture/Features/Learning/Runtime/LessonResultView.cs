using System;
using System.Collections.Generic;
using AlgoVenture.Core;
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
        private readonly RectTransform _overlay, _panel;
        private readonly TextMeshProUGUI _title, _time, _timeScore, _metric, _note, _sync;
        private readonly Image _fox;
        private readonly Image[] _stars = new Image[3];
        private readonly Button _retry, _next, _algorithm, _map;
        private readonly Action<int> _playDifficulty;
        private readonly string _nextLabel;
        private int _playedLevel;
        private bool _challenge, _nextStage;
        private TextMeshProUGUI _nextActionMessage;
        private Button _nextActionPrimary, _nextActionSecondary;
        private readonly LearningSceneEntry _entry;
        private readonly Sprite _happy, _encouraging;
        private readonly bool _fitContent;
        private readonly List<(TextMeshProUGUI Label, TextMeshProUGUI Value)> _rows = new();
        private int _rowCount;
        private bool _completed;
        private GameplayTelemetry _telemetry;
        private IAttemptResults _officialResults;
        private Guid _officialAttempt;
        private AttemptSyncState? _officialState;

        internal bool IsOpen => _overlay.gameObject.activeSelf;
        private bool CanContinue => IsOpen && _completed && (_officialState is null or AttemptSyncState.Confirmed);
        internal LessonLaunch NextAlgorithm => CanContinue && _challenge && _entry
            ? _entry.FindNextAlgorithm(_playedLevel) : null;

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
            Action retry, Action next, Action back, string nextLabel = "Tăng độ khó", bool fitContent = false,
            Action<int> playDifficulty = null)
        {
            _ui = ui;
            _entry = ui.Stage.GetComponentInParent<LearningSceneEntry>();
            _happy = happy;
            _encouraging = encouraging;
            _fitContent = fitContent;
            _playDifficulty = playDifficulty;
            _nextLabel = nextLabel;
            _overlay = Rect(ui.Stage.parent, "Kết quả");
            Stretch(_overlay);
            _overlay.gameObject.AddComponent<Image>().color = new Color32(32, 35, 38, 145);
            _panel = ui.Art(_overlay, "Khung kết quả", "panel", true).rectTransform;
            _title = Text("Tiêu đề kết quả", 28, bold: true);
            _title.alignment = TextAlignmentOptions.Center;
            _time = Text("Thời gian", 16);
            _timeScore = Text("Điểm thời gian", 20, bold: true);
            _metric = Text("Điểm hoặc độ chính xác", 21, bold: true);
            _note = Text("Thông báo", 15);
            if (fitContent) _note.textWrappingMode = TextWrappingModes.Normal;
            _sync = Text("Đồng bộ", 13);
            _sync.alignment = TextAlignmentOptions.Center;
            _fox = Rect(_panel, "Cáo").gameObject.AddComponent<Image>();
            _fox.raycastTarget = false;
            _fox.preserveAspect = true;
            for (int i = 0; i < _stars.Length; i++)
                _stars[i] = ui.Art(_panel, $"Sao {i + 1}", "icon-star");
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

        internal void Show(string title, float elapsed, int stars, bool next, string metric = null, string note = null,
            params (string Label, string Value)[] statistics)
        {
            Render(title, elapsed, stars, next, stars > 0, metric, note, statistics);
            WatchTelemetryResult();
        }

        internal static (string Label, string Value) MistakeStat(int mistakes) => ("Số lỗi", mistakes.ToString());

        internal void ShowOfficial(string title, float elapsed, OfficialAttemptScore score, AttemptSyncState state, string note, int mistakes)
        {
            _note.richText = false;
            _officialState = state;
            int? points = score?.TimeScore ?? _ui.VisibleTimeScore;
            Render(title, elapsed, points is int value ? LessonTiming.StarsForScore(value) : 0,
                false, state != AttemptSyncState.Rejected, null, note, score == null ? new[] { MistakeStat(mistakes) } :
                    new[] { ("Bước hợp lệ", score.ValidMoves.ToString()), MistakeStat(mistakes) }, points);
        }

        private void Render(string title, float elapsed, int stars, bool next, bool completed, string metric,
            string note, (string Label, string Value)[] statistics, int? officialTimeScore = null)
        {
            _title.text = title;
            int seconds = Mathf.FloorToInt(elapsed);
            _time.text = $"Thời gian: {seconds / 60:00}:{seconds % 60:00}";
            int? points = officialTimeScore ?? _ui.VisibleTimeScore;
            _timeScore.text = points is int shownPoints && (completed || officialTimeScore.HasValue || shownPoints == 0)
                ? $"Điểm thời gian: {shownPoints}" : "";
            if (completed && points is int timeScore) stars = LessonTiming.StarsForScore(timeScore);
            _metric.text = metric?.EndsWith(" điểm", StringComparison.Ordinal) == true ? "" : metric ?? "";
            _note.text = note ?? "";
            DrawStars(stars, completed);

            _rowCount = statistics.Length;
            while (_rows.Count < _rowCount)
            {
                var value = Text("Giá trị", 15, bold: true);
                value.alignment = TextAlignmentOptions.MidlineRight;
                _rows.Add((Text("Thống kê", 15), value));
            }
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                bool visible = i < _rowCount;
                row.Label.gameObject.SetActive(visible);
                row.Value.gameObject.SetActive(visible);
                if (!visible) continue;
                row.Label.text = statistics[i].Label;
                row.Value.text = statistics[i].Value;
            }

            _nextStage = next;
            _next.interactable = true;
            _completed = completed;
            _overlay.gameObject.SetActive(true);
            if (_entry) _entry.TrackResult(this);
            Layout();
        }

        private void DrawStars(int stars, bool completed)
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
            for (int i = 0; i < _stars.Length; i++)
                _stars[i].sprite = _ui.Sprite(i < stars ? "icon-star" : "icon-star-empty");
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
            if (score?.TimeScore is int points)
            {
                _timeScore.text = $"Điểm thời gian: {points}";
                DrawStars(score.Stars, completed: true);
            }
            _officialState = _officialResults.SyncStateFor(_officialAttempt);
            _sync.text = _officialState switch
            {
                AttemptSyncState.Confirmed => score != null ? "Máy chủ đã xác nhận." : "Đã lưu tiến độ. Chưa có kết quả chính thức.",
                AttemptSyncState.Syncing => "Đang đồng bộ kết quả…",
                AttemptSyncState.Rejected => "Máy chủ từ chối xác nhận lượt này.",
                AttemptSyncState.RetryRequired => "Sẽ gửi lại khi có kết nối.",
                _ => "Đang chờ đồng bộ kết quả…"
            };
            Layout();
        }

        internal void Hide()
        {
            if (_telemetry) _telemetry.WatchResult(null);
            _telemetry = null;
            _officialResults = null;
            _officialState = null;
            _challenge = false;
            _overlay.gameObject.SetActive(false);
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
            if (_nextActionMessage == null && string.IsNullOrEmpty(message)) return;
            _nextActionMessage ??= Text("Tiếp theo bạn nên làm gì?", 15);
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
            Vector2 available = _overlay.rect.size;
            if (available.x <= 0 || available.y <= 24) return;
            bool portrait = available.x / available.y < .95f;
            float layoutWidth = portrait ? 390 : Mathf.Clamp(available.x, 740, 1440);
            float scale = Mathf.Min(available.x / layoutWidth, available.y / (portrait ? 565 : 440));
            float layoutHeight = available.y / scale;
            float width = Mathf.Min(620, layoutWidth - 28);
            bool compact = width < 400;
            float edge = compact ? 18 : 27;
            float bodyTop = compact ? 142 : 151;
            float detailX = compact ? 99 : 142;
            float detailWidth = width - detailX - edge;
            _title.fontSize = compact ? 22 : 28;
            Box(_title.rectTransform, 16, 18, width - 32, 48);
            float star = compact ? 46 : 57;
            for (int i = 0; i < _stars.Length; i++)
                Box(_stars[i].rectTransform, width / 2 - star * 1.5f - 12 + (star + 12) * i, 78, star, star);
            Box(_fox.rectTransform, edge, bodyTop + 26, compact ? 66 : 86, compact ? 90 : 116);
            Box(_time.rectTransform, detailX, bodyTop, detailWidth, 28);
            float y = bodyTop + 28;
            _timeScore.gameObject.SetActive(_timeScore.text.Length > 0);
            if (_timeScore.gameObject.activeSelf)
                y += LayoutMessage(_timeScore, detailX, y, detailWidth, 28) + 4;
            _metric.gameObject.SetActive(!string.IsNullOrEmpty(_metric.text));
            if (_metric.gameObject.activeSelf)
                y += LayoutMessage(_metric, detailX, y, detailWidth, 32) + 4;
            for (int i = 0; i < _rowCount; i++)
            {
                var row = _rows[i];
                float valueWidth = Mathf.Clamp(row.Value.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(row.Value.text)).x + 4, 32, detailWidth * .4f);
                float height = Mathf.Max(24, row.Label.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(row.Label.text),
                    detailWidth - valueWidth - 8, float.PositiveInfinity).y + 4);
                Box(row.Label.rectTransform, detailX, y, detailWidth - valueWidth - 8, height);
                Box(row.Value.rectTransform, detailX + detailWidth - valueWidth, y, valueWidth, height);
                y += height;
            }
            if (!string.IsNullOrEmpty(_note.text))
            {
                y += 10;
                y += LayoutMessage(_note, detailX, y, detailWidth);
            }
            float contentBottom = _fox.enabled
                ? Mathf.Max(y, bodyTop + 26 + _fox.rectTransform.rect.height)
                : y;
            float buttonsTop = _fitContent ? contentBottom + 20 : Mathf.Max(compact ? 316 : 358, y + 20);
            if (!string.IsNullOrEmpty(_sync.text))
            {
                y = _fitContent ? contentBottom + 8 : Mathf.Max(y + 8, bodyTop + (compact ? 115 : 135));
                buttonsTop = Mathf.Max(buttonsTop, y + LayoutMessage(_sync, edge, y, width - 2 * edge) + 10);
            }

            bool won = _completed && _officialState != AttemptSyncState.Rejected;
            bool challengeWin = won && _challenge;
            bool showAlgorithm = _algorithm && NextAlgorithm != null;
            var (difficulty, advanceStage) = showAlgorithm ? default : NextWithinLesson;
            bool showNext = difficulty.HasValue || advanceStage;
            bool showRecommendation = _nextActionPrimary && _nextActionPrimary.gameObject.activeSelf;
            bool recommendationInRow = challengeWin && showRecommendation && !showAlgorithm && !showNext;
            if (_nextActionMessage)
            {
                bool visible = !string.IsNullOrEmpty(_nextActionMessage.text);
                _nextActionMessage.gameObject.SetActive(visible);
                if (visible)
                {
                    float actionWidth = width - 2 * edge;
                    buttonsTop += LayoutMessage(_nextActionMessage, edge, buttonsTop, actionWidth) + 8;
                    if (showRecommendation && !challengeWin)
                    {
                        bool second = _nextActionSecondary.gameObject.activeSelf;
                        float actionHalf = (actionWidth - 12) / 2;
                        LayoutButton(_nextActionPrimary, edge, buttonsTop, second ? actionHalf : actionWidth, 47);
                        if (second) LayoutButton(_nextActionSecondary, edge + actionHalf + 12, buttonsTop, actionHalf, 47);
                        buttonsTop += 57;
                    }
                }
            }
            float heightWithActions = buttonsTop + 154;
            Center(_panel, 0, 0, width, heightWithActions);
            _panel.localScale = Vector3.one * (scale * Mathf.Min(1, (layoutHeight - 24) / heightWithActions));
            float buttonWidth = width - 2 * edge;
            float half = (buttonWidth - 12) / 2;
            float right = edge + half + 12;
            if (_algorithm) _algorithm.gameObject.SetActive(showAlgorithm);
            _next.gameObject.SetActive(showNext);
            Label(_retry).text = won ? "Chơi lại" : "Thử lại";
            LayoutButton(_retry, edge, buttonsTop, showAlgorithm || showNext || recommendationInRow ? half : buttonWidth, 51);
            if (showAlgorithm)
                LayoutButton(_algorithm, right, buttonsTop, half, 51, allowWrapping: true);
            if (showNext)
            {
                Label(_next).text = difficulty is int level ? DifficultyLabel(level) : _nextLabel;
                LayoutButton(_next, right, buttonsTop, half, 51);
            }
            if (recommendationInRow)
                LayoutButton(_nextActionPrimary, right, buttonsTop, half, 51);
            Label(_map).text = challengeWin || showRecommendation ? "Để sau" : "Về bản đồ";
            LayoutButton(_map, edge, buttonsTop + 63, buttonWidth, 56, leftAligned: true);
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


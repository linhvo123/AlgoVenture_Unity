using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;
using ScrollRect = UnityEngine.UI.ScrollRect;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxScreen
    {
        private sealed class ChallengeRun
        {
            internal readonly SandboxChallengeDeck Deck;
            internal readonly IReadOnlyList<SandboxChallengeQuestion> Questions;
            internal readonly Attempt[] Attempts;
            internal int Index;

            internal ChallengeRun(SandboxChallengeDeck deck)
            {
                Deck = deck;
                Questions = deck.NextRound();
                Attempts = new Attempt[Questions.Count];
                for (int i = 0; i < Attempts.Length; i++) Attempts[i] = new Attempt();
            }
        }

        private sealed class Attempt
        {
            internal string Answer;
            internal bool Submitted, Correct;
            internal bool Ready => !Submitted && Answer != null;
        }

        private static readonly Color32 CorrectInk = new(17, 99, 59, 255);
        private static readonly Color32 RetryInk = new(125, 26, 49, 255);
        private readonly Dictionary<string, ChallengeRun> _challengeRuns = new();
        private Attempt _shownAttempt;
        private ScrollRect _challengeScroll;
        private Button _challengeSubmit;
        private Sprite _challengeSelected, _challengeUnselected;
        private readonly List<(Button Button, string Choice)> _answerButtons = new();

        private ChallengeRun GetChallengeRun(string algorithm)
        {
            if (_challengeRuns.TryGetValue(algorithm, out var run)) return run;
            return _challengeRuns[algorithm] = new ChallengeRun(new SandboxChallengeDeck(algorithm));
        }

        private static string Topic(SandboxChallengeQuestion question) =>
            question.Input == null ? "Độ phức tạp" : "Dự đoán kết quả và bước chạy";

        private void BuildChallenge(bool showFeedback = false)
        {
            var run = GetChallengeRun(_algorithm);
            int total = run.Attempts.Length;
            bool finished = run.Index == total;
            var attempt = finished ? null : run.Attempts[run.Index];
            float offset = _challengeScroll && attempt != null && attempt == _shownAttempt
                ? _challengeScroll.content.anchoredPosition.y : 0;
            _shownAttempt = attempt;

            Clear(_challenge);
            _answerButtons.Clear();
            _challengeSubmit = null;
            if (!_challengeSelected) _challengeSelected = Resources.Load<Sprite>("Bubble/button");
            if (!_challengeUnselected) _challengeUnselected = Resources.Load<Sprite>("Sandbox/button-secondary");

            float width = Mathf.Min(finished ? 520 : 940, _challenge.rect.width);
            float left = (_challenge.rect.width - width) / 2;
            float height = _challenge.rect.height;
            const float footer = 55, gap = 8;
            float header = finished ? 0 : 50;
            string name = SandboxModel.Info(_algorithm).Name;
            if (!finished)
            {
                var title = Text(_challenge, _heading, name, width < 410 ? 18 : 24, TextAlignmentOptions.Left);
                title.textWrappingMode = TextWrappingModes.Normal;
                const float progressWidth = 120;
                Box(title.rectTransform, left + 2, 0, width - progressWidth - 12, header - 5);
                var progress = Text(_challenge, _heading, $"Câu {run.Index + 1}/{total}", 16, TextAlignmentOptions.Right);
                progress.color = Plum;
                Box(progress.rectTransform, left + width - progressWidth - 2, 0, progressWidth, header - 5);
            }

            var viewport = Rect(_challenge, "Challenge viewport");
            Box(viewport, left, header, width, Mathf.Max(1, height - header - footer));
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            _challengeScroll = viewport.gameObject.AddComponent<ScrollRect>();
            _challengeScroll.viewport = viewport;
            _challengeScroll.horizontal = false;
            _challengeScroll.movementType = ScrollRect.MovementType.Clamped;
            _challengeScroll.scrollSensitivity = 32;
            var content = Rect(viewport, "Challenge question content");
            _challengeScroll.content = content;

            if (finished)
            {
                BuildChallengeResult(run, name, viewport, content, left, width);
                return;
            }

            float buttonY = height - footer + 4, buttonW = (width - 2 * gap) / 3;
            void FooterButton(int index, string label, Action action, bool primary, bool enabled = true)
            {
                var button = ChallengeButton(_challenge, label, label, action, primary);
                button.interactable = enabled;
                Box((RectTransform)button.transform, left + index * (buttonW + gap), buttonY, buttonW, TouchTarget);
                if (index == 1) _challengeSubmit = button;
            }

            float y = BuildChallengeQuestion(content, width, run, attempt);
            Box(content, 0, 0, width, Mathf.Max(viewport.rect.height, y + 8));
            FooterButton(0, "Câu trước", () => MoveChallenge(run, run.Index - 1), false, run.Index > 0);
            FooterButton(1, "Kiểm tra", () => SubmitChallenge(run.Questions[run.Index], attempt), !attempt.Submitted, attempt.Ready);
            string next = run.Index + 1 == total ? "Kết quả" : attempt.Submitted ? "Câu tiếp" : "Bỏ qua";
            FooterButton(2, next, () => MoveChallenge(run, run.Index + 1), attempt.Submitted);

            UpdateChallengeAnswer(attempt);
            Canvas.ForceUpdateCanvases();
            float overflow = content.rect.height - viewport.rect.height;
            _challengeScroll.verticalNormalizedPosition = overflow <= 0 ? 1 :
                showFeedback ? 0 : 1 - Mathf.Clamp01(offset / overflow);
        }

        private void BuildChallengeResult(ChallengeRun run, string algorithm, RectTransform viewport, RectTransform content,
            float left, float width)
        {
            const float gap = 10, rowHeight = 50;
            float inset = width < 360 ? 14 : 22;
            float inner = width - 2 * inset - 4;
            var card = SandboxShape.Outline(content, "Challenge result card", new Color32(249, 246, 255, 255),
                new Color32(112, 84, 154, 255), 2, radius: 20);
            float y = inset;
            AddChallengeText(card.rectTransform, "Kết quả thử thách", _heading, width < 360 ? 23 : 28, inset, inner, ref y);
            var subtitle = AddChallengeText(card.rectTransform, algorithm, _body, 16, inset, inner, ref y);
            subtitle.color = Plum;
            int correct = 0;
            foreach (var attempt in run.Attempts)
                if (attempt.Correct) correct++;
            AddChallengeText(card.rectTransform, $"Đúng {correct}/{run.Attempts.Length} câu", _heading, 18, inset, inner, ref y);
            y += 6;

            for (int i = 0; i < run.Questions.Count; i++)
            {
                var attempt = run.Attempts[i];
                var row = SandboxShape.Surface(card.transform, "Challenge result row", new Color32(237, 231, 249, 255), radius: 12);
                Box(row.rectTransform, inset, y, inner, rowHeight);
                var number = Text(row.transform, _heading, $"{i + 1}.", 15);
                Box(number.rectTransform, 6, 2, 28, rowHeight - 4);
                var label = Text(row.transform, _heading, Topic(run.Questions[i]), 15, TextAlignmentOptions.Left);
                label.textWrappingMode = TextWrappingModes.Normal;
                float badgeWidth = width < 360 ? 94 : 116;
                Box(label.rectTransform, 38, 2, inner - badgeWidth - 54, rowHeight - 4);

                string status = !attempt.Submitted ? "Chưa làm" : attempt.Correct ? "Đúng" : "Sai";
                Color32 fill = !attempt.Submitted ? new(230, 222, 241, 255) :
                    attempt.Correct ? new(216, 243, 225, 255) : new(251, 226, 232, 255);
                var badge = SandboxShape.Surface(row.transform, "Challenge result status", fill, radius: 15);
                Box(badge.rectTransform, inner - badgeWidth - 8, 10, badgeWidth, 30);
                var statusLabel = Text(badge.transform, _heading, status, 14);
                statusLabel.color = !attempt.Submitted ? Plum : attempt.Correct ? CorrectInk : RetryInk;
                Fill(statusLabel.rectTransform, 3);
                y += rowHeight + 8;
            }

            float cardHeight = y + inset - 8;
            float available = viewport.rect.height;
            float top = Mathf.Max(4, (available - cardHeight) / 2);
            Box(card.rectTransform, 2, top, width - 4, cardHeight);
            Box(content, 0, 0, width, Mathf.Max(available, top + cardHeight + 6));
            Canvas.ForceUpdateCanvases();
            _challengeScroll.verticalNormalizedPosition = 1;

            float buttonY = Mathf.Min(available + 4, top + cardHeight + 14);
            float buttonWidth = (width - gap - 4) / 2;
            var restart = ChallengeButton(_challenge, "Bộ câu mới", "Bộ câu mới", () =>
            {
                _challengeRuns[_algorithm] = new ChallengeRun(run.Deck);
                BuildChallenge();
            }, false);
            Box((RectTransform)restart.transform, left + 2, buttonY, buttonWidth, TouchTarget);
            int reviewIndex = Array.FindIndex(run.Attempts, attempt => !attempt.Correct);
            var review = ChallengeButton(_challenge, "Xem lại", "Xem lại", () => MoveChallenge(run, Mathf.Max(0, reviewIndex)), true);
            Box((RectTransform)review.transform, left + 2 + buttonWidth + gap, buttonY, buttonWidth, TouchTarget);
        }

        private float BuildChallengeQuestion(RectTransform content, float width, ChallengeRun run, Attempt attempt)
        {
            const float inset = 12;
            float bodyWidth = width - 2 * inset;
            var info = SandboxModel.Info(_algorithm);
            var question = run.Questions[run.Index];
            var panel = SandboxShape.Outline(content, "Question card", new Color32(247, 244, 255, 255),
                new Color32(159, 140, 196, 255), 2, radius: 16).rectTransform;
            float promptY = inset;
            var topic = AddChallengeText(panel, Topic(question), _heading, 15, inset, bodyWidth, ref promptY);
            topic.color = Plum;
            AddChallengeText(panel, question.Prompt, _heading, width < 420 ? 18 : 21, inset, bodyWidth, ref promptY);
            if (question.Input != null) BuildChallengeInput(panel, question.Input, info, inset, bodyWidth, ref promptY);
            Box(panel, 0, 0, width, promptY + 4);
            float y = promptY + 16;

            const float gap = 8;
            int columns = width < 600 ? 1 : 2;
            float buttonWidth = (width - (columns - 1) * gap) / columns;
            float rowHeight = 0;
            for (int i = 0; i < question.Choices.Count; i++)
            {
                string choice = question.Choices[i];
                string caption = $"{(char)('A' + i)}.  {GameLanguage.Text(choice)}";
                var button = ChallengeButton(content, $"Option {i + 1}", caption, () =>
                {
                    if (attempt.Submitted) return;
                    attempt.Answer = choice;
                    UpdateChallengeAnswer(attempt);
                }, choice == attempt.Answer, localize: false);

                var label = Label(button);
                label.enableAutoSizing = false;
                label.fontSize = width < 420 ? 15 : 17;
                label.richText = false;
                label.alignment = TextAlignmentOptions.Left;
                Fill(label.rectTransform, 12);
                float buttonHeight = Mathf.Max(TouchTarget, Mathf.Ceil(label.GetPreferredValues(caption,
                    buttonWidth - 24, float.PositiveInfinity).y) + 24);
                rowHeight = Mathf.Max(rowHeight, buttonHeight);
                _answerButtons.Add((button, choice));
                int column = i % columns;
                if (column + 1 < columns && i + 1 < question.Choices.Count) continue;
                for (int j = 0; j <= column; j++)
                    Box((RectTransform)_answerButtons[i - column + j].Button.transform,
                        j * (buttonWidth + gap), y, buttonWidth, rowHeight);
                y += rowHeight + gap;
                rowHeight = 0;
            }

            if (attempt.Submitted)
            {
                var tint = attempt.Correct ? CorrectInk : RetryInk;
                var feedback = SandboxShape.Outline(content, "Challenge feedback", new Color32(247, 244, 255, 255),
                    Color.Lerp(tint, Color.white, .5f), 2, radius: 14).rectTransform;
                float feedbackY = 10;
                var verdict = AddChallengeText(feedback, attempt.Correct ? "Chính xác!" : "Chưa đúng.",
                    _heading, 19, inset, bodyWidth, ref feedbackY);
                verdict.color = tint;
                AddChallengeText(feedback, "Đáp án đúng", _heading, 16, inset, bodyWidth, ref feedbackY);
                AddChallengeText(feedback, question.Answer, _body, 16, inset, bodyWidth, ref feedbackY);
                Box(feedback, 0, y, width, feedbackY + 4);
                y += feedbackY + 4;
            }
            return y;
        }

        private void BuildChallengeInput(RectTransform panel, SandboxInput input, SandboxAlgorithm info, float x, float width, ref float y)
        {
            string labelText = info.InputKey switch
            {
                "tree" => "Dãy giá trị theo tầng",
                "bst-target" or "bst-insert" => "Dãy giá trị theo thứ tự chèn",
                _ => "Dữ liệu đầu vào"
            };
            AddChallengeText(panel, labelText, _heading, 16, x, width, ref y);
            if (!string.IsNullOrEmpty(input.Data))
                AddChallengeText(panel, input.Data, _body, 16, x, width, ref y, false);
            foreach (var option in input.Options)
            {
                if (string.IsNullOrWhiteSpace(option.Value)) continue;
                string label = option.Key switch
                {
                    "target" => info.Id is "linked-deletion" or "bst-delete" ? "Giá trị cần xóa" : "Giá trị cần tìm",
                    "value" => "Giá trị mới",
                    "index" => "Vị trí chèn (từ 0)",
                    "start" => "Đỉnh bắt đầu",
                    "end" => "Đỉnh đích",
                    "nodes" => "Đỉnh bổ sung (tùy chọn)",
                    _ => option.Key
                };
                AddChallengeText(panel, GameLanguage.Text(label) + "  " + option.Value, _body, 16, x, width, ref y, false);
            }
            string rule = info.Id switch
            {
                "bubble" => "Quét từ trái sang phải. Thu hẹp đoạn chưa sắp sau mỗi lượt và dừng nếu không có hoán đổi.",
                "merge" => "Chia đoạn làm hai, nửa trái lấy phần nguyên của một nửa độ dài. Xử lý nửa trái trước, rồi ghép bằng bộ đệm.",
                "quick" => "Chọn phần tử cuối đoạn làm chốt. Đưa các giá trị nhỏ hơn hoặc bằng chốt sang trái và xử lý nhánh trái trước.",
                "bst-delete" => "Nếu nút bị xóa có hai con, thay bằng giá trị nhỏ nhất trong cây con bên phải.",
                "stack-pop" or "queue-dequeue" => "Bắt đầu với dãy đã cho, rồi lấy ra lần lượt đến khi rỗng.",
                "stack-push" or "queue-enqueue" => "Bắt đầu rỗng và thêm lần lượt các phần tử đã cho.",
                "bfs" or "dfs" => "Xét các đỉnh kề theo thứ tự chữ cái.",
                "dijkstra" => "Xét các đỉnh kề theo thứ tự chữ cái. Khi khoảng cách bằng nhau, chốt đỉnh đứng trước theo chữ cái.",
                "matrix-bfs" or "matrix-dfs" => "Đánh tên ô A, B, C… theo từng hàng từ trái sang phải. A là điểm bắt đầu, ô cuối là đích. Dấu . là ô đi được, # là ô chắn. Xét ô kề theo thứ tự trên, phải, dưới, trái.",
                _ => null
            };
            if (rule != null) AddChallengeText(panel, rule, _body, 15, x, width, ref y);
        }

        private void UpdateChallengeAnswer(Attempt attempt)
        {
            foreach (var (button, choice) in _answerButtons)
            {
                bool selected = choice == attempt.Answer;
                button.GetComponent<Image>().sprite = selected ? _challengeSelected : _challengeUnselected;
                button.interactable = !attempt.Submitted;
            }
            if (_challengeSubmit) _challengeSubmit.interactable = attempt.Ready;
        }

        private Button ChallengeButton(Transform parent, string name, string label, Action action, bool primary, bool localize = true)
        {
            var button = Button(parent, name, label, action, primary, localize);
            Label(button).textWrappingMode = TextWrappingModes.Normal;
            return button;
        }

        private TMP_Text AddChallengeText(RectTransform parent, string value, TMP_FontAsset font, float size,
            float x, float width, ref float y, bool localize = true)
        {
            var text = Text(parent, font, value, size, TextAlignmentOptions.TopLeft, localize);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            float height = Mathf.Ceil(text.GetPreferredValues(localize ? GameLanguage.Text(value) : value,
                width, float.PositiveInfinity).y) + 4;
            Box(text.rectTransform, x, y, width, height);
            y += height + 6;
            return text;
        }

        private void MoveChallenge(ChallengeRun run, int index)
        {
            run.Index = Mathf.Clamp(index, 0, run.Attempts.Length);
            if (run.Index == run.Attempts.Length)
            {
                long eligible = AchievementCatalog.EligibleSandbox(run.Attempts.Length,
                    run.Attempts.Count(attempt => attempt.Submitted), run.Attempts.Count(attempt => attempt.Correct));
                try { _services.Progress.RecordLocalAchievements(eligible, _services.Account?.Settings); }
                catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning("Could not save Sandbox achievements (" + error.GetType().Name + ").");
                }
            }
            BuildChallenge();
        }

        private void SubmitChallenge(SandboxChallengeQuestion question, Attempt attempt)
        {
            if (!attempt.Ready) return;
            attempt.Submitted = true;
            attempt.Correct = attempt.Answer == question.Answer;
            Cue(attempt.Correct ? "correct" : "retry");
            BuildChallenge(showFeedback: true);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxScreen
    {
        private sealed class ChallengeRun
        {
            internal readonly SandboxInput Input;
            internal readonly IReadOnlyList<SandboxFrame> Frames;
            internal readonly Attempt[] Attempts = { new(), new() };
            internal int Index;

            internal ChallengeRun(string algorithm, SandboxInput input)
            {
                Input = input;
                Frames = SandboxModel.Create(algorithm, input);
            }
        }

        private sealed class Attempt
        {
            internal string Answer = "";
            internal bool Submitted, Correct;
            internal bool Ready => !Submitted && !string.IsNullOrWhiteSpace(Answer);
        }

        private static readonly Color32 CorrectInk = new(17, 99, 59, 255);
        private static readonly Color32 RetryInk = new(125, 26, 49, 255);
        private readonly Dictionary<string, ChallengeRun> _challengeRuns = new();
        private Attempt _shownAttempt;
        private ScrollRect _challengeScroll;
        private Button _challengeSubmit;
        private Sprite _challengeSelected, _challengeUnselected;
        private readonly List<(Button Button, string Choice)> _complexityButtons = new();

        private ChallengeRun GetChallengeRun(string algorithm, SandboxInput input)
        {
            if (_challengeRuns.TryGetValue(algorithm, out var run) && SandboxChallenge.SameInput(run.Input, input)) return run;
            return _challengeRuns[algorithm] = new ChallengeRun(algorithm, input);
        }

        private void BuildChallenge(bool showFeedback = false)
        {
            var run = GetChallengeRun(_algorithm, _inputs[SandboxModel.Info(_algorithm).InputKey]);
            int total = run.Attempts.Length;
            bool finished = run.Index == total;
            var attempt = finished ? null : run.Attempts[run.Index];
            float offset = _challengeScroll && attempt != null && attempt == _shownAttempt
                ? _challengeScroll.content.anchoredPosition.y : 0;
            _shownAttempt = attempt;

            Clear(_challenge);
            _complexityButtons.Clear();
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
                Box(title.rectTransform, left + 2, 0, width - 4, header - 5);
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
            FooterButton(1, attempt.Submitted && !attempt.Correct ? "Thử lại" : "Kiểm tra", () =>
            {
                if (attempt.Submitted)
                {
                    if (!attempt.Correct)
                    {
                        run.Attempts[run.Index] = new Attempt();
                        BuildChallenge();
                    }
                }
                else SubmitChallenge(run, attempt);
            }, !attempt.Submitted, attempt.Ready || attempt.Submitted && !attempt.Correct);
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
            y += 6;

            string[] labels = { "Dự đoán đầu ra", "Độ phức tạp thời gian" };
            for (int i = 0; i < labels.Length; i++)
            {
                var attempt = run.Attempts[i];
                var row = SandboxShape.Surface(card.transform, "Challenge result row", new Color32(237, 231, 249, 255), radius: 12);
                Box(row.rectTransform, inset, y, inner, rowHeight);
                var label = Text(row.transform, _heading, labels[i], 16, TextAlignmentOptions.Left);
                label.textWrappingMode = TextWrappingModes.Normal;
                float badgeWidth = width < 360 ? 94 : 116;
                Box(label.rectTransform, 12, 2, inner - badgeWidth - 30, rowHeight - 4);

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

            float buttonY = Mathf.Min(available + 4, top + cardHeight + 14);
            float buttonWidth = (width - gap - 4) / 2;
            var restart = ChallengeButton(_challenge, "Làm lại", "Làm lại", () =>
            {
                _challengeRuns.Remove(_algorithm);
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
            bool predict = run.Index == 0;
            string prompt = predict ? info.Id == "binary"
                ? "Dự đoán chỉ số đầu tiên (từ 0) trên mảng đã sắp tăng. Nhập -1 nếu không tìm thấy."
                : SandboxModel.Question(info.Id)
                : string.Format(GameLanguage.Text(SandboxChallenge.ComplexityPrompt(info)), GameLanguage.Text(info.Name));
            var panel = SandboxShape.Outline(content, "Question card", new Color32(247, 244, 255, 255),
                new Color32(159, 140, 196, 255), 2, radius: 16).rectTransform;
            float promptY = inset;
            AddChallengeText(panel, prompt, _heading, width < 420 ? 18 : 21, inset, bodyWidth, ref promptY);
            if (predict) BuildChallengeInput(panel, run, info, inset, bodyWidth, ref promptY);
            Box(panel, 0, 0, width, promptY + 4);
            float y = promptY + 16;

            if (predict)
            {
                AddChallengeText(content, "Đáp án của bạn", _heading, 16, 4, width - 8, ref y);
                var field = Input(content, "Đáp án", attempt.Answer, true);
                field.interactable = !attempt.Submitted;
                field.onValueChanged.AddListener(value => { attempt.Answer = value; UpdateChallengeAnswer(attempt); });
                Box((RectTransform)field.transform, 0, y, Mathf.Min(width, 580), 66);
                y += 76;
                AddChallengeText(content, "Dùng dấu phẩy để tách các phần tử.", _body, 14, 4, width - 8, ref y);
            }
            else
            {
                string[] choices = SandboxChallenge.ComplexityChoices(info);
                int cols = width < 340 ? 1 : 2;
                const float gap = 8, row = 56;
                float buttonWidth = (width - (cols - 1) * gap) / cols;
                for (int i = 0; i < choices.Length; i++)
                {
                    string choice = choices[i];
                    var button = ChallengeButton(content, choice, choice, () =>
                    {
                        if (!attempt.Submitted) attempt.Answer = choice;
                        UpdateChallengeAnswer(attempt);
                    }, choice == attempt.Answer);
                    Box((RectTransform)button.transform, i % cols * (buttonWidth + gap),
                        y + i / cols * row, buttonWidth, TouchTarget);
                    _complexityButtons.Add((button, choice));
                }
                y += Mathf.CeilToInt((float)choices.Length / cols) * row;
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
                string answer = predict ? string.Join(", ", run.Frames.Last().Output.Select(GameLanguage.Text)) : info.Complexity;
                AddChallengeText(feedback, answer, _body, 16, inset, bodyWidth, ref feedbackY, false);
                Box(feedback, 0, y, width, feedbackY + 4);
                y += feedbackY + 4;
            }
            return y;
        }

        private void BuildChallengeInput(RectTransform panel, ChallengeRun run, SandboxAlgorithm info, float x, float width, ref float y)
        {
            string labelText = info.InputKey switch
            {
                "tree" => "Dãy giá trị theo tầng",
                "bst-target" or "bst-insert" => "Dãy giá trị theo thứ tự chèn",
                _ => "Dữ liệu đầu vào"
            };
            AddChallengeText(panel, labelText, _heading, 16, x, width, ref y);
            string data = info.Id == "binary" ? string.Join(", ", run.Frames[0].Values) : run.Input.Data;
            if (!string.IsNullOrEmpty(data))
                AddChallengeText(panel, data, _body, 16, x, width, ref y, false);
            foreach (var option in run.Input.Options)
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
            if ((info.Id is "stack" or "queue") && !data.Any(char.IsLetter))
                AddChallengeText(panel, "Thêm lần lượt các giá trị rồi lấy ra cho đến khi rỗng.", _body, 15, x, width, ref y);
            if (info.InputKey == "matrix-grid")
                AddChallengeText(panel, "Dùng . cho ô trống và # cho ô chắn.", _body, 15, x, width, ref y);
        }

        private void UpdateChallengeAnswer(Attempt attempt)
        {
            foreach (var (button, choice) in _complexityButtons)
            {
                bool selected = choice == attempt.Answer;
                button.GetComponent<Image>().sprite = selected ? _challengeSelected : _challengeUnselected;
                button.interactable = !attempt.Submitted;
            }
            if (_challengeSubmit) _challengeSubmit.interactable = attempt.Ready || attempt.Submitted && !attempt.Correct;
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
            BuildChallenge();
        }

        private void SubmitChallenge(ChallengeRun run, Attempt attempt)
        {
            if (!attempt.Ready) return;
            attempt.Submitted = true;
            attempt.Correct = run.Index == 0 ? SandboxModel.Grade(attempt.Answer, run.Frames.Last().Output)
                : attempt.Answer == SandboxModel.Info(_algorithm).Complexity;
            Cue(attempt.Correct ? "correct" : "retry");
            BuildChallenge(showFeedback: true);
        }
    }
}

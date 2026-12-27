using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ClassroomQuizView
    {
        private readonly ClassroomView _view;
        private RectTransform Content => _view.Content;

        internal ClassroomQuizView(ClassroomView view) => _view = view;

        internal RectTransform DrawResult(ClassroomQuizResult result, bool preview)
        {
            _view.CenterBody();
            var summary = Centered(Content, "Quiz result summary", 630);
            _view.Chapter(summary, "Kết quả trắc nghiệm", preview ? "Kết quả xem thử" : "Đã nộp bài!", null, ClassroomSymbol.Trophy);
            var score = _view.Panel(summary, "Submitted score", _view.Narrow ? 18 : 24, 4, Honey);
            _view.Label(score, $"{result.ScorePercent}%", _view.Narrow ? 55 : 62, true, Dark,
                localize: false, align: TextAlignmentOptions.Center);
            _view.Label(score, $"Đúng {result.CorrectCount}/{result.Total} câu", 23, true, Purple,
                align: TextAlignmentOptions.Center);
            return summary;
        }

        internal void DrawQuestion(ClassroomQuizAttempt attempt, int index, bool interactable, Action<int> select)
        {
            var quiz = attempt.Assignment;
            var header = _view.Panel(Content, "Quiz progress", _view.Narrow ? 14 : 18, 7, Tint);
            _view.Label(header, quiz.Title, _view.Narrow ? 27 : 32, true, Dark, localize: false);
            _view.Label(header, $"Đã trả lời {attempt.AnsweredCount}/{quiz.Questions.Length} câu", 21, false, Purple);
            Meter(header, (float)attempt.AnsweredCount / quiz.Questions.Length);
            var question = quiz.Questions[index];
            var card = _view.Panel(Content, "Quiz question", _view.Narrow ? 16 : 22, 7);
            _view.IconText(card, $"Câu {index + 1}/{quiz.Questions.Length}", ClassroomSymbol.Quiz, Purple);
            _view.Label(card, question.Prompt, _view.Narrow ? 25 : 28, true, Dark, localize: false);
            int? selected = attempt.SelectedIndex(index);
            for (int i = 0; i < question.Options.Length; i++)
                DrawOption(question.Options[i], i, selected == i, interactable, select);
        }

        private void DrawOption(string option, int index, bool selected, bool interactable, Action<int> select)
        {
            var face = Plate(Content, "Quiz option", selected ? Honey : Paper, selected ? Dark : Edge, 15, raised: true);
            var row = Horizontal(face.transform, 13, 11);
            row.childAlignment = TextAnchor.MiddleLeft;
            var letter = Outline(face, "Option letter", selected ? Sunshine : Tint, Dark, 1.5f, radius: 10);
            Width(letter.transform, 40);
            Height(letter.transform, 40);
            var letterLabel = _view.Label(letter.transform, ((char)('A' + index)).ToString(), 22, true,
                Dark, false, TextAlignmentOptions.Center);
            Fill(letterLabel.rectTransform);
            Flex(_view.Label(face.transform, option, 23, false, Dark, localize: false).transform);
            if (selected)
            {
                var check = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Check, Purple);
                Width(check, 23);
                Height(check, 23);
            }
            Clickable(face, () => select(index)).interactable = interactable;
        }

        internal void DrawConfirmation(bool submit, bool preview, int remaining)
        {
            string title = submit ? (preview ? "Chấm thử bài trắc nghiệm?" : "Xác nhận nộp bài trắc nghiệm?") : "Rời bài đang làm?";
            _view.State(Content, submit ? ClassroomSymbol.Send : ClassroomSymbol.Exit, title,
                submit ? (remaining == 0 ? "Bạn đã trả lời tất cả câu hỏi." :
                    $"Còn {remaining} câu chưa trả lời. Các câu này sẽ được tính sai.") :
                    "Các câu trả lời chưa nộp sẽ bị bỏ.");
            if (submit && !preview)
                _view.Label(Content, "Bạn chỉ có thể nộp bài này một lần.", 20, false, Muted);
        }

        internal void DrawScore(ClassroomQuizResult result, string submittedAt)
        {
            var copy = _view.Record(Content, "Quiz score", ClassroomSymbol.Trophy, Leaf, Forest,
                $"{result.ScorePercent}%", authored: false);
            _view.Label(copy, $"Đúng {result.CorrectCount}/{result.Total} câu", 22, true, Forest);
            if (submittedAt != null)
                _view.IconText(copy, $"Đã nộp: {submittedAt}", ClassroomSymbol.Clock, Muted);
        }
    }
}

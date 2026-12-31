using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.UI;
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

        internal RectTransform DrawResult(ClassroomQuizResult result, bool preview, double? officialScore, bool labelAttempt)
        {
            _view.CenterBody();
            var summary = Centered(Content, "Quiz result summary", 630);
            _view.Chapter(summary, "Kết quả trắc nghiệm", preview ? "Kết quả xem thử" : "Đã nộp bài!", null, ClassroomSymbol.Trophy);
            var score = _view.Panel(summary, "Submitted score", _view.Narrow ? 18 : 24, 4, Honey);
            if (officialScore.HasValue || labelAttempt)
                _view.Label(score, GameLanguage.IsEnglish ? "This attempt" : "Điểm lượt này", 20, true, Purple,
                    localize: false, align: TextAlignmentOptions.Center);
            _view.Label(score, result.DisplayScore, _view.Narrow ? 55 : 62, true, Dark,
                localize: false, align: TextAlignmentOptions.Center);
            if (officialScore is double points)
                _view.Label(score, (GameLanguage.IsEnglish ? "Official score " : "Điểm chính thức ") +
                    ClassroomAssignment.FormatScore(points), 23, true, Forest, localize: false, align: TextAlignmentOptions.Center);
            if (preview)
                _view.Label(score, $"Đúng {result.CorrectCount}/{result.Total} câu", 23, true, Purple,
                    align: TextAlignmentOptions.Center);
            else if (Reason(result.Reason) is string reason)
                _view.Label(score, reason, 21, true, Purple, localize: false, align: TextAlignmentOptions.Center);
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
            if (question.CanSelectMany)
                _view.Label(card, "Chọn tất cả đáp án đúng.", 19, true, Purple);
            for (int i = 0; i < question.Options.Length; i++)
                DrawOption(question.Options[i], i, attempt.IsSelected(index, i), interactable, select);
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

        internal void DrawConfirmation(bool submit, bool preview, int remaining, bool leavingOnly = false)
        {
            string title = leavingOnly ? "Rời bài đang làm?" : submit ? (preview ? "Chấm thử bài trắc nghiệm?" : "Xác nhận nộp bài trắc nghiệm?") : "Rời bài đang làm?";
            _view.State(Content, submit ? ClassroomSymbol.Send : ClassroomSymbol.Exit, title,
                submit ? (remaining == 0 ? "Bạn đã trả lời tất cả câu hỏi." :
                    $"Còn {remaining} câu chưa trả lời. Các câu này sẽ được tính sai.") :
                    preview ? "Các câu trả lời chưa nộp sẽ bị bỏ." : leavingOnly
                        ? "Mở lịch sử để kiểm tra kết quả đã ghi nhận."
                        : "Bỏ lượt sẽ nộp ngay những câu trả lời hiện có, kể cả khi bạn chưa chọn đáp án nào.");
            if (!leavingOnly && !preview)
            {
                if (!submit && remaining > 0)
                    _view.Label(Content, $"Còn {remaining} câu chưa trả lời. Các câu này sẽ được tính sai.", 19, true, Berry);
                _view.Label(Content, "Bạn chỉ có thể nộp bài này một lần.", 20, false, Muted);
            }
        }

        internal static string Reason(string reason)
        {
            bool en = GameLanguage.IsEnglish;
            return reason switch
            {
                null or "" or "SUBMITTED" or "COMPLETED" or "MANUAL" => null,
                "VERIFYING" => en ? "The system is verifying your result." : "Hệ thống đang xác minh kết quả.",
                "CONFIRMED" => en ? "A system error was confirmed. Your result is pending recovery." :
                    "Đã xác nhận lỗi hệ thống. Kết quả đang chờ xử lý.",
                "MAKEUP_PENDING" => en ? "Waiting for the makeup result." : "Đang chờ kết quả đợt bù.",
                "LOST_RESULT" => en ? "The result could not be recovered." : "Mất kết quả, không khôi phục được.",
                "MISSING_SCORE" => en ? "Submitted, score data missing" : "Đã nộp, mất dữ liệu điểm",
                "BLANK_PAPER" => en ? "Submitted blank" : "Nộp trắng",
                "NO_CORRECT_ANSWER" => en ? "No fully correct answers" : "Không có câu nào đúng đủ",
                "ABANDONED" or "ABANDON" => en ? "Submitted when leaving the quiz" : "Nộp khi bỏ lượt làm",
                "DEVICE_CHANGED" or "DEVICE_SWITCH" or "DEVICE_CHANGE" => en ? "Submitted on device change" : "Tự nộp do đổi thiết bị",
                "EXPIRED" or "DEADLINE" or "DEADLINE_EXPIRED" => en ? "Submitted at the deadline" : "Tự nộp do hết hạn",
                "TIMEOUT" or "TIME_LIMIT" or "TIMED_OUT" => en ? "Time expired" : "Tự nộp do hết giờ",
                "LEFT" or "LEFT_CLASS" => en ? "Submitted when leaving class" : "Tự nộp do rời lớp",
                "CLOSED" => en ? "Closed by the instructor" : "Giảng viên đã đóng bài",
                "CLOSED_WHILE_AWAY" => en ? "The assignment closed while you were outside the class" :
                    "Bài đã đóng trong thời gian sinh viên rời lớp",
                "REPLACED" => en ? "Replacement issued" : "Đã cấp lượt thay thế",
                "REMOVED" => en ? "Removed from class" : "Đã bị loại khỏi lớp",
                "CANCELED" or "CANCELLED" => en ? "Canceled" : "Đã hủy",
                "NOT_STARTED" or "NO_ATTEMPT" => en ? "Never started" : "Chưa bắt đầu",
                _ => reason
            };
        }

        internal void DrawReview(ClassroomQuizQuestion[] questions, ClassroomQuizResult result)
        {
            bool en = GameLanguage.IsEnglish;
            foreach (var question in questions ?? Array.Empty<ClassroomQuizQuestion>())
            {
                if (question?.Options == null || question.OptionIds?.Length != question.Options.Length ||
                    question.CorrectIds.Length == 0) continue;
                var box = _view.Panel(Content, "Published question", 16, 6);
                _view.Label(box, question.Prompt, 22, true, Dark, localize: false);
                var submitted = result?.Answers?.FirstOrDefault(row => row?.QuestionId == question.Id)?.SelectedOptionIds;
                // A missing historical snapshot is different from a recorded empty selection.
                if (submitted != null && submitted.Any(id => !question.OptionIds.Contains(id))) submitted = null;
                if (result != null)
                {
                    bool exact = submitted is { Length: > 0 } && new HashSet<string>(question.CorrectIds).SetEquals(submitted);
                    string outcome = submitted == null ? en ? "Answer details unavailable" : "Không có dữ liệu trả lời"
                        : submitted.Length == 0 ? en ? "Unanswered" : "Bỏ trống"
                        : exact ? en ? "Fully correct" : "Đúng đủ"
                        : en ? "Incorrect or incomplete" : "Sai hoặc chưa đủ";
                    _view.Label(box, outcome, 19, true, submitted == null || submitted.Length == 0 ? Muted : exact ? Forest : Berry,
                        localize: false);
                }
                for (int i = 0; i < question.Options.Length; i++)
                {
                    var id = question.OptionId(i);
                    bool correct = question.CorrectIds.Contains(id);
                    bool selected = submitted?.Contains(id) == true;
                    string mark = correct ? GameLanguage.IsEnglish ? "Correct" : "Đúng" : "";
                    if (selected) mark += (correct ? " · " : "") + (GameLanguage.IsEnglish ? "Selected" : "Đã chọn");
                    _view.Label(box, question.Options[i] + (mark.Length == 0 ? "" : $"  ({mark})"),
                        19, correct, correct ? Forest : selected ? Berry : Muted, localize: false);
                }
                if (!string.IsNullOrWhiteSpace(question.Explanation))
                    _view.Label(box, question.Explanation, 19, false, Purple, localize: false);
            }
        }

        internal void DrawScore(ClassroomQuizResult result, string submittedAt, bool canceled)
        {
            var copy = _view.Record(Content, "Quiz score", ClassroomSymbol.Trophy, Leaf, Forest,
                canceled ? "0/100" : result.DisplayScore, authored: false);
            if (Reason(canceled ? "CANCELED" : result.Reason) is string reason)
                _view.Label(copy, reason, 20, false, Muted, localize: false);
            if (result.Total == 0)
                _view.Label(copy, GameLanguage.IsEnglish ? "Question details unavailable" : "Không có chi tiết từng câu",
                    18, false, Muted, localize: false);
            if (submittedAt != null)
                _view.IconText(copy, $"Đã nộp: {submittedAt}", ClassroomSymbol.Clock, Muted);
        }
    }
}

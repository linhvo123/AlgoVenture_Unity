using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.Features.WorldMap.WorldMapDialog;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class NextActionsScreen : MonoBehaviour
    {
        private WorldMapDialog _dialog;
        private RectTransform _cards, _notice;
        private TMP_FontAsset _heading, _body;
        private Action<LessonLaunch> _open;
        private Action<GameNotification> _openAssignment;
        private TMP_Text _message;

        internal static NextActionsScreen Create(Transform parent, TMP_FontAsset heading, TMP_FontAsset body,
            Action close, Action<LessonLaunch> open, Action<GameNotification> openAssignment)
        {
            var host = Rect(parent, "Thông báo");
            Fill(host);
            var view = host.gameObject.AddComponent<NextActionsScreen>();
            view._heading = heading;
            view._body = body;
            view._open = open;
            view._openAssignment = openAssignment;
            view._dialog = new WorldMapDialog(host, GameLanguage.Text("Thông báo"), ClassroomSymbol.Bell, heading,
                "Đóng thông báo", close, 590, 650, fitContent: true);
            var content = view._dialog.Content;

            view._notice = Plate(content, "Notification status", Rose, Berry, 14);
            Vertical(view._notice, 0, 12);
            view._message = Label(view._notice, body, "", 16, localize: true);
            view._message.color = Berry;
            view._notice.gameObject.SetActive(false);

            view._cards = Rect(content, "Gợi ý tiếp theo");
            Vertical(view._cards, 12);

            view._dialog.Resize();
            return view;
        }

        private static string T(string vi, string en) => GameLanguage.IsEnglish ? en : vi;

        private void Update() => _dialog.Resize();

        internal void Show(LessonLaunch continuation, BubbleNextAction advice, string bubbleTitle, bool journeyComplete,
            GameNotification[] notifications, Func<string, string> lessonName, Func<GameNotification, LessonLaunch> nextLesson,
            bool feedUnavailable)
        {
            RemoveChildren(_cards);
            foreach (var item in notifications)
            {
                if (item.IsAvailability)
                {
                    bool archived = item.Kind == "classroom_archived";
                    string availabilityTitle = item.Title ?? (archived ? T("Lớp học", "Classroom") : lessonName(item.LessonId));
                    string availabilityDetail = archived
                        ? T("Lớp học đã được lưu trữ. Bạn vẫn xem được lịch sử, nhưng không thể bắt đầu hoặc nộp bài mới.",
                            "This classroom has been archived. History remains available; starting or submitting new work is blocked.")
                        : T("Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu.",
                            "This lesson is no longer available. Your previous progress has been saved.");
                    Card(ClassroomSymbol.Lock, availabilityTitle, availabilityDetail, archived ? T("Xem lớp học", "View classroom") : null,
                        archived ? () => _openAssignment(item) : null, null, null);
                    continue;
                }
                if (item.IsMap)
                {
                    MapOutcomeCard(item, lessonName(item.LessonId), item.IsCompleted ? nextLesson(item) : null);
                    continue;
                }
                string title = item.IsCompleted ? T("Đã hoàn thành bài giao", "Assignment complete")
                    : T("Ôn lại màn đã hết giờ", "Review a timed-out lesson");
                string detail = item.IsCompleted
                    ? T($"Chúc mừng! Bạn đã hoàn thành bài giao «{item.AssignmentTitle}».",
                        $"Well done! You completed “{item.AssignmentTitle}”.")
                    : T($"Bạn đã hết giờ ở {lessonName(item.LessonId)} trong bài giao «{item.AssignmentTitle}». Xem demo rồi thử lại màn được giao.",
                        $"You ran out of time on {lessonName(item.LessonId)} in “{item.AssignmentTitle}”. Watch the demo, then retry the assigned lesson.");
                Card(item.IsCompleted ? ClassroomSymbol.Trophy : ClassroomSymbol.Book, title, detail,
                    T("Xem bài giao", "View assignment"), () => _openAssignment(item), null, null);
            }
            if (feedUnavailable)
                Note(ClassroomSymbol.Info, Tint, T("Phản hồi sau lượt chơi", "Game feedback"),
                    T("Chưa tải được phản hồi mới. Mở lại chuông để thử lại.",
                        "New feedback is unavailable. Reopen notifications to try again."));
            if (journeyComplete)
            {
                Note(ClassroomSymbol.Check, Leaf, T("Đã hoàn thành hành trình", "Journey complete"),
                    T("Bạn có thể chơi lại các màn để cải thiện kết quả.", "Replay lessons to improve your results."));
            }
            else
            {
                bool hasAdvice = advice?.IsActionable == true;
                if (continuation != null)
                    Card(ClassroomSymbol.Map, T("Tiếp tục hành trình", "Continue your journey"), continuation.Title,
                        "Chơi tiếp", () => _open(continuation), null, null);
                if (hasAdvice)
                {
                    bool hasReplay = advice.replay?.IsPlayable == true;
                    var play = hasReplay ? advice.replay.ToLaunch(bubbleTitle)
                        : new LessonLaunch("bubble", bubbleTitle, LearningMode.Challenge, bubbleLevel: advice.TargetLevel);
                    string playLabel = hasReplay ? "Chơi lại" : advice.PlayLabel;
                    string detail = hasReplay
                        ? T($"Đề Bubble mức {BubbleNextAction.DifficultyName(advice.replay.difficulty)} do AI thử nghiệm chọn.",
                            $"Experimental AI selected a Bubble exercise (level {advice.replay.difficulty}).")
                        : advice.Advice;
                    var demo = new LessonLaunch("bubble", bubbleTitle, LearningMode.Demo, bubbleLevel: advice.TargetLevel);
                    Card(ClassroomSymbol.Spark, T("Gợi ý ôn Bubble", "Bubble practice suggestion"), advice.Summary + "\n" + detail,
                        playLabel, () => _open(play),
                        advice.IsDemo ? "Xem demo" : null, advice.IsDemo ? () => _open(demo) : null);
                }
                if (continuation == null && !hasAdvice && notifications.Length == 0 && !feedUnavailable)
                    Note(ClassroomSymbol.Bell, Tint, T("Bạn đã xem hết thông báo", "You're all caught up"),
                        T("Chưa có gợi ý mới.", "No new suggestions."));
            }
            _dialog.Resize(contentChanged: true);
        }

        private void MapOutcomeCard(GameNotification item, string lessonName, LessonLaunch nextLesson)
        {
            string played = lessonName;
            if (item.Level is int level)
            {
                var progression = ChallengeProgression.ForLesson(item.LessonId);
                if (progression == ChallengeProgression.Kind.SequentialStages)
                    played += T($" · Chặng {level + 1}", $" · Stage {level + 1}");
                else if (progression == ChallengeProgression.Kind.SelectableDifficulties)
                    played += " · " + GameLanguage.Text(BubbleNextAction.DifficultyName(BubbleNextAction.DifficultyKey(level)));
            }
            var challenge = new LessonLaunch(item.LessonId, lessonName, LearningMode.Challenge);
            if (item.IsCompleted)
            {
                string detail = nextLesson == null ? played : played + T($"\nBài tiếp theo · {nextLesson.Title}", $"\nNext lesson · {nextLesson.Title}");
                string action = nextLesson?.ProgressionDemo == true ? T($"Xem demo {nextLesson.Title}", $"Watch the {nextLesson.Title} demo")
                    : nextLesson == null ? T("Mở lại bài", "Reopen lesson") : T("Mở bài tiếp theo", "Open next lesson");
                Card(ClassroomSymbol.Trophy, T("Chúc mừng bạn đã vượt màn!", "Well done on clearing the challenge!"), detail,
                    action, () => _open(nextLesson ?? challenge), null, null);
            }
            else
            {
                var demo = new LessonLaunch(item.LessonId, lessonName, LearningMode.Demo);
                Card(ClassroomSymbol.Spark, T("Ôn lại màn đã hết giờ", "Review a timed-out lesson"),
                    played + T("\nXem demo để ôn lại các bước, rồi mở thử thách.", "\nWatch the demo to review the steps, then open the challenge."),
                    T("Mở thử thách", "Open challenge"), () => _open(challenge), "Xem demo", () => _open(demo));
            }
        }

        internal void SetMessage(string message)
        {
            _message.text = message ?? "";
            _notice.gameObject.SetActive(!string.IsNullOrEmpty(message));
            _dialog.Resize(contentChanged: true);
            if (_notice.gameObject.activeSelf) _dialog.ScrollToTop();
        }

        private void Note(ClassroomSymbol icon, Color badgeColor, string title, string description)
        {
            var card = Plate(_cards, title, Paper, Edge, 17);
            Vertical(card, 8, 14);
            CardHeading(card, icon, badgeColor, title);
            Label(card, _body, description, 16).color = Muted;
        }

        private void Card(ClassroomSymbol icon, string title, string description, string primary, Action open,
            string secondary, Action alternate)
        {
            var card = Plate(_cards, title, Color.white, Edge, 17);
            Vertical(card, 9, 14);
            CardHeading(card, icon, Honey, title);
            Label(card, _body, description, 17, localize: true).color = Muted;

            var actions = Rect(card, "Lesson actions");
            Horizontal(actions, 8);
            var button = TextButton(actions, _heading, primary, GameLanguage.Text(primary), Gold, open);
            if (alternate == null)
            {
                Width(button.transform, 180);
                return;
            }
            Flex(button.transform);
            Flex(TextButton(actions, _heading, secondary, T(secondary, "Watch demo"), Pale, alternate).transform);
        }

        private void CardHeading(RectTransform card, ClassroomSymbol icon, Color badgeColor, string title)
        {
            var row = Rect(card, "Card heading");
            Horizontal(row, 10).childAlignment = TextAnchor.MiddleLeft;
            Badge(row, icon, badgeColor, Ink, 34);
            Flex(Label(row, _heading, title, 20, bold: true).transform);
        }
    }
}

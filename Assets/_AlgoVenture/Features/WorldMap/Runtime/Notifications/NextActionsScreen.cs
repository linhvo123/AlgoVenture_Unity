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
        internal bool ShowSuggestions { get; set; } = true;
        internal bool PendingRead { get; set; }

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
            view._dialog = new WorldMapDialog(host, "Thông báo", ClassroomSymbol.Bell, heading,
                "Đóng thông báo", close, 590, 650, fitContent: true, localizeTitle: true);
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
            if (PendingRead)
                Note(ClassroomSymbol.Info, Tint, T("Đang đồng bộ", "Syncing"),
                    T("Trạng thái đã đọc sẽ cập nhật khi máy chủ xác nhận.", "Read status will update once the server confirms it."));
            if (!ShowSuggestions)
            {
                continuation = null;
                advice = null;
                journeyComplete = false;
            }
            bool hasAdvice = !journeyComplete && advice?.IsActionable == true && advice.replay?.IsPlayable != true;
            var mapSuggestion = !journeyComplete && !hasAdvice ? continuation : null;
            if (hasAdvice)
                BubbleSuggestion(advice, bubbleTitle);
            else if (mapSuggestion != null)
                MapSuggestion(mapSuggestion, Array.Find(notifications, item => item.IsMap));

            foreach (var item in notifications)
            {
                if (item.IsClassroomEvent)
                {
                    string caption = item.IsMap ? T("Hoàn thành màn chơi", "Level complete")
                        : item.Title ?? item.AssignmentTitle ?? item.Kind;
                    string heading = (item.Read ? "" : "• ") + caption;
                    string body = item.Message ?? (item.IsMap ? lessonName(item.LessonId) : "");
                    if (DateTimeOffset.TryParse(item.CreatedAt, out var time))
                        body += "\n" + VietnamTime.FromInstant(time).ToString("dd/MM/yyyy HH:mm") + " (UTC+7)";
                    bool maintenance = item.Kind == "MAINTENANCE";
                    var icon = item.IsCompleted ? ClassroomSymbol.Trophy : maintenance ? ClassroomSymbol.Info : ClassroomSymbol.Lock;
                    if (item.MarkReadOnly && item.Read) Note(icon, Tint, heading, body);
                    else Card(icon, heading, body, item.MarkReadOnly ? T("Đánh dấu đã đọc", "Mark as read")
                        : T("Xem bài giao", "View assignment"), () => _openAssignment(item), null, null, authored: true);
                    continue;
                }
                if (item.IsAvailability)
                {
                    bool archived = item.Kind == "classroom_archived";
                    string availabilityTitle = item.Title ?? (archived ? T("Lớp học", "Classroom") : lessonName(item.LessonId));
                    string availabilityDetail = archived
                        ? T("Lớp học đã được lưu trữ. Bạn vẫn xem được lịch sử, nhưng không thể bắt đầu hoặc nộp bài mới.",
                            "This classroom has been archived. History remains available; starting or submitting new work is blocked.")
                        : T(LessonRule.MaintenanceNotice,
                            "This level is under maintenance. Your saved progress is preserved.");
                    Card(ClassroomSymbol.Lock, availabilityTitle, availabilityDetail, archived ? T("Xem lớp học", "View classroom") : null,
                        archived ? () => _openAssignment(item) : null, null, null);
                    continue;
                }
                if (item.IsMap)
                {
                    MapOutcomeCard(item, lessonName(item.LessonId), item.IsCompleted ? nextLesson(item) : null, mapSuggestion);
                    continue;
                }
                string title = item.IsCompleted ? T("Đã hoàn thành bài giao", "Assignment complete")
                    : T("Ôn lại màn đã hết giờ", "Review a timed-out lesson");
                string lesson = item.IsCompleted ? null : GameLanguage.Text(lessonName(item.LessonId));
                string detail = item.IsCompleted
                    ? T($"Chúc mừng! Bạn đã hoàn thành bài giao «{item.AssignmentTitle}».",
                        $"Well done! You completed “{item.AssignmentTitle}”.")
                    : T($"Bạn đã hết giờ ở {lesson} trong bài giao «{item.AssignmentTitle}». Xem minh họa rồi thử lại.",
                        $"You ran out of time on {lesson} in “{item.AssignmentTitle}”. Watch the demo, then try again.");
                Card(item.IsCompleted ? ClassroomSymbol.Trophy : ClassroomSymbol.Book, title, detail,
                    T("Xem bài giao", "View assignment"), () => _openAssignment(item), null, null);
            }
            if (feedUnavailable)
                Note(ClassroomSymbol.Info, Tint, T("Thông báo", "Notifications"),
                    T("Chưa tải được thông báo mới. Mở lại chuông để thử lại.",
                        "New notifications are unavailable. Reopen the bell to try again."));
            if (journeyComplete)
            {
                Note(ClassroomSymbol.Check, Leaf, T("Đã hoàn thành hành trình", "Journey complete"),
                    T("Bạn có thể chơi lại các màn để cải thiện kết quả.", "Replay lessons to improve your results."));
            }
            else if (continuation == null && !hasAdvice && notifications.Length == 0 && !feedUnavailable)
                Note(ClassroomSymbol.Bell, Tint, T("Bạn đã xem hết thông báo", "You're all caught up"),
                    T("Chưa có thông báo mới.", "No new notifications."));
            _dialog.Resize(contentChanged: true);
        }

        private static string NextPlayTitle => T("Bài nên chơi tiếp theo", "Recommended next lesson");

        private void MapSuggestion(LessonLaunch launch, GameNotification result)
        {
            string reason = T("Theo lộ trình của bạn trên bản đồ.", "Based on your progress on the map.");
            string action = launch.Mode == LearningMode.Demo ? T("Xem giới thiệu", "Watch introduction")
                : T("Chơi bài này", "Play this lesson");
            LessonLaunch demo = null;
            if (result?.LessonId == launch.LessonId && launch.DifficultyLevel is int level)
            {
                if (!result.IsCompleted && result.Level == level)
                {
                    reason = T("Bạn vừa hết giờ ở màn này. Thử lại để tiếp tục.", "You ran out of time here. Try this round again.");
                    demo = new LessonLaunch(launch.LessonId, launch.Title, LearningMode.Demo, bubbleLevel: level);
                }
                else if (result.IsCompleted && result.Level == level - 1)
                    reason = T("Bạn vừa vượt màn trước và có thể chơi màn kế tiếp.", "You cleared the previous round and can play the next one.");
            }
            string lesson = DescribeRound(launch.LessonId, launch.Title, launch.DifficultyLevel);
            if (launch.NextPlayReasonCode == "review_dequeue")
            {
                lesson = T("Ôn hàng đợi · Lấy khỏi đầu hàng", "Review Queue · Dequeue");
                reason = T("Gần đây bạn hay sai khi lấy phần tử đầu hàng đợi.", "You have recently made mistakes removing the front of the queue.");
            }
            else if (launch.NextPlayReasonCode == "queue_ready")
            {
                lesson = T("Tiếp tục BFS", "Continue BFS");
                reason = T("Bạn đã làm tốt các lượt chơi hàng đợi gần đây.", "You did well in your recent queue rounds.");
            }
            else if (launch.NextPlayReasonCode is "review_ai" or "review_history")
            {
                lesson = T("Ôn " + lesson, "Review " + lesson);
                reason = T("Bạn gặp khó ở một số thao tác trong các lượt gần đây.",
                    "Some actions were difficult in your recent attempts.");
            }
            else if (launch.NextPlayReasonCode == "continue_stage")
            {
                reason = T("Tiếp tục từ chặng đang chơi.", "Continue from your current stage.");
            }
            else if (launch.NextPlayReasonCode == "increase_difficulty")
            {
                reason = T("Bạn đã mở mức này và có thể thử sức.", "You have unlocked this difficulty.");
            }
            Card(ClassroomSymbol.Map, NextPlayTitle, lesson, action, () => _open(launch),
                demo == null ? null : "Xem demo", demo == null ? null : () => _open(demo), reason);
        }

        private void BubbleSuggestion(BubbleNextAction advice, string bubbleTitle)
        {
            var play = new LessonLaunch("bubble", bubbleTitle, LearningMode.Challenge, bubbleLevel: advice.TargetLevel);
            string lesson = DescribeRound("bubble", bubbleTitle, advice.TargetLevel);
            var demo = new LessonLaunch("bubble", bubbleTitle, LearningMode.Demo, bubbleLevel: advice.TargetLevel);
            Card(ClassroomSymbol.Map, NextPlayTitle, lesson, advice.PlayLabel, () => _open(play),
                advice.IsDemo ? "Xem demo" : null, advice.IsDemo ? () => _open(demo) : null,
                GameLanguage.Text(advice.Summary) + "\n" + GameLanguage.Text(advice.Advice));
        }

        private void MapOutcomeCard(GameNotification item, string lessonName, LessonLaunch nextLesson, LessonLaunch suggestion)
        {
            string played = DescribeRound(item.LessonId, lessonName, item.Level);
            var challenge = new LessonLaunch(item.LessonId, lessonName, LearningMode.Challenge);
            if (item.IsCompleted)
            {
                string title = T("Chúc mừng bạn đã vượt màn!", "Well done on clearing the challenge!");
                if (nextLesson != null && nextLesson.LessonId == suggestion?.LessonId && nextLesson.Mode == suggestion.Mode &&
                    nextLesson.DifficultyLevel == suggestion.DifficultyLevel)
                {
                    Note(ClassroomSymbol.Trophy, Honey, title, played);
                    return;
                }
                string nextTitle = GameLanguage.Text(nextLesson?.Title);
                string detail = nextLesson == null ? played : played + T($"\nBài tiếp theo · {nextTitle}", $"\nNext lesson · {nextTitle}");
                string action = nextLesson?.ProgressionDemo == true ? T($"Xem minh họa {nextTitle}", $"Watch the {nextTitle} demo")
                    : nextLesson == null ? T("Mở lại bài", "Reopen lesson") : T("Mở bài tiếp theo", "Open next lesson");
                Card(ClassroomSymbol.Trophy, title, detail, action, () => _open(nextLesson ?? challenge), null, null);
            }
            else
            {
                string title = T("Ôn lại màn đã hết giờ", "Review a timed-out lesson");
                if (suggestion != null && suggestion.LessonId == item.LessonId && item.Level is int level &&
                    suggestion.DifficultyLevel == level)
                {
                    Note(ClassroomSymbol.Spark, Honey, title, played);
                    return;
                }
                var demo = new LessonLaunch(item.LessonId, lessonName, LearningMode.Demo);
                Card(ClassroomSymbol.Spark, title,
                    played + T("\nXem minh họa để ôn lại các bước, rồi mở thử thách.", "\nWatch the demo to review the steps, then open the challenge."),
                    T("Mở thử thách", "Open challenge"), () => _open(challenge), "Xem demo", () => _open(demo));
            }
        }

        internal static string DescribeRound(string lessonId, string lessonName, int? level)
        {
            string title = GameLanguage.Text(lessonName);
            return level is not int round ? title : ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SequentialStages => title + T($" · Chặng {round + 1}", $" · Stage {round + 1}"),
                ChallengeProgression.Kind.SelectableDifficulties => title + " · " +
                    GameLanguage.Text(BubbleNextAction.DifficultyName(BubbleNextAction.DifficultyKey(round))),
                _ => title
            };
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
            string secondary, Action alternate, string reason = null, bool authored = false)
        {
            var card = Plate(_cards, title, Color.white, Edge, 17);
            Vertical(card, 9, 14);
            CardHeading(card, icon, Honey, title);
            Label(card, _body, description, 17, localize: !authored).color = Muted;
            if (!string.IsNullOrEmpty(reason)) Label(card, _body, reason, 15).color = Muted;

            var actions = Rect(card, "Lesson actions");
            Horizontal(actions, 8);
            var button = TextButton(actions, _heading, primary, GameLanguage.Text(primary), Gold, open);
            if (alternate == null)
            {
                Width(button.transform, 180);
                return;
            }
            Flex(button.transform);
            Flex(TextButton(actions, _heading, secondary, GameLanguage.Text(secondary), Pale, alternate).transform);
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

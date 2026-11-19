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
        private TMP_Text _message;

        internal static NextActionsScreen Create(Transform parent, TMP_FontAsset heading, TMP_FontAsset body,
            Action close, Action<LessonLaunch> open, Action practice)
        {
            var host = Rect(parent, "Thông báo");
            Fill(host);
            var view = host.gameObject.AddComponent<NextActionsScreen>();
            view._heading = heading;
            view._body = body;
            view._open = open;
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

            var practiceCard = Plate(content, "Bubble practice", Paper, Edge, 17);
            Vertical(practiceCard, 9, 14);
            view.CardHeading(practiceCard, ClassroomSymbol.Spark, Tint, T("Bài luyện bổ trợ", "Extra practice"));
            var details = Label(practiceCard, body, T(
                "Tự chọn bài Bubble Sort hoặc nhận đề xuất từ AI.",
                "Choose a Bubble Sort exercise or get an AI recommendation."), 16);
            details.color = Muted;
            var actions = Rect(practiceCard, "Practice action");
            Horizontal(actions, 0);
            Width(TextButton(actions, heading, "Open adaptive practice",
                T("Mở bài luyện", "Open practice"), Pale, practice).transform, 180);
            view._dialog.Resize();
            return view;
        }

        private static string T(string vi, string en) => GameLanguage.IsEnglish ? en : vi;

        private void Update() => _dialog.Resize();

        internal void Show(LessonLaunch continuation, BubbleNextAction advice, string bubbleTitle, bool journeyComplete)
        {
            RemoveChildren(_cards);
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
                if (continuation == null && !hasAdvice)
                    Note(ClassroomSymbol.Bell, Tint, T("Bạn đã xem hết thông báo", "You're all caught up"),
                        GameLanguage.Text("Chưa có gợi ý mới. Chơi Bubble Sort để nhận gợi ý tiếp theo."));
            }
            _dialog.Resize(contentChanged: true);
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

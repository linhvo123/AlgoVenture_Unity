using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class NextActionsScreen : MonoBehaviour
    {
        private RectTransform _panel, _cards;
        private TMP_FontAsset _body;
        private Action _close;
        private Action<LessonLaunch> _open;
        private TMP_Text _message;

        internal static NextActionsScreen Create(Transform parent, TMP_FontAsset heading, TMP_FontAsset body,
            Action close, Action<LessonLaunch> open, Action practice)
        {
            var host = Rect(parent, "Thông báo");
            Fill(host);
            host.gameObject.AddComponent<Image>().color = new Color32(34, 23, 59, 150);
            var view = host.gameObject.AddComponent<NextActionsScreen>();
            view._body = body;
            view._close = close;
            view._open = open;
            view._panel = Outline(host, "Khung thông báo", Lilac, Ink, 3, radius: 24).rectTransform;
            Place(view._panel, .08f, .08f, .92f, .92f);
            Place(Text(view._panel, heading, "Thông báo", 30).rectTransform, .13f, .85f, .87f, .98f);
            var back = Action(view._panel, "Đóng thông báo", Pale, view._close);
            Place((RectTransform)back.transform, .88f, .87f, .98f, .96f);
            Fill(Text(back.transform, body, "×", 24).rectTransform);
            var practiceButton = Action(view._panel, "Open adaptive practice", Gold, practice);
            Place((RectTransform)practiceButton.transform, .06f, .74f, .94f, .83f);
            var practiceLabel = Text(practiceButton.transform, body,
                GameLanguage.IsEnglish ? "Extra practice · AI" : "Bài luyện bổ trợ · AI", 18, localize: false);
            practiceLabel.enableAutoSizing = true; practiceLabel.fontSizeMin = 13; practiceLabel.fontSizeMax = 18;
            Fill(practiceLabel.rectTransform, 4);
            view._cards = Rect(view._panel, "Gợi ý tiếp theo");
            Place(view._cards, .06f, .14f, .94f, .72f);
            view._message = Text(view._panel, body, "", 16);
            Place(view._message.rectTransform, .06f, .025f, .94f, .13f);
            return view;
        }

        internal void Show(LessonLaunch continuation, BubbleNextAction advice, string bubbleTitle, bool journeyComplete)
        {
            foreach (Transform child in _cards)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (journeyComplete)
            {
                Place(Text(_cards, _body, "Bạn đã hoàn thành hành trình. Bạn có thể chơi lại các màn để cải thiện kết quả.", 20)
                    .rectTransform, 0f, .57f, 1f, 1f);
                return;
            }
            bool hasAdvice = advice?.IsActionable == true;
            if (continuation != null)
                Card(0, "Tiếp tục hành trình", continuation.Title,
                    "Chơi tiếp", () => _open(continuation), null, null);
            if (hasAdvice)
            {
                bool hasReplay = advice.replay?.IsPlayable == true;
                var play = hasReplay ? advice.replay.ToLaunch(bubbleTitle)
                    : new LessonLaunch("bubble", bubbleTitle, LearningMode.Challenge, bubbleLevel: advice.TargetLevel);
                string playLabel = hasReplay ? "Chơi lại" : advice.PlayLabel;
                string detail = hasReplay
                    ? $"Đề Bubble mức {BubbleNextAction.DifficultyName(advice.replay.difficulty)} do AI thử nghiệm chọn."
                    : advice.Advice;
                var demo = new LessonLaunch("bubble", bubbleTitle, LearningMode.Demo, bubbleLevel: advice.TargetLevel);
                Card(continuation == null ? 0 : 1, "Gợi ý ôn Bubble", advice.Summary + "\n" + detail,
                    playLabel, () => _open(play),
                    advice.IsDemo ? "Xem demo" : null, advice.IsDemo ? () => _open(demo) : null);
            }
            if (continuation == null && !hasAdvice)
                Place(Text(_cards, _body, "Chưa có gợi ý mới. Chơi Bubble Sort để nhận gợi ý tiếp theo.", 20).rectTransform,
                    0f, .58f, 1f, .95f);
        }

        internal void SetMessage(string message) => _message.text = message ?? "";

        private void Card(int index, string title, string description, string primary, Action open,
            string secondary, Action alternate)
        {
            var card = Action(_cards, title, Color.white, open);
            float top = 1f - index * .52f;
            var rect = (RectTransform)card.transform;
            Place(rect, 0, top - .48f, 1, top);
            var heading = Text(rect, _body, title, 19, TextAlignmentOptions.MidlineLeft);
            heading.fontStyle = FontStyles.Bold;
            Place(heading.rectTransform, .04f, .73f, .96f, .97f);
            var detail = Text(rect, _body, description, 17, TextAlignmentOptions.MidlineLeft);
            detail.enableAutoSizing = true;
            detail.fontSizeMin = 12;
            detail.fontSizeMax = 17;
            Place(detail.rectTransform, .04f, .32f, .96f, .73f);
            AddAction(rect, primary, Gold, open, .04f, alternate != null ? .49f : .96f);
            if (alternate != null) AddAction(rect, secondary, Pale, alternate, .51f, .96f);
        }

        private void AddAction(RectTransform parent, string label, Color color, Action open, float left, float right)
        {
            var button = Action(parent, label, color, open);
            Place((RectTransform)button.transform, left, .08f, right, .31f);
            var text = Text(button.transform, _body, label, 16);
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 16;
            Fill(text.rectTransform, 2);
        }

        private static void Place(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(left, bottom);
            rect.anchorMax = new Vector2(right, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}

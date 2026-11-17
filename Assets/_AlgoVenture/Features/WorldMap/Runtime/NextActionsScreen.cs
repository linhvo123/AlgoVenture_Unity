using System;
using AlgoVenture.Core;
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
            Action close, Action<LessonLaunch> open)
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
            view._cards = Rect(view._panel, "Gợi ý tiếp theo");
            Place(view._cards, .06f, .14f, .94f, .82f);
            view._message = Text(view._panel, body, "", 16);
            Place(view._message.rectTransform, .06f, .025f, .94f, .13f);
            return view;
        }

        internal void Show(LessonLaunch unlocked, string unlockedBy, BubbleNextAction advice, string bubbleTitle)
        {
            foreach (Transform child in _cards)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            bool hasAdvice = advice?.IsActionable == true;
            if (unlocked != null)
                Card(0, "Bài mới đã mở", $"{unlocked.Title} – Dễ\nBạn đã vượt qua {unlockedBy}.",
                    "Chơi ngay", () => _open(unlocked), null, null);
            if (hasAdvice)
            {
                var mode = advice.IsDemo ? LearningMode.Demo : LearningMode.Challenge;
                Card(unlocked == null ? 0 : 1, advice.source == "ai" ? "Gợi ý AI thử nghiệm" : "Gợi ý luyện tiếp",
                    advice.Summary + "\n" + advice.Advice, advice.ActionLabel,
                    () => _open(new LessonLaunch("bubble", bubbleTitle, mode, bubbleLevel: advice.TargetLevel)),
                    advice.IsDemo ? advice.PlayLabel : null,
                    advice.IsDemo ? () => _open(new LessonLaunch("bubble", bubbleTitle, LearningMode.Challenge,
                        bubbleLevel: advice.TargetLevel)) : null);
            }
            if (unlocked == null && !hasAdvice)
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
            var detail = Text(rect, _body, description, 17, TextAlignmentOptions.MidlineLeft, localize: false);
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

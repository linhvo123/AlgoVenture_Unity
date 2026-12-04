using TMPro;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class TraversalRailMarker
    {
        private const float Height = 16;
        private const float Gap = 3;
        internal const float Clearance = Height + Gap;
        internal const float ArrivalStart = .65f;

        internal static Vector2 Above(Vector2 cardCenter, float cardHeight) =>
            cardCenter + Vector2.up * (cardHeight / 2 + Gap + Height / 2);

        internal static Vector2 Above(RectTransform card) => Above(card.anchoredPosition, card.rect.height);

        internal static void Follow(TMP_Text label, RectTransform card, Vector2? origin = null, float progress = 1)
        {
            label.gameObject.SetActive(card);
            if (!card) return;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(48, Height);
            Vector2 goal = Above(card);
            float amount = Mathf.SmoothStep(0, 1, progress);
            rect.anchoredPosition = Vector2.Lerp(origin ?? goal, goal, amount);
            label.alpha = origin.HasValue ? 1 : amount;
            rect.SetAsLastSibling();
        }
    }
}

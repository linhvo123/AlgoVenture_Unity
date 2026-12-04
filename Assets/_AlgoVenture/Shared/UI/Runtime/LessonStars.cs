using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    public sealed class LessonStars
    {
        private static readonly Sprite Full = Resources.Load<Sprite>("Bubble/icon-star");
        private static readonly Sprite Empty = Resources.Load<Sprite>("Bubble/icon-star-empty");
        private readonly Image[] _icons = new Image[3];

        public RectTransform Rect { get; }
        public int Earned { get; private set; }

        public LessonStars(Transform parent, string name, float gap)
        {
            Rect = ProfileUi.Rect(parent, name);
            for (int i = 0; i < _icons.Length; i++)
            {
                var icon = ProfileUi.Rect(Rect, $"Star {i + 1}");
                icon.anchorMin = new Vector2(i / 3f, 0);
                icon.anchorMax = new Vector2((i + 1) / 3f, 1);
                icon.offsetMin = new Vector2(gap / 2, 0);
                icon.offsetMax = new Vector2(-gap / 2, 0);
                var image = icon.gameObject.AddComponent<Image>();
                image.preserveAspect = true;
                image.raycastTarget = false;
                _icons[i] = image;
            }
            Set(0);
        }

        public void Set(int stars)
        {
            Earned = Mathf.Clamp(stars, 0, _icons.Length);
            for (int i = 0; i < _icons.Length; i++)
                _icons[i].sprite = i < Earned ? Full : Empty;
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    internal static class MatrixTileArt
    {
        internal const float Aspect = 104f / 96;
        internal static readonly Sprite Tile = Resources.Load<Sprite>("Bubble/tile");
        internal static readonly Sprite Visited = Resources.Load<Sprite>("Bubble/tile-correct");
        internal static readonly Sprite Waiting = Resources.Load<Sprite>("Bubble/tile-active");
        internal static readonly Sprite Slot = Resources.Load<Sprite>("Insertion/slot");
        internal static readonly Sprite Outline = Resources.Load<Sprite>("Selection/tile-outline");
        internal static readonly Sprite Start = Resources.Load<Sprite>("Bubble/icon-play");
        internal static readonly Sprite Goal = Resources.Load<Sprite>("Graph/finish-flag");
        internal static readonly Color32 WallColor = new Color32(79, 68, 119, 170);
        internal static readonly Color32 WallText = new Color32(74, 56, 111, 255);
        internal static readonly Color32 RailColor = new Color32(91, 73, 156, 155);
        internal static readonly Color32 PathColor = new Color32(55, 137, 108, 255);

        internal static void PlaceMarker(RectTransform icon, float size, bool left = false) =>
            BubbleLessonView.Center(icon, size * (left ? -.27f : .27f), size * .29f, size * .25f, size * .25f);

        internal static void PlacePath(Image image, RectTransform from, RectTransform to, float thickness, float offset = 0)
        {
            var line = image.rectTransform;
            Vector2 start = line.parent.InverseTransformPoint(from.TransformPoint(from.rect.center));
            Vector2 end = line.parent.InverseTransformPoint(to.TransformPoint(to.rect.center));
            Vector2 direction = end - start;
            BubbleLessonView.Center(line, 0, 0, direction.magnitude, thickness);
            line.localPosition = (start + end) / 2 + Vector2.Perpendicular(direction.normalized) * offset;
            line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }
    }
}

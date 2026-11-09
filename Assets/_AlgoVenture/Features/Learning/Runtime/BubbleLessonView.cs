using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleLessonView
    {
        internal const string ChallengeInstruction = "Xếp số từ bé đến lớn, từ trái sang phải.";
        internal const float ActionLabelSize = 18;
        internal const float DemoFooterInset = 164;
        internal const float DemoNumberSize = 46;
        internal static readonly Color32 DropHighlight = new Color32(107, 69, 188, 255);
        private static readonly Color32 Ink = new Color32(23, 20, 34, 255);
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly TMP_FontAsset _heading;
        private readonly TMP_FontAsset _body;
        internal RectTransform Stage { get; }

        internal BubbleLessonView(RectTransform parent, TMP_FontAsset heading, TMP_FontAsset body, string lesson = "Bubble")
        {
            _heading = heading;
            _body = body ? body : heading;
            var backdrop = Rect(parent, lesson + " Background");
            Stretch(backdrop);
            var color = backdrop.gameObject.AddComponent<Image>();
            color.color = new Color32(145, 145, 255, 255);
            color.raycastTarget = false;
            Stage = Rect(backdrop, lesson + " Stage");
        }

        internal static RectTransform Rect(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static void Box(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static void Center(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static float TileSize(float width, float height, int count, bool compact, bool demo, out float gap)
        {
            gap = compact ? (demo ? 5 : 6) : demo ? 18 : 24;
            float margin = compact ? (demo ? 10 : 16) : 28;
            float limit = demo ? 112 : height < 500 ? 90 : 160;
            return Mathf.Min(limit, (width - 2 * margin - (count - 1) * gap) / Mathf.Max(1, count));
        }

        internal static float NarrationSize(bool compact, float height) => compact ? 15 : height < 620 ? 17 : 21;
        internal static float InstructionSize(bool compact) => compact ? 14 : 16;
        internal static RectTransform RectOf(Button button) => (RectTransform)button.transform;
        internal static TextMeshProUGUI Label(Button button) => button.GetComponentInChildren<TextMeshProUGUI>(true);

        internal static void CenterButtonContent(Button button, Image icon, float iconSize)
        {
            const float gap = 7;
            var label = Label(button);
            label.rectTransform.offsetMin = new Vector2(5 + iconSize + gap, 5);
            Center(icon.rectTransform, -(label.preferredWidth + gap) / 2, 2.5f, iconSize, iconSize);
        }

        internal void LayoutDemoFooter(RectTransform footer, bool compact, TextMeshProUGUI stats,
            TextMeshProUGUI complexity, TextMeshProUGUI position, Image track, Button previous, Button play,
            Button next, Button speed)
        {
            float width = Mathf.Min(600, Stage.rect.width - 32);
            Box(footer, (Stage.rect.width - width) / 2, Stage.rect.height - DemoFooterInset, width, 150);
            stats.fontSize = complexity.fontSize = compact ? 11 : 14;
            Box(stats.rectTransform, 0, 0, width / 2, 24);
            Box(complexity.rectTransform, width / 2, 0, width / 2, 24);
            Box(RectOf(previous), 0, 30, 60, 60);
            Box(RectOf(play), 70, 28, width - 140, 64);
            Box(RectOf(next), width - 60, 30, 60, 60);
            Label(play).fontSize = compact ? 20 : 21;
            foreach (var button in new[] { previous, next })
                Center((RectTransform)button.transform.Find("Icon"), 0, 2.5f, 28, 28);
            Box(position.rectTransform, 0, 106, 58, 36);
            Box(track.rectTransform, 58, 118, width - 126, 12);
            Box(RectOf(speed), width - 58, 99, 58, 50);
            Label(speed).fontSize = 18;
        }

        internal static void RenderDemoProgress(Image track, Image fill, float fraction)
        {
            var rect = track.rectTransform;
            fill.gameObject.SetActive(fraction > 0);
            Box(fill.rectTransform, rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.rect.width * fraction, rect.rect.height);
        }

        internal Sprite Sprite(string name)
        {
            if (!_sprites.TryGetValue(name, out var sprite))
            {
                sprite = Resources.Load<Sprite>("Bubble/" + name);
                if (!sprite) throw new InvalidOperationException("Missing Bubble sprite: " + name);
                _sprites.Add(name, sprite);
            }
            return sprite;
        }

        internal Image Art(Transform parent, string name, string sprite, bool sliced = false)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = Sprite(sprite);
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        internal static Image TileDecoration(Transform parent, string name, Sprite sprite)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            Stretch(image.rectTransform);
            return image;
        }

        internal static Image FocusCorners(Transform parent, Sprite sprite, float size)
        {
            var image = TileDecoration(parent, "Focus corners", sprite);
            image.type = Image.Type.Sliced;
            image.fillCenter = false;
            image.pixelsPerUnitMultiplier = sprite.border.x / size;
            return image;
        }

        internal static void PlaceHighlight(Image highlight, Transform tile, float outset)
        {
            if (tile)
            {
                var rect = highlight.rectTransform;
                if (rect.parent != tile) rect.SetParent(tile, false);
                rect.offsetMin = Vector2.one * -outset;
                rect.offsetMax = Vector2.one * outset;
            }
            highlight.gameObject.SetActive(tile != null);
        }

        internal TextMeshProUGUI Text(Transform parent, string name, string value, float size, bool heading = false)
        {
            var label = Rect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = heading ? _heading : _body;
            label.fontSize = size;
            label.color = Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.text = value;
            return label;
        }

        internal Button Action(Transform parent, string name, string label, string icon, Action action)
        {
            var art = Art(parent, name, "button", true);
            art.raycastTarget = true;
            var button = art.gameObject.AddComponent<Button>();
            button.targetGraphic = art;
            if (icon != null)
            {
                var iconImage = Art(art.transform, "Icon", icon);
                iconImage.preserveAspect = true;
                Center(iconImage.rectTransform, 0, 2, 23, 23);
            }
            if (label != null)
            {
                var text = Text(art.transform, "Label", label, 16, true);
                Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(5, 5);
                text.rectTransform.offsetMax = new Vector2(-5, 0);
            }
            button.onClick.AddListener(() => action());
            return button;
        }
    }
}

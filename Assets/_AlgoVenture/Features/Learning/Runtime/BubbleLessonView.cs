using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleLessonView
    {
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

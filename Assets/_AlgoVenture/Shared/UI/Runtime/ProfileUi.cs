using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    public static class ProfileUi
    {
        public static readonly Color32 Ink = new Color32(54, 40, 77, 255);
        public static readonly Color32 Plum = new Color32(101, 69, 131, 255);
        public static readonly Color32 Pale = new Color32(242, 233, 255, 255);
        public static readonly Color32 Lilac = new Color32(226, 214, 255, 255);
        public static readonly Color32 Gold = new Color32(255, 219, 59, 255);
        public static readonly Color32 Green = new Color32(60, 207, 133, 255);
        private const float SourceRadius = 64;
        private static Sprite _rounded, _circle;

        public static RectTransform Rect(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        public static void Fill(RectTransform rect, float inset = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * inset;
            rect.offsetMax = Vector2.one * -inset;
        }

        public static Canvas AddMobileModalCanvas(RectTransform overlay)
        {
            if (!UnityEngine.Device.Application.isMobilePlatform) return null;
            var parentCanvas = overlay.GetComponentInParent<Canvas>(includeInactive: true);
            if (!parentCanvas) return null;
            var root = parentCanvas.rootCanvas;
            overlay.gameObject.AddComponent<Canvas>();
            overlay.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            FitMobileModal(overlay, root);
            return root;
        }

        // Giữ lớp phủ thuộc trang của nó, đồng thời để lớp phủ che Canvas phía trên cả trang lẫn thanh thẻ.
        public static Vector2 FitMobileModal(RectTransform overlay, Canvas root)
        {
            if (!root || overlay.parent is not RectTransform parent) return overlay.rect.size;
            if (overlay.TryGetComponent<Canvas>(out var layer) && (!layer.overrideSorting || layer.sortingOrder <= root.sortingOrder))
            {
                var parentCanvas = parent.GetComponentInParent<Canvas>(includeInactive: true);
                layer.overrideSorting = true;
                layer.sortingLayerID = root.sortingLayerID;
                layer.sortingOrder = Mathf.Max(root.sortingOrder, parentCanvas ? parentCanvas.sortingOrder : 0) + 10;
            }
            var viewport = (RectTransform)root.transform;
            Vector2 min = parent.InverseTransformPoint(viewport.TransformPoint(viewport.rect.min));
            Vector2 max = parent.InverseTransformPoint(viewport.TransformPoint(viewport.rect.max));
            Vector2 offsetMin = min - parent.rect.min;
            Vector2 offsetMax = max - parent.rect.max;
            if (overlay.offsetMin != offsetMin) overlay.offsetMin = offsetMin;
            if (overlay.offsetMax != offsetMax) overlay.offsetMax = offsetMax;

            // Giới hạn kích thước thẻ đối xứng quanh tâm màn hình để thẻ nằm trong vùng an toàn.
            var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, overlay.TransformPoint(overlay.rect.center));
            Rect safe = UnityEngine.Device.Screen.safeArea;
            Vector2 half = Vector2.Min(center - safe.min, safe.max - center);
            if (half.x <= 0 || half.y <= 0 ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, center + half, camera, out var edge))
                return overlay.rect.size;
            return Vector2.Min(overlay.rect.size, 2 * (edge - overlay.rect.center));
        }

        public static Image Surface(Transform parent, string name, Color color, bool circle = false, float radius = 14)
        {
            var image = MobileUiImage.Add(Rect(parent, name).gameObject);
            image.sprite = circle ? Circle() : Rounded();
            image.type = circle ? Image.Type.Simple : Image.Type.Sliced;
            if (!circle) SetRadius(image, radius);
            image.color = color;
            image.raycastTarget = false;
            if (image is MobileUiImage mobile) mobile.Surface(circle, radius);
            return image;
        }

        public static void SetRadius(Image image, float radius)
        {
            image.pixelsPerUnitMultiplier = SourceRadius / radius;
            if (image is MobileUiImage mobile) mobile.Radius(radius);
        }

        public static Image Outline(Transform parent, string name, Color fill, Color border, float inset,
            float radius = 14, bool circle = false, float highlight = 0)
        {
            var outline = Surface(parent, name, border, circle, radius);
            float innerRadius = Mathf.Max(1, radius - inset);
            if (highlight > 0)
                Fill(Surface(outline.transform, "Top highlight", Color.Lerp(fill, Color.white, .6f), circle, innerRadius).rectTransform, inset);
            var face = Surface(outline.transform, "Fill", fill, circle, innerRadius).rectTransform;
            Fill(face, inset);
            face.offsetMax += Vector2.down * highlight;
            return outline;
        }

        public static void Depth(Image image, Color color, float distance)
        {
            var shadow = image.gameObject.AddComponent<Shadow>();
            shadow.effectColor = color;
            shadow.effectDistance = Vector2.down * distance;
        }

        public static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, string value, float size,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center, bool localize = true)
        {
            var text = Rect(parent, "Text").gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = Ink;
            text.alignment = alignment;
            text.raycastTarget = false;
            if (localize) AlgoVenture.UI.LocalizedText.Bind(text);
            return text;
        }

        public static RawImage Art(Transform parent, string name, string asset)
        {
            var image = Rect(parent, name).gameObject.AddComponent<RawImage>();
            if (asset != null) image.texture = Texture(asset);
            image.raycastTarget = false;
            return image;
        }

        public static Button Action(Transform parent, string name, Color fill, Action run, bool visible = true,
            bool circle = false, bool raised = true)
        {
            bool primary = fill == (Color)Gold;
            var image = visible
                ? Outline(parent, name, fill, primary ? Ink : Plum, 2, radius: 13, circle: circle, highlight: raised && !circle ? 2 : 0)
                : Surface(parent, name, fill);
            if (visible && raised)
                Depth(image, primary ? new Color32(174, 130, 39, 255) : new Color32(173, 141, 206, 255), primary ? 4 : 3);
            image.raycastTarget = true;
            image.canvasRenderer.cullTransparentMesh = false;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => run());
            return button;
        }

        public static Texture2D Texture(string name) => Resources.Load<Texture2D>("Profile/" + name);

        private static Sprite Rounded() => _rounded ? _rounded : (_rounded = MakeSprite("rounded", Vector4.one * SourceRadius));
        private static Sprite Circle() => _circle ? _circle : (_circle = MakeSprite("circle", Vector4.zero));

        private static Sprite MakeSprite(string name, Vector4 border)
        {
            var texture = Texture(name);
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one / 2,
                100, 0, SpriteMeshType.FullRect, border);
        }
    }

    public static class LessonIconButton
    {
        public const float StandardSize = 50;
        public const float TouchSize = 56;

        public static Button Create(Transform parent, string name, string icon, Action click)
        {
            var root = ProfileUi.Rect(parent, name).gameObject;
            root.AddComponent<Image>();
            var button = root.AddComponent<Button>();
            Apply(button, icon);
            if (click != null) button.onClick.AddListener(() => click());
            return button;
        }

        public static void Apply(Button button, string icon, Image glyph = null)
        {
            var face = button.GetComponent<Image>();
            face.sprite = Resources.Load<Sprite>("Bubble/button");
            face.type = Image.Type.Sliced;
            face.color = Color.white;
            face.preserveAspect = false;
            face.raycastTarget = true;
            button.targetGraphic = face;

            if (string.IsNullOrEmpty(icon)) return;
            if (!glyph) glyph = ProfileUi.Rect(button.transform, "Icon").gameObject.AddComponent<Image>();
            glyph.sprite = Resources.Load<Sprite>("Bubble/" + icon);
            glyph.color = Color.white;
            glyph.preserveAspect = true;
            glyph.raycastTarget = false;
            var rect = glyph.rectTransform;
            var half = Vector2.one * (27f / (2 * StandardSize));
            var center = new Vector2(.5f, .5f + 2f / StandardSize);
            rect.anchorMin = center - half;
            rect.anchorMax = center + half;
            rect.pivot = Vector2.one * .5f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        public static void FitArtwork(Button button, float size)
        {
            if (size <= 0) return;
            float multiplier = StandardSize / size;
            if (!Mathf.Approximately(button.image.pixelsPerUnitMultiplier, multiplier))
                button.image.pixelsPerUnitMultiplier = multiplier;
        }

        public static void Place(Button button, float x, float y, float size)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = Vector2.one * size;
            FitArtwork(button, size);
        }
    }
}

using System;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class WorldMapDialog
    {
        private const float HeaderHeight = 76;
        private readonly RectTransform _host, _frame;
        private readonly Canvas _canvas;
        private readonly Canvas _mobileModalRoot;
        private readonly UnityEngine.UI.ScrollRect _scroll;
        private readonly float _maxWidth, _maxHeight;
        private readonly bool _fitContent;
        private Vector2 _size;
        private float _scale;

        internal RectTransform Content { get; }

        internal WorldMapDialog(RectTransform host, string title, ClassroomSymbol icon, TMP_FontAsset heading,
            string closeName, Action close, float maxWidth, float maxHeight, bool fitContent = false, bool localizeTitle = false)
        {
            _host = host;
            _canvas = host.GetComponentInParent<Canvas>()?.rootCanvas;
            _maxWidth = maxWidth;
            _maxHeight = maxHeight;
            _fitContent = fitContent;
            host.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(34, 23, 59, 156);
            _mobileModalRoot = AddMobileModalCanvas(host);

            _frame = Plate(host, "Dialog frame", Lilac, Ink, 26, raised: true);
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = Vector2.one * .5f;
            _frame.anchoredPosition = Vector2.zero;
            var header = Plate(_frame, "Dialog header", Tint, Edge, 19);
            header.anchorMin = Vector2.up;
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(.5f, 1);
            header.sizeDelta = new Vector2(-16, HeaderHeight);
            header.anchoredPosition = new Vector2(0, -8);
            var toolbar = Horizontal(header, 12, 12);
            toolbar.childAlignment = TextAnchor.MiddleLeft;
            Badge(header, icon, Gold, Ink, 44);
            var caption = Label(header, heading, title, 28, bold: true, localize: localizeTitle);
            Flex(caption.transform);
            Height(caption.transform, 46);
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 17;
            caption.fontSizeMax = 28;

            var closeButton = LessonIconButton.Create(header, closeName, "icon-close", close);
            Width(closeButton.transform, 46);
            Height(closeButton.transform, 46);
            LessonIconButton.FitArtwork(closeButton, 46);

            var scrollRoot = Rect(_frame, "Dialog scroll");
            Fill(scrollRoot);
            scrollRoot.offsetMin = new Vector2(18, 12);
            scrollRoot.offsetMax = new Vector2(-18, -HeaderHeight - 20);
            var viewport = Rect(scrollRoot, "Dialog viewport");
            Fill(viewport);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var hit = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            hit.color = Color.clear;
            hit.canvasRenderer.cullTransparentMesh = false;

            Content = Rect(viewport, "Dialog content");
            Content.anchorMin = Vector2.up;
            Content.anchorMax = Vector2.one;
            Content.pivot = new Vector2(.5f, 1);
            Content.sizeDelta = Vector2.zero;
            Content.anchoredPosition = Vector2.zero;
            Vertical(Content, 12).padding = new RectOffset(0, 0, 0, 6);
            Content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit =
                UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            _scroll = scrollRoot.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = Content;
            _scroll.horizontal = false;
            _scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 34;

            var track = Surface(scrollRoot, "Scroll track", Tint, radius: 3);
            track.raycastTarget = true;
            var rail = track.rectTransform;
            rail.anchorMin = Vector2.right;
            rail.anchorMax = Vector2.one;
            rail.pivot = new Vector2(0, .5f);
            rail.sizeDelta = new Vector2(6, 0);
            rail.anchoredPosition = new Vector2(5, 0);
            var slide = Rect(rail, "Sliding area");
            Fill(slide);
            var handle = Surface(slide, "Scroll handle", Plum, radius: 3);
            Fill(handle.rectTransform);
            var scrollbar = rail.gameObject.AddComponent<UnityEngine.UI.Scrollbar>();
            scrollbar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handle;
            scrollbar.handleRect = handle.rectTransform;
            _scroll.verticalScrollbar = scrollbar;
            _scroll.verticalScrollbarVisibility = UnityEngine.UI.ScrollRect.ScrollbarVisibility.AutoHide;
        }

        internal void Resize(bool contentChanged = false)
        {
            Vector2 size = FitMobileModal(_host, _mobileModalRoot);
            if (size.x <= 0 || size.y <= 0) return;

            float canvasScale = _canvas ? _canvas.scaleFactor : 1;
            Vector2 pixels = size * canvasScale;
            bool portrait = pixels.x < pixels.y * .85f;
            float density = portrait ? Mathf.Max(.9f, pixels.x / 430) :
                Mathf.Max(.8f, Mathf.Min(pixels.x / 1120, pixels.y / 720));
            density = Mathf.Min(density, pixels.x / 375, pixels.y / 420);
            float scale = density / canvasScale;
            if (size == _size && Mathf.Approximately(scale, _scale) && (!contentChanged || !_fitContent)) return;
            _size = size;
            _scale = scale;

            Vector2 available = size / scale;
            float width = Mathf.Min(_maxWidth, available.x - 24);
            float height = Mathf.Min(_maxHeight, available.y - 32);
            _frame.localScale = Vector3.one * scale;
            _frame.sizeDelta = new Vector2(width, height);
            if (_fitContent)
            {
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(Content);
                float preferred = UnityEngine.UI.LayoutUtility.GetPreferredHeight(Content);
                _frame.sizeDelta = new Vector2(width, Mathf.Min(height, HeaderHeight + 33 + preferred));
            }
        }

        internal void ScrollToTop()
        {
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(Content);
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = 1;
        }

        internal static TMP_Text Label(Transform parent, TMP_FontAsset font, string value, float size,
            bool bold = false, bool localize = false)
        {
            var text = Text(parent, font, value, size, TextAlignmentOptions.MidlineLeft, localize);
            if (bold) text.fontStyle = FontStyles.Bold;
            text.richText = false;
            return text;
        }

        internal static UnityEngine.UI.Button TextButton(Transform parent, TMP_FontAsset font, string name,
            string title, Color color, Action run)
        {
            var button = ProfileUi.Action(parent, name, color, run);
            var label = Text(button.transform, font, title, 16, localize: false);
            label.richText = false;
            label.fontStyle = FontStyles.Bold;
            label.enableAutoSizing = true;
            label.fontSizeMin = 12;
            label.fontSizeMax = 16;
            Fill(label.rectTransform, 6);
            Height(button.transform, 44);
            return button;
        }

        internal static void RemoveChildren(Transform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }
}

using System;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ClassroomView
    {
        internal static readonly Color32 Ground = new(145, 145, 255, 255);
        internal static readonly Color32 Paper = new(246, 240, 255, 255);
        internal static readonly Color32 Dark = new(54, 40, 77, 255);
        internal static readonly Color32 Muted = new(82, 61, 111, 255);
        internal static readonly Color32 Purple = new(88, 64, 120, 255);
        internal static readonly Color32 Tint = new(204, 182, 239, 255);
        internal static readonly Color32 Edge = new(106, 78, 146, 255);
        internal static readonly Color32 Sunshine = new(255, 219, 59, 255);
        internal static readonly Color32 Honey = new(255, 244, 192, 255);
        internal static readonly Color32 Leaf = new(227, 247, 235, 255);
        internal static readonly Color32 Forest = new(23, 103, 73, 255);
        internal static readonly Color32 Rose = new(255, 233, 240, 255);
        internal static readonly Color32 Berry = new(144, 43, 75, 255);
        private static readonly Color32 Window = new(226, 214, 255, 255);
        private static readonly Color32 WindowRim = new(164, 140, 204, 255);
        private const float WindowMax = 1216;
        private const float ToolbarHeight = 80;
        private const float Touch = 58;

        private readonly TMP_FontAsset _heading, _body;
        private readonly Texture2D _studyFox;
        private readonly Canvas _canvas;
        private readonly RectTransform _safe, _frame, _bar, _footer;
        private readonly UnityEngine.UI.HorizontalLayoutGroup _barLayout, _footerLayout;
        private readonly UnityEngine.UI.VerticalLayoutGroup _contentLayout;
        private readonly UnityEngine.UI.LayoutElement _contentMinimum;
        private readonly UnityEngine.UI.ScrollRect _scroll;
        private Vector2 _size;
        private float _scale;

        internal RectTransform Content { get; }
        internal bool Narrow { get; private set; }
        internal bool Short { get; private set; }
        internal System.Threading.Tasks.Task<int?> ChooseDifficulty(AlgoVenture.Core.ProgressService progress, string lessonId) =>
            ChallengeDifficultyPicker.ChooseAsync(_safe, progress, lessonId, _heading, _body);

        internal float ScrollPosition => Content.rect.height <= _scroll.viewport.rect.height + .5f
            ? 1
            : _scroll.verticalNormalizedPosition;

        internal ClassroomView(RectTransform host, TMP_FontAsset heading, TMP_FontAsset body, bool parentAlreadyInset)
        {
            _heading = heading;
            _body = body;
            _studyFox = Resources.Load<Texture2D>("Classroom/fox-studying");
            _canvas = host.GetComponentInParent<Canvas>()?.rootCanvas;
            _safe = Rect(host, "Classroom safe area");
            Fill(_safe);
            if (!parentAlreadyInset) _safe.gameObject.AddComponent<AlgoVenture.UI.SafeArea>();
            _frame = Rect(_safe, "Classroom frame");
            BuildFrame(_frame);
            Vertical(_frame, 0);

            _bar = Strip(_frame, "Classroom toolbar", below: true);
            Height(_bar, ToolbarHeight);
            _barLayout = Horizontal(_bar, 10);
            _barLayout.childAlignment = TextAnchor.MiddleCenter;

            var scrollRoot = Rect(_frame, "Classroom scroll");
            scrollRoot.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1;
            var viewport = Rect(scrollRoot, "Classroom viewport");
            Fill(viewport);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var hit = viewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            hit.color = Color.clear;
            hit.canvasRenderer.cullTransparentMesh = false;
            Content = Rect(viewport, "Classroom content");
            Content.anchorMin = Vector2.up;
            Content.anchorMax = Vector2.one;
            Content.pivot = new Vector2(.5f, 1);
            Content.sizeDelta = Vector2.zero;
            Content.anchoredPosition = Vector2.zero;
            _contentLayout = Vertical(Content, 16);
            _contentMinimum = Element(Content);
            Content.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>().verticalFit =
                UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

            _scroll = scrollRoot.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = Content;
            _scroll.horizontal = false;
            _scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 36;

            _footer = Strip(_frame, "Classroom footer", below: false);
            Height(_footer, 78);
            _footerLayout = Horizontal(_footer, 9);
            _footerLayout.childAlignment = TextAnchor.MiddleCenter;
            _footer.gameObject.SetActive(false);
            Resize(out _);
        }

        // Giữ cấu hình Canvas của bản đồ. Chỉ phần nội dung lớp học co giãn trong vùng an toàn.
        internal bool Resize(out float scrollPosition)
        {
            scrollPosition = 1;
            float canvasScale = _canvas ? _canvas.scaleFactor : 1;
            Vector2 size = _safe.rect.size;
            if (size.x <= 0 || size.y <= 0 || canvasScale <= 0) return false;
            float pixels = Screen.width, height = Mathf.Max(1, Screen.height);
            bool portrait = pixels / height < .83f;
            float density = portrait ? Mathf.Max(.76f, pixels / 438f) :
                Mathf.Max(.8f, Mathf.Min(pixels / 1440f, height / 810f));
            float scale = density / canvasScale;
            if (_size == size && Mathf.Approximately(_scale, scale)) return false;
            scrollPosition = ScrollPosition;
            _size = size;
            _scale = scale;
            Vector2 available = size / scale;
            bool narrow = available.x < 760, shortView = available.y < 560;
            bool changed = Narrow != narrow || Short != shortView;
            Narrow = narrow;
            Short = shortView;
            float margin = Narrow || Short ? 10 : 24;
            _frame.sizeDelta = new Vector2(Mathf.Max(1, Mathf.Min(WindowMax, available.x - 2 * margin)),
                Mathf.Max(1, available.y - 2 * margin - 8));
            _frame.anchoredPosition = Vector2.up * (4 * scale);
            _frame.localScale = Vector3.one * scale;
            int inset = Narrow ? 16 : 28;
            _barLayout.padding = new RectOffset(inset, inset, 8, 10);
            _footerLayout.padding = new RectOffset(inset, inset, 7, 11);
            _contentLayout.padding = new RectOffset(inset, inset, Short ? 14 : Narrow ? 18 : 24, 24);
            if (_contentLayout.childAlignment == TextAnchor.MiddleCenter) CenterBody();
            return changed;
        }

        internal void Begin(Action back, bool busy, Action refresh)
        {
            ClearChildren(_bar, "Rule");
            ClearChildren(_footer, "Rule");
            ClearChildren(Content);
            _footer.gameObject.SetActive(false);
            _contentLayout.childAlignment = TextAnchor.UpperLeft;
            _contentMinimum.minHeight = -1;

            if (back != null)
            {
                var backButton = NavigationButton(_bar, "Classroom back", "icon-back", back);
                backButton.interactable = !busy;
            }
            else Width(Rect(_bar, "Toolbar spacer"), NavigationSize);

            var heading = Rect(_bar, "Classroom heading");
            Flex(heading);
            Horizontal(heading, 8).childAlignment = TextAnchor.MiddleCenter;
            var book = ClassroomGlyph.Add(heading, ClassroomSymbol.Book, Dark);
            Width(book, 26);
            Height(book, 26);
            Label(heading, "Lớp học", Narrow ? 27 : 32, true, Dark, align: TextAlignmentOptions.Center);

            if (refresh != null)
            {
                var reload = NavigationButton(_bar, "Refresh classroom", "icon-replay", refresh);
                reload.interactable = !busy;
            }
            else Width(Rect(_bar, "Toolbar spacer"), NavigationSize);
        }

        private static float NavigationSize => UnityEngine.Device.Application.isMobilePlatform ?
            LessonIconButton.TouchSize : LessonIconButton.StandardSize;

        private static UnityEngine.UI.Button NavigationButton(Transform parent, string name, string icon, Action click)
        {
            var button = LessonIconButton.Create(parent, name, icon, click);
            float size = NavigationSize;
            Width(button.transform, size);
            Height(button.transform, size);
            LessonIconButton.FitArtwork(button, size);
            return button;
        }

        internal void End(float position)
        {
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(_frame);
            _scroll.StopMovement();
            _scroll.verticalNormalizedPosition = Mathf.Clamp01(position);
        }

        internal void CenterBody()
        {
            _contentLayout.childAlignment = TextAnchor.MiddleCenter;
            _contentMinimum.minHeight = Mathf.Max(0, _frame.sizeDelta.y - ToolbarHeight);
        }

        internal RectTransform NavigationRow(string label, Action previous, Action next, bool inline = false)
        {
            var row = _footer;
            if (inline)
            {
                row = Rect(Content, "Quiz question navigation");
                Horizontal(row, 9).childAlignment = TextAnchor.MiddleCenter;
            }
            else row.gameObject.SetActive(true);
            if (label == null) return row;
            var left = NavigationButton(row, "Previous", "icon-previous", previous);
            var count = Label(row, label, 20, true, Purple, localize: false, align: TextAlignmentOptions.Center);
            var right = NavigationButton(row, "Next", "icon-next", next);
            Width(count.transform, Narrow ? 62 : 86);
            left.interactable = previous != null;
            right.interactable = next != null;
            return row;
        }

        internal RectTransform Chapter(Transform parent, string section, string title, string description,
            ClassroomSymbol symbol, bool authoredTitle = false)
        {
            var chapter = Plate(parent, "Classroom chapter", Tint, Dark, 20, raised: true);
            Horizontal(chapter, Narrow ? 12 : 18, Narrow ? 14 : 20).childAlignment = TextAnchor.MiddleLeft;
            Badge(chapter, symbol, Sunshine, Dark, Narrow ? 50 : 66);
            var copy = Rect(chapter, "Chapter heading");
            Flex(copy);
            Vertical(copy, 4);
            if (!string.IsNullOrEmpty(section))
                Label(copy, section, 18, true, Purple);
            Label(copy, title, Narrow ? 28 : 36, true, Dark, !authoredTitle);
            if (!string.IsNullOrWhiteSpace(description))
                Label(copy, description, 20, false, Muted, localize: false);
            return chapter;
        }

        internal void StudyIllustration(Transform parent)
        {
            float height = Short ? 136 : Narrow ? 200 : 250;
            var art = Rect(parent, "Study illustration");
            Height(art, height + 10);
            var disc = Outline(art, "Illustration disc", Honey, Sunshine, 4, circle: true);
            Center(disc.rectTransform, height * .76f);
            disc.rectTransform.anchoredPosition = new Vector2(0, height * -.06f);
            Stamp(art, new Vector2(.5f, .5f), new Vector2(height * -.59f, height * .17f), 27, Purple);
            Stamp(art, new Vector2(.5f, .5f), new Vector2(height * .57f, height * .28f), 36, Dark);
            Stamp(art, new Vector2(.5f, .5f), new Vector2(height * .62f, height * -.22f), 17, Purple);
            if (_studyFox)
            {
                var image = Rect(art, "Fox studying").gameObject.AddComponent<UnityEngine.UI.RawImage>();
                image.texture = _studyFox;
                image.raycastTarget = false;
                Center(image.rectTransform, height);
                image.rectTransform.sizeDelta = new Vector2(height * _studyFox.width / _studyFox.height, height);
            }
            else Center(ClassroomGlyph.Add(art, ClassroomSymbol.Book, Purple), height * .4f);
        }

        internal static RectTransform Centered(Transform parent, string name, int width, int spacing = 16)
        {
            var row = Rect(parent, name);
            Horizontal(row, 0).childAlignment = TextAnchor.UpperCenter;
            var column = Rect(row, "Centered content");
            var size = Element(column);
            size.minWidth = 0;
            size.preferredWidth = width;
            size.flexibleWidth = 0;
            Vertical(column, spacing);
            return column;
        }

        internal RectTransform Panel(Transform parent, string name, int padding = 20, int spacing = 10, Color? background = null)
        {
            var panel = Plate(parent, name, background ?? Paper, Edge, 20, raised: true);
            Vertical(panel, spacing, padding);
            return panel;
        }

        internal void State(Transform parent, ClassroomSymbol symbol, string title, string description,
            Color? background = null)
        {
            var card = Panel(parent, "Classroom state", Short ? 14 : Narrow ? 18 : 25, 8, background);
            var layout = card.GetComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandWidth = false;
            Badge(card, symbol, Tint, Purple, Short ? 48 : 60);
            Label(card, title, Narrow ? 23 : Short ? 25 : 29, true, Dark, align: TextAlignmentOptions.Center);
            if (!string.IsNullOrEmpty(description))
                Label(card, description, 20, false, Muted, align: TextAlignmentOptions.Center);
        }

        internal RectTransform Record(Transform parent, string name, ClassroomSymbol symbol, Color badge,
            Color accent, string title, Action open = null, bool authored = true, bool interactable = true)
        {
            var face = Plate(parent, name, Paper, Dark, 18, raised: true);
            var row = Horizontal(face.transform, Narrow ? 11 : 16, Narrow ? 13 : 16);
            row.childAlignment = TextAnchor.MiddleLeft;
            Badge(face.transform, symbol, badge, accent, Narrow ? 48 : 56);
            var copy = Rect(face.transform, "Record copy");
            Flex(copy);
            Vertical(copy, 5);
            Label(copy, title, Narrow ? 24 : 28, true, Dark, !authored);
            if (open != null)
            {
                Clickable(face, open).interactable = interactable;
                Badge(face, ClassroomSymbol.Next, Sunshine, Dark, Narrow ? 38 : 44);
            }
            return copy;
        }

        internal void Notice(Transform parent, string message, bool error)
        {
            var face = Plate(parent, "Classroom notice", error ? Rose : Tint, error ? Rose : Edge, 14);
            var row = Horizontal(face.transform, 10, 12);
            row.childAlignment = TextAnchor.MiddleLeft;
            var glyph = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Info, error ? Berry : Purple);
            Width(glyph, 22);
            Height(glyph, 22);
            Flex(Label(face.transform, message, 19, false, error ? Berry : Purple).transform);
        }

        internal void IconText(Transform parent, string text, ClassroomSymbol symbol, Color color, int size = 19,
            bool localize = true)
        {
            var row = Rect(parent, "Metadata");
            var line = Horizontal(row, 7);
            line.childAlignment = TextAnchor.MiddleLeft;
            var icon = ClassroomGlyph.Add(row, symbol, color);
            Width(icon, 21);
            Height(icon, 21);
            Flex(Label(row, text, size, false, color, localize).transform);
        }

        internal static void Meter(Transform parent, float progress)
        {
            var track = Surface(parent, "Progress track", Dark, radius: 7);
            Height(track.transform, 14);
            var trough = Surface(track.transform, "Progress trough", Tint, radius: 5);
            Fill(trough.rectTransform, 2);
            if (progress <= 0) return;
            var fill = Surface(trough.transform, "Progress fill", Sunshine, radius: 5);
            Fill(fill.rectTransform);
            fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(progress), 1);
        }

        internal UnityEngine.UI.Button Control(Transform parent, string name, string text, ClassroomSymbol symbol, Action run,
            Color fill, Color ink, int size = 21)
        {
            var face = Plate(parent, name, fill, Dark, 13, raised: true);
            Height(face.transform, Touch);
            var line = Horizontal(face.transform, 8, text == null ? 0 : 9);
            line.childAlignment = TextAnchor.MiddleCenter;
            if (symbol != ClassroomSymbol.None)
            {
                var icon = ClassroomGlyph.Add(face.transform, symbol, ink);
                Width(icon, 23);
                Height(icon, 23);
            }
            if (!string.IsNullOrEmpty(text))
            {
                var label = Label(face.transform, text, size, true, ink, align: TextAlignmentOptions.Center);
                var fit = label.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                fit.minWidth = 20;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMin = Mathf.Max(15, size - 5);
                label.fontSizeMax = size;
                label.overflowMode = TextOverflowModes.Ellipsis;
            }
            return Clickable(face, run);
        }

        internal TMP_InputField InviteField(Transform parent, string value, Action<string> changed, Action submit)
        {
            var face = Plate(parent, "Classroom invite code", Paper, Dark, 13);
            var background = BackgroundOf(face);
            background.raycastTarget = true;
            Height(face.transform, 62);
            var icon = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Key, Purple);
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
            icon.anchoredPosition = new Vector2(24, 0);
            icon.sizeDelta = Vector2.one * 22;
            var viewport = Rect(face.transform, "Code text viewport");
            Fill(viewport);
            viewport.offsetMin = new Vector2(45, 4);
            viewport.offsetMax = new Vector2(-10, -4);
            viewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            var entry = Label(viewport, "", 24, true, Dark, false, TextAlignmentOptions.MidlineLeft);
            Fill(entry.rectTransform);
            var hint = Label(viewport, "Mã lớp (8 ký tự)", 19, false, Muted, align: TextAlignmentOptions.MidlineLeft);
            Fill(hint.rectTransform);
            var field = face.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = background;
            field.textViewport = viewport;
            field.textComponent = entry;
            field.placeholder = hint;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.inputType = TMP_InputField.InputType.Standard;
            field.keyboardType = TouchScreenKeyboardType.ASCIICapable;
            field.richText = false;
            field.characterLimit = 32;
            field.SetTextWithoutNotify(value);
            field.onValueChanged.AddListener(code => changed(code));
            field.onSubmit.AddListener(_ => submit());
            return field;
        }

        internal TMP_Text Label(Transform parent, string value, int size, bool heading, Color color, bool localize = true,
            TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var text = Text(parent, heading ? _heading : _body, value, size, align, localize);
            text.richText = false;
            text.color = color;
            return text;
        }

        internal static RectTransform Badge(Transform parent, ClassroomSymbol symbol, Color background, Color ink, int size)
        {
            var tile = Plate(parent, "Icon tile", background, Dark, Mathf.RoundToInt(size * .26f));
            Width(tile, size);
            Height(tile, size);
            Center(ClassroomGlyph.Add(tile, symbol, ink), size * .54f);
            return tile;
        }

        internal static RectTransform Plate(Transform parent, string name, Color fill, Color border, int radius,
            bool raised = false)
        {
            // Kích thước gốc của sprite dạng nine-slice không được quyết định chiều cao tối thiểu của thẻ.
            var plate = Rect(parent, name);
            var background = Outline(plate, "Plate background", fill, border, 2, radius: radius,
                highlight: raised ? 2 : 0);
            if (raised) Depth(background, border, 4);
            Fill(background.rectTransform);
            Element(background.transform).ignoreLayout = true;
            return plate;
        }

        private static UnityEngine.UI.Image BackgroundOf(RectTransform plate) =>
            plate.GetChild(0).GetComponent<UnityEngine.UI.Image>();

        internal static UnityEngine.UI.VerticalLayoutGroup Vertical(Transform parent, int spacing, int padding = 0)
        {
            var layout = parent.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        internal static UnityEngine.UI.HorizontalLayoutGroup Horizontal(Transform parent, int spacing, int padding = 0)
        {
            var layout = parent.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            return layout;
        }

        internal static void Flex(Transform item)
        {
            var size = Element(item);
            size.minWidth = size.preferredWidth = 0;
            size.flexibleWidth = 1;
        }

        internal static void Width(Transform item, float width)
        {
            var size = Element(item);
            size.minWidth = size.preferredWidth = width;
            size.flexibleWidth = 0;
        }

        internal static void Height(Transform item, float height)
        {
            var size = Element(item);
            size.minHeight = size.preferredHeight = height;
        }

        internal static UnityEngine.UI.Button Clickable(RectTransform plate, Action run)
        {
            var image = BackgroundOf(plate);
            image.raycastTarget = true;
            var button = plate.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image.transform.Find("Fill").GetComponent<UnityEngine.UI.Image>();
            var colors = button.colors;
            colors.highlightedColor = new Color32(251, 244, 255, 255);
            colors.selectedColor = new Color32(240, 229, 255, 255);
            colors.pressedColor = new Color32(222, 202, 241, 255);
            colors.disabledColor = new Color32(206, 197, 222, 255);
            button.colors = colors;
            if (run != null) button.onClick.AddListener(() => run());
            return button;
        }

        private static UnityEngine.UI.LayoutElement Element(Transform item) =>
            item.GetComponent<UnityEngine.UI.LayoutElement>() ?? item.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();

        private static RectTransform Strip(Transform parent, string name, bool below)
        {
            var rect = Rect(parent, name);
            var edge = Plain(rect, "Rule", WindowRim).rectTransform;
            edge.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            edge.anchorMin = new Vector2(0, below ? 0 : 1);
            edge.anchorMax = new Vector2(1, below ? 0 : 1);
            edge.pivot = new Vector2(.5f, below ? 0 : 1);
            edge.sizeDelta = new Vector2(-6, 2);
            edge.anchoredPosition = Vector2.zero;
            return rect;
        }

        internal static UnityEngine.UI.Image Plain(Transform parent, string name, Color fill)
        {
            var image = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = fill;
            image.raycastTarget = false;
            return image;
        }

        private static void BuildFrame(RectTransform frame)
        {
            var rim = Outline(frame, "Classroom lower rim", WindowRim, Dark, 3, radius: 29);
            Fill(rim.rectTransform);
            rim.rectTransform.anchoredPosition = Vector2.down * 8;
            Element(rim.transform).ignoreLayout = true;
            var shell = Outline(frame, "Classroom window", Window, Dark, 3, radius: 29, highlight: 4);
            Fill(shell.rectTransform);
            Element(shell.transform).ignoreLayout = true;
        }

        private static void Stamp(Transform parent, Vector2 anchor, Vector2 offset, float size, Color color)
        {
            var spark = ClassroomGlyph.Add(parent, ClassroomSymbol.Spark, color);
            spark.anchorMin = spark.anchorMax = anchor;
            spark.sizeDelta = Vector2.one * size;
            spark.anchoredPosition = offset;
        }

        private static void Center(RectTransform rect, float size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.one * size;
        }

        private static void ClearChildren(Transform parent, string keep = null)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child.name == keep) continue;
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }
    }
}

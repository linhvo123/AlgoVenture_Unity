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
        internal const string WrappedArrayInstruction = "Xếp số tăng dần. Đọc từng hàng từ trái sang phải.";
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

        internal static Vector2 ArraySlotPoint(int index, int columns, float columnPitch, float rowPitch) =>
            new Vector2(index % columns * columnPitch, index / columns * rowPitch);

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
            float labelWidth = label.preferredWidth;
            if (UnityEngine.Device.Application.isMobilePlatform)
                labelWidth = Mathf.Min(labelWidth, Mathf.Max(0, RectOf(button).rect.width - iconSize - gap - 10));
            Center(icon.rectTransform, -(labelWidth + gap) / 2, 2.5f, iconSize, iconSize);
        }

        internal void LayoutDemoFooter(RectTransform footer, bool compact, TextMeshProUGUI stats,
            TextMeshProUGUI complexity, TextMeshProUGUI position, Image track, Button previous, Button play,
            Button next, Button speed)
        {
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                LayoutTouchDemoFooter(footer, stats, complexity, position, track, previous, play, next, speed);
                return;
            }
            LayoutDemoFooter(footer, compact, position, track, previous, play, next, speed);
            LayoutDemoSummary(stats, complexity, footer.rect.width, compact, 24);
        }

        internal void LayoutDemoFooter(RectTransform footer, bool compact, TextMeshProUGUI position,
            Image track, Button previous, Button play, Button next, Button speed)
        {
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                LayoutTouchDemoFooter(footer, null, null, position, track, previous, play, next, speed);
                return;
            }
            footer.localScale = Vector3.one;
            float width = Mathf.Min(600, Stage.rect.width - 32);
            Box(footer, (Stage.rect.width - width) / 2, Stage.rect.height - DemoFooterInset, width, 150);
            Box(RectOf(previous), 0, 30, 60, 60);
            Box(RectOf(play), 70, 28, width - 140, 64);
            Box(RectOf(next), width - 60, 30, 60, 60);
            Label(play).fontSize = compact ? 20 : 21;
            foreach (var button in new[] { previous, next })
                Center((RectTransform)button.transform.Find("Icon"), 0, 2.5f, 28, 28);
            Box(position.rectTransform, 0, 106, 58, 36);
            LayoutDemoSpeed(track, speed, width, 58, 99, 50, 18);
        }

        internal static void RenderDemoProgress(Image track, Image fill, float fraction)
        {
            var rect = track.rectTransform;
            fill.gameObject.SetActive(fraction > 0);
            Box(fill.rectTransform, rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.rect.width * fraction, rect.rect.height);
        }

        internal float FitWebStage(Vector2 available, float canvasScale)
        {
            float scale = UnityEngine.Device.Application.isMobilePlatform
                ? TouchStageScale(canvasScale)
                : Mathf.Min(1 / canvasScale, Mathf.Min(available.x / 320, available.y / 400));
            Center(Stage, 0, 0, available.x / scale, available.y / scale);
            Stage.localScale = Vector3.one * scale;
            return scale;
        }

        internal static float TouchStageScale(float canvasScale)
        {
            float dpi = UnityEngine.Device.Screen.dpi;
            return (dpi > 0 ? dpi / 160f : 1) / canvasScale;
        }

        internal static float DefaultNodeDiameter(bool narrow, bool shortScreen) =>
            shortScreen ? 65 : narrow ? 76 : 100;

        internal static float TouchNodeSize(Vector2 center, float visualSize, IEnumerable<Vector2> neighbors)
        {
            float size = 48;
            foreach (Vector2 point in neighbors)
            {
                if (point == center) continue;
                Vector2 distance = point - center;
                size = Mathf.Min(size, Mathf.Max(Mathf.Abs(distance.x), Mathf.Abs(distance.y)) - 4);
            }
            return Mathf.Max(visualSize, size);
        }

        internal static (float Width, float Scale, bool Portrait) MeasureBubbleStage(Vector2 available, float canvasScale)
        {
            bool portrait = available.x / available.y < .9f;
            float width = portrait ? 390 : Mathf.Clamp(available.x * canvasScale, 840, 1440);
            float scale = Mathf.Min(available.x / width, available.y / (portrait ? 565 : 410));
            return (width, scale, portrait);
        }

        internal (float HeaderBottom, float InstructionBottom) LayoutChallengeHeader(Vector2 available, float canvasScale,
            TextMeshProUGUI title, Button back, Button restart, Button settings, Image[] marks,
            TextMeshProUGUI clock, TextMeshProUGUI instruction, bool emphasizeInstruction = false, bool touchControls = false)
        {
            if (touchControls && UnityEngine.Device.Application.isMobilePlatform)
                return (64, LayoutTouchChallengeHeader(title, back, restart, settings, marks, clock, instruction, emphasizeInstruction));
            var (referenceWidth, referenceScale, portrait) = MeasureBubbleStage(available, canvasScale);
            float unit = referenceScale / Stage.localScale.x;
            float width = referenceWidth * unit;
            float left = (Stage.rect.width - width) / 2;
            float margin = (portrait ? 12 : 28) * unit;
            float header = LayoutLessonHeader(title, back, restart, settings);
            for (int i = 0; i < marks.Length; i++)
                Box(marks[i].rectTransform, left + width / 2 + ((i - (marks.Length - 1) / 2f) * 52 - 22) * unit,
                    header + 20 * unit, 44 * unit, 12 * unit);
            clock.fontSize = (portrait ? 13 : 16) * unit;
            Box(clock.rectTransform, left, header + 35 * unit, width, 30 * unit);
            instruction.fontSize = InstructionSize(portrait) * (emphasizeInstruction ? 1.5f : 1) * unit;
            instruction.fontWeight = emphasizeInstruction ? FontWeight.Bold : FontWeight.Regular;
            float captionHeight = (emphasizeInstruction ? (portrait ? 60 : 36) : (portrait ? 42 : 24)) * unit;
            float captionTop = header + 65 * unit;
            Box(instruction.rectTransform, left + margin, captionTop, width - 2 * margin, captionHeight);
            return (header, captionTop + captionHeight);
        }

        internal float LayoutTouchChallengeHeader(TMP_Text title, Button back, Button restart,
            Button gear, Image[] levelMarks, TMP_Text clock, TMP_Text instruction, bool emphasizeInstruction = false)
        {
            float width = Stage.rect.width;
            bool shortScreen = Stage.rect.height < 440;
            const float margin = 8;
            LayoutLessonHeader(title, back, restart, gear);

            float infoY = shortScreen ? 68 : 76;
            float marksX = shortScreen ? width / 2 - 140 : width / 2 - 70;
            for (int i = 0; i < levelMarks.Length; i++)
                Box(levelMarks[i].rectTransform, marksX + 48 * i, infoY + 8, 44, 12);
            clock.fontSize = 16;
            Box(clock.rectTransform, shortScreen ? width / 2 : 0, infoY + (shortScreen ? 0 : 22),
                shortScreen ? 140 : width, 28);
            instruction.fontSize = emphasizeInstruction ? 17 : 15;
            instruction.fontWeight = emphasizeInstruction ? FontWeight.Bold : FontWeight.Regular;
            float instructionY = infoY + (shortScreen ? 28 : 52);
            float instructionHeight = shortScreen ? 26 : emphasizeInstruction ? 44 : 36;
            Box(instruction.rectTransform, margin, instructionY, width - 2 * margin, instructionHeight);
            return instructionY + instructionHeight;
        }

        internal float LayoutLessonHeader(TMP_Text title, Button back, Button restart, Button settings)
        {
            var available = ((RectTransform)Stage.parent).rect.size;
            float canvasScale = Stage.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            var (referenceWidth, referenceScale, portrait) = MeasureBubbleStage(available, canvasScale);
            float referenceHeight = available.y / referenceScale;
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            bool shortScreen = referenceHeight < 620;
            float unit = mobile ? TouchControlUnit() : referenceScale / Stage.localScale.x;
            float width = mobile ? available.x / Stage.localScale.x : referenceWidth * unit;
            float edge = (Stage.rect.width - width) / 2;
            float size = (mobile ? 56 : portrait ? 43 : shortScreen ? 44 : 50) * unit;
            float gap = (mobile ? 8 : 10) * unit;
            float x = edge + (mobile ? 8 : portrait ? 12 : 28) * unit;
            float y = (mobile ? 8 : portrait ? 11 : shortScreen ? 6 : 16) * unit;
            float right = Stage.rect.width - x;
            LayoutHeaderButton(back, x, y, size);
            LayoutHeaderButton(settings, right - size, y, size);
            LayoutHeaderButton(restart, right - 2 * size - gap, y, size);

            float titleLeft = x + size + gap;
            float titleRight = right - 2 * (size + gap);
            if (!mobile && !portrait) titleLeft = Stage.rect.width - titleRight;
            float titleWidth = Mathf.Max(1, titleRight - titleLeft);
            title.enableAutoSizing = false;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.fontSize = (mobile ? 23 : portrait ? 18 : shortScreen ? 23 : 32) * unit;
            title.fontSize *= Mathf.Min(1, titleWidth / Mathf.Max(1, title.GetPreferredValues(AlgoVenture.UI.GameLanguage.Text(title.text)).x));
            Box(title.rectTransform, titleLeft, y, titleWidth, size);
            return y + size;
        }

        private static void LayoutHeaderButton(Button button, float x, float y, float size)
        {
            Box(RectOf(button), x, y, size, size);
            button.image.pixelsPerUnitMultiplier = 50 / size;
            float glyph = size * (27f / 50);
            Center((RectTransform)button.transform.Find("Icon"), 0, size * (2f / 50), glyph, glyph);
        }

        internal static string DemoStepTotal(int operations) => $"Tổng số bước: <b>{operations}</b> bước";

        internal void LayoutTouchDemoFooter(RectTransform footer, TextMeshProUGUI stats, TextMeshProUGUI complexity,
            TextMeshProUGUI position, Image track, Button previous, Button play, Button next, Button speed)
        {
            const float button = 48, gap = 8;
            float unit = TouchControlUnit();
            float width = Mathf.Min(600, Stage.rect.width / unit - 16);
            bool inline = width >= 438 && Stage.rect.height / unit <= 440;
            float summary = stats ? 20 : 0;
            float body = inline ? button : 2 * button + gap;
            Box(footer, (Stage.rect.width - width * unit) / 2, Stage.rect.height - (summary + body + 8) * unit, width, summary + body);
            footer.localScale = Vector3.one * unit;
            if (stats) LayoutDemoSummary(stats, complexity, width, true, summary);
            float playback = inline ? 224 : width;
            Box(RectOf(previous), 0, summary, button, button);
            Box(RectOf(play), button + gap, summary, playback - 2 * (button + gap), button);
            Box(RectOf(next), playback - button, summary, button, button);
            float progressX = inline ? playback + gap : 0;
            float progressY = summary + (inline ? 0 : button + gap);
            Box(position.rectTransform, progressX, progressY, 48, button);
            LayoutDemoSpeed(track, speed, width, progressX + 52, progressY, button);
            Label(play).fontSize = 16;
            Label(play).enableAutoSizing = true;
            Label(play).fontSizeMin = 12;
            Label(play).fontSizeMax = 16;
            Label(play).textWrappingMode = TextWrappingModes.NoWrap;
        }

        internal static void LayoutDemoSpeed(Image track, Button speed, float right, float trackX, float y,
            float height, float fontSize = 15, float trackHeight = 12)
        {
            const float speedWidth = 60, gap = 10;
            float speedX = right - speedWidth;
            Box(track.rectTransform, trackX, y + (height - trackHeight) / 2, Mathf.Max(1, speedX - gap - trackX), trackHeight);
            Box(RectOf(speed), speedX, y, speedWidth, height);
            var label = Label(speed);
            label.fontSize = fontSize;
            label.textWrappingMode = TextWrappingModes.NoWrap;
        }

        private float TouchControlUnit()
        {
            Canvas canvas = Stage.GetComponentInParent<Canvas>().rootCanvas;
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, Stage.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, Stage.TransformPoint(Vector3.right));
            float dpi = UnityEngine.Device.Screen.dpi;
            return (dpi > 0 ? dpi / 160f : 1) / Mathf.Max(.01f, Vector2.Distance(origin, right));
        }

        internal static void LayoutDemoSummary(TextMeshProUGUI stats, TextMeshProUGUI complexity, float width, bool compact, float height)
        {
            stats.fontSize = complexity.fontSize = compact ? 11 : 14;
            Box(stats.rectTransform, 0, 0, width / 2, height);
            Box(complexity.rectTransform, width / 2, 0, width / 2, height);
        }

        internal void LayoutWebDemoFooter(RectTransform footer, TextMeshProUGUI stats, TextMeshProUGUI complexity, TextMeshProUGUI position,
            Image track, Button previous, Button play, Button next, Button speed)
        {
            footer.localScale = Vector3.one;
            float height = Stage.rect.height;
            bool shortScreen = height <= 500, compact = shortScreen || Stage.rect.width <= 650;
            float inset = shortScreen ? 118 : compact ? 138 : 156;
            float width = Mathf.Min(500, Stage.rect.width - 32);
            float playY = shortScreen ? 26 : compact ? 32 : 36;
            float playHeight = compact ? 44 : 50;
            float progressY = playY + playHeight + 5;
            Box(footer, (Stage.rect.width - width) / 2, height - inset, width, inset);
            LayoutDemoSummary(stats, complexity, width, compact, 23);
            Box(RectOf(previous), 0, playY + (playHeight - 44) / 2, 44, 44);
            Box(RectOf(play), 52, playY, width - 104, playHeight);
            Box(RectOf(next), width - 44, playY + (playHeight - 44) / 2, 44, 44);
            Label(play).fontSize = compact ? 15 : 17;
            Box(position.rectTransform, 0, progressY, 52, 36);
            LayoutDemoSpeed(track, speed, width, 54, progressY, 42);
        }

        internal void WebDemoPlay(Button button, string label, bool playing, bool finished)
        {
            Label(button).text = label;
            var icon = button.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = Sprite(finished ? "icon-next" : playing ? "icon-pause" : "icon-play");
            CenterButtonContent(button, icon, 17);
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

        internal Image Art(Transform parent, string name, string sprite, bool sliced = false, bool originalArtwork = false)
        {
            var target = Rect(parent, name).gameObject;
            var image = originalArtwork ? target.AddComponent<Image>() : AlgoVenture.UI.MobileUiImage.Add(target);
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
            AlgoVenture.UI.LocalizedText.Bind(label);
            return label;
        }

        internal RectTransform CreateSettings(AlgoVenture.Core.ApplicationServices services, Action close) =>
            AlgoVenture.UI.GameSettingsDialog.Create((RectTransform)Stage.parent, services, _heading, _body, close).RectTransform;

        internal Button HeaderButton(string name, string icon, Action action) =>
            Action(Stage, name, null, icon, action, originalArtwork: true);

        internal Button Action(Transform parent, string name, string label, string icon, Action action, bool originalArtwork = false)
        {
            var art = Art(parent, name, "button", true, originalArtwork);
            art.raycastTarget = true;
            var button = art.gameObject.AddComponent<Button>();
            button.targetGraphic = art;
            if (icon != null)
            {
                var iconImage = Art(art.transform, "Icon", icon, originalArtwork: originalArtwork);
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

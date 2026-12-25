using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleLessonView
    {
        internal const string ChallengeInstruction = "Xếp số từ bé đến lớn, từ trái sang phải.";
        internal const string WrappedArrayInstruction = "Xếp số tăng dần. Đọc từng hàng từ trái sang phải.";
        internal const string TryLessonLabel = "Thử sức bài này";
        internal const float ActionLabelSize = 18;
        internal const float DemoPlayIconSize = 18;
        internal const float DemoNumberSize = 46;
        internal static readonly Color32 DropHighlight = new Color32(107, 69, 188, 255);
        private static readonly Color32 Ink = new Color32(23, 20, 34, 255);
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly TMP_FontAsset _heading;
        private readonly TMP_FontAsset _body;
        private readonly IAudioService _audio;
        private readonly LearningSceneEntry _scene;
        internal string DemoChallengeLabel(string fallback) => _scene ? _scene.ProgressionPlayLabel(fallback) : fallback;
        private TMP_Text _scoredClock;
        private int _timeScore;
        private LessonActionConfirmation _confirmation;
        internal RectTransform Stage { get; }
        internal int? VisibleTimeScore => _scoredClock && _scoredClock.gameObject.activeInHierarchy ? _timeScore : null;
        internal bool ConfirmationOpen => _confirmation && _confirmation.IsOpen;
        internal bool AllowsRestart { get; }

        internal BubbleLessonView(RectTransform parent, TMP_FontAsset heading, TMP_FontAsset body, IAudioService audio, string lesson = "Bubble")
        {
            _heading = heading;
            _body = body ? body : heading;
            _audio = audio;
            _scene = parent.GetComponentInParent<LearningSceneEntry>();
            AllowsRestart = !_scene || !_scene.IsAssignedChallenge;
            var backdrop = Rect(parent, lesson + " Background");
            Stretch(backdrop);
            var color = backdrop.gameObject.AddComponent<Image>();
            color.color = new Color32(145, 145, 255, 255);
            color.raycastTarget = false;
            Stage = Rect(backdrop, lesson + " Stage");
        }

        internal void AnnounceAiRecommendation(RectTransform parent) =>
            AiRecommendationToast.Show(parent, _heading, _audio);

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

        internal static void StretchBackdrop(RectTransform backdrop, RectTransform canvas)
        {
            // Nền phủ có thể vượt ra ngoài vùng an toàn mà không làm hộp thoại dịch chuyển.
            var parent = (RectTransform)backdrop.parent;
            var canvasToParent = parent.worldToLocalMatrix * canvas.localToWorldMatrix;
            backdrop.offsetMin = (Vector2)canvasToParent.MultiplyPoint3x4(canvas.rect.min) - parent.rect.min;
            backdrop.offsetMax = (Vector2)canvasToParent.MultiplyPoint3x4(canvas.rect.max) - parent.rect.max;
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

        private (float Unit, bool Narrow, bool Short) LessonTextMetrics()
        {
            var available = ((RectTransform)Stage.parent).rect.size;
            float canvasScale = Stage.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            float touchUnit = touch ? TouchControlUnit() : 0;
            float unitsPerCanvas = touch ? 1 / (touchUnit * Stage.localScale.x) : canvasScale;
            float width = available.x * unitsPerCanvas;
            float height = available.y * unitsPerCanvas;
            bool narrow = width <= 650 || width / height < .92f;
            bool shortScreen = height < 620;
            float scale = Mathf.Min(1, Mathf.Min(width / 320, height / 375)) / canvasScale;
            float unit = touch ? touchUnit : scale / Stage.localScale.x;
            return (unit, narrow, shortScreen);
        }

        internal float LayoutLessonCopy(TMP_Text label, float x, float y, float width, float reservedHeight)
        {
            var (unit, narrow, shortScreen) = LessonTextMetrics();
            float size = narrow ? 21 : shortScreen ? 23 : 25;
            float height = Mathf.Max(reservedHeight, (narrow ? 76 : shortScreen ? 50 : 58) * unit);
            FitLessonText(label, size * unit, (narrow ? 16 : 18) * unit);
            Box(label.rectTransform, x, y, width, height);
            return y + height;
        }

        private static void FitLessonText(TMP_Text label, float preferred, float minimum)
        {
            label.fontSize = preferred;
            label.fontSizeMin = minimum;
            label.fontSizeMax = preferred;
            label.enableAutoSizing = true;
            label.textWrappingMode = TextWrappingModes.Normal;
        }
        internal static RectTransform RectOf(Button button) => (RectTransform)button.transform;
        internal static TextMeshProUGUI Label(Button button) => button.GetComponentInChildren<TextMeshProUGUI>(true);

        internal static void CenterButtonContent(Button button, Image icon, float iconSize)
        {
            const float gap = 7;
            var label = Label(button);
            label.rectTransform.offsetMin = new Vector2(5 + iconSize + gap, 5);
            float labelWidth = label.preferredWidth;
            labelWidth = Mathf.Min(labelWidth, Mathf.Max(0, RectOf(button).rect.width - iconSize - gap - 10));
            Center(icon.rectTransform, -(labelWidth + gap) / 2, 2.5f, iconSize, iconSize);
        }

        internal void LayoutDemoFooter(RectTransform footer, TextMeshProUGUI stats,
            TextMeshProUGUI complexity, TextMeshProUGUI position, Image track, Button previous, Button play,
            Button next, Button speed)
        {
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            var available = ((RectTransform)Stage.parent).rect.size;
            float canvasScale = Stage.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            bool portrait = available.x / available.y < .92f;
            float referenceWidth = portrait
                ? Mathf.Clamp(available.x * canvasScale, 320, 500)
                : Mathf.Clamp(available.x * canvasScale, 660, 1440);
            float referenceScale = Mathf.Min(available.x / referenceWidth, available.y / (portrait ? 510 : 420));
            // Giữ giao diện nhất quán với Linked List ngay cả khi bài học co giãn bàn chơi theo tỉ lệ khác.
            float unit = touch ? TouchControlUnit() : referenceScale / Stage.localScale.x;
            var bounds = Vector2.Min(available / Stage.localScale.x, Stage.rect.size) / unit;
            float width = Mathf.Min(500, bounds.x - (touch ? 16 : 32));
            bool compact = !portrait && bounds.y <= (touch ? 440 : 500);
            bool inline = compact && width >= 438;
            const float gap = 8, playHeight = 48, positionWidth = 66;
            float arrow = touch ? 48 : 44;
            float speedHeight = touch ? 48 : 42;
            float playY = compact || touch ? 26 : 31;
            float progressY = inline ? playY + (playHeight - speedHeight) / 2
                : playY + playHeight + (compact || touch ? gap : 11);
            float height = progressY + speedHeight;
            float bottom = (compact || touch ? 8 : 12) * unit;
            float stageInset = (Stage.rect.height - bounds.y * unit) / 2;

            Box(footer, (Stage.rect.width - width * unit) / 2,
                Stage.rect.height - stageInset - height * unit - bottom, width, height);
            footer.localScale = Vector3.one * unit;
            LayoutDemoSummary(stats, complexity, width, portrait || compact || touch, playY - 2);

            float playbackWidth = inline ? 260 : width;
            float arrowY = playY + (playHeight - arrow) / 2;
            Box(RectOf(previous), 0, arrowY, arrow, arrow);
            Box(RectOf(play), arrow + gap, playY, playbackWidth - 2 * (arrow + gap), playHeight);
            Box(RectOf(next), playbackWidth - arrow, arrowY, arrow, arrow);
            foreach (var button in new[] { previous, next })
                Center((RectTransform)button.transform.Find("Icon"), 0, 2.5f, 24, 24);
            FitDemoLabel(Label(play), 16, 12);

            float progressX = inline ? playbackWidth + gap : 0;
            Box(position.rectTransform, progressX, progressY, positionWidth, speedHeight);
            FitDemoLabel(position, portrait ? 13 : 14, 10);
            LayoutDemoSpeed(track, speed, width, progressX + positionWidth + 4, progressY, speedHeight);
        }

        internal static void FitDemoLabel(TMP_Text label, float size, float minSize)
        {
            label.fontSize = size;
            label.enableAutoSizing = true;
            label.fontSizeMin = minSize;
            label.fontSizeMax = size;
            label.textWrappingMode = TextWrappingModes.NoWrap;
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
                : Mathf.Min(Mathf.Max(1, Mathf.Min(available.x * canvasScale / 960, available.y * canvasScale / 600)) / canvasScale,
                    Mathf.Min(available.x / 320, available.y / 400));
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
            {
                float bottom = LayoutTouchChallengeHeader(title, back, restart, settings, marks, clock, instruction, emphasizeInstruction);
                return (-title.rectTransform.anchoredPosition.y + title.rectTransform.rect.height, bottom);
            }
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
            instruction.fontWeight = emphasizeInstruction ? FontWeight.Bold : FontWeight.Regular;
            float captionTop = header + 65 * unit;
            return (header, LayoutLessonCopy(instruction, left + margin, captionTop, width - 2 * margin,
                (emphasizeInstruction ? 46 : 36) * unit));
        }

        internal float LayoutTouchChallengeHeader(TMP_Text title, Button back, Button restart,
            Button gear, Image[] levelMarks, TMP_Text clock, TMP_Text instruction, bool emphasizeInstruction = false)
        {
            float width = Stage.rect.width;
            bool shortScreen = Stage.rect.height < 440;
            const float margin = 8;
            float header = LayoutLessonHeader(title, back, restart, gear);

            float infoY = shortScreen ? header + 4 : Mathf.Max(76, header + 4);
            float marksX = width / 2 - (levelMarks.Length - 1) * 24 - 22;
            for (int i = 0; i < levelMarks.Length; i++)
                Box(levelMarks[i].rectTransform, marksX + 48 * i, infoY + (shortScreen ? 4 : 8), 44, 12);
            clock.fontSize = 16;
            Box(clock.rectTransform, margin, infoY + (shortScreen ? 17 : 22), width - 2 * margin, 28);
            instruction.fontWeight = emphasizeInstruction ? FontWeight.Bold : FontWeight.Regular;
            float instructionY = infoY + (shortScreen ? 43 : 52);
            return LayoutLessonCopy(instruction, margin, instructionY, width - 2 * margin, shortScreen ? 36 : 42);
        }

        internal void UpdateChallengeClock(TMP_Text clock, int seconds, float limit, string prefix = "", string suffix = "")
        {
            _scoredClock = clock;
            _timeScore = LessonTiming.TimeScore(seconds, limit);
            clock.text = $"{prefix}Còn lại  <b>{seconds / 60:00}:{seconds % 60:00}</b>  ·  <b>{_timeScore} điểm</b>{suffix}";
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
            float size = (mobile ? LessonIconButton.TouchSize : portrait ? 43 : shortScreen ? 44 : LessonIconButton.StandardSize) * unit;
            float gap = (mobile ? 8 : 10) * unit;
            float x = edge + (mobile ? 8 : portrait ? 12 : 28) * unit;
            float y = (mobile ? 8 : portrait ? 11 : shortScreen ? 6 : 16) * unit;
            float right = Stage.rect.width - x;
            LessonIconButton.Place(back, x, y, size);
            LessonIconButton.Place(settings, right - size, y, size);
            LessonIconButton.Place(restart, right - 2 * size - gap, y, size);

            float titleLeft = x + size + gap;
            float titleRight = right - 2 * (size + gap);
            if (!mobile && !portrait) titleLeft = Stage.rect.width - titleRight;
            float titleWidth = Mathf.Max(1, titleRight - titleLeft);
            var (textUnit, narrow, low) = LessonTextMetrics();
            float titleHeight = Mathf.Max(size, (narrow ? 54 : 45) * textUnit);
            FitLessonText(title, (narrow ? 22 : low ? 26 : 32) * textUnit, 18 * textUnit);
            Box(title.rectTransform, titleLeft, y, titleWidth, titleHeight);
            return y + titleHeight;
        }

        internal static string DemoStepTotal(int operations) => $"Tổng số bước: <b>{operations}</b> bước";

        private static void LayoutDemoSpeed(Image track, Button speed, float right, float trackX, float y,
            float height)
        {
            const float speedWidth = 60, gap = 10, trackHeight = 12;
            float speedX = right - speedWidth;
            Box(track.rectTransform, trackX, y + (height - trackHeight) / 2, Mathf.Max(1, speedX - gap - trackX), trackHeight);
            Box(RectOf(speed), speedX, y, speedWidth, height);
            var label = Label(speed);
            FitDemoLabel(label, 15, 12);
        }

        internal float TouchControlUnit()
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
            float split = stats ? width * .46f : 0;
            if (stats)
            {
                FitDemoLabel(stats, compact ? 15 : 17, 12);
                Box(stats.rectTransform, 0, 0, split, height);
            }
            if (!complexity) return;
            FitDemoLabel(complexity, compact ? 15 : 17, 12);
            Box(complexity.rectTransform, split, 0, width - split, height);
        }

        internal void WebDemoPlay(Button button, string label, bool playing, bool finished)
        {
            Label(button).text = label;
            var icon = button.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = Sprite(finished ? "icon-next" : playing ? "icon-pause" : "icon-play");
            CenterButtonContent(button, icon, DemoPlayIconSize);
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
            var target = Rect(parent, name).gameObject;
            var image = MobileUiImage.Add(target);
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

        internal TextMeshProUGUI Text(Transform parent, string name, string value, float size, bool heading = false,
            bool literal = false)
        {
            var label = Rect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = heading ? _heading : _body;
            label.fontSize = size;
            label.color = Ink;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.text = value;
            AlgoVenture.UI.LocalizedText.Bind(label, literal);
            return label;
        }

        internal RectTransform CreateSettings(ApplicationServices services, Action close) =>
            AlgoVenture.UI.GameSettingsDialog.Create((RectTransform)Stage.parent, services, _heading, _body, close).RectTransform;

        internal Button HeaderButton(string name, string icon, Action action)
        {
            var button = LessonIconButton.Create(Stage, name, icon, icon switch
            {
                "icon-back" => () => ConfirmAction(false, action),
                "icon-replay" => () => ConfirmAction(true, action),
                _ => action
            });
            if (icon == "icon-replay" && !AllowsRestart) button.gameObject.SetActive(false);
            return button;
        }

        internal void ConfirmAction(bool restart, Action action)
        {
            if (restart && !AllowsRestart) return;
            if (!_confirmation)
                _confirmation = LessonActionConfirmation.Create((RectTransform)Stage.parent, _heading, _audio);
            _confirmation.Show(restart, action);
        }

        internal Button Action(Transform parent, string name, string label, string icon, Action action, bool literal = false)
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
                var text = Text(art.transform, "Label", label, 16, true, literal);
                Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(5, 5);
                text.rectTransform.offsetMax = new Vector2(-5, 0);
            }
            button.onClick.AddListener(() => action());
            return button;
        }
    }
}

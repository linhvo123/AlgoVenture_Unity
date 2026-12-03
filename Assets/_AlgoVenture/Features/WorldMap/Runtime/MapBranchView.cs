using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapBranchView : MonoBehaviour
    {
        public bool upper;
        public bool sideBranch;
        public RectTransform title;
        public MapRouteGraphic trunk;
        public MapLessonView[] lessons;

        internal const float ArrayColumnSpacing = 390;
        internal const float UpperJoinGap = 14;
        private const float TopicCaptionSpan = 330;
        private const float HeadingSpace = 28;
        private const float LaneInset = 8;
        private const float RailBend = 28;
        private const float RailClearance = 22;
        private const float QuarterCircleHandle = .55228475f;
        private const float DiamondSpriteWidth = 44;
        private const float DiamondSpriteHeight = 48;
        private const float DiamondWidth = DiamondSpriteWidth * MapLessonView.DiamondBaseScale;
        private const float DiamondHeight = DiamondSpriteHeight * MapLessonView.DiamondBaseScale;
        private const float LabelGap = 6;
        private const float TouchPadding = 5;
        private const float EntryEnd = .18f;
        private const float TrunkEnd = .65f;

        [NonSerialized] private MapRouteGraphic _entryRoute;
        [NonSerialized] private CanvasGroup _titleFade;
        [NonSerialized] private CanvasGroup[] _lessonFades;
        [NonSerialized] private float[] _forkStarts;
        [NonSerialized] private Vector2[] _lessonPositions;

        // Consecutive lessons on the same side are two steps apart.
        internal static float RowStep(float captionHeight, bool portrait) =>
            Mathf.Max(portrait ? 58 : 54, Mathf.Ceil((DiamondHeight + LabelGap + captionHeight + 2 * TouchPadding + 6) / 2));

        private static float FirstRowCenter(float rowStep, bool growsUp) =>
            (growsUp ? 0 : HeadingSpace) + rowStep / 2;

        internal float Height(float rowStep, float captionHeight, bool growsUp) =>
            FirstRowCenter(rowStep, growsUp) + (lessons.Length - 1) * rowStep + DiamondHeight / 2 + LabelGap + captionHeight;

        private static float CaptionWidth(float width, bool contained) =>
            (contained ? width : TopicCaptionSpan) / 2 - RailClearance - LaneInset;

        internal float MeasureCaptionHeight(float width, bool portrait, bool arrayColumn)
        {
            float available = CaptionWidth(width, portrait || arrayColumn);
            float height = 0;
            foreach (var lesson in lessons)
            {
                lesson.label.fontSize = portrait ? 16 : 15;
                height = Mathf.Max(height, lesson.MeasureLabel(available).y);
            }
            return height;
        }

        public Vector2 Layout(bool portrait, float width, float row, float height, Vector2? entryOrigin = null,
            bool mobile = false, bool arrayColumn = false, bool followsBranch = false)
        {
            if (lessons.Length == 0) return entryOrigin ?? Vector2.zero;

            var size = new Vector2(width, height);
            bool contained = portrait || arrayColumn;
            bool growsUp = upper && !contained;
            float railX = width / 2;
            float captionWidth = CaptionWidth(width, contained);
            int firstSide = sideBranch ? 1 : -1;
            float firstRowY = FirstRowCenter(row, growsUp);

            // On upward branches the heading shares the top row with a lesson on the opposite side.
            int headingSide = growsUp && lessons.Length % 2 != 0 ? -firstSide : firstSide;
            float headingLeft = headingSide > 0 ? railX + RailClearance : railX - RailClearance - captionWidth;
            Box(title, headingLeft, growsUp ? firstRowY - 12 : 0, captionWidth, 24);
            var heading = title.GetComponentInChildren<TMP_Text>(true);
            if (heading) heading.alignment = TextAlignmentOptions.Center;

            bool animate = Application.IsPlaying(gameObject);
            if (animate)
            {
                _titleFade = GetFadeGroup(title);
                if (_lessonFades?.Length != lessons.Length)
                {
                    _lessonFades = new CanvasGroup[lessons.Length];
                    _forkStarts = new float[lessons.Length];
                    _lessonPositions = new Vector2[lessons.Length];
                }
            }

            Vector2 railStart = new Vector2(railX, growsUp ? height + UpperJoinGap : 0);
            Vector2 railEnd = new Vector2(railX, growsUp ? firstRowY : firstRowY + (lessons.Length - 1) * row);
            Vector2 middle = (railStart + railEnd) * .5f;
            Vector2 verticalHandle = (railEnd - railStart) / 6f;
            var middleHandle = verticalHandle - Vector2.right * (firstSide * RailBend);
            SetCurve(trunk, size, railStart, railStart + verticalHandle, middle - middleHandle, middle, mobile);
            trunk.Continuation = new MapRouteGraphic.Cubic(middle, middle + middleHandle, railEnd - verticalHandle, railEnd);
            trunk.JoinedEnd = portrait;
            trunk.transform.SetAsFirstSibling();

            var entry = transform.Find("MobileEntry");
            _entryRoute = null;
            if (entry)
            {
                entry.gameObject.SetActive(entryOrigin.HasValue);
                if (entryOrigin is Vector2 origin)
                {
                    _entryRoute = entry.GetComponent<MapRouteGraphic>();
                    LayoutConnector(_entryRoute, size, origin, railStart, mobile, followsBranch);
                    entry.SetAsFirstSibling();
                }
            }
            trunk.JoinedStart = _entryRoute;

            for (int i = 0; i < lessons.Length; i++)
            {
                var lesson = lessons[i];
                int visualRow = growsUp ? lessons.Length - 1 - i : i;
                float y = firstRowY + visualRow * row;
                int side = i % 2 == 0 ? firstSide : -firstSide;
                float joinY = y + (growsUp ? 8 : -8);
                float reach = trunk.ParameterAtY(joinY);
                Vector2 from = trunk.PointAt(reach);
                float laneLeft = side > 0 ? railX + RailClearance : railX - RailClearance - captionWidth;
                float leafX = railX + side * (RailClearance + captionWidth * .36f) + (from.x - railX) * .35f;
                var to = new Vector2(leafX, y);
                float bendX = Mathf.Lerp(from.x, to.x, .55f);
                SetCurve(lesson.fork, size, from, new Vector2(bendX, from.y), new Vector2(bendX, y), to, mobile, joint: true);
                LayoutLesson(lesson, leafX, y, laneLeft, captionWidth, portrait);

                if (!animate) continue;
                var rect = (RectTransform)lesson.transform;
                _lessonFades[i] = GetFadeGroup(rect);
                _lessonPositions[i] = rect.anchoredPosition;
                _forkStarts[i] = _entryRoute ? Mathf.Lerp(EntryEnd, TrunkEnd, reach) : TrunkEnd * reach;
            }

            return railEnd;
        }

        internal static void LayoutConnector(MapRouteGraphic route, Vector2 size, Vector2 start, Vector2 end,
            bool mobile, bool followsPath)
        {
            Vector2 offset = end - start;
            float run = Mathf.Abs(offset.x);
            if (offset.y >= 30f && run > 1.5f * offset.y)
            {
                // Drop clear of the card before the long run, then round into the vertical rail.
                float direction = Mathf.Sign(offset.x);
                float radius = Mathf.Min(34f, Mathf.Min(run * .16f, offset.y * .7f));
                var horizontal = new Vector2(direction * radius, 0);
                var vertical = new Vector2(0, radius);
                Vector2 turn = end - horizontal - vertical;
                Vector2 lead = start + Vector2.up * ((turn.y - start.y) * .72f);
                float approachRun = Mathf.Min(20f, (run - radius) * .35f);
                var approach = new Vector2(start.x + direction * approachRun, turn.y);
                SetCurve(route, size, start, lead, approach, turn, mobile);
                route.Continuation = new MapRouteGraphic.Cubic(turn, turn + horizontal * QuarterCircleHandle,
                    end - vertical * QuarterCircleHandle, end);
            }
            else
            {
                float handle = offset.y * .46f;
                SetCurve(route, size, start, start + Vector2.up * handle, end - Vector2.up * handle, end, mobile);
            }
            route.JoinedStart = followsPath;
            route.JoinedEnd = true;
        }

        private static void SetCurve(MapRouteGraphic route, Vector2 size, Vector2 start, Vector2 control1,
            Vector2 control2, Vector2 end, bool mobile, bool joint = false)
        {
            Box(route.rectTransform, 0, 0, size.x, size.y);
            route.referenceSize = size;
            route.start = start;
            route.control1 = control1;
            route.control2 = control2;
            route.end = end;
            route.Continuation = null;
            route.JoinedStart = route.JoinedEnd = false;
            route.drawJoint = joint;
            route.joint = start;
            route.SmoothMobileEdges = mobile;
            route.raycastTarget = false;
            route.SetVerticesDirty();
        }

        private static void LayoutLesson(MapLessonView lesson, float leafX, float rowCenter, float laneLeft,
            float captionWidth, bool portrait)
        {
            lesson.label.fontSize = portrait ? 16 : 15;
            lesson.label.alignment = TextAlignmentOptions.Center;
            Vector2 labelSize = lesson.MeasureLabel(captionWidth);
            float labelLeft = Mathf.Clamp(leafX - labelSize.x / 2, laneLeft, laneLeft + captionWidth - labelSize.x);
            float labelTop = rowCenter + DiamondHeight / 2 + LabelGap;
            float left = Mathf.Min(leafX - DiamondWidth / 2, labelLeft) - TouchPadding;
            float right = Mathf.Max(leafX + DiamondWidth / 2, labelLeft + labelSize.x) + TouchPadding;
            float top = rowCenter - DiamondHeight / 2 - TouchPadding;
            float height = labelTop + labelSize.y + TouchPadding - top;

            var rect = (RectTransform)lesson.transform;
            Box(rect, left, top, right - left, height);
            lesson.GetComponent<CanvasRenderer>().cullTransparentMesh = false;
            var diamond = lesson.diamond.rectTransform;
            Box(diamond, 0, 0, DiamondSpriteWidth, DiamondSpriteHeight);
            diamond.pivot = new Vector2(.5f, .5f);
            diamond.anchoredPosition = new Vector2(leafX - left, top - rowCenter);
            lesson.ApplyDiamondScale();

            var frame = lesson.labelFrame;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = 2;
            Box(frame.rectTransform, labelLeft - left, labelTop - top, labelSize.x, labelSize.y);
            var text = lesson.label.rectTransform;
            text.anchorMin = Vector2.zero;
            text.anchorMax = Vector2.one;
            text.offsetMin = new Vector2(7, 3);
            text.offsetMax = new Vector2(-7, -3);
        }

        internal void SetReveal(float progress, bool opening)
        {
            if (!Application.IsPlaying(gameObject) || _lessonFades?.Length != lessons.Length) return;

            if (_entryRoute) _entryRoute.SetVisibleRange(0f, Phase(progress, 0f, EntryEnd));
            trunk.SetVisibleRange(0f, Phase(progress, _entryRoute ? EntryEnd : 0f, TrunkEnd));
            _titleFade.alpha = Mathf.SmoothStep(0f, 1f, Phase(progress, .05f, .32f));
            for (int i = 0; i < lessons.Length; i++)
            {
                var fork = lessons[i].fork;
                float start = _forkStarts[i];
                fork.SetVisibleRange(0f, Mathf.SmoothStep(0f, 1f, Phase(progress, start, start + .16f)));

                float arrival = Phase(progress, start + .13f, start + .34f);
                float remaining = 1f - arrival;
                var rect = (RectTransform)lessons[i].transform;
                rect.localScale = Vector3.one * (1f + .16f * remaining * remaining * (1.45f - 2.45f * remaining));
                rect.anchoredPosition = _lessonPositions[i] + Vector2.right *
                    (Mathf.Sign(fork.start.x - fork.end.x) * 9f * remaining * remaining);
                var fade = _lessonFades[i];
                fade.alpha = Mathf.SmoothStep(0f, 1f, arrival);
                fade.blocksRaycasts = fade.interactable = opening && arrival >= 1f;
            }
        }

        private static CanvasGroup GetFadeGroup(Transform target) =>
            target.TryGetComponent(out CanvasGroup group) ? group : target.gameObject.AddComponent<CanvasGroup>();

        private static float Phase(float progress, float start, float end) =>
            Mathf.InverseLerp(start, end, progress);

        public static void Box(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }
    }
}

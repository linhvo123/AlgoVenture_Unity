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

        private const float TopicCaptionSpan = 330;
        private const float HeadingSpace = 28;
        private const float PortraitRailInset = 12;
        private const float PortraitRailClearance = 10;
        private const float RailBend = 28;
        private const float RailClearance = 22;
        private const float QuarterCircleHandle = .55228475f;
        private const float SideConnectorDrop = 24f;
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
        [NonSerialized] private Vector2[] _captionSizes;
        [NonSerialized] private bool _portrait;
        [NonSerialized] private float _portraitRevealCenter;

        // Consecutive lessons on the same side are two steps apart.
        internal static float UpperJoinGap(bool compact) => compact ? 12f : 24f;

        internal static float RowStep(float captionHeight, bool portrait, bool compact)
        {
            float tileHeight = DiamondHeight + LabelGap + captionHeight + (compact ? 6 : 2 * TouchPadding + 6);
            return Mathf.Max(portrait ? 100 : 54, Mathf.Ceil(portrait ? tileHeight : tileHeight / 2));
        }

        private static float FirstRowCenter(float rowStep, bool compact) => (compact ? 3f : HeadingSpace) + rowStep / 2;

        internal float Height(float rowStep, bool portrait, bool compact)
        {
            float bottom = 0;
            for (int i = 0; i < lessons.Length; i++)
            {
                int row = upper && !portrait ? lessons.Length - 1 - i : i;
                bottom = Mathf.Max(bottom, row * rowStep + _captionSizes[i].y);
            }
            return FirstRowCenter(rowStep, compact) + DiamondHeight / 2 + LabelGap + bottom;
        }

        private float RailX(float width, bool portrait) =>
            portrait ? (upper ? width - PortraitRailInset : PortraitRailInset) : width / 2;

        private int LessonSide(int index, bool portrait)
        {
            if (portrait) return upper ? -1 : 1;
            return (index % 2 == 0) == sideBranch ? 1 : -1;
        }

        private static Vector2 CaptionLane(float railX, Vector2 bounds, int side, bool portrait)
        {
            float clearance = portrait ? PortraitRailClearance : RailClearance;
            return side < 0
                ? new Vector2(Mathf.Max(bounds.x, railX - TopicCaptionSpan / 2), railX - clearance)
                : new Vector2(railX + clearance, Mathf.Min(bounds.y, railX + TopicCaptionSpan / 2));
        }

        internal float MeasureCaptionHeight(float width, Vector2 bounds, bool portrait)
        {
            float railX = RailX(width, portrait);
            float height = 0;
            if (_captionSizes?.Length != lessons.Length) _captionSizes = new Vector2[lessons.Length];
            for (int i = 0; i < lessons.Length; i++)
            {
                var lesson = lessons[i];
                Vector2 lane = CaptionLane(railX, bounds, LessonSide(i, portrait), portrait);
                lesson.label.fontSize = portrait ? 16 : 15;
                lesson.label.alignment = TextAlignmentOptions.Center;
                _captionSizes[i] = lesson.MeasureLabel(lane.y - lane.x);
                height = Mathf.Max(height, _captionSizes[i].y);
            }
            return height;
        }

        internal void Layout(bool portrait, float width, float row, float height, Vector2 bounds,
            Vector2? entryOrigin, bool mobile, bool compact)
        {
            if (lessons.Length == 0) return;

            var size = new Vector2(width, height);
            bool growsUp = upper && !portrait;
            float railX = RailX(width, portrait);
            float firstRowY = FirstRowCenter(row, compact);
            float lastRowY = firstRowY + (lessons.Length - 1) * row;
            _portrait = portrait;

            if (compact)
            {
                int firstVisible = growsUp ? lessons.Length - 1 : 0;
                Vector2 lane = CaptionLane(railX, bounds, -LessonSide(firstVisible, false), false);
                float headingWidth = Mathf.Min(110, lane.y - lane.x);
                Box(title, (lane.x + lane.y - headingWidth) / 2, firstRowY - 12, headingWidth, 24);
            }
            else if (growsUp)
                Box(title, railX - 60, 0, 120, 24);
            else
            {
                Vector2 titleLane = CaptionLane(railX, bounds, portrait ? LessonSide(0, true) : 1, portrait);
                float titleWidth = Mathf.Min(110, titleLane.y - titleLane.x);
                float titleLeft = portrait ? (titleLane.x + titleLane.y - titleWidth) / 2 : titleLane.x;
                Box(title, titleLeft, 0, titleWidth, 24);
            }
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

            float entryY = compact && sideBranch ? firstRowY - 16f : 0f;
            Vector2 railStart = new Vector2(railX, portrait ? firstRowY - 7 : growsUp ? height + UpperJoinGap(compact) : entryY);
            Vector2 railEnd = new Vector2(railX, portrait ? lastRowY + 7 : growsUp ? firstRowY : lastRowY);
            Vector2 junction = railStart;
            if (portrait)
            {
                SetCurve(trunk, size, railStart, Vector2.Lerp(railStart, railEnd, 1f / 3f),
                    Vector2.Lerp(railStart, railEnd, 2f / 3f), railEnd, mobile);
                junction.y = firstRowY + (lessons.Length - 1) / 2 * row;
                _portraitRevealCenter = trunk.ParameterAtY(junction.y);
            }
            else
            {
                Vector2 middle = (railStart + railEnd) * .5f;
                Vector2 verticalHandle = (railEnd - railStart) / 6f;
                Vector2 middleHandle = verticalHandle - Vector2.right * (LessonSide(0, false) * RailBend);
                SetCurve(trunk, size, railStart, railStart + verticalHandle, middle - middleHandle, middle, mobile);
                trunk.Continuation = new MapRouteGraphic.Cubic(middle, middle + middleHandle, railEnd - verticalHandle, railEnd);
            }
            trunk.transform.SetAsFirstSibling();

            var entry = transform.Find("MobileEntry");
            _entryRoute = null;
            if (entry)
            {
                entry.gameObject.SetActive(entryOrigin.HasValue);
                if (entryOrigin is Vector2 origin)
                {
                    _entryRoute = entry.GetComponent<MapRouteGraphic>();
                    if (portrait)
                    {
                        // The side path arrives under the gold joint, so the stem has no cap across the junction.
                        var approach = new Vector2(sideBranch ? origin.x : Mathf.Lerp(origin.x, junction.x, .45f), junction.y);
                        var departure = sideBranch ? Vector2.Lerp(origin, approach, .72f)
                            : new Vector2(Mathf.Lerp(origin.x, junction.x, .65f), origin.y);
                        SetCurve(_entryRoute, size, origin, departure, approach, junction, mobile);
                        _entryRoute.JoinedEnd = true;
                    }
                    else LayoutConnector(_entryRoute, size, origin, railStart, mobile);
                    entry.SetAsFirstSibling();
                }
            }
            trunk.JoinedStart = !portrait && _entryRoute;

            for (int i = 0; i < lessons.Length; i++)
            {
                var lesson = lessons[i];
                int visualRow = growsUp ? lessons.Length - 1 - i : i;
                float y = firstRowY + visualRow * row;
                int side = LessonSide(i, portrait);
                float joinY = y + (portrait ? 0 : growsUp ? 8 : -8);
                float reach = trunk.ParameterAtY(joinY);
                Vector2 from = trunk.PointAt(reach);
                Vector2 lane = CaptionLane(railX, bounds, side, portrait);
                float leafX = railX + side * (portrait ? 66 : 46) + (from.x - railX) * .35f;
                var to = new Vector2(leafX, y);
                float bendX = Mathf.Lerp(from.x, to.x, .55f);
                SetCurve(lesson.fork, size, from, new Vector2(bendX, from.y), new Vector2(bendX, y), to, mobile, joint: true);
                LayoutLesson(lesson, leafX, y, lane, _captionSizes[i], compact);

                if (!animate) continue;
                var rect = (RectTransform)lesson.transform;
                _lessonFades[i] = GetFadeGroup(rect);
                _lessonPositions[i] = rect.anchoredPosition;
                if (portrait)
                    reach = Mathf.InverseLerp(_portraitRevealCenter, reach < _portraitRevealCenter ? 0f : 1f, reach);
                _forkStarts[i] = _entryRoute ? Mathf.Lerp(EntryEnd, TrunkEnd, reach) : TrunkEnd * reach;
            }
        }

        private void LayoutConnector(MapRouteGraphic route, Vector2 size, Vector2 start, Vector2 end, bool mobile)
        {
            Vector2 offset = end - start;
            float run = Mathf.Abs(offset.x);
            if (offset.y >= 22f && run > 1.5f * offset.y)
            {
                // Drop clear of the card before the long run, then round into the vertical rail.
                float direction = Mathf.Sign(offset.x);
                float radius = Mathf.Min(34f, Mathf.Min(run * .16f, offset.y * .7f));
                if (sideBranch) radius = Mathf.Min(radius, Mathf.Max(8f, offset.y - SideConnectorDrop));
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

        private static void LayoutLesson(MapLessonView lesson, float leafX, float rowCenter, Vector2 lane,
            Vector2 labelSize, bool compact)
        {
            float labelLeft = Mathf.Clamp(leafX - labelSize.x / 2, lane.x, lane.y - labelSize.x);
            float labelTop = rowCenter + DiamondHeight / 2 + LabelGap;
            float left = Mathf.Min(leafX - DiamondWidth / 2, labelLeft) - TouchPadding;
            float right = Mathf.Max(leafX + DiamondWidth / 2, labelLeft + labelSize.x) + TouchPadding;
            float verticalPadding = compact ? 2f : TouchPadding;
            float top = rowCenter - DiamondHeight / 2 - verticalPadding;
            float height = labelTop + labelSize.y + verticalPadding - top;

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

        internal void SetReveal(float progress, bool opening, float titleVisibility)
        {
            if (!Application.IsPlaying(gameObject) || _lessonFades?.Length != lessons.Length) return;

            if (_entryRoute) _entryRoute.SetVisibleRange(0f, Phase(progress, 0f, EntryEnd));
            float stem = Phase(progress, _entryRoute ? EntryEnd : 0f, TrunkEnd);
            if (_portrait)
                trunk.SetVisibleRange(Mathf.Lerp(_portraitRevealCenter, 0f, stem), Mathf.Lerp(_portraitRevealCenter, 1f, stem));
            else trunk.SetVisibleRange(0f, stem);
            _titleFade.alpha = titleVisibility * Mathf.SmoothStep(0f, 1f, Phase(progress, .05f, .32f));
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

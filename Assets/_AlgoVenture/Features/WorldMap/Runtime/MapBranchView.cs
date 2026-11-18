using System;
using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapBranchView : MonoBehaviour
    {
        public bool upper;
        public bool sideBranch;
        public RectTransform title;
        public MapRouteGraphic trunk;
        public MapLessonView[] lessons;

        // Keep the facing Sort and Matrix labels and their touch areas apart.
        internal const float LandscapeSideBranchOffset = 312;
        private const float DiamondSpriteWidth = 44;
        private const float DiamondSpriteHeight = 48;
        private const float DiamondHeight = DiamondSpriteHeight * MapLessonView.DiamondBaseScale;
        private const float LabelTop = DiamondHeight + 3;
        private const float TouchPadding = 6;
        private const float MapMargin = 4;
        private const float PortraitTopicClearance = 6;
        private const float PortraitLabelFontSize = 16;
        private const float EntryEnd = .18f;
        private const float TrunkEnd = .65f;
        [NonSerialized] private MapRouteGraphic _entryRoute;
        [NonSerialized] private CanvasGroup _titleFade;
        [NonSerialized] private CanvasGroup[] _lessonFades;
        [NonSerialized] private float[] _forkStarts;
        [NonSerialized] private Vector2[] _lessonPositions;
        [NonSerialized] private bool _portrait;
        [NonSerialized] private float _portraitRevealCenter = .5f;

        internal float PortraitRowHeight(float mapWidth)
        {
            const float rowGap = 8;
            float height = 100;
            foreach (var lesson in lessons)
            {
                lesson.label.fontSize = PortraitLabelFontSize;
                float labelHeight = lesson.MeasureLabel(PortraitLabelWidth(mapWidth)).y;
                height = Mathf.Max(height, LabelTop + labelHeight + 2 * TouchPadding + rowGap);
            }
            return Mathf.Ceil(height);
        }

        private static float PortraitLabelWidth(float mapWidth) =>
            (mapWidth - MapJourneyLayout.PortraitTopicWidth) / 2 - PortraitTopicClearance - MapMargin;

        public void Layout(bool portrait,float width,float row,float sideEntryOffset=0,Vector2? landscapeEntry=null,
            bool mobile = false)
        {
            const float diamondWidth = DiamondSpriteWidth * MapLessonView.DiamondBaseScale;
            const float referenceRow = 49;
            const float firstLessonY = 19;
            const float forkOffset = 13;
            int count=lessons.Length;float height=count*row,referenceHeight=count*referenceRow;
            bool directMobile = mobile && count == 1;
            bool curvedMobile = mobile && !directMobile;
            bool curvedSideEntry = sideBranch && landscapeEntry.HasValue && count > 1;
            _portrait = portrait;
            _portraitRevealCenter = .5f;
            bool animate = Application.IsPlaying(gameObject);
            if (animate)
            {
                _titleFade = GetFadeGroup(title);
                if (_lessonFades?.Length != count)
                {
                    _lessonFades = new CanvasGroup[count];
                    _forkStarts = new float[count];
                    _lessonPositions = new Vector2[count];
                }
            }
            // Leave space for the gold connector beside each diamond on narrow screens.
            float portraitLabelSpineX = upper ? 120f : 80f;
            float mobileSpineX = portraitLabelSpineX;
            float mobileJunctionY = referenceHeight / 2;
            float portraitTopicEdge = upper ? 200 + 8 / width * 200 : -8 / width * 200;
            if (curvedMobile && !sideBranch)
            {
                // Move the spine toward the topic to expose more of the curve beside the diamond.
                mobileSpineX += upper ? 18 : -18;
                mobileJunctionY += upper ? -9 : 9;
            }
            Box(title,landscapeEntry.HasValue?42:0,-30,width,24);
            trunk.enabled = !directMobile;
            Box(trunk.rectTransform,0,0,width,height);
            trunk.referenceSize=new Vector2(200,referenceHeight);
            if (curvedMobile)
            {
                float firstJointY = MobileJointY(firstLessonY, mobileJunctionY);
                float lastJointY = MobileJointY(firstLessonY + referenceRow * (count - 1), mobileJunctionY);
                trunk.start = new Vector2(mobileSpineX, Mathf.Min(firstJointY, mobileJunctionY));
                trunk.end = new Vector2(mobileSpineX, Mathf.Max(lastJointY, mobileJunctionY));
                trunk.control1 = Vector2.Lerp(trunk.start, trunk.end, 1f / 3f);
                trunk.control2 = Vector2.Lerp(trunk.start, trunk.end, 2f / 3f);
                _portraitRevealCenter = trunk.ParameterAtY(mobileJunctionY);
            }
            else if(portrait)
            {
                // The stem has a horizontal entry from the topic, then the vertical lesson spine.
                // Render the entry on a separate curve so it shares the exact same junction.
                trunk.start=new Vector2(mobileSpineX,19);trunk.control1=trunk.start;
                trunk.end=new Vector2(mobileSpineX,sideBranch && count==1?referenceHeight/2:referenceHeight-30);trunk.control2=trunk.end;
            }
            else
            {
                // Start below the lower heading so its background cannot slice off the round cap.
                trunk.start=new Vector2(100,upper?referenceHeight+36*49/row:0);
                trunk.control1=new Vector2(96,referenceHeight*.62f);trunk.control2=new Vector2(104,referenceHeight*.38f);
                trunk.end=new Vector2(100,upper?19:referenceHeight-30);
                if (sideBranch)
                {
                    // The first two Matrix lessons branch from the point where the entry turns vertical.
                    if (curvedSideEntry)
                        trunk.start = new Vector2(trunk.start.x, firstLessonY + referenceRow - forkOffset);
                    trunk.control1 = Vector2.Lerp(trunk.start, trunk.end, 1f / 3f);
                    trunk.control2 = Vector2.Lerp(trunk.start, trunk.end, 2f / 3f);
                }
            }
            trunk.SmoothMobileEdges = mobile;
            trunk.raycastTarget=false;trunk.SetVerticesDirty();
            Transform entry=transform.Find("MobileEntry");
            _entryRoute = null;
            if(entry)
            {
                bool hasEntry = !directMobile && (portrait || landscapeEntry.HasValue);
                entry.gameObject.SetActive(hasEntry);
                if(hasEntry)
                {
                    var route = _entryRoute = entry.GetComponent<MapRouteGraphic>();
                    Box(route.rectTransform,0,0,width,height);route.referenceSize=new Vector2(200,referenceHeight);
                    if (landscapeEntry is Vector2 origin)
                    {
                        route.start = new Vector2(origin.x / width * 200, origin.y * referenceRow / row);
                        route.end = trunk.start;
                        route.control1 = route.start;
                        route.control2 = route.end;
                        if (curvedSideEntry)
                        {
                            route.control1 += new Vector2(6, 120 * referenceRow / row);
                            // A vertical tangent joins the straight Matrix trunk without a corner.
                            route.control2 -= new Vector2(0, 92 * referenceRow / row);
                        }
                    }
                    else
                    {
                        float edge=portraitTopicEdge;
                        float entryY = sideBranch ? sideEntryOffset * 49 / row : referenceHeight / 2;
                        route.start=new Vector2(edge,entryY);route.control1=new Vector2(upper?150:50,entryY);
                        route.control2=route.end=new Vector2(mobileSpineX,mobileJunctionY);
                        if (sideBranch)
                        {
                            // Keep this entry in the clear lane beside Sort's labels.
                            route.control1=route.control2=new Vector2(edge,referenceHeight/2);
                        }
                        else if (curvedMobile)
                        {
                            route.control1 = new Vector2(Mathf.Lerp(edge, mobileSpineX, .6f), entryY);
                            route.control2 = new Vector2(mobileSpineX, (entryY + mobileJunctionY) / 2);
                        }
                    }
                    route.SmoothMobileEdges = mobile;
                    route.SetVerticesDirty();
                }
            }
            // Layer the entry under the trunk and both purple paths under the gold joints.
            trunk.transform.SetAsFirstSibling();
            if (entry) entry.SetAsFirstSibling();
            var branchRect = (RectTransform)transform;
            float branchLeft = branchRect.anchoredPosition.x;
            float mapWidth = ((RectTransform)branchRect.parent).rect.width;
            float labelMin = MapMargin;
            float labelMax = mapWidth - MapMargin;
            if (portrait)
            {
                float laneWidth = PortraitLabelWidth(mapWidth);
                if (upper) labelMax = labelMin + laneWidth;
                else labelMin = labelMax - laneWidth;
            }
            for(int i=0;i<count;i++)
            {
                bool right = (i % 2 == 0) == sideBranch;
                bool firstSideLesson = curvedSideEntry && i == 0;
                float x = portrait ? (upper ? 70 : 130) : (right ? 142 : 58);
                float y = upper && !portrait
                    ? referenceHeight - referenceRow * (i + 1) + firstLessonY
                    : referenceRow * i + firstLessonY;
                var fork=lessons[i].fork;Box(fork.rectTransform,0,0,width,height);fork.referenceSize=trunk.referenceSize;
                if (directMobile)
                {
                    float entryY = sideBranch ? sideEntryOffset * referenceRow / row : y;
                    fork.start = fork.control1 = new Vector2(portraitTopicEdge, entryY);
                    fork.end = fork.control2 = new Vector2(x, y);
                }
                else if (curvedMobile)
                {
                    float jointY = MobileJointY(y, mobileJunctionY);
                    fork.start = new Vector2(mobileSpineX, jointY);
                    fork.control1 = new Vector2(mobileSpineX, Mathf.Lerp(jointY, y, .65f));
                    fork.control2 = new Vector2(Mathf.Lerp(mobileSpineX, x, .55f), y);
                    fork.end = new Vector2(x, y);
                }
                else if(portrait)
                {
                    fork.start=new Vector2(mobileSpineX,y);fork.control1=new Vector2(mobileSpineX+(upper?-12:12),y);
                    fork.control2=new Vector2(x+(upper?12:-12),y);fork.end=new Vector2(x,y);
                }
                else if (firstSideLesson)
                {
                    y = trunk.start.y;
                    fork.control1 = fork.start = trunk.start;
                    fork.control2 = fork.end = new Vector2(x, y);
                }
                else
                {
                    float from=y+(upper?forkOffset:-forkOffset);
                    fork.start=new Vector2(100,from);fork.control1=new Vector2(100,y);
                    fork.control2=new Vector2(x,from);fork.end=new Vector2(x,y);
                }
                fork.SmoothMobileEdges = mobile;
                fork.drawJoint=!directMobile;fork.joint=fork.start;fork.raycastTarget=false;fork.SetVerticesDirty();
                var lesson = lessons[i];
                lesson.label.fontSize = portrait ? PortraitLabelFontSize : 15;
                Vector2 labelSize = portrait ? lesson.MeasureLabel(labelMax - labelMin) : lesson.MeasureLabel();
                float leafX = x / 200 * width;
                float stemX = (portrait ? portraitLabelSpineX : fork.start.x) / 200 * width;
                // The next right-hand diamond is close below the first Matrix diamond.
                float labelLeft = firstSideLesson ? diamondWidth / 2 + 7 :
                    LabelOffset(leafX, stemX, labelSize.x, branchLeft, labelMin, labelMax) - labelSize.x / 2;
                float labelY = firstSideLesson ? (DiamondHeight - labelSize.y) / 2 : LabelTop;
                float touchLeft = Mathf.Min(-diamondWidth / 2, labelLeft) - TouchPadding;
                float touchRight = Mathf.Max(diamondWidth / 2, labelLeft + labelSize.x) + TouchPadding;
                // Keep the transparent button graphic available for raycasts around the artwork.
                lesson.GetComponent<CanvasRenderer>().cullTransparentMesh = false;
                var lessonRect = (RectTransform)lesson.transform;
                Box(lessonRect, leafX + touchLeft,
                    y / referenceHeight * height - DiamondHeight / 2 - TouchPadding,
                    touchRight - touchLeft, Mathf.Max(DiamondHeight, labelY + labelSize.y) + 2 * TouchPadding);
                if (animate)
                {
                    _lessonFades[i] = GetFadeGroup(lessonRect);
                    _lessonPositions[i] = lessonRect.anchoredPosition;
                    float reach = trunk.ParameterAtY(fork.start.y);
                    _forkStarts[i] = directMobile ? 0f : portrait
                        ? Mathf.Lerp(EntryEnd, TrunkEnd, Mathf.InverseLerp(_portraitRevealCenter,
                            reach < _portraitRevealCenter ? 0f : 1f, reach))
                        : _entryRoute ? Mathf.Lerp(EntryEnd,TrunkEnd,reach) : TrunkEnd * reach;
                }
                var diamond = lesson.diamond.rectTransform;
                Box(diamond, 0, 0, DiamondSpriteWidth, DiamondSpriteHeight);
                diamond.pivot = new Vector2(.5f, .5f);
                diamond.anchoredPosition = new Vector2(-touchLeft, -TouchPadding - DiamondHeight / 2);
                lesson.ApplyDiamondScale();
                var frame = lesson.labelFrame;
                frame.type=UnityEngine.UI.Image.Type.Sliced;frame.pixelsPerUnitMultiplier=2;
                Box(frame.rectTransform, labelLeft - touchLeft, labelY + TouchPadding, labelSize.x, labelSize.y);
                var text=lesson.label.rectTransform;
                text.anchorMin=Vector2.zero;text.anchorMax=Vector2.one;
                text.offsetMin=new Vector2(7,3);text.offsetMax=new Vector2(-7,-3);
            }
        }

        internal void SetReveal(float progress, bool opening)
        {
            if (!Application.IsPlaying(gameObject) || _lessonFades?.Length != lessons.Length) return;

            if (_entryRoute) _entryRoute.SetVisibleRange(0f, Phase(progress, 0f, EntryEnd));
            float stem = Phase(progress, _entryRoute ? EntryEnd : 0f, TrunkEnd);
            if (_portrait)
            {
                // Reveal the two halves outward from the entry junction.
                trunk.SetVisibleRange(Mathf.Lerp(_portraitRevealCenter, 0f, stem),
                    Mathf.Lerp(_portraitRevealCenter, 1f, stem));
            }
            else
            {
                trunk.SetVisibleRange(0f, stem);
            }

            _titleFade.alpha = Mathf.SmoothStep(0f, 1f, Phase(progress, .05f, .32f));
            for (int i = 0; i < lessons.Length; i++)
            {
                var fork = lessons[i].fork;
                float start = _forkStarts[i];
                fork.SetVisibleRange(0f, Mathf.SmoothStep(0f, 1f, Phase(progress, start, start + .16f)));

                float arrival = Phase(progress, start + .13f, start + .34f);
                float remaining = 1f - arrival;
                // A small overshoot gives the diamond and its label a soft landing.
                float scale = 1f + .16f * remaining * remaining * (1.45f - 2.45f * remaining);
                var rect = (RectTransform)lessons[i].transform;
                rect.localScale = Vector3.one * scale;
                rect.anchoredPosition = _lessonPositions[i] + Vector2.right *
                    (Mathf.Sign(fork.start.x - fork.end.x) * 9f * remaining * remaining);
                var fade = _lessonFades[i];
                fade.alpha = Mathf.SmoothStep(0f, 1f, arrival);
                fade.blocksRaycasts = fade.interactable = opening && arrival >= 1f;
            }
        }

        private static CanvasGroup GetFadeGroup(Transform target)
        {
            var group = target.GetComponent<CanvasGroup>();
            return group ? group : target.gameObject.AddComponent<CanvasGroup>();
        }

        private static float Phase(float progress, float start, float end) =>
            Mathf.InverseLerp(start, end, progress);

        private static float MobileJointY(float lessonY, float junctionY) =>
            lessonY + Mathf.Clamp((junctionY - lessonY) * .65f, -11f, 11f);

        private static float LabelOffset(float leafX, float stemX, float labelWidth, float branchLeft, float labelMin, float labelMax)
        {
            const float clearance = 7;
            float halfLabel = labelWidth / 2;
            float needed = halfLabel + clearance - Mathf.Abs(leafX - stemX);
            bool left = leafX < stemX;
            float labelCenter = branchLeft + leafX;
            float preferredCenter = labelCenter + (left ? -1 : 1) * Mathf.Max(0, needed);
            return Mathf.Clamp(preferredCenter, labelMin + halfLabel, labelMax - halfLabel) - labelCenter;
        }
        public static void Box(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
            rect.localScale=Vector3.one;rect.localRotation=Quaternion.identity;
        }
    }
}

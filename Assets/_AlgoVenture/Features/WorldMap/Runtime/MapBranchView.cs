using System;
using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapBranchView : MonoBehaviour
    {
        public bool upper;
        public RectTransform title;
        public MapRouteGraphic trunk;
        public MapLessonView[] lessons;

        private const float EntryEnd = .18f;
        private const float TrunkEnd = .65f;
        [NonSerialized] private MapRouteGraphic _entryRoute;
        [NonSerialized] private CanvasGroup _titleFade;
        [NonSerialized] private CanvasGroup[] _lessonFades;
        [NonSerialized] private float[] _forkStarts;
        [NonSerialized] private Vector2[] _lessonPositions;
        [NonSerialized] private bool _portrait;

        public void Layout(bool portrait,float width,float row)
        {
            const float diamondSpriteWidth = 44;
            const float diamondSpriteHeight = 48;
            const float diamondWidth = diamondSpriteWidth * MapLessonView.DiamondBaseScale;
            const float diamondHeight = diamondSpriteHeight * MapLessonView.DiamondBaseScale;
            const float labelTop = diamondHeight + 3;
            const float touchPadding = 6;
            int count=lessons.Length;float height=count*row,referenceHeight=count*49;
            _portrait = portrait;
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
            float mobileSpineX = upper ? 120f : 80f;
            Box(title,0,-30,width,24);
            Box(trunk.rectTransform,0,0,width,height);
            trunk.referenceSize=new Vector2(200,referenceHeight);
            if(portrait)
            {
                // The stem has a horizontal entry from the topic, then the vertical lesson spine.
                // Render the entry on a separate curve so it shares the exact same junction.
                trunk.start=new Vector2(mobileSpineX,19);trunk.control1=trunk.start;
                trunk.end=new Vector2(mobileSpineX,referenceHeight-30);trunk.control2=trunk.end;
            }
            else
            {
                // Start below the lower heading so its background cannot slice off the round cap.
                trunk.start=new Vector2(100,upper?referenceHeight+36*49/row:0);
                trunk.control1=new Vector2(96,referenceHeight*.62f);trunk.control2=new Vector2(104,referenceHeight*.38f);
                trunk.end=new Vector2(100,upper?19:referenceHeight-30);
            }
            trunk.raycastTarget=false;trunk.SetVerticesDirty();
            Transform entry=transform.Find("MobileEntry");
            if(entry)
            {
                entry.gameObject.SetActive(portrait);
                if(portrait)
                {
                    var route = _entryRoute = entry.GetComponent<MapRouteGraphic>();
                    Box(route.rectTransform,0,0,width,height);route.referenceSize=new Vector2(200,referenceHeight);
                    float edge=upper?200+8/width*200:-8/width*200;
                    route.start=new Vector2(edge,referenceHeight/2);route.control1=new Vector2(upper?150:50,referenceHeight/2);
                    route.control2=route.end=new Vector2(mobileSpineX,referenceHeight/2);route.SetVerticesDirty();
                }
            }
            // Layer the entry under the trunk and both purple paths under the gold joints.
            trunk.transform.SetAsFirstSibling();
            if (entry) entry.SetAsFirstSibling();
            var branchRect = (RectTransform)transform;
            float branchLeft = branchRect.anchoredPosition.x;
            float mapWidth = ((RectTransform)branchRect.parent).rect.width;
            for(int i=0;i<count;i++)
            {
                float x=portrait?(upper?70:130):(i%2==0?58:142);
                float y=portrait?49*i+19:upper?referenceHeight-49*(i+1)+19:49*i+19;
                var fork=lessons[i].fork;Box(fork.rectTransform,0,0,width,height);fork.referenceSize=trunk.referenceSize;
                if(portrait)
                {
                    fork.start=new Vector2(mobileSpineX,y);fork.control1=new Vector2(mobileSpineX+(upper?-12:12),y);
                    fork.control2=new Vector2(x+(upper?12:-12),y);fork.end=new Vector2(x,y);
                }
                else
                {
                    float from=y+(upper?13:-13);
                    fork.start=new Vector2(100,from);fork.control1=new Vector2(100,y);
                    fork.control2=new Vector2(x,from);fork.end=new Vector2(x,y);
                }
                fork.drawJoint=true;fork.joint=fork.start;fork.raycastTarget=false;fork.SetVerticesDirty();
                var lesson = lessons[i];
                lesson.label.fontSize = portrait ? 16 : 15;
                Vector2 labelSize = lesson.MeasureLabel();
                float leafX = x / 200 * width;
                float stemX = fork.start.x / 200 * width;
                float labelOffset = LabelOffset(leafX, stemX, labelSize.x, branchLeft, mapWidth);
                float labelLeft = labelOffset - labelSize.x / 2;
                float touchLeft = Mathf.Min(-diamondWidth / 2, labelLeft) - touchPadding;
                float touchRight = Mathf.Max(diamondWidth / 2, labelLeft + labelSize.x) + touchPadding;
                // Keep the transparent button graphic available for raycasts around the artwork.
                lesson.GetComponent<CanvasRenderer>().cullTransparentMesh = false;
                var lessonRect = (RectTransform)lesson.transform;
                Box(lessonRect, leafX + touchLeft,
                    y / referenceHeight * height - diamondHeight / 2 - touchPadding,
                    touchRight - touchLeft, labelTop + labelSize.y + 2 * touchPadding);
                if (animate)
                {
                    _lessonFades[i] = GetFadeGroup(lessonRect);
                    _lessonPositions[i] = lessonRect.anchoredPosition;
                    float reach = trunk.ParameterAtY(fork.start.y);
                    _forkStarts[i] = portrait
                        ? Mathf.Lerp(EntryEnd, TrunkEnd, 2 * Mathf.Abs(reach - .5f))
                        : TrunkEnd * reach;
                }
                var diamond = lesson.diamond.rectTransform;
                Box(diamond, 0, 0, diamondSpriteWidth, diamondSpriteHeight);
                diamond.pivot = new Vector2(.5f, .5f);
                diamond.anchoredPosition = new Vector2(-touchLeft, -touchPadding - diamondHeight / 2);
                lesson.ApplyDiamondScale();
                var frame = lesson.labelFrame;
                frame.type=UnityEngine.UI.Image.Type.Sliced;frame.pixelsPerUnitMultiplier=2;
                Box(frame.rectTransform, labelLeft - touchLeft, labelTop + touchPadding, labelSize.x, labelSize.y);
                var text=lesson.label.rectTransform;
                text.anchorMin=Vector2.zero;text.anchorMax=Vector2.one;
                text.offsetMin=new Vector2(7,3);text.offsetMax=new Vector2(-7,-3);
            }
        }

        internal void SetReveal(float progress, bool opening)
        {
            if (!Application.IsPlaying(gameObject) || _lessonFades?.Length != lessons.Length) return;

            float stem = Phase(progress, _portrait ? EntryEnd : 0f, TrunkEnd);
            if (_portrait)
            {
                // On mobile, the entry connects the topic to the middle of the spine.
                if (_entryRoute) _entryRoute.SetVisibleRange(0f, Phase(progress, 0f, EntryEnd));
                trunk.SetVisibleRange(.5f - stem * .5f, .5f + stem * .5f);
            }
            else
                trunk.SetVisibleRange(0f, stem);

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

        private static float LabelOffset(float leafX, float stemX, float labelWidth, float branchLeft, float mapWidth)
        {
            const float clearance = 7;
            const float mapMargin = 4;
            float halfLabel = labelWidth / 2;
            float needed = halfLabel + clearance - Mathf.Abs(leafX - stemX);
            bool left = leafX < stemX;
            float labelCenter = branchLeft + leafX;
            float preferredCenter = labelCenter + (left ? -1 : 1) * Mathf.Max(0, needed);
            return Mathf.Clamp(preferredCenter, mapMargin + halfLabel, mapWidth - mapMargin - halfLabel) - labelCenter;
        }
        public static void Box(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
            rect.localScale=Vector3.one;rect.localRotation=Quaternion.identity;
        }
    }
}

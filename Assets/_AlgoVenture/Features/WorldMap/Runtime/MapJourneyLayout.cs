using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Same upper/lower branch geometry as CurriculumMap; mobile expands real scrollable branches.</summary>
    [ExecuteAlways]
    public sealed class MapJourneyLayout : MonoBehaviour
    {
        public RectTransform stage, viewport, content;
        public ScrollRect scroll;
        public RectTransform[] topics;
        public GameObject[] branches;
        public MapBranchView[] groups;
        public Image spine;
        public Sprite horizontalSpine,verticalSpine;
        public Sprite collapsedToggle,expandedToggle;
        public RectTransform startTent,startLabel,startConnector,finishFlag,finishNode,finishCaption;
        public RectTransform[] arrows;
        [Range(-1,5)] public int expandedTopic=-1;
        private Vector2 _size=new Vector2(-1,-1);
        private int _expanded=-2;
        private int _selection=-2;
        private bool _english;
        private int _closingTopic=-1;
        private float _reveal=1f;
        private float _mobileHeader;
        private Vector4[] _togglePadding;
        internal const float PortraitTopicWidth = 116;
        private int VisibleTopic => expandedTopic >= 0 ? expandedTopic : _closingTopic;
        public bool Portrait => stage && stage.rect.width<700;

        internal void SetMobileHeader(float height)
        {
            if (_mobileHeader == height) return;
            if ((height > 0) != (_mobileHeader > 0))
            {
                if (height > 0) _togglePadding = new Vector4[topics.Length];
                for (int i = 0; i < topics.Length; i++)
                {
                    var graphic = topics[i].Find("Toggle")?.GetComponent<Graphic>();
                    if (!graphic) continue;
                    if (height > 0) _togglePadding[i] = graphic.raycastPadding;
                    graphic.raycastPadding = height > 0 ? Vector4.one * -15 : _togglePadding[i];
                }
                if (height == 0) _togglePadding = null;
            }
            _mobileHeader = height;
            _size = new Vector2(-1, -1);
            Refresh();
        }
        private void OnEnable()
        {
            _size=new Vector2(-1,-1);Refresh();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update+=RefreshInEditor;
#endif
        }
        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update-=RefreshInEditor;
#endif
        }
#if UNITY_EDITOR
        private void RefreshInEditor()
        {
            if(!this){UnityEditor.EditorApplication.update-=RefreshInEditor;return;}
            if(!Application.isPlaying)Refresh();
        }
#endif
        private void OnValidate(){_size=new Vector2(-1,-1);}
        private void Update()
        {
            Refresh();
            if (!Application.isPlaying || VisibleTopic < 0) return;

            bool opening = expandedTopic >= 0;
            if (opening && _reveal == 1f) return;

            float duration = opening ? .48f : .26f;
            _reveal = Mathf.MoveTowards(_reveal, opening ? 1f : 0f, Time.unscaledDeltaTime / duration);
            if (!opening && _reveal == 0f)
            {
                _closingTopic = -1;
                Refresh();
            }
            else
                ApplyReveal();
        }

        private void OnRectTransformDimensionsChange()=>Refresh();
        public void SetExpanded(int index, bool animate = false)
        {
            bool transition = animate && Application.isPlaying;
            if (transition && index == expandedTopic) return;

            if (transition)
            {
                if (index < 0)
                {
                    // Keep the outgoing geometry and scroll space until the branches retract.
                    _closingTopic = expandedTopic;
                }
                else
                {
                    if (index != _closingTopic) _reveal = 0f;
                    _closingTopic = -1;
                }
            }
            else
            {
                _closingTopic = -1;
                _reveal = 1f;
            }

            expandedTopic = index;
            Refresh();
            ApplyReveal();
        }

        private void ApplyReveal()
        {
            if (!Application.isPlaying || groups == null || branches == null ||
                VisibleTopic < 0 || VisibleTopic >= branches.Length) return;

            Transform visibleBranch = branches[VisibleTopic].transform;
            foreach (var group in groups)
                if (group.transform.parent == visibleBranch)
                    group.SetReveal(_reveal, expandedTopic >= 0);
        }

        public void RefreshLabels()
        {
            _size = new Vector2(-1, -1);
            Refresh();
        }

        public void Refresh()
        {
            if(!isActiveAndEnabled)return;
            if(!stage||!content||topics==null||topics.Length!=6||groups==null)return;
            int visibleTopic = VisibleTopic;
            bool english = Application.isPlaying && GameLanguage.IsEnglish;
            if (_size == stage.rect.size && _expanded == visibleTopic && _selection == expandedTopic && _english == english) return;
            bool changedSelection = _expanded != visibleTopic;
            _size=stage.rect.size;_expanded=visibleTopic;_selection=expandedTopic;_english=english;
            bool portrait=Portrait;
            float header = _mobileHeader > 0 ? _mobileHeader : portrait ? 230 : 100;
            viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=Vector2.zero;viewport.offsetMax=new Vector2(0,-header);
            content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.localScale=Vector3.one;
            const int upperArrayRows = 2, lowerBranchRows = 5;
            const float portraitSideBranchGap = 46;
            float cursor=90,first=0;
            float row = portrait ? 100 : Mathf.Clamp((_size.y - 370) / 8, 54, 62);
            if (!portrait && visibleTopic == 0)
                row = Mathf.Clamp((_size.y - header - 282) / (upperArrayRows + lowerBranchRows), 56, 62);
            if (portrait && visibleTopic >= 0 && visibleTopic < branches.Length)
                foreach (var group in groups)
                    if (group.transform.parent == branches[visibleTopic].transform)
                        row = Mathf.Max(row, group.PortraitRowHeight(content.rect.width));
            for(int i=0;i<6;i++)
            {
                bool open = i == visibleTopic;
                if (branches[i].transform.GetSiblingIndex() > topics[i].GetSiblingIndex())
                    branches[i].transform.SetSiblingIndex(topics[i].GetSiblingIndex());
                branches[i].SetActive(open);
                float largest=0, sideHeight=0;
                int lessonCount=0;
                foreach(var group in groups)if(group.transform.parent==branches[i].transform)
                {
                    lessonCount+=group.lessons.Length;
                    if(group.sideBranch)sideHeight=Mathf.Max(sideHeight,group.lessons.Length*row+portraitSideBranchGap);
                    else largest=Mathf.Max(largest,group.lessons.Length*row);
                }
                float topicY;
                if(portrait)
                {
                    float block=open?largest+110:100;
                    topicY=cursor+block/2-36;
                    MapBranchView.Box(topics[i], (stage.rect.width - PortraitTopicWidth) / 2, topicY, PortraitTopicWidth, 72);
                    cursor+=block+(open?sideHeight:0);
                }
                else
                {
                    // Leave room for Start above the Search heading at short viewport heights.
                    float minimumY=visibleTopic==0?Mathf.Max(3*row+24,upperArrayRows*row+134):3*row+24;
                    topicY=Mathf.Max(_size.y*.5f-header-36,minimumY);
                    if (visibleTopic == 0)
                        topicY=Mathf.Max(minimumY,Mathf.Min(topicY,_size.y-header-148-lowerBranchRows*row));
                    MapBranchView.Box(topics[i],42+230*i,topicY,184,72);
                }
                if(i==0)first=topicY+36;
                var toggle = (RectTransform)topics[i].Find("Toggle");
                MapBranchView.Box(toggle, portrait ? (PortraitTopicWidth - 30) / 2 : 77, 49, 30, 30);
                foreach(var group in groups)
                {
                    if(group.transform.parent!=branches[i].transform)continue;
                    float h=group.lessons.Length*row;
                    float x=portrait?(group.upper?8:252):26.5f+230*i;
                    float y=portrait?topicY+36-h/2:group.upper?topicY-36-h:topicY+72+40;
                    if(group.sideBranch)
                    {
                        if(portrait)y=topicY+36+largest/2+portraitSideBranchGap;
                        else x+=MapBranchView.LandscapeSideBranchOffset;
                    }
                    MapBranchView.Box((RectTransform)group.transform,x,y,portrait?130:215,h);
                    Vector2? arrayEntry = null;
                    if (!portrait && i == 0 && !group.upper)
                    {
                        RectTransform topic = topics[i];
                        float exitX = topic.anchoredPosition.x + topic.rect.width / 2;
                        float exitY = topicY + topic.rect.height;
                        if (group.sideBranch)
                        {
                            exitX = topic.anchoredPosition.x + toggle.anchoredPosition.x + toggle.rect.width / 2;
                            exitY = topicY - toggle.anchoredPosition.y + toggle.rect.height / 2;
                        }
                        arrayEntry = new Vector2(exitX - x, exitY - y);
                    }
                    group.Layout(portrait,portrait?130:215,row,topicY+36-y,arrayEntry,mobile: portrait && _mobileHeader > 0);
                }
                var label=topics[i].Find("Label").GetComponent<TMPro.TMP_Text>();
                label.enableAutoSizing=true;
                label.fontSizeMin=portrait?12:17;
                label.fontSizeMax=portrait?18:26;
                label.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
                toggle.GetComponent<Image>().sprite=i==expandedTopic?expandedToggle:collapsedToggle;
                var badge = (RectTransform)topics[i].Find("CountBadge");
                float badgeWidth=lessonCount>=10?52:37;
                MapBranchView.Box(badge, portrait ? PortraitTopicWidth+9-badgeWidth : 176-badgeWidth, -7, badgeWidth, 24);
                badge.GetComponentInChildren<TMPro.TMP_Text>().fontSize = 14;
            }
            float height=portrait?cursor+100:Mathf.Max(_size.y-header,first+36+40+lowerBranchRows*row+36);
            content.sizeDelta=new Vector2(0,height);scroll.vertical=height>viewport.rect.height+1;scroll.horizontal=false;
            spine.sprite=portrait?verticalSpine:horizontalSpine;spine.preserveAspect=false;spine.type=Image.Type.Sliced;spine.pixelsPerUnitMultiplier=2;
            // The exported 16-unit cross-section has its visible stroke in the first 9 units.
            MapBranchView.Box(spine.rectTransform,portrait?190.5f:133,portrait?52:first-4.5f,portrait?16:1326,portrait?height-90:16);
            float markerWidth = portrait ? 62 : 72;
            float markerHeight = portrait ? 50 : 59;
            const float captionWidth = 98;
            float captionHeight = portrait ? 28 : 30;
            startLabel.GetComponentInChildren<TMPro.TMP_Text>().fontSize = 14;
            finishCaption.GetComponentInChildren<TMPro.TMP_Text>().fontSize = 14;
            if(portrait)
            {
                MapBranchView.Box(startTent,164,4,markerWidth,markerHeight);
                MapBranchView.Box(startLabel,146,59,captionWidth,captionHeight);
                startConnector.gameObject.SetActive(false);
                MapBranchView.Box(finishFlag,243,height-100,markerWidth,markerHeight);
                MapBranchView.Box(finishNode,180,height-70,30,33);
                MapBranchView.Box(finishCaption,146,height-32,captionWidth,captionHeight);
            }
            else
            {
                bool arrayOpen = visibleTopic == 0;
                float expandedStartY = first - upperArrayRows * row - 170;
                MapBranchView.Box(startTent,arrayOpen?45:96,arrayOpen?expandedStartY:first-163,markerWidth,markerHeight);
                MapBranchView.Box(startLabel,arrayOpen?125:83,arrayOpen?expandedStartY+(markerHeight-captionHeight)/2:first-99,captionWidth,captionHeight);
                startConnector.gameObject.SetActive(!arrayOpen);MapBranchView.Box(startConnector,132,first-68,4,24);
                MapBranchView.Box(finishFlag,1443,first-82,markerWidth,markerHeight);
                MapBranchView.Box(finishNode,1446,first-12,30,33);
                MapBranchView.Box(finishCaption,1412,first+26,captionWidth,captionHeight);
            }
            startTent.gameObject.SetActive(true);startLabel.gameObject.SetActive(true);
            for(int i=0;i<arrows.Length;i++){arrows[i].gameObject.SetActive(!portrait);MapBranchView.Box(arrows[i],234+230*i,first-15,26,26);}
            if(changedSelection)scroll.StopMovement();
            // Horizontal scrolling is disabled; do not retain a serialized or transient X offset.
            Vector2 position=content.anchoredPosition;
            position.x=0;
            if(changedSelection||!portrait)position.y=0;
            content.anchoredPosition=position;
            ApplyReveal();
        }
    }
}

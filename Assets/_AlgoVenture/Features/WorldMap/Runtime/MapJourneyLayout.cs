using System.Linq;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Positions the route and its expanded lessons for the current viewport.</summary>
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
        private Image _portraitSpineTail;
        private MapRouteGraphic _portraitRejoin;
        internal const float PortraitTopicWidth = 116;
        private const float TopicHeight = 72;
        private const float BranchGap = 40;
        private const float DesktopBranchGap = 16;
        private const float ArrayColumnGap = 48;
        private const float ArrayExitSpacing = 56;
        private const float ArrayStartOffset = 88;
        private const float PortraitBranchMargin = 16;
        private const float PortraitGroupGap = 18;
        private const float PortraitGroupIndent = 24;
        private const float PortraitSpineCenter = 195;
        private const float ArrayGroupWidth = MapBranchView.ArrayColumnSpacing - 24;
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
            if (_portraitRejoin && _portraitRejoin.gameObject.activeSelf)
                _portraitRejoin.SetVisibleRange(0, Mathf.InverseLerp(.76f, 1f, _reveal));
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
            content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);
            float viewportHeight = Mathf.Max(1f, viewport.rect.height);
            float cursor = 90, first = 0;
            float portraitSpineBreak = 0, portraitSpineResume = 0;
            Vector2? portraitExit = null;
            float portraitWidth = _size.x - 2 * PortraitBranchMargin;
            float maxCaptionHeight = 0;
            if (visibleTopic >= 0 && visibleTopic < branches.Length)
            {
                bool arrayColumn = !portrait && visibleTopic == 0;
                float groupWidth = portrait ? portraitWidth - PortraitGroupIndent : arrayColumn ? ArrayGroupWidth : 215;
                foreach (var group in groups)
                    if (group.transform.parent == branches[visibleTopic].transform)
                        maxCaptionHeight = Mathf.Max(maxCaptionHeight, group.MeasureCaptionHeight(groupWidth, portrait, arrayColumn));
            }
            float row = MapBranchView.RowStep(maxCaptionHeight, portrait);

            float landscapeY = 0, landscapeHeight = 0;
            if (!portrait)
                (landscapeY, landscapeHeight) = FitLandscape(visibleTopic, row, maxCaptionHeight, viewportHeight, header);

            for(int i=0;i<6;i++)
            {
                bool open = i == visibleTopic;
                if (branches[i].transform.GetSiblingIndex() > topics[i].GetSiblingIndex())
                    branches[i].transform.SetSiblingIndex(topics[i].GetSiblingIndex());
                branches[i].SetActive(open);
                float topicY = portrait ? cursor + 14 : landscapeY;
                if(portrait)
                    MapBranchView.Box(topics[i], (_size.x - PortraitTopicWidth) / 2, topicY, PortraitTopicWidth, TopicHeight);
                else
                    MapBranchView.Box(topics[i], 42 + 230 * i, topicY, 184, TopicHeight);
                if(i==0)first=topicY+36;
                var toggle = (RectTransform)topics[i].Find("Toggle");
                MapBranchView.Box(toggle, portrait ? (PortraitTopicWidth - 30) / 2 : 77, 49, 30, 30);
                var exit = new Vector2(topics[i].anchoredPosition.x + toggle.anchoredPosition.x + toggle.rect.width / 2,
                    topicY - toggle.anchoredPosition.y + toggle.rect.height);

                float portraitGroupY = topicY + TopicHeight + BranchGap;
                int portraitGroupIndex = 0;
                int lessonCount = 0;
                var topicGroups = groups.Where(group => group.transform.parent == branches[i].transform);
                if (portrait && i == 0) topicGroups = topicGroups.OrderBy(ArrayColumnIndex);
                foreach (var group in topicGroups)
                {
                    lessonCount += group.lessons.Length;
                    if (!open) continue;

                    bool arrayColumn = !portrait && i == 0;
                    bool growsUp = !portrait && !arrayColumn && group.upper;
                    float groupHeight = group.Height(row, maxCaptionHeight, growsUp);
                    if (portrait)
                    {
                        float indent = portraitGroupIndex % 2 * PortraitGroupIndent;
                        var groupPosition = new Vector2(PortraitBranchMargin + indent, portraitGroupY);
                        float width = portraitWidth - indent;
                        MapBranchView.Box((RectTransform)group.transform, groupPosition.x, groupPosition.y, width, groupHeight);
                        exit = groupPosition + group.Layout(true, width, row, groupHeight, exit - groupPosition,
                            mobile: _mobileHeader > 0, followsBranch: portraitGroupIndex > 0);
                        portraitGroupY += groupHeight + PortraitGroupGap;
                        portraitGroupIndex++;
                    }
                    else
                    {
                        float width = arrayColumn ? ArrayGroupWidth : 215;
                        int column = arrayColumn ? ArrayColumnIndex(group) : 0;
                        float x = 26.5f + (arrayColumn ? column * MapBranchView.ArrayColumnSpacing : 230 * i);
                        float y = growsUp ? topicY - MapBranchView.UpperJoinGap - groupHeight
                            : topicY + TopicHeight + (arrayColumn ? ArrayColumnGap + ArrayColumnOffset(group) : DesktopBranchGap);
                        MapBranchView.Box((RectTransform)group.transform, x, y, width, groupHeight);
                        Vector2 start = exit;
                        if (arrayColumn)
                        {
                            // Anchor the outer paths inside the bottom edge of the card, away from its toggle.
                            start.x += (column - 1) * ArrayExitSpacing;
                            start.y = column == 1 ? exit.y - 6f : topicY + TopicHeight - 5f;
                        }
                        var origin = start - new Vector2(x, y);
                        group.Layout(false, width, row, groupHeight, growsUp ? null : origin, arrayColumn: arrayColumn);
                    }
                }
                if (portrait)
                {
                    if (open)
                    {
                        portraitSpineBreak = topicY + TopicHeight;
                        portraitSpineResume = portraitGroupY + 6;
                        portraitExit = exit;
                        cursor = portraitSpineResume + 24;
                    }
                    else cursor += 100;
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
            float height = portrait ? cursor + 100 : landscapeHeight;
            content.sizeDelta = new Vector2(0, height);
            // Keep the complete route inside short landscape views. Portrait uses vertical scrolling.
            content.localScale = Vector3.one * (portrait ? 1f : viewportHeight / height);
            bool canScroll = portrait && height > viewportHeight + 1f;
            scroll.vertical = canScroll;
            scroll.horizontal = false;
            if (changedSelection || !canScroll) scroll.StopMovement();
            scroll.enabled = canScroll;
            spine.sprite=portrait?verticalSpine:horizontalSpine;spine.preserveAspect=false;spine.type=Image.Type.Sliced;spine.pixelsPerUnitMultiplier=2;
            PlaceSpine(portrait, first, height, portraitSpineBreak, portraitSpineResume);
            PlacePortraitRejoin(height, portraitExit, portraitSpineResume);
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
                float expandedStartY = landscapeY - ArrayStartOffset;
                MapBranchView.Box(startTent,arrayOpen?45:96,arrayOpen?expandedStartY:first-163,markerWidth,markerHeight);
                MapBranchView.Box(startLabel,arrayOpen?125:83,arrayOpen?expandedStartY+(markerHeight-captionHeight)/2:first-99,captionWidth,captionHeight);
                startConnector.gameObject.SetActive(!arrayOpen);
                MapBranchView.Box(startConnector,132,first-68,4,24);
                MapBranchView.Box(finishFlag,1443,first-82,markerWidth,markerHeight);
                MapBranchView.Box(finishNode,1446,first-12,30,33);
                MapBranchView.Box(finishCaption,1412,first+26,captionWidth,captionHeight);
            }
            startTent.gameObject.SetActive(true);startLabel.gameObject.SetActive(true);
            for(int i=0;i<arrows.Length;i++){arrows[i].gameObject.SetActive(!portrait);MapBranchView.Box(arrows[i],234+230*i,first-15,26,26);}
            // Horizontal scrolling is disabled; do not retain a serialized or transient X offset.
            Vector2 position=content.anchoredPosition;
            position.x=0;
            if (!portrait) position.y = 0;
            else
            {
                if (changedSelection && visibleTopic >= 0)
                    position.y = -topics[visibleTopic].anchoredPosition.y - 14;
                position.y = Mathf.Clamp(position.y, 0, Mathf.Max(0, height - viewportHeight));
            }
            content.anchoredPosition=position;
            ApplyReveal();
        }

        private static int ArrayColumnIndex(MapBranchView group) => group.sideBranch ? 2 : group.upper ? 1 : 0;

        private static float ArrayColumnOffset(MapBranchView group) => group.sideBranch ? 10 : group.upper ? 26 : 20;

        private void PlacePortraitRejoin(float height, Vector2? branchExit, float resumeY)
        {
            if (!Application.isPlaying || !branchExit.HasValue)
            {
                if (_portraitRejoin) _portraitRejoin.gameObject.SetActive(false);
                return;
            }

            if (!_portraitRejoin)
            {
                var rejoin = new GameObject("Route to Next Topic", typeof(RectTransform), typeof(MapRouteGraphic));
                rejoin.layer = content.gameObject.layer;
                rejoin.transform.SetParent(content, false);
                rejoin.transform.SetSiblingIndex(spine.transform.GetSiblingIndex() + 1);
                _portraitRejoin = rejoin.GetComponent<MapRouteGraphic>();
            }

            _portraitRejoin.gameObject.SetActive(true);
            MapBranchView.LayoutConnector(_portraitRejoin, new Vector2(_size.x, height), branchExit.Value,
                new Vector2(PortraitSpineCenter, resumeY), _mobileHeader > 0, followsPath: true);
        }

        private void PlaceSpine(bool portrait, float first, float height, float branchStart, float branchEnd)
        {
            if (_portraitSpineTail) _portraitSpineTail.gameObject.SetActive(false);
            if (!portrait)
            {
                // The exported 16-unit cross-section has its visible stroke in the first 9 units.
                MapBranchView.Box(spine.rectTransform, 133, first - 4.5f, 1326, 16);
                return;
            }

            const float top = 52, x = PortraitSpineCenter - 4.5f;
            float bottom = height - 38;
            float end = branchStart > 0 ? branchStart : bottom;
            MapBranchView.Box(spine.rectTransform, x, top, 16, Mathf.Max(0, end - top));
            if (branchEnd <= 0 || branchEnd >= bottom || !Application.isPlaying) return;

            if (!_portraitSpineTail)
            {
                _portraitSpineTail = Instantiate(spine, spine.transform.parent);
                _portraitSpineTail.name = "Spine After Expanded Topic";
                _portraitSpineTail.raycastTarget = false;
                _portraitSpineTail.transform.SetSiblingIndex(spine.transform.GetSiblingIndex() + 1);
            }
            _portraitSpineTail.gameObject.SetActive(true);
            MapBranchView.Box(_portraitSpineTail.rectTransform, x, branchEnd, 16, bottom - branchEnd);
        }

        private (float topicY, float contentHeight) FitLandscape(int visibleTopic, float row, float captionHeight,
            float viewportHeight, float header)
        {
            float upperHeight = 0, lowerHeight = 0;
            if (visibleTopic >= 0 && visibleTopic < branches.Length)
            {
                Transform branch = branches[visibleTopic].transform;
                foreach (var group in groups)
                {
                    if (group.transform.parent != branch) continue;
                    bool growsUp = group.upper && visibleTopic != 0;
                    float height = group.Height(row, captionHeight, growsUp);
                    if (growsUp) upperHeight = Mathf.Max(upperHeight, height);
                    else lowerHeight = Mathf.Max(lowerHeight, height + (visibleTopic == 0 ? ArrayColumnOffset(group) : 0));
                }
            }

            float minimumY = visibleTopic == 0 ? ArrayStartOffset + 14 : Mathf.Max(140, upperHeight + MapBranchView.UpperJoinGap + 8);
            float belowTopic = 100; // The Finish caption extends below the spine even with no branch.
            if (lowerHeight > 0)
                belowTopic = TopicHeight + (visibleTopic == 0 ? ArrayColumnGap : DesktopBranchGap) + lowerHeight + 28;

            float maximumY = Mathf.Max(minimumY, viewportHeight - belowTopic);
            float preferredY = visibleTopic == 0
                ? (viewportHeight + ArrayStartOffset - belowTopic) / 2
                : _size.y / 2 - header - 36;
            float topicY = Mathf.Clamp(preferredY, minimumY, maximumY);
            return (topicY, Mathf.Max(viewportHeight, topicY + belowTopic));
        }
    }
}

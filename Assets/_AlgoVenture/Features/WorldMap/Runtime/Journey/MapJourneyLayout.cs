using System.Collections.Generic;
using System.Linq;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Đặt tuyến đường và các bài đang mở rộng theo viewport hiện tại.</summary>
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
        private bool _lastPortrait;
        private int _closingTopic=-1;
        private float _reveal=1f;
        private float _mobileHeader;
        private Vector4[] _togglePadding;
        private Mask _viewportMask;
        private RectMask2D _mobileViewportMask;
        private Color _viewportColor;
        private bool _viewportCullTransparentMesh;
        private const float LayoutMoveDuration = .34f;
        private const float RevealDuration = .42f;
        private const float RetractDuration = .30f;
        private readonly List<LayoutMotion> _layoutMotion = new();
        private readonly Dictionary<TMP_Text, Color> _desktopLabelColors = new();
        private float _layoutMoveElapsed;

        private struct LayoutMotion
        {
            public RectTransform Rect;
            public Vector2 FromPosition, ToPosition, FromSize, ToSize;
        }

        internal const float PortraitTopicWidth = 116;
        private const float TopicHeight = 72;
        private const float DesktopBranchWidth = 215;
        private const float DesktopBranchGap = 30;
        private const float ArraySideOffset = 312;
        private const float ArraySideDrop = 28;
        private const float ArrayStartTopOffset = 18;
        private const float PortraitBranchWidth = 130;
        private const float PortraitBlockPadding = 34;
        private const float PortraitSideGap = 42;
        private const float SideMargin = 8;
        private const float PortraitSpineCenter = 195;
        private const float MobileEdgePadding = 20f;
        private int VisibleTopic => expandedTopic >= 0 ? expandedTopic : _closingTopic;
        public bool Portrait => stage && stage.rect.width<700;

        internal void SetMobileHeader(float height)
        {
            if (_mobileHeader == height) return;
            if ((height > 0) != (_mobileHeader > 0))
            {
                SetMobileViewportMask(height > 0);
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

        private void SetMobileViewportMask(bool mobile)
        {
            if (!viewport.TryGetComponent<Image>(out var hitArea) || !viewport.TryGetComponent(out _viewportMask)) return;
            if (mobile)
            {
                if (!_mobileViewportMask) _mobileViewportMask = viewport.gameObject.AddComponent<RectMask2D>();
                _viewportColor = hitArea.color;
                _viewportCullTransparentMesh = hitArea.canvasRenderer.cullTransparentMesh;
                _viewportMask.enabled = false;
                hitArea.color = Color.clear;
                hitArea.canvasRenderer.cullTransparentMesh = false;
                _mobileViewportMask.enabled = true;
            }
            else if (_mobileViewportMask)
            {
                _mobileViewportMask.enabled = false;
                hitArea.color = _viewportColor;
                hitArea.canvasRenderer.cullTransparentMesh = _viewportCullTransparentMesh;
                _viewportMask.enabled = true;
            }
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
            if (_layoutMotion.Count > 0) ApplyLayoutMotion(1f);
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
            if (!Application.isPlaying) return;
            if (_layoutMotion.Count > 0)
            {
                _layoutMoveElapsed += Time.unscaledDeltaTime;
                ApplyLayoutMotion(Mathf.Clamp01(_layoutMoveElapsed / LayoutMoveDuration));
            }
            if (VisibleTopic < 0) return;

            bool opening = expandedTopic >= 0;
            if (opening && _reveal == 1f) return;

            float duration = opening ? RevealDuration : RetractDuration;
            _reveal = Mathf.MoveTowards(_reveal, opening ? 1f : 0f, Time.unscaledDeltaTime / duration);
            if (!opening && _reveal == 0f)
            {
                _closingTopic = -1;
                Refresh(animateMovement: true);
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
                    // Giữ hình dạng và khoảng cuộn của nhánh cũ cho đến khi nhánh thu lại xong.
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
            Refresh(animateMovement: transition);
            ApplyReveal();
        }

        private void ApplyReveal()
        {
            if (!Application.isPlaying || groups == null || branches == null ||
                VisibleTopic < 0 || VisibleTopic >= branches.Length) return;

            Transform visibleBranch = branches[VisibleTopic].transform;
            float titleVisibility = _layoutMotion.Count == 0 || _reveal >= 1f ? 1f :
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.5f * LayoutMoveDuration, LayoutMoveDuration, _layoutMoveElapsed));
            foreach (var group in groups)
                if (group.transform.parent == visibleBranch)
                    group.SetReveal(_reveal, expandedTopic >= 0, titleVisibility);
        }

        public void RefreshLabels()
        {
            _size = new Vector2(-1, -1);
            Refresh();
        }

        public void Refresh() => Refresh(animateMovement: false);

        private void Refresh(bool animateMovement)
        {
            if(!isActiveAndEnabled)return;
            if(!stage||!content||topics==null||topics.Length!=6||groups==null)return;
            int visibleTopic = VisibleTopic;
            int previousTopic = _expanded;
            bool english = Application.isPlaying && GameLanguage.IsEnglish;
            if (_size == stage.rect.size && _expanded == visibleTopic && _selection == expandedTopic && _english == english) return;
            bool changedSelection = _expanded != visibleTopic;
            bool portrait=Portrait;
            bool changedMode = _lastPortrait != portrait;
            bool wasMoving = _layoutMotion.Count > 0;
            Vector2 previousScrollTarget = wasMoving ? _layoutMotion[0].ToPosition : content.anchoredPosition;
            bool move = Application.isPlaying && !changedMode && (animateMovement || wasMoving);
            if (move) CaptureLayout();
            else _layoutMotion.Clear();
            _size=stage.rect.size;_expanded=visibleTopic;_selection=expandedTopic;_english=english;
            _lastPortrait = portrait;
            // Các nút đầu trang trên di động là đối tượng cùng cấp nằm phía trên viewport. Bản đồ có thể cuộn qua khoảng giữa và phía sau chúng.
            float header = _mobileHeader > 0 ? 0 : portrait ? 230 : 100;
            viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=Vector2.zero;viewport.offsetMax=new Vector2(0,-header);
            content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);
            float viewportHeight = Mathf.Max(1f, viewport.rect.height);
            bool mobilePortrait = portrait && _mobileHeader > 0;
            float edgePadding = mobilePortrait ? MobileEdgePadding : 0;
            float cursor = 90 + edgePadding, first = 0, selectedPortraitTop = 0, collapsedTop = 0;
            // Giữ nguyên kích thước các thẻ. Nếu thẻ chính cuối cùng có thể vừa, thu hẹp khoảng cách giữa các thẻ.
            float collapsedStep = mobilePortrait
                ? Mathf.Clamp((viewportHeight - cursor - TopicHeight / 2 - edgePadding) / (topics.Length - .5f), 86, 100)
                : 100;
            float groupWidth = portrait ? PortraitBranchWidth : DesktopBranchWidth;
            float maxCaptionHeight = 0;
            for (int i = 0; i < branches.Length; i++)
                branches[i].SetActive(i == visibleTopic);
            if (visibleTopic >= 0 && visibleTopic < branches.Length)
            {
                foreach (var group in groups)
                {
                    if (group.transform.parent == branches[visibleTopic].transform)
                    {
                        float left = BranchLeft(visibleTopic, group, portrait);
                        Vector2 bounds = CaptionBounds(visibleTopic, group, left, portrait);
                        maxCaptionHeight = Mathf.Max(maxCaptionHeight, group.MeasureCaptionHeight(groupWidth, bounds, portrait));
                    }
                }
            }
            bool compact = false;
            float row = MapBranchView.RowStep(maxCaptionHeight, portrait, compact);

            float landscapeY = 0, landscapeHeight = 0, arrayStartY = 0;
            if (!portrait)
            {
                (landscapeY, landscapeHeight, arrayStartY) = FitLandscape(visibleTopic, row,
                    viewportHeight, header, compact);
                if (landscapeHeight > viewportHeight + 1f)
                {
                    compact = true;
                    row = MapBranchView.RowStep(maxCaptionHeight, false, compact);
                    (landscapeY, landscapeHeight, arrayStartY) = FitLandscape(visibleTopic, row,
                        viewportHeight, header, compact);
                }
            }

            for(int i=0;i<6;i++)
            {
                bool open = i == visibleTopic;
                if (branches[i].transform.GetSiblingIndex() > topics[i].GetSiblingIndex())
                    branches[i].transform.SetSiblingIndex(topics[i].GetSiblingIndex());
                var topicGroups = groups.Where(group => group.transform.parent == branches[i].transform).ToArray();
                float portraitMainHeight = 0, portraitSideHeight = 0;
                if (portrait && open)
                {
                    foreach (var group in topicGroups)
                    {
                        float groupHeight = group.Height(row, true, false);
                        if (BelowPortraitPair(i, group)) portraitSideHeight = Mathf.Max(portraitSideHeight, groupHeight);
                        else portraitMainHeight = Mathf.Max(portraitMainHeight, groupHeight);
                    }
                    selectedPortraitTop = cursor + PortraitBlockPadding - 10;
                }
                float portraitCenter = cursor + (open ? PortraitBlockPadding + portraitMainHeight / 2 : collapsedStep / 2);
                float topicY = portrait ? portraitCenter - TopicHeight / 2 : landscapeY;
                if (mobilePortrait && open) selectedPortraitTop = topicY - 7;
                if (mobilePortrait && !open && i == previousTopic) collapsedTop = topicY;
                if(portrait)
                    MapBranchView.Box(topics[i], (_size.x - PortraitTopicWidth) / 2, topicY, PortraitTopicWidth, TopicHeight);
                else
                    MapBranchView.Box(topics[i], 42 + 230 * i, topicY, 184, TopicHeight);
                if(i==0)first=topicY+36;
                var toggle = (RectTransform)topics[i].Find("Toggle");
                MapBranchView.Box(toggle, portrait ? (PortraitTopicWidth - 30) / 2 : 77, 49, 30, 30);
                float topicLeft = topics[i].anchoredPosition.x;
                float topicWidth = topics[i].rect.width;
                int lessonCount = 0;
                int leftCount = 0, rightCount = 0, leftPort = 0, rightPort = 0;
                if (portrait && open)
                {
                    leftCount = topicGroups.Where(group => group.PortraitLeft).Sum(group => group.lessons.Length);
                    rightCount = topicGroups.Where(group => !group.PortraitLeft).Sum(group => group.lessons.Length);
                    topicGroups = topicGroups.OrderBy(group => BelowPortraitPair(i, group)).ToArray();
                }
                foreach (var group in topicGroups)
                {
                    lessonCount += group.lessons.Length;
                    if (!open) continue;

                    float groupHeight = group.Height(row, portrait, compact);
                    float x = BranchLeft(i, group, portrait);
                    float y;
                    float portSpacing = 0;
                    Vector2? start;
                    if (portrait)
                    {
                        y = BelowPortraitPair(i, group) ? cursor + PortraitBlockPadding + portraitMainHeight + PortraitSideGap
                            : i == 0 ? cursor + PortraitBlockPadding : portraitCenter - groupHeight / 2;
                        if (mobilePortrait) selectedPortraitTop = Mathf.Min(selectedPortraitTop, y);
                        bool left = group.PortraitLeft;
                        int routesOnSide = left ? leftCount : rightCount;
                        int firstPort = left ? leftPort : rightPort;
                        if (left) leftPort += group.lessons.Length;
                        else rightPort += group.lessons.Length;
                        // Cấp cho mỗi tuyến một điểm nối riêng dọc mép thẻ theo đúng thứ tự các bài học.
                        portSpacing = Mathf.Min(10f, (TopicHeight - 28f) / Mathf.Max(1, routesOnSide - 1));
                        float edge = topicLeft + (left ? 4f : topicWidth - 4f);
                        start = new Vector2(edge, portraitCenter + (firstPort - (routesOnSide - 1) / 2f) * portSpacing);
                    }
                    else
                    {
                        y = group.upper ? topicY - MapBranchView.UpperJoinGap(compact) - groupHeight
                            : topicY + TopicHeight + LowerBranchGap(compact) + (group.sideBranch ? SideBranchDrop(compact) : 0);
                        float edge = topicLeft + topicWidth * (group.sideBranch ? .8f : .5f);
                        start = group.upper ? null : new Vector2(edge, topicY + TopicHeight - 3f);
                    }
                    MapBranchView.Box((RectTransform)group.transform, x, y, groupWidth, groupHeight);
                    SetLabelColor(group.title.GetComponentInChildren<TMP_Text>(true), portrait);
                    group.Layout(portrait, groupWidth, row, groupHeight, CaptionBounds(i, group, x, portrait),
                        start - new Vector2(x, y), portrait && _mobileHeader > 0, compact, portSpacing);
                }
                if (portrait)
                {
                    cursor += open ? portraitMainHeight + 2 * PortraitBlockPadding : collapsedStep;
                    if (portraitSideHeight > 0) cursor += PortraitSideGap + portraitSideHeight;
                }
                var label=topics[i].Find("Label").GetComponent<TMP_Text>();
                SetLabelColor(label, portrait);
                label.enableAutoSizing=true;
                label.fontSizeMin=portrait?12:17;
                label.fontSizeMax=portrait?18:26;
                label.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
                toggle.GetComponent<Image>().sprite=i==expandedTopic?expandedToggle:collapsedToggle;
                var badge = (RectTransform)topics[i].Find("CountBadge");
                float badgeWidth=lessonCount>=10?52:37;
                MapBranchView.Box(badge, portrait ? PortraitTopicWidth+9-badgeWidth : 176-badgeWidth, -7, badgeWidth, 24);
                var count = badge.GetComponentInChildren<TMP_Text>();
                count.fontSize = 14;
                SetLabelColor(count, portrait);
            }
            float height = portrait ? cursor + 100 + edgePadding : landscapeHeight;
            content.sizeDelta = new Vector2(0, height);
            content.localScale = Vector3.one;
            bool canScroll = height > viewportHeight + 1f;
            if (_mobileViewportMask && _mobileViewportMask.enabled)
            {
                int softness = canScroll ? Mathf.Clamp(Mathf.RoundToInt(16 * Mathf.Abs(viewport.lossyScale.y)), 2, 40) : 0;
                _mobileViewportMask.softness = new Vector2Int(0, softness);
            }
            scroll.vertical = canScroll;
            scroll.horizontal = false;
            if (changedSelection || changedMode || !canScroll) scroll.StopMovement();
            scroll.enabled = canScroll;
            spine.sprite=portrait?verticalSpine:horizontalSpine;spine.preserveAspect=false;spine.type=Image.Type.Sliced;spine.pixelsPerUnitMultiplier=2;
            // Nét của sprite trục chính chiếm chín đơn vị đầu trong tổng số mười sáu đơn vị.
            MapBranchView.Box(spine.rectTransform, portrait ? PortraitSpineCenter - 4.5f : 133, portrait ? 52 + edgePadding : first - 4.5f,
                portrait ? 16 : 1326, portrait ? height - 90 - 2 * edgePadding : 16);
            float markerWidth = portrait ? 62 : 72;
            float markerHeight = portrait ? 50 : 59;
            const float captionWidth = 98;
            float captionHeight = portrait ? 28 : 30;
            var startText = startLabel.GetComponentInChildren<TMP_Text>();
            var finishText = finishCaption.GetComponentInChildren<TMP_Text>();
            startText.fontSize = finishText.fontSize = 14;
            SetLabelColor(startText, portrait);
            SetLabelColor(finishText, portrait);
            if(portrait)
            {
                MapBranchView.Box(startTent,164,4 + edgePadding,markerWidth,markerHeight);
                MapBranchView.Box(startLabel,146,59 + edgePadding,captionWidth,captionHeight);
                startConnector.gameObject.SetActive(false);
                float end = height - edgePadding;
                MapBranchView.Box(finishFlag,243,end-100,markerWidth,markerHeight);
                MapBranchView.Box(finishNode,180,end-70,30,33);
                MapBranchView.Box(finishCaption,146,end-32,captionWidth,captionHeight);
            }
            else
            {
                bool arrayOpen = visibleTopic == 0;
                MapBranchView.Box(startTent, arrayOpen ? (compact ? 224 : 33) : 96,
                    arrayOpen ? arrayStartY : first - 163, markerWidth, markerHeight);
                MapBranchView.Box(startLabel, arrayOpen ? (compact ? 303 : 20) : 83,
                    arrayOpen ? arrayStartY + (compact ? 14 : 56) : first - 99, captionWidth, captionHeight);
                startConnector.gameObject.SetActive(!arrayOpen);
                MapBranchView.Box(startConnector,132,first-68,4,24);
                MapBranchView.Box(finishFlag,1443,first-82,markerWidth,markerHeight);
                MapBranchView.Box(finishNode,1446,first-12,30,33);
                MapBranchView.Box(finishCaption,1412,first+26,captionWidth,captionHeight);
            }
            startTent.gameObject.SetActive(true);startLabel.gameObject.SetActive(true);
            for(int i=0;i<arrows.Length;i++){arrows[i].gameObject.SetActive(!portrait);MapBranchView.Box(arrows[i],234+230*i,first-15,26,26);}
            // Đã tắt cuộn ngang nên không giữ độ lệch X đã lưu hoặc phát sinh tạm thời.
            Vector2 position=previousScrollTarget;
            position.x=0;
            if (mobilePortrait && changedSelection && visibleTopic >= 0)
                position.y = visibleTopic == 0 ? 0 : selectedPortraitTop - edgePadding;
            else if (mobilePortrait && changedSelection && previousTopic >= 0)
                position.y = Mathf.Clamp(position.y, collapsedTop + TopicHeight + edgePadding - viewportHeight,
                    collapsedTop - 7 - edgePadding);
            else if (changedSelection || changedMode)
                position.y = portrait && visibleTopic >= 0 ? selectedPortraitTop : 0;
            position.y = canScroll ? Mathf.Clamp(position.y, 0, height - viewportHeight) : 0;
            content.anchoredPosition=position;
            if (move) StartLayoutMotion(visibleTopic);
            ApplyReveal();
        }

        private void SetLabelColor(TMP_Text label, bool portrait)
        {
            if (!label) return;
            if (portrait)
            {
                _desktopLabelColors.TryAdd(label, label.color);
                label.color = Color.black;
            }
            else if (_desktopLabelColors.Remove(label, out Color color))
                label.color = color;
        }

        private void CaptureLayout()
        {
            _layoutMotion.Clear();
            // Cập nhật nội dung và chủ đề trước để các độ lệch cuộn và nhánh dùng được vị trí đang chuyển động.
            Capture(content);
            foreach (var topic in topics) Capture(topic);
            Capture(spine.rectTransform);
            Capture(startTent);
            Capture(startLabel);
            Capture(startConnector);
            Capture(finishFlag);
            Capture(finishNode);
            Capture(finishCaption);
            foreach (var arrow in arrows) Capture(arrow);
        }

        private void Capture(RectTransform rect) => _layoutMotion.Add(new LayoutMotion
        {
            Rect = rect, FromPosition = rect.anchoredPosition, FromSize = rect.sizeDelta
        });

        private void StartLayoutMotion(int visibleTopic)
        {
            bool hasMovement = false;
            for (int i = 0; i < _layoutMotion.Count; i++)
            {
                var motion = _layoutMotion[i];
                motion.ToPosition = motion.Rect.anchoredPosition;
                motion.ToSize = motion.Rect.sizeDelta;
                hasMovement |= motion.FromPosition != motion.ToPosition || motion.FromSize != motion.ToSize;
                _layoutMotion[i] = motion;
            }
            if (!hasMovement) { _layoutMotion.Clear(); return; }

            if (visibleTopic >= 0 && visibleTopic < branches.Length)
            {
                var topic = _layoutMotion[visibleTopic + 1];
                Vector2 offset = topic.FromPosition - topic.ToPosition;
                foreach (var group in groups)
                {
                    var rect = (RectTransform)group.transform;
                    if (rect.parent != branches[visibleTopic].transform) continue;
                    // Giữ đầu nối nhánh bám vào chủ đề đang di chuyển trong suốt hiệu ứng mở.
                    _layoutMotion.Add(new LayoutMotion
                    {
                        Rect = rect, FromPosition = rect.anchoredPosition + offset, ToPosition = rect.anchoredPosition,
                        FromSize = rect.sizeDelta, ToSize = rect.sizeDelta
                    });
                }
            }

            scroll.StopMovement();
            scroll.enabled = false;
            _layoutMoveElapsed = 0f;
            ApplyLayoutMotion(0f);
        }

        private void ApplyLayoutMotion(float progress)
        {
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            foreach (var motion in _layoutMotion)
            {
                if (!motion.Rect) continue;
                if (motion.FromSize != motion.ToSize)
                    motion.Rect.sizeDelta = Vector2.Lerp(motion.FromSize, motion.ToSize, eased);
                motion.Rect.anchoredPosition = Vector2.Lerp(motion.FromPosition, motion.ToPosition, eased);
            }
            if (progress < 1f) return;
            _layoutMotion.Clear();
            if (scroll) scroll.enabled = scroll.vertical;
        }

        private float BranchLeft(int topic, MapBranchView group, bool portrait)
        {
            if (portrait) return group.PortraitLeft ? SideMargin : _size.x - PortraitBranchWidth - SideMargin;
            return 26.5f + 230 * topic + (group.sideBranch ? ArraySideOffset : 0f);
        }

        // Matrix và Sort có năm bài mỗi chủ đề. Ghép các hàng tương ứng và đặt Search bên dưới.
        private static bool BelowPortraitPair(int topic, MapBranchView group) => topic == 0 && group.upper;

        private Vector2 CaptionBounds(int topic, MapBranchView group, float left, bool portrait)
        {
            float min = SideMargin;
            float max = _size.x - SideMargin;
            if (!portrait && topic == 0 && !group.upper)
            {
                // Chừa khoảng trống giữa các nhãn của Sort và Matrix đang quay mặt vào nhau.
                const float divider = 134 + ArraySideOffset / 2;
                if (group.sideBranch) min = divider + SideMargin;
                else max = divider - SideMargin;
            }
            if (!portrait && topic == 1) min = 195; // Chừa khoảng cách giữa Linked List và điểm Start.
            return new Vector2(min - left, max - left);
        }

        private static float LowerBranchGap(bool compact) => compact ? 12f : DesktopBranchGap;
        private static float SideBranchDrop(bool compact) => compact ? 14f : ArraySideDrop;

        private (float topicY, float contentHeight, float arrayStartY) FitLandscape(int visibleTopic, float row,
            float viewportHeight, float header, bool compact)
        {
            float upperHeight = 0, lowerHeight = 0;
            if (visibleTopic >= 0 && visibleTopic < branches.Length)
            {
                Transform branch = branches[visibleTopic].transform;
                foreach (var group in groups)
                {
                    if (group.transform.parent != branch) continue;
                    float height = group.Height(row, false, compact);
                    if (group.upper) upperHeight = Mathf.Max(upperHeight, height);
                    else lowerHeight = Mathf.Max(lowerHeight, height + (group.sideBranch ? SideBranchDrop(compact) : 0));
                }
            }

            float aboveTopic = upperHeight + MapBranchView.UpperJoinGap(compact);
            float startOffset = compact ? 4f : ArrayStartTopOffset;
            float topMargin = compact ? 8f : 10f;
            float minimumY = visibleTopic == 0 ? aboveTopic + startOffset + topMargin : Mathf.Max(140, aboveTopic + topMargin);
            float belowTopic = 100; // Nhãn Finish kéo xuống dưới trục chính kể cả khi không có nhánh.
            if (lowerHeight > 0)
                belowTopic = TopicHeight + LowerBranchGap(compact) + lowerHeight + (compact ? 10 : 18);

            float maximumY = Mathf.Max(minimumY, viewportHeight - belowTopic);
            float preferredY = _size.y / 2 - header - 36;
            float topicY = Mathf.Clamp(preferredY, minimumY, maximumY);
            return (topicY, Mathf.Max(viewportHeight, topicY + belowTopic), topicY - aboveTopic - startOffset);
        }
    }
}

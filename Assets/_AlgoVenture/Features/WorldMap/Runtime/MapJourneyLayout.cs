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
        public bool Portrait => stage && stage.rect.width<700;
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
        private void Update()=>Refresh();
        private void OnRectTransformDimensionsChange()=>Refresh();
        public void SetExpanded(int index){expandedTopic=index;Refresh();}
        public void Refresh()
        {
            if(!isActiveAndEnabled)return;
            if(!stage||!content||topics==null||topics.Length!=6||groups==null)return;
            if(_size==stage.rect.size&&_expanded==expandedTopic)return;
            bool changedSelection=_expanded!=expandedTopic;
            _size=stage.rect.size;_expanded=expandedTopic;
            bool portrait=Portrait;
            float header=portrait?230:100;
            viewport.anchorMin=Vector2.zero;viewport.anchorMax=Vector2.one;viewport.offsetMin=Vector2.zero;viewport.offsetMax=new Vector2(0,-header);
            content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);content.localScale=Vector3.one;
            float cursor=90,first=0,last=0;
            float row = portrait ? 100 : Mathf.Clamp((_size.y - 370) / 8, 54, 62);
            const float portraitTopicWidth = 116;
            for(int i=0;i<6;i++)
            {
                bool open=i==expandedTopic;
                if (branches[i].transform.GetSiblingIndex() > topics[i].GetSiblingIndex())
                    branches[i].transform.SetSiblingIndex(topics[i].GetSiblingIndex());
                branches[i].SetActive(open);
                float largest=0;
                foreach(var group in groups)if(group.transform.parent==branches[i].transform)largest=Mathf.Max(largest,group.lessons.Length*row);
                float topicY;
                if(portrait)
                {
                    float block=open?largest+110:100;
                    topicY=cursor+block/2-36;
                    MapBranchView.Box(topics[i], (stage.rect.width - portraitTopicWidth) / 2, topicY, portraitTopicWidth, 72);
                    cursor+=block;
                }
                else
                {
                    // Leave room for Start above the Search heading at short viewport heights.
                    float minimumY=expandedTopic==0?Mathf.Max(3*row+24,2*row+134):3*row+24;
                    topicY=Mathf.Max(_size.y*.5f-header-36,minimumY);
                    MapBranchView.Box(topics[i],42+230*i,topicY,184,72);
                }
                if(i==0)first=topicY+36;if(i==5)last=topicY+36;
                foreach(var group in groups)
                {
                    if(group.transform.parent!=branches[i].transform)continue;
                    float h=group.lessons.Length*row;
                    float x=portrait?(group.upper?8:252):26.5f+230*i;
                    float y=portrait?topicY+36-h/2:group.upper?topicY-36-h:topicY+72+40;
                    MapBranchView.Box((RectTransform)group.transform,x,y,portrait?130:215,h);
                    group.Layout(portrait,portrait?130:215,row);
                }
                var label=topics[i].Find("Label").GetComponent<TMPro.TMP_Text>();label.fontSize=portrait?18:26;
                topics[i].Find("Toggle").GetComponent<Image>().sprite=open?expandedToggle:collapsedToggle;
                var badge = (RectTransform)topics[i].Find("CountBadge");
                MapBranchView.Box(badge, portrait ? portraitTopicWidth - 28 : 139, -7, 37, 24);
                badge.GetComponentInChildren<TMPro.TMP_Text>().fontSize = 14;
                MapBranchView.Box((RectTransform)topics[i].Find("Toggle"), portrait ? (portraitTopicWidth - 30) / 2 : 77, 49, 30, 30);
            }
            float height=portrait?cursor+100:Mathf.Max(_size.y-header,first+36+40+5*row+36);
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
                bool arrayOpen = expandedTopic == 0;
                float expandedStartY = first - 2 * row - 170;
                MapBranchView.Box(startTent,arrayOpen?45:96,arrayOpen?expandedStartY:first-163,markerWidth,markerHeight);
                MapBranchView.Box(startLabel,arrayOpen?125:83,arrayOpen?expandedStartY+(markerHeight-captionHeight)/2:first-99,captionWidth,captionHeight);
                startConnector.gameObject.SetActive(expandedTopic!=0);MapBranchView.Box(startConnector,132,first-68,4,24);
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
        }
    }
}

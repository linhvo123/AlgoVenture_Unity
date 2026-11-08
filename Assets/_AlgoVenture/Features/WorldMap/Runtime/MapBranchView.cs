using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapBranchView : MonoBehaviour
    {
        public bool upper;
        public RectTransform title;
        public MapRouteGraphic trunk;
        public MapLessonView[] lessons;
        public void Layout(bool portrait,float width,float row)
        {
            int count=lessons.Length;float height=count*row,referenceHeight=count*49;
            Box(title,0,-30,width,24);
            Box(trunk.rectTransform,0,0,width,height);
            trunk.referenceSize=new Vector2(200,referenceHeight);
            if(portrait)
            {
                // The stem has a horizontal entry from the topic, then the vertical lesson spine.
                // Render the entry on a separate curve so it shares the exact same junction.
                trunk.start=new Vector2(100,19);trunk.control1=new Vector2(100,19);
                trunk.control2=new Vector2(100,referenceHeight-30);trunk.end=new Vector2(100,referenceHeight-30);
            }
            else
            {
                float extension=(upper?36:40)*49/row;
                trunk.start=new Vector2(100,upper?referenceHeight+extension:-extension);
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
                    var route=entry.GetComponent<MapRouteGraphic>();Box(route.rectTransform,0,0,width,height);route.referenceSize=new Vector2(200,referenceHeight);
                    float edge=upper?200+8/width*200:-8/width*200;
                    route.start=new Vector2(edge,referenceHeight/2);route.control1=new Vector2(upper?150:50,referenceHeight/2);
                    route.control2=route.end=new Vector2(100,referenceHeight/2);route.SetVerticesDirty();
                }
            }
            for(int i=0;i<count;i++)
            {
                float x=portrait?(upper?70:130):(i%2==0?58:142);
                float y=portrait?49*i+19:upper?referenceHeight-49*(i+1)+19:49*i+19;
                var fork=lessons[i].fork;Box(fork.rectTransform,0,0,width,height);fork.referenceSize=trunk.referenceSize;
                if(portrait)
                {
                    fork.start=new Vector2(100,y);fork.control1=new Vector2(upper?88:112,y);
                    fork.control2=new Vector2(x+(upper?12:-12),y);fork.end=new Vector2(x,y);
                }
                else
                {
                    float from=y+(upper?13:-13);
                    fork.start=new Vector2(100,from);fork.control1=new Vector2(100,y);
                    fork.control2=new Vector2(x,from);fork.end=new Vector2(x,y);
                }
                fork.drawJoint=true;fork.joint=fork.start;fork.raycastTarget=false;fork.SetVerticesDirty();
                Vector2 labelSize=lessons[i].MeasureLabel();
                float nodeWidth=Mathf.Max(44,labelSize.x);
                Box((RectTransform)lessons[i].transform,x/200*width-nodeWidth/2,y/referenceHeight*height-24,nodeWidth,49+labelSize.y);
                Box(lessons[i].diamond.rectTransform,nodeWidth/2-22,0,44,48);
                var diamond=lessons[i].diamond.rectTransform;
                diamond.pivot=new Vector2(.5f,.5f);diamond.anchoredPosition=new Vector2(nodeWidth/2,-24);
                diamond.localScale=Vector3.one*(lessons[i].IsSelected?1.08f:1);
                var frame=lessons[i].labelFrame;
                frame.type=UnityEngine.UI.Image.Type.Sliced;frame.pixelsPerUnitMultiplier=2;
                Box(frame.rectTransform,(nodeWidth-labelSize.x)/2,49,labelSize.x,labelSize.y);
                var text=lessons[i].label.rectTransform;
                text.anchorMin=Vector2.zero;text.anchorMax=Vector2.one;
                text.offsetMin=new Vector2(7,3);text.offsetMax=new Vector2(-7,-3);
            }
        }
        public static void Box(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=new Vector2(0,1);rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(x,-y);rect.sizeDelta=new Vector2(width,height);
            rect.localScale=Vector3.one;rect.localRotation=Quaternion.identity;
        }
    }
}

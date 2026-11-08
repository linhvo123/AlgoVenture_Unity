using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapLessonView : MonoBehaviour
    {
        public string lessonId;
        public Image diamond, stateIcon, labelFrame;
        public TMP_Text number, label;
        public Sprite openDiamond, lockedDiamond, completeDiamond, lockIcon, checkIcon, normalLabel, selectedLabel;
        public MapRouteGraphic fork;
        public bool IsSelected { get; private set; }
        public Vector2 MeasureLabel()
        {
            label.enableAutoSizing=false;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.margin=Vector4.zero;
            Vector2 textSize=label.GetPreferredValues(label.text,float.PositiveInfinity,float.PositiveInfinity);
            return new Vector2(Mathf.Ceil(textSize.x)+14,Mathf.Ceil(textSize.y)+6);
        }
        public void SetState(bool completed,bool playable,int order,bool selected)
        {
            IsSelected=selected;
            diamond.sprite=completed?completeDiamond:playable?openDiamond:lockedDiamond;
            stateIcon.enabled=completed||!playable;
            stateIcon.sprite=completed?checkIcon:lockIcon;
            number.text=playable&&!completed?order.ToString("00"):"";
            labelFrame.sprite=selected?selectedLabel:normalLabel;
            label.color=selected?Color.white:playable||completed?new Color32(57,41,78,255):new Color32(123,107,142,255);
            diamond.transform.localScale=Vector3.one*(selected?1.08f:1);
            if(fork){fork.complete=completed;fork.SetVerticesDirty();}
        }
    }
}

using UnityEngine;
using UnityEngine.UI;
using TMPro;
using AlgoVenture.UI;

namespace AlgoVenture.Features.WorldMap
{
    public sealed class MapLessonView : MonoBehaviour
    {
        internal const float DiamondBaseScale = 1.18f;

        public string lessonId;
        public Image diamond, stateIcon, labelFrame;
        public TMP_Text number, label;
        public Sprite openDiamond, lockedDiamond, completeDiamond, lockIcon, checkIcon, normalLabel, selectedLabel;
        public MapRouteGraphic fork;
        public bool IsSelected { get; private set; }

        internal void ApplyDiamondScale() =>
            diamond.rectTransform.localScale = Vector3.one * (DiamondBaseScale * (IsSelected ? 1.08f : 1));

        public Vector2 MeasureLabel(float maxWidth = float.PositiveInfinity)
        {
            const float horizontalPadding = 14;
            label.enableAutoSizing=false;
            label.textWrappingMode = float.IsPositiveInfinity(maxWidth) ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            label.margin=Vector4.zero;
            string caption = Application.isPlaying ? GameLanguage.Text(label.text) : label.text;
            Vector2 textSize = label.GetPreferredValues(caption, maxWidth - horizontalPadding, float.PositiveInfinity);
            return new Vector2(Mathf.Min(Mathf.Ceil(textSize.x) + horizontalPadding, maxWidth), Mathf.Ceil(textSize.y) + 6);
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
            ApplyDiamondScale();
        }
    }
}

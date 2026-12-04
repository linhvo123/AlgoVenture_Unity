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
        private bool _portraitLabels;
        private bool _mutedLabel;

        internal void ApplyDiamondScale() =>
            diamond.rectTransform.localScale = Vector3.one * (DiamondBaseScale * (IsSelected ? 1.08f : 1));

        public Vector2 MeasureLabel(float maxWidth = float.PositiveInfinity)
        {
            const float horizontalPadding = 14;
            label.enableAutoSizing = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.margin = Vector4.zero;
            string caption = Application.isPlaying ? GameLanguage.Text(label.text) : label.text;
            float contentWidth = maxWidth - horizontalPadding;
            if (contentWidth > 1 && !float.IsPositiveInfinity(contentWidth))
            {
                float widestWord = 0;
                foreach (string word in caption.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries))
                    widestWord = Mathf.Max(widestWord, label.GetPreferredValues(word).x);
                if (widestWord > contentWidth)
                    label.fontSize *= (contentWidth - 1) / widestWord;
                label.textWrappingMode = TextWrappingModes.Normal;
            }
            Vector2 textSize = label.GetPreferredValues(caption, contentWidth, float.PositiveInfinity);
            return new Vector2(Mathf.Min(Mathf.Ceil(textSize.x) + horizontalPadding, maxWidth), Mathf.Ceil(textSize.y) + 6);
        }
        public void SetState(bool completed,bool playable,int order,bool selected)
        {
            IsSelected=selected;
            diamond.sprite=completed?completeDiamond:playable?openDiamond:lockedDiamond;
            stateIcon.enabled=completed||!playable;
            stateIcon.sprite=completed?checkIcon:lockIcon;
            number.text=playable&&!completed?order.ToString("00"):"";
            _mutedLabel = !playable && !completed;
            ApplyLabelStyle();
            ApplyDiamondScale();
        }

        internal void SetPortraitLabels(bool portrait)
        {
            if (_portraitLabels == portrait) return;
            _portraitLabels = portrait;
            ApplyLabelStyle();
        }

        private void ApplyLabelStyle()
        {
            labelFrame.sprite = IsSelected && !_portraitLabels ? selectedLabel : normalLabel;
            labelFrame.color = IsSelected && _portraitLabels ? new Color32(231, 212, 255, 255) : Color.white;
            number.color = _portraitLabels ? Color.black : new Color32(36, 26, 53, 255);
            label.color = _portraitLabels ? Color.black : IsSelected ? Color.white :
                _mutedLabel ? new Color32(123, 107, 142, 255) : new Color32(57, 41, 78, 255);
        }
    }
}

using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.GameSettingsDialog;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    internal sealed class SettingsVolumeSlider
    {
        private const float Inset = 13;
        private TMP_Text _label;
        private RectTransform _control, _track, _fillArea, _handleArea, _handle;

        internal Slider Slider { get; private set; }
        internal TMP_Text Percent { get; private set; }

        internal static SettingsVolumeSlider Add(RectTransform panel, TMP_FontAsset heading, TMP_FontAsset body, IAudioService audio)
        {
            var label = Text(panel, heading, "Volume", 17, TextAlignmentOptions.MidlineLeft);
            var percent = Text(panel, body, "", 17, TextAlignmentOptions.MidlineRight);

            var control = Rect(panel, "Game volume");
            control.gameObject.AddComponent<Image>().color = Color.clear;
            var slider = control.gameObject.AddComponent<Slider>();

            var track = Outline(control, "Volume track", Pale, Plum, 2, radius: 8);
            var fillArea = Rect(track.transform, "Fill area");
            var fill = Surface(fillArea, "Volume fill", Green, radius: 6);
            Fill(fill.rectTransform);

            var handleArea = Rect(control, "Handle area");
            var handle = Outline(handleArea, "Volume handle", Gold, Ink, 2, radius: 12);
            var handleRect = handle.rectTransform;
            handleRect.anchorMin = new Vector2(.5f, 0);
            handleRect.anchorMax = new Vector2(.5f, 1);
            handleRect.pivot = Vector2.one * .5f;
            handleRect.anchoredPosition = Vector2.zero;

            slider.maxValue = 100;
            slider.wholeNumbers = true;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.SetValueWithoutNotify(Mathf.RoundToInt(audio.Volume * 100));
            percent.text = $"{slider.value:0}%";
            slider.onValueChanged.AddListener(value =>
            {
                audio.Volume = value / 100f;
                percent.text = $"{value:0}%";
            });
            return new SettingsVolumeSlider
            {
                Slider = slider,
                Percent = percent,
                _label = label,
                _control = control,
                _track = track.rectTransform,
                _fillArea = fillArea,
                _handleArea = handleArea,
                _handle = handleRect
            };
        }

        internal void Layout(float left, float top, float width, float height, bool mobile)
        {
            float trackHeight = mobile ? 18 : 16;
            float trackY = (height - trackHeight) / 2;
            float labelY = mobile ? top - 25 : top + trackY - 30;
            float handleHeight = mobile ? 32 : 26;
            _label.fontSize = Percent.fontSize = mobile ? 19 : 17;
            Box(_label.rectTransform, left, labelY, width - 60, 24);
            Box(Percent.rectTransform, left + width - 60, labelY, 60, 24);
            Box(_control, left, top, width, height);
            Box(_track, Inset - 2, trackY, width - 2 * (Inset - 2), trackHeight);
            Box(_fillArea, 2, 2, width - 2 * Inset, trackHeight - 4);
            Box(_handleArea, Inset, (height - handleHeight) / 2, width - 2 * Inset, handleHeight);
            _handle.sizeDelta = new Vector2(mobile ? 26 : 24, 0);
        }
    }
}

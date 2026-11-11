using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.Features.WorldMap.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal static class MapVolumeSlider
    {
        internal static void Add(RectTransform panel, RectTransform sound, TMP_FontAsset heading, TMP_FontAsset body, IAudioService audio)
        {
            const float inset = 13;
            float margin = sound.anchoredPosition.x;
            float left = margin + sound.rect.width + 24;
            float width = panel.rect.width - left - margin;
            float top = -sound.anchoredPosition.y, height = sound.rect.height;
            float trackY = (height - 16) / 2;
            float labelY = top + trackY - 30;
            var label = Text(panel, heading, "Volume", 17, TextAlignmentOptions.MidlineLeft);
            Box(label.rectTransform, left, labelY, width - 60, 24);
            var percent = Text(panel, body, "", 17, TextAlignmentOptions.MidlineRight);
            Box(percent.rectTransform, left + width - 60, labelY, 60, 24);

            var control = Rect(panel, "Game volume");
            Box(control, left, top, width, height);
            control.gameObject.AddComponent<Image>().color = Color.clear;
            var slider = control.gameObject.AddComponent<Slider>();

            var track = SandboxShape.Outline(control, "Volume track", Pale, Plum, 2, radius: 8);
            Box(track.rectTransform, inset - 2, trackY, width - 2 * (inset - 2), 16);
            var fillArea = Rect(track.transform, "Fill area");
            Box(fillArea, 2, 2, width - 2 * inset, 12);
            var fill = SandboxShape.Surface(fillArea, "Volume fill", Green, radius: 6);
            Fill(fill.rectTransform);

            var handleArea = Rect(control, "Handle area");
            Box(handleArea, inset, (height - 26) / 2, width - 2 * inset, 26);
            var handle = SandboxShape.Outline(handleArea, "Volume handle", Gold, Ink, 2, radius: 12);
            var handleRect = handle.rectTransform;
            handleRect.anchorMin = new Vector2(.5f, 0);
            handleRect.anchorMax = new Vector2(.5f, 1);
            handleRect.pivot = Vector2.one * .5f;
            handleRect.anchoredPosition = Vector2.zero;
            handleRect.sizeDelta = new Vector2(24, 0);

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
        }
    }
}

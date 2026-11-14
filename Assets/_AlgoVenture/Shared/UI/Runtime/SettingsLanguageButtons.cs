using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.GameSettingsDialog;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    internal sealed class SettingsLanguageButtons : MonoBehaviour
    {
        private (Image Border, Image Face, Image Highlight, Shadow Depth) _vietnamese, _english;

        internal static void Add(RectTransform panel, TMP_FontAsset heading)
            => Add(panel, heading, 30, 199, panel.rect.width - 60);

        internal static void Add(RectTransform panel, TMP_FontAsset heading, float x, float y, float width)
        {
            var root = Rect(panel, "Game language");
            Box(root, x, y, width, 48);
            float left = width >= 400 ? 110 : 0;
            if (left > 0)
            {
                var label = Text(root, heading, "Language", 17, TextAlignmentOptions.MidlineLeft);
                Box(label.rectTransform, 0, 0, left, 46);
            }

            const float gap = 12;
            float buttonWidth = (width - left - gap) / 2;
            var control = root.gameObject.AddComponent<SettingsLanguageButtons>();
            control._vietnamese = AddOption(root, heading, "VN", false, left, buttonWidth);
            control._english = AddOption(root, heading, "EN", true, left + buttonWidth + gap, buttonWidth);
            control.Refresh();
        }

        private static (Image, Image, Image, Shadow) AddOption(RectTransform root, TMP_FontAsset font,
            string title, bool english, float x, float width)
        {
            var border = Outline(root, title, Pale, Plum, 2, radius: 13, highlight: 2);
            Box(border.rectTransform, x, 0, width, 42);
            Depth(border, Plum, 3);
            border.raycastTarget = true;
            var face = border.transform.Find("Fill").GetComponent<Image>();
            var highlight = border.transform.Find("Top highlight").GetComponent<Image>();
            var button = border.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => GameLanguage.Select(english));
            var label = Text(border.transform, font, title, 16, localize: false);
            Fill(label.rectTransform, 5);
            return (border, face, highlight, border.GetComponent<Shadow>());
        }

        private void OnEnable()
        {
            GameLanguage.Changed += Refresh;
            if (_vietnamese.Border) Refresh();
        }

        private void OnDisable() => GameLanguage.Changed -= Refresh;

        private void Refresh()
        {
            _english.Border.GetComponent<Button>().interactable = GameLanguage.BilingualEnabled;
            bool english = GameLanguage.IsEnglish;
            Paint(_vietnamese, !english);
            Paint(_english, english);
        }

        private static void Paint((Image Border, Image Face, Image Highlight, Shadow Depth) option, bool selected)
        {
            Color fill = selected ? Gold : Pale;
            option.Border.color = selected ? Ink : Plum;
            option.Face.color = fill;
            option.Highlight.color = Color.Lerp(fill, Color.white, .65f);
            option.Depth.effectColor = selected ? new Color32(174, 130, 39, 255) : new Color32(173, 141, 206, 255);
        }
    }
}

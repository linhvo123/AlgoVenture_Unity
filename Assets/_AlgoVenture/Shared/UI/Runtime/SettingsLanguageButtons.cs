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
        private TMP_Text _label, _vietnameseLabel, _englishLabel;

        internal static SettingsLanguageButtons Add(RectTransform panel, TMP_FontAsset heading)
        {
            var root = Rect(panel, "Game language");
            var control = root.gameObject.AddComponent<SettingsLanguageButtons>();
            control._label = Text(root, heading, "Language", 17, TextAlignmentOptions.MidlineLeft);
            control._vietnamese = AddOption(root, heading, "VN", false, out control._vietnameseLabel);
            control._english = AddOption(root, heading, "EN", true, out control._englishLabel);
            control.Refresh();
            return control;
        }

        internal void Layout(float x, float y, float width, bool mobile)
        {
            const float gap = 12;
            float left = mobile ? 0 : 110;
            float buttonY = mobile ? 25 : 0;
            float buttonHeight = mobile ? 50 : 42;
            float buttonWidth = (width - left - gap) / 2;
            Box((RectTransform)transform, x, y, width, mobile ? 78 : 48);
            _label.fontSize = mobile ? 19 : 17;
            Box(_label.rectTransform, 0, 0, mobile ? width : left, mobile ? 24 : 46);
            _vietnameseLabel.fontSize = _englishLabel.fontSize = mobile ? 18 : 16;
            Box(_vietnamese.Border.rectTransform, left, buttonY, buttonWidth, buttonHeight);
            Box(_english.Border.rectTransform, left + buttonWidth + gap, buttonY, buttonWidth, buttonHeight);
        }

        private static (Image, Image, Image, Shadow) AddOption(RectTransform root, TMP_FontAsset font,
            string title, bool english, out TMP_Text label)
        {
            var border = Outline(root, title, Pale, Plum, 2, radius: 13, highlight: 2);
            Depth(border, Plum, 3);
            border.raycastTarget = true;
            var face = border.transform.Find("Fill").GetComponent<Image>();
            var highlight = border.transform.Find("Top highlight").GetComponent<Image>();
            var button = border.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => GameLanguage.Select(english));
            label = Text(border.transform, font, title, 16, localize: false);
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

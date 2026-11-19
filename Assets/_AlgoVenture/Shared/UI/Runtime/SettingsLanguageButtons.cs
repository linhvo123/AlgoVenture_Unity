using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.GameSettingsDialog;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.UI
{
    internal sealed class SettingsLanguageButtons : MonoBehaviour
    {
        private Button _vietnamese, _english;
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
            Box((RectTransform)_vietnamese.transform, left, buttonY, buttonWidth, buttonHeight);
            Box((RectTransform)_english.transform, left + buttonWidth + gap, buttonY, buttonWidth, buttonHeight);
        }

        private static Button AddOption(RectTransform root, TMP_FontAsset font,
            string title, bool english, out TMP_Text label)
        {
            var button = CreatePanelButton(root, title, Pale, () => GameLanguage.Select(english));
            label = Text(button.transform, font, title, 16, localize: false);
            InsetButtonLabel(label);
            return button;
        }

        private void OnEnable()
        {
            GameLanguage.Changed += Refresh;
            if (_vietnamese) Refresh();
        }

        private void OnDisable() => GameLanguage.Changed -= Refresh;

        private void Refresh()
        {
            _english.interactable = GameLanguage.BilingualEnabled;
            bool english = GameLanguage.IsEnglish;
            PaintPanelButton(_vietnamese, english ? Pale : Gold);
            PaintPanelButton(_english, english ? Gold : Pale);
        }
    }
}

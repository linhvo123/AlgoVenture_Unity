using TMPro;
using UnityEngine;

namespace AlgoVenture.UI
{
    [CreateAssetMenu(menuName = "AlgoVenture/UI/Theme", fileName = "Theme_Default")]
    public sealed class UiTheme : ScriptableObject
    {
        public Color background = new Color32(145, 145, 255, 255);
        public Color ink = new Color32(36, 26, 53, 255);
        public Color panel = new Color32(226, 214, 255, 255);
        public Color yellow = new Color32(255, 219, 59, 255);
        public TMP_FontAsset bodyFont;
        public TMP_FontAsset headingFont;
        public Sprite primaryButton;
        public Sprite secondaryButton;
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(Toggle))]
    public sealed class LanguageSwitch : MonoBehaviour
    {
        private Toggle _toggle;
        private RectTransform _thumb;
        private TMP_Text _vietnamese, _english;
        private Vector2 _left, _right;

        public void Initialize(RectTransform thumb, TMP_Text vietnamese, TMP_Text english, Vector2 left, Vector2 right)
        {
            _toggle = GetComponent<Toggle>();
            _thumb = thumb;
            _vietnamese = vietnamese;
            _english = english;
            _left = left;
            _right = right;
            _toggle.onValueChanged.AddListener(GameLanguage.Select);
            Refresh();
        }

        private void OnEnable()
        {
            GameLanguage.Changed += Refresh;
            if (_toggle) Refresh();
        }

        private void OnDisable() => GameLanguage.Changed -= Refresh;

        private void Refresh()
        {
            bool english = GameLanguage.IsEnglish;
            _toggle.SetIsOnWithoutNotify(english);
            _thumb.anchoredPosition = english ? _right : _left;
            _vietnamese.fontWeight = english ? FontWeight.Regular : FontWeight.Bold;
            _english.fontWeight = english ? FontWeight.Bold : FontWeight.Regular;
        }
    }
}

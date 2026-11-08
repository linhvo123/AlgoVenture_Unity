using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Entry
{
    public sealed class PasswordVisibility : MonoBehaviour
    {
        public TMP_InputField input;
        public Image icon;
        public Sprite showIcon;
        public Sprite hideIcon;
        private void Awake() => GetComponent<Button>().onClick.AddListener(Toggle);
        private void OnEnable() => SetVisible(false);
        private void Toggle() => SetVisible(input.contentType == TMP_InputField.ContentType.Password);
        private void SetVisible(bool visible)
        {
            if (!input) return;
            input.contentType = visible ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
            input.ForceLabelUpdate();
            if (icon) icon.sprite = visible ? hideIcon : showIcon;
        }
    }
}

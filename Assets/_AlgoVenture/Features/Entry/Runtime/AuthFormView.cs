using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Entry
{
    public sealed class AuthFormView : MonoBehaviour
    {
        [SerializeField] private TMP_InputField fullName;
        [SerializeField] private TMP_InputField email;
        [SerializeField] private TMP_InputField password;
        [SerializeField] private TMP_InputField confirmation;
        [SerializeField] private Button submit;
        [SerializeField] private TMP_Text submitLabel;
        [SerializeField] private TMP_Text message;
        [SerializeField] private Button back;
        [SerializeField] private Button switchMode;
        public event Action Submitted;
        public event Action BackRequested;
        public event Action SwitchRequested;
        public string FullName => fullName ? fullName.text : "";
        public string Email => email.text;
        public string Password => password.text;
        public string Confirmation => confirmation ? confirmation.text : "";
        private string _normalLabel;

        private void Awake()
        {
            _normalLabel = submitLabel.text;
            submit.onClick.AddListener(() => Submitted?.Invoke());
            back.onClick.AddListener(() => BackRequested?.Invoke());
            switchMode.onClick.AddListener(() => SwitchRequested?.Invoke());
            email.onValueChanged.AddListener(_ => ShowMessage(""));
            password.onValueChanged.AddListener(_ => ShowMessage(""));
            if (fullName) fullName.onValueChanged.AddListener(_ => ShowMessage(""));
            if (confirmation) confirmation.onValueChanged.AddListener(_ => ShowMessage(""));
        }

        public void ShowMessage(string text) => message.text = text ?? "";

        public void ClearSecrets()
        {
            password.text = "";
            if (confirmation) confirmation.text = "";
            ShowMessage("");
        }

        public void SetBusy(bool busy)
        {
            if (fullName) fullName.interactable = !busy;
            email.interactable = password.interactable = submit.interactable = back.interactable = switchMode.interactable = !busy;
            if (confirmation) confirmation.interactable = !busy;
            submitLabel.text = busy ? "Đang xử lý…" : (_normalLabel ?? submitLabel.text);
        }
    }
}

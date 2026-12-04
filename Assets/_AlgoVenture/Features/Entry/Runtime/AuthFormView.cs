using System;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
        [SerializeField] private ReferenceStage formStage;
        [SerializeField] private RectTransform errorBox;
        [SerializeField] private RectTransform submitArrow;
        [SerializeField] private RectTransform spinner;
        public event Action Submitted;
        public event Action BackRequested;
        public event Action SwitchRequested;
        public string FullName => fullName ? fullName.text : "";
        internal void PrefillName(string name) { if (fullName) fullName.SetTextWithoutNotify(name ?? ""); }
        public string Email => email.text;
        public string Password => password.text;
        public string Confirmation => confirmation ? confirmation.text : "";
        private string _normalLabel;
        private Color _errorTextColor;
        private Image _noticeBorder;
        private Image _noticeFill;
        private bool _successMessage;
        private UnityEngine.UI.LayoutElement _panelLayout;
        private RectTransform _submitRect;
        private RectTransform _switchRect;
        private Vector2 _submitRest;
        private Vector2 _switchRest;
        private float _panelRestHeight;
        private float _messageWidth;
        private Button[] _extraActions;
        private RectTransform _extraRow;

        internal void AllowUsernameLogin()
        {
            const string label = "Email hoặc tên đăng nhập";
            email.contentType = TMP_InputField.ContentType.Standard;
            var title = email.transform.parent.Find("Label")?.GetComponent<TMP_Text>();
            if (title) title.text = label;
            if (email.placeholder is TMP_Text hint) hint.text = label;
            SmoothLoginArtwork();
        }

        private void SmoothLoginArtwork()
        {
            SmoothArtwork(GetComponent<Image>(), ProfileUi.Lilac, ProfileUi.Ink, 3, 25, 4, 10,
                new Color32(179, 160, 216, 255));
            SmoothArtwork(transform.Find("HeadingPlate")?.GetComponent<Image>(), ProfileUi.Gold, ProfileUi.Ink,
                3, 17, 3, 7, new Color32(181, 139, 38, 255));
            var fieldFill = new Color32(247, 242, 255, 255);
            var fieldBorder = new Color32(139, 116, 168, 255);
            email.targetGraphic = SmoothArtwork(email.image, fieldFill, fieldBorder, 2, 13, 2);
            password.targetGraphic = SmoothArtwork(password.image, fieldFill, fieldBorder, 2, 13, 2);
            submit.targetGraphic = SmoothArtwork(submit.image, ProfileUi.Gold, new Color32(32, 35, 38, 255),
                3, 14, 2, 6, new Color32(232, 165, 27, 255));
            if (errorBox && errorBox.TryGetComponent<Image>(out var originalNotice))
            {
                _noticeBorder = ProfileUi.Surface(errorBox, "Notice border", new Color32(229, 168, 178, 255), radius: 8);
                ProfileUi.Fill(_noticeBorder.rectTransform);
                _noticeBorder.transform.SetAsFirstSibling();
                _noticeFill = ProfileUi.Surface(_noticeBorder.transform, "Notice fill", new Color32(255, 237, 240, 255), radius: 7);
                ProfileUi.Fill(_noticeFill.rectTransform, 1);
                originalNotice.enabled = false;
            }
            AccountVerificationView.SmoothCardEdges((RectTransform)transform);
        }

        private static Image SmoothArtwork(Image original, Color fill, Color border, float stroke, float radius,
            float highlight = 0, float depth = 0, Color depthColor = default)
        {
            if (!original || !original.enabled || original is MobileUiImage) return original;
            var artwork = ProfileUi.Rect(original.transform, "Smooth artwork");
            ProfileUi.Fill(artwork);
            artwork.SetAsFirstSibling();
            if (depth > 0)
                ProfileUi.Fill(ProfileUi.Outline(artwork, "Depth", depthColor, border, stroke, radius).rectTransform);
            var face = ProfileUi.Outline(artwork, "Face", fill, border, stroke, radius, highlight: highlight);
            ProfileUi.Fill(face.rectTransform);
            face.rectTransform.offsetMin = Vector2.up * depth;
            face.raycastTarget = original.raycastTarget;
            original.enabled = false;
            return face;
        }

        internal Button[] AddActions(params (string Label, Action Run, string Icon)[] actions)
        {
            var anchor = (RectTransform)switchMode.transform;
            _extraRow = ProfileUi.Rect(transform, "Account actions");
            _extraRow.anchorMin = anchor.anchorMin;
            _extraRow.anchorMax = anchor.anchorMax;
            _extraRow.pivot = anchor.pivot;
            _extraRow.sizeDelta = new Vector2(anchor.sizeDelta.x, 36);
            var row = _extraRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 8;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = true;
            var font = submitLabel.font;
            _extraActions = Array.ConvertAll(actions, action =>
            {
                var button = ProfileUi.Action(_extraRow, action.Label, action.Icon == null ? ProfileUi.Pale : Color.white, action.Run, raised: false);
                var label = ProfileUi.Text(button.transform, font, action.Label, 12);
                ProfileUi.Fill(label.rectTransform, 3);
                if (action.Icon != null)
                {
                    bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                    float iconSize = mobile ? 16 : 18;
                    float iconInset = mobile ? 7 : 10;
                    var icon = ProfileUi.Art(button.transform, "Google logo", action.Icon).rectTransform;
                    icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
                    icon.sizeDelta = Vector2.one * iconSize;
                    icon.anchoredPosition = new Vector2(iconInset + iconSize / 2, 0);
                    label.rectTransform.offsetMin = new Vector2(iconInset + iconSize + (mobile ? 4 : 5), 3);
                    if (mobile)
                    {
                        label.rectTransform.offsetMax = new Vector2(-7, -3);
                        label.textWrappingMode = TextWrappingModes.NoWrap;
                        label.enableAutoSizing = true;
                        label.fontSizeMin = 8;
                        label.fontSizeMax = 12;
                        label.characterWidthAdjustment = 10;
                        label.overflowMode = TextOverflowModes.Ellipsis;
                    }
                }
                return button;
            });
            AccountVerificationView.SmoothCardEdges(_extraRow);
            PositionActions(anchor);
            RefreshMessageLayout();
            return _extraActions;
        }

        private void PositionActions(RectTransform anchor)
        {
            if (_extraRow) _extraRow.anchoredPosition = anchor.anchoredPosition + Vector2.down * (anchor.rect.height + 4);
        }

        private void Awake()
        {
            _normalLabel = submitLabel.text;
            _errorTextColor = message.color;
            if (confirmation && transform.Find("Notice/NoticeText")?.GetComponent<TMP_Text>() is { } passwordHint)
                passwordHint.text = "Ít nhất 6 ký tự, tối đa 72 byte UTF-8. Cần chữ hoa, chữ thường, chữ số và ký tự đặc biệt.";
            if (formStage && errorBox && TryGetComponent(out _panelLayout))
            {
                _submitRect = (RectTransform)submit.transform;
                _switchRect = (RectTransform)switchMode.transform;
                _submitRest = _submitRect.anchoredPosition;
                _switchRest = _switchRect.anchoredPosition;
                _panelRestHeight = _panelLayout.preferredHeight;
            }
            if (_extraRow) RefreshMessageLayout();
            RefreshSubmitIcon(false);
            submit.onClick.AddListener(() => Submitted?.Invoke());
            back.onClick.AddListener(() => BackRequested?.Invoke());
            switchMode.onClick.AddListener(() => SwitchRequested?.Invoke());
            email.onValueChanged.AddListener(_ => ShowMessage(""));
            password.onValueChanged.AddListener(_ => ShowMessage(""));
            if (fullName) fullName.onValueChanged.AddListener(_ => ShowMessage(""));
            if (confirmation) confirmation.onValueChanged.AddListener(_ => ShowMessage(""));
            email.onSubmit.AddListener(_ => Submitted?.Invoke());
            password.onSubmit.AddListener(_ => Submitted?.Invoke());
            if (fullName) fullName.onSubmit.AddListener(_ => Submitted?.Invoke());
            if (confirmation) confirmation.onSubmit.AddListener(_ => Submitted?.Invoke());
        }

        private void OnGUI()
        {
            var keyEvent = Event.current;
            if (!submit.interactable || keyEvent.type != EventType.KeyDown || keyEvent.keyCode != KeyCode.Tab) return;
            keyEvent.Use();
            var fields = fullName ? new[] { fullName, email, password, confirmation } : new[] { email, password };
            var selected = EventSystem.current?.currentSelectedGameObject;
            int current = Array.FindIndex(fields, field => field.gameObject == selected);
            bool reverse = keyEvent.shift;
            int next = current < 0
                ? (reverse ? fields.Length - 1 : 0)
                : (current + (reverse ? fields.Length - 1 : 1)) % fields.Length;
            fields[next].Select();
            fields[next].ActivateInputField();
        }

        public void ShowMessage(string text) => ShowMessage(text, success: false);

        internal void ShowSuccess(string text) => ShowMessage(text, success: true);

        private void ShowMessage(string text, bool success)
        {
            string next = text ?? "";
            if (message.text == next && _successMessage == success) return;
            _successMessage = success;
            message.text = next;
            message.color = success ? (Color)new Color32(27, 89, 52, 255) : _errorTextColor;
            if (_noticeBorder)
            {
                _noticeBorder.color = success ? new Color32(137, 195, 156, 255) : new Color32(229, 168, 178, 255);
                _noticeFill.color = success ? new Color32(230, 248, 235, 255) : new Color32(255, 237, 240, 255);
            }
            RefreshMessageLayout();
        }

        private void OnEnable() => GameLanguage.Changed += RefreshMessageLayout;

        private void OnDisable() => GameLanguage.Changed -= RefreshMessageLayout;

        private void LateUpdate()
        {
            if (_panelLayout && errorBox.gameObject.activeSelf && _messageWidth != message.rectTransform.rect.width)
                RefreshMessageLayout();
            if (spinner && spinner.gameObject.activeSelf)
                spinner.Rotate(0, 0, -450f * Time.unscaledDeltaTime);
        }

        private void RefreshMessageLayout()
        {
            if (!_panelLayout) return;
            bool visible = !string.IsNullOrEmpty(message.text);
            errorBox.gameObject.SetActive(visible);
            _messageWidth = message.rectTransform.rect.width;
            float extra = 0;
            if (visible)
            {
                float textHeight = message.GetPreferredValues(GameLanguage.Text(message.text), Mathf.Max(1, _messageWidth), 0).y;
                float boxHeight = Mathf.Ceil(textHeight) + 12;
                errorBox.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, boxHeight);
                extra = boxHeight + 9;
            }
            _submitRect.anchoredPosition = _submitRest + Vector2.down * extra;
            _switchRect.anchoredPosition = _switchRest + Vector2.down * extra;
            PositionActions(_switchRect);
            _panelLayout.preferredHeight = _panelRestHeight + extra + (_extraRow ? 42 : 0);
            formStage.Refresh(force: true);
        }

        public void ClearSecrets()
        {
            password.text = "";
            if (confirmation) confirmation.text = "";
            ShowMessage("");
        }

        public void SetBusy(bool busy, bool allowBack = false)
        {
            if (fullName) fullName.interactable = !busy;
            email.interactable = password.interactable = submit.interactable = switchMode.interactable = !busy;
            back.interactable = !busy || allowBack;
            if (confirmation) confirmation.interactable = !busy;
            if (_extraActions != null)
                foreach (var action in _extraActions) action.interactable = !busy;
            submitLabel.text = busy ? "Đang xử lý…" : (_normalLabel ?? submitLabel.text);
            RefreshSubmitIcon(busy);
        }

        private void RefreshSubmitIcon(bool busy)
        {
            if (!submitArrow || !spinner) return;
            RectTransform icon = busy ? spinner : submitArrow;
            submitArrow.gameObject.SetActive(!busy);
            spinner.gameObject.SetActive(busy);
            spinner.localRotation = Quaternion.identity;
            float labelWidth = submitLabel.GetPreferredValues().x;
            icon.anchoredPosition = new Vector2(labelWidth * .5f + 9 + icon.rect.width * .5f, 2);
        }
    }
}

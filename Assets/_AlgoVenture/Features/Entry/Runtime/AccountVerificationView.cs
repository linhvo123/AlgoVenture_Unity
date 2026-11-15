using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.Entry
{
    internal sealed class AccountVerificationView : MonoBehaviour
    {
        private const string Working = "Đang xử lý…";
        private const string PasswordHint = "Mật khẩu cần ít nhất 10 ký tự và tối đa 72 byte UTF-8.";
        private const int ContentTop = 48;
        private const int ContentBottom = 24;
        private static readonly Color32 NoticeSurface = new Color32(255, 229, 235, 255);
        private static readonly Color32 NoticeInk = new Color32(140, 38, 69, 255);
        private enum Step { RegistrationEmail, RegistrationOtp, ResetEmail, ResetOtp, NewPassword }
        private Step _step;
        private IAccountVerification _api;
        private ApplicationServices _services;
        private Action<string> _close;
<<<<<<< Updated upstream
        private TMP_InputField _email, _otp, _name, _username, _password, _confirmation;
        private TMP_Text _heading, _description, _notice, _submitText, _resendText;
=======
        private TMP_InputField _email, _otp, _name, _password, _confirmation;
        private TMP_Text _heading, _progress, _description, _notice, _submitText, _resendText;
        private RectTransform _card, _loginPanel, _content, _noticeBox;
        private CanvasGroup _loginPanelVisibility;
>>>>>>> Stashed changes
        private Button _submit, _resend, _back;
        private EmailChallenge _challenge;
        private PasswordResetGrant _grant;
        private DateTimeOffset _resendAt;
        private string _address, _instructions;
        private bool _busy, _layoutDirty;

        internal static AccountVerificationView Create(RectTransform loginPanel, TMP_FontAsset headingFont, TMP_FontAsset bodyFont,
            ApplicationServices services, IAccountVerification api, Action<string> close)
        {
            var panel = Outline(loginPanel.parent, "AccountVerification", Lilac, Ink, 3, 20, highlight: 4);
            Depth(panel, Ink, 6);
            panel.gameObject.SetActive(false);
            var view = panel.gameObject.AddComponent<AccountVerificationView>();
            view._card = panel.rectTransform;
            view._loginPanel = loginPanel;
            if (!loginPanel.TryGetComponent(out view._loginPanelVisibility))
                view._loginPanelVisibility = loginPanel.gameObject.AddComponent<CanvasGroup>();
            view._api = api;
            view._services = services;
            view._close = close;
            view.Build(headingFont, bodyFont);
            return view;
        }

        internal void OpenRegistration() => Open(Step.RegistrationEmail, "");
        internal void OpenReset(string email) => Open(Step.ResetEmail, email);

        private void Open(Step step, string email)
        {
            _address = email ?? "";
            _email.text = _address;
            _name.text = "";
            _username.text = "";
            _challenge = null;
            _instructions = null;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Show(step);
        }

        private void Show(Step step)
        {
            _step = step;
            ClearPasswords();
            _otp.text = "";
<<<<<<< Updated upstream
            _notice.text = "";
            _email.gameObject.SetActive(step is Step.RegistrationEmail or Step.ResetEmail);
            _otp.gameObject.SetActive(step is Step.RegistrationOtp or Step.ResetOtp);
            _name.gameObject.SetActive(step == Step.RegistrationOtp);
            _username.gameObject.SetActive(step == Step.RegistrationOtp);
            _password.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
            _confirmation.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
=======
            ShowNotice("");
            _email.transform.parent.gameObject.SetActive(step is Step.RegistrationEmail or Step.ResetEmail);
            _otp.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.ResetOtp);
            _name.transform.parent.gameObject.SetActive(step == Step.RegistrationOtp);
            _password.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
            _confirmation.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
>>>>>>> Stashed changes
            _resend.gameObject.SetActive(step is Step.RegistrationOtp or Step.ResetOtp);
            _progress.gameObject.SetActive(step is Step.RegistrationEmail or Step.RegistrationOtp);
            _progress.text = step == Step.RegistrationEmail ? "Bước 1/2" : "Bước 2/2";
            _heading.text = step switch
            {
                Step.RegistrationEmail => "Tạo tài khoản",
                Step.RegistrationOtp => "Xác thực email",
                Step.ResetEmail => "Quên mật khẩu",
                Step.ResetOtp => "Xác thực mã đặt lại mật khẩu",
                _ => "Đặt lại mật khẩu"
            };
            _description.text = step switch
            {
                Step.RegistrationEmail => "Nhập email để nhận mã xác thực. Bạn sẽ điền họ tên và mật khẩu ở bước tiếp theo.",
                Step.RegistrationOtp => $"Mã đã được gửi đến {_challenge.MaskedEmail}.\n{PasswordHint}",
                Step.ResetEmail => "Nhập địa chỉ email của tài khoản AlgoVenture.",
                Step.ResetOtp => _instructions,
                _ => "Ít nhất 6 ký tự, gồm một chữ hoa và một ký tự đặc biệt. Tối đa 72 byte UTF-8."
            };
            if (step != Step.NewPassword) _grant = null;
            EventSystem.current?.SetSelectedGameObject(null);
            RefreshActions();
            MarkLayoutDirty();
            FitCard();
        }

        private void OnEnable()
        {
            GameLanguage.Changed += MarkLayoutDirty;
            SetLoginPanelVisible(false);
        }

        private void OnDisable()
        {
            GameLanguage.Changed -= MarkLayoutDirty;
            if (_loginPanelVisibility) SetLoginPanelVisible(true);
        }

        private void SetLoginPanelVisible(bool visible)
        {
            _loginPanelVisibility.alpha = visible ? 1 : 0;
            _loginPanelVisibility.interactable = _loginPanelVisibility.blocksRaycasts = visible;
        }

        private void MarkLayoutDirty() => _layoutDirty = true;

        private void LateUpdate() => FitCard();

        private void Update()
        {
            if (_step == Step.NewPassword && !_busy && _grant.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                Show(Step.ResetEmail);
                ShowNotice("Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
            }
            if (_step == Step.RegistrationOtp && !_busy && _submit.interactable &&
                _challenge.ExpiresAt <= DateTimeOffset.UtcNow) RefreshActions();
            if (_resend.gameObject.activeSelf) RefreshResend();
        }

        private void RefreshActions()
        {
            _submitText.text = _busy ? Working : _step switch
            {
                Step.RegistrationEmail or Step.ResetEmail => "Gửi mã xác thực",
                Step.RegistrationOtp => "Xác thực và tạo tài khoản",
                Step.ResetOtp => "Xác thực mã",
                _ => "Lưu mật khẩu mới"
            };
            _submit.interactable = !_busy;
            if (_step == Step.RegistrationOtp && _challenge.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                _submit.interactable = false;
                ShowNotice("Mã hoặc liên kết xác thực đã hết hạn. Vui lòng gửi lại mã.");
            }
            _back.interactable = !_busy;
            RefreshResend();
            _email.interactable = _otp.interactable = _name.interactable = _username.interactable =
                _password.interactable = _confirmation.interactable = !_busy;
        }

        private void RefreshResend()
        {
            _resend.interactable = !_busy && DateTimeOffset.UtcNow >= _resendAt;
            if (_resend.gameObject.activeSelf)
            {
                int seconds = Math.Max(0, (int)Math.Ceiling((_resendAt - DateTimeOffset.UtcNow).TotalSeconds));
                _resendText.text = seconds == 0 ? "Gửi lại mã" : $"Gửi lại mã sau {seconds} giây";
            }

        }

        private void Submit()
        {
            if (_busy) return;
            string validation = _step switch
            {
                Step.RegistrationEmail or Step.ResetEmail => AccountValidator.ValidateEmail(_email.text),
                Step.RegistrationOtp => AccountValidator.ValidateOtp(_otp.text) ??
                    AccountValidator.ValidateName(_name.text, 100) ??
                    (string.IsNullOrWhiteSpace(_username.text) ? null : AccountValidator.ValidateUsername(_username.text)) ??
                    AccountValidator.ValidateNewPassword(_password.text, _confirmation.text),
                Step.ResetOtp => AccountValidator.ValidateOtp(_otp.text),
                _ => AccountValidator.ValidateResetPassword(_password.text, _confirmation.text)
            };
            if (validation != null) { ShowNotice(validation); return; }
            Run(async cancellation =>
            {
                switch (_step)
                {
                    case Step.RegistrationEmail:
                        _challenge = await _api.StartRegistrationAsync(_email.text.Trim(), cancellation);
                        _resendAt = DateTimeOffset.UtcNow.AddSeconds(_challenge.ResendAfterSeconds);
                        Show(Step.RegistrationOtp);
                        break;
                    case Step.RegistrationOtp:
                        await _api.VerifyRegistrationAsync(_challenge.RegistrationId, _otp.text, _name.text.Trim(), _password.text, cancellation,
                            string.IsNullOrWhiteSpace(_username.text) ? null : _username.text.Trim());
                        Close("Đã xác thực email. Bạn có thể đăng nhập bằng tài khoản vừa tạo.");
                        break;
                    case Step.ResetEmail:
                        _address = _email.text.Trim();
                        await SendResetCode(false, cancellation);
                        break;
                    case Step.ResetOtp:
                        _grant = await _api.VerifyResetCodeAsync(_address, _otp.text, cancellation);
                        Show(Step.NewPassword);
                        break;
                    case Step.NewPassword:
                        if (_grant.ExpiresAt <= DateTimeOffset.UtcNow)
                        {
                            Show(Step.ResetEmail);
                            ShowNotice("Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
                            break;
                        }
                        await _api.ResetPasswordAsync(_grant.Token, _password.text, cancellation);
                        Close("Đã cập nhật mật khẩu. Vui lòng đăng nhập lại.");
                        break;
                }
            });
        }

        private void Resend()
        {
            if (_busy || DateTimeOffset.UtcNow < _resendAt) return;
            Run(async cancellation =>
            {
                if (_step == Step.RegistrationOtp)
                {
                    _challenge = await _api.ResendRegistrationAsync(_challenge.RegistrationId, cancellation);
                    _resendAt = DateTimeOffset.UtcNow.AddSeconds(_challenge.ResendAfterSeconds);
                    Show(Step.RegistrationOtp);
                }
                else await SendResetCode(true, cancellation);
            });
        }

        private async Task SendResetCode(bool resend, CancellationToken cancellation)
        {
            _instructions = await _api.RequestResetCodeAsync(_address, resend, cancellation);
            _resendAt = DateTimeOffset.UtcNow.AddSeconds(60);
            Show(Step.ResetOtp);
        }

        private async void Run(Func<CancellationToken, Task> action)
        {
            _services.Audio.PlayTap();
            _busy = true;
            ShowNotice("");
            RefreshActions();
            try { await action(destroyCancellationToken); }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) ShowNotice(error.Message); }
            catch (Exception error)
            {
                Debug.LogError($"Account verification failed ({error.GetType().Name}).");
                if (this) ShowNotice("Không thể kết nối tài khoản. Hãy thử lại sau.");
            }
            finally
            {
                if (this)
                {
                    _busy = false;
                    if (isActiveAndEnabled) RefreshActions();
                }
            }
        }

        private void Close(string notice)
        {
            ClearPasswords();
            _otp.text = "";
            _grant = null;
            _challenge = null;
            EventSystem.current?.SetSelectedGameObject(null);
            gameObject.SetActive(false);
            _close(notice);
        }

        private void ClearPasswords()
        {
            _password.text = "";
            _confirmation.text = "";
        }

        private void ShowNotice(string message)
        {
<<<<<<< Updated upstream
            var bounds = Rect(overlay, "Card bounds");
            Fill(bounds, 12);
            var card = Outline(bounds, "Verification form", Pale, Plum, 2, 20).rectTransform;
            var stage = card.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = card.sizeDelta = new Vector2(480, 565);
            stage.maximumScale = 1;
            var content = Rect(card, "Fields");
            Fill(content, 24);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            _heading = AddText(content, font, 25, 38);
            _description = AddText(content, font, 15, 58);
            _email = AddInput(content, font, "Email", TMP_InputField.ContentType.EmailAddress, 254);
            _otp = AddInput(content, font, "Mã xác thực (6 chữ số)", TMP_InputField.ContentType.IntegerNumber, 6);
            _name = AddInput(content, font, "Họ và tên", TMP_InputField.ContentType.Standard, 100);
            _username = AddInput(content, font, "Tên đăng nhập (tùy chọn)", TMP_InputField.ContentType.Standard, 30);
            _password = AddInput(content, font, "Mật khẩu", TMP_InputField.ContentType.Password, 100);
            _confirmation = AddInput(content, font, "Xác nhận mật khẩu", TMP_InputField.ContentType.Password, 72);
            _notice = AddText(content, font, 15, 58);
            _notice.color = new Color32(140, 38, 69, 255);
            (_submit, _submitText) = AddAction(content, font, "Submit", Gold, Submit);
            (_resend, _resendText) = AddAction(content, font, "Resend code", Lilac, Resend);
            var (back, backText) = AddAction(content, font, "Back", Pale, () => Close(null));
=======
            if (_notice.text == message) return;
            _notice.text = message;
            _noticeBox.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
            MarkLayoutDirty();
        }

        private void FitCard()
        {
            // Use the same slot as the login form in the team's desktop and portrait layouts.
            var loginSize = _loginPanel.rect.size;
            var center = _loginPanel.anchoredPosition + Vector2.Scale(_card.pivot - _loginPanel.pivot, loginSize);
            if (_card.anchorMin != _loginPanel.anchorMin) _card.anchorMin = _loginPanel.anchorMin;
            if (_card.anchorMax != _loginPanel.anchorMax) _card.anchorMax = _loginPanel.anchorMax;
            if (_card.anchoredPosition != center) _card.anchoredPosition = center;
            if (_layoutDirty || !Mathf.Approximately(_card.rect.width, loginSize.x))
            {
                _layoutDirty = false;
                _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, loginSize.x);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
                float height = LayoutUtility.GetPreferredHeight(_content);
                _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, ContentTop + height + ContentBottom);
            }
            float stageHeight = ((RectTransform)_card.parent).rect.height;
            float scale = stageHeight > 40 ? Mathf.Min(1, (stageHeight - 40) / _card.rect.height) : 1;
            if (!Mathf.Approximately(_card.localScale.x, scale)) _card.localScale = Vector3.one * scale;
        }

        private void Build(TMP_FontAsset headingFont, TMP_FontAsset bodyFont)
        {
            var plate = Outline(_card, "HeadingPlate", Gold, Ink, 3, 16, highlight: 3);
            Depth(plate, Ink, 4);
            plate.rectTransform.anchorMin = Vector2.up;
            plate.rectTransform.anchorMax = Vector2.one;
            plate.rectTransform.offsetMin = new Vector2(16, -33);
            plate.rectTransform.offsetMax = new Vector2(-16, 17);
            plate.rectTransform.localEulerAngles = new Vector3(0, 0, 1);
            _heading = Text(plate.transform, headingFont, "", 24);
            _heading.enableAutoSizing = true;
            _heading.fontSizeMin = 17;
            _heading.fontSizeMax = 24;
            _heading.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(_heading.rectTransform, 8);

            _content = Rect(_card, "Content");
            Fill(_content, 26);
            _content.offsetMin = new Vector2(26, ContentBottom);
            _content.offsetMax = new Vector2(-26, -ContentTop);
            AddColumn(_content, 10);
            _progress = AddBodyText(_content, headingFont, 14);
            _progress.color = Plum;
            _description = AddBodyText(_content, bodyFont, 17);
            _email = AddInput(_content, headingFont, bodyFont, "Email", "you@example.com", TMP_InputField.ContentType.EmailAddress, 254);
            _otp = AddInput(_content, headingFont, bodyFont, "Mã xác thực (6 chữ số)", "", TMP_InputField.ContentType.IntegerNumber, 6);
            (_resend, _resendText) = AddAction(_content, headingFont, "ResendCode", Pale, 34, Resend, raised: false);
            _name = AddInput(_content, headingFont, bodyFont, "Họ và tên", "Your name", TMP_InputField.ContentType.Standard, 100);
            _password = AddInput(_content, headingFont, bodyFont, "Mật khẩu", "Enter password", TMP_InputField.ContentType.Password, 100);
            _confirmation = AddInput(_content, headingFont, bodyFont, "Xác nhận mật khẩu", "Repeat password", TMP_InputField.ContentType.Password, 72);

            _noticeBox = Surface(_content, "Notice", NoticeSurface, radius: 10).rectTransform;
            AddColumn(_noticeBox, 0).padding = new RectOffset(12, 12, 9, 9);
            _notice = AddBodyText(_noticeBox, bodyFont, 15);
            _notice.color = NoticeInk;
            _noticeBox.gameObject.SetActive(false);

            (_submit, _submitText) = AddAction(_content, headingFont, "Submit", Gold, 49, Submit);
            var (back, backText) = AddAction(_content, headingFont, "Back", Pale, 39, () => Close(null), raised: false);
>>>>>>> Stashed changes
            _back = back;
            backText.text = "Về đăng nhập";
        }

<<<<<<< Updated upstream
        internal static TMP_Text AddText(Transform parent, TMP_FontAsset font, int size, int height)
=======
        private static VerticalLayoutGroup AddColumn(RectTransform parent, float spacing)
>>>>>>> Stashed changes
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        private static TMP_Text AddBodyText(Transform parent, TMP_FontAsset font, int size)
        {
            var text = Text(parent, font, "", size, TextAlignmentOptions.TopLeft);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

<<<<<<< Updated upstream
        internal static TMP_InputField AddInput(Transform parent, TMP_FontAsset font, string label,
            TMP_InputField.ContentType type, int limit)
=======
        private static TMP_InputField AddInput(Transform parent, TMP_FontAsset headingFont, TMP_FontAsset bodyFont,
            string label, string hint, TMP_InputField.ContentType type, int limit)
>>>>>>> Stashed changes
        {
            var row = Rect(parent, label);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 65;
            var caption = Text(row, headingFont, label, 15, TextAlignmentOptions.MidlineLeft);
            Fill(caption.rectTransform);
            caption.rectTransform.anchorMin = Vector2.up;
            caption.rectTransform.offsetMin = new Vector2(2, -19);
            var image = Outline(row, "Input", Color.white, Plum, 2, 11);
            var field = image.rectTransform;
            Fill(field);
            field.offsetMax = Vector2.down * 21;
            image.raycastTarget = true;
            var viewport = Rect(field, "Viewport");
            Fill(viewport, 12);
            viewport.offsetMin = new Vector2(12, 4);
            viewport.offsetMax = new Vector2(-12, -4);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Text(viewport, bodyFont, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            var placeholder = Text(viewport, bodyFont, hint, 15, TextAlignmentOptions.MidlineLeft);
            placeholder.color = Plum;
            text.textWrappingMode = placeholder.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(text.rectTransform);
            Fill(placeholder.rectTransform);
            var input = field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = image;
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.richText = false;
            input.contentType = type;
            input.characterLimit = limit;
            input.onSelect.AddListener(_ => image.color = Ink);
            input.onDeselect.AddListener(_ => image.color = Plum);
            return input;
        }

<<<<<<< Updated upstream
        internal static (Button button, TMP_Text text) AddAction(Transform parent, TMP_FontAsset font, string name, Color color, Action run)
=======
        private static (Button button, TMP_Text text) AddAction(Transform parent, TMP_FontAsset font, string name,
            Color color, int height, Action run, bool raised = true)
>>>>>>> Stashed changes
        {
            var button = Action(parent, name, color, run, raised: raised);
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            button.gameObject.AddComponent<ButtonFeedback>();
            var text = Text(button.transform, font, "", raised ? 18 : 15);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(text.rectTransform, 6);
            return (button, text);
        }
    }
}

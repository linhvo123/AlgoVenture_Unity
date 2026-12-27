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
        internal const int ContentTop = 48;
        internal const int ContentBottom = 24;
        private static readonly Color32 NoticeSurface = new Color32(255, 229, 235, 255);
        private static readonly Color32 NoticeInk = new Color32(140, 38, 69, 255);
        private enum Step { RegistrationEmail, RegistrationOtp, ResetEmail, ResetOtp, NewPassword }
        private Step _step;
        private IAccountVerification _api;
        private ApplicationServices _services;
        private Action<string> _close;
        private Action _backToHome;
        private TMP_InputField _email, _otp, _name, _username, _password, _confirmation;
        private TMP_Text _heading, _progress, _description, _notice, _submitText, _resendText, _backText;
        private RectTransform _card, _loginPanel, _portraitLogo, _content, _noticeBox;
        private CanvasGroup _loginPanelVisibility;
        private CanvasGroup _stepContent;
        private RectMask2D _stepMask;
        private Button _submit, _resend, _back;
        private EmailChallenge _challenge;
        private PasswordResetGrant _grant;
        private double _resendAt;
        private string _address, _instructions;
        private bool _busy, _layoutDirty;
        private bool _closeWithScreen;
        private float _stepStart = -1, _stepFromHeight, _targetHeight;
        private Vector2 _entryOffset;
        internal Action<string> RegistrationCompleted { get; set; }
        internal bool AnimateExit { get; set; }

        internal static AccountVerificationView Create(RectTransform loginPanel, TMP_FontAsset headingFont, TMP_FontAsset bodyFont,
            ApplicationServices services, IAccountVerification api, Action<string> close)
        {
            var panel = Outline(loginPanel.parent, "AccountVerification", Lilac, Ink, 3, 20, highlight: 4);
            Depth(panel, Ink, 6);
            panel.gameObject.SetActive(false);
            var view = panel.gameObject.AddComponent<AccountVerificationView>();
            view._card = panel.rectTransform;
            view._loginPanel = loginPanel;
            view._portraitLogo = loginPanel.parent.Find("PortraitBrandLogo") as RectTransform;
            if (!loginPanel.TryGetComponent(out view._loginPanelVisibility))
                view._loginPanelVisibility = loginPanel.gameObject.AddComponent<CanvasGroup>();
            view._api = api;
            view._services = services;
            view._close = close;
            view.Build(headingFont, bodyFont);
            return view;
        }

        internal void OpenRegistration(Action backToHome) => Open(Step.RegistrationEmail, "", backToHome);
        internal void OpenReset(string email) => Open(Step.ResetEmail, email);

        private void Open(Step step, string email, Action backToHome = null)
        {
            _backToHome = backToHome;
            _backText.text = backToHome != null ? "Về trang chủ" : "Về đăng nhập";
            _address = email ?? "";
            _email.text = _address;
            _name.text = step == Step.RegistrationEmail ? _services.GuestProgress.GuestName : "";
            _username.text = "";
            _challenge = null;
            _instructions = null;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Show(step, animate: false);
        }

        private void Show(Step step, bool animate = true)
        {
            if (animate && Application.isPlaying && step == Step.RegistrationOtp && _step == Step.RegistrationEmail)
            {
                _stepStart = Time.unscaledTime;
                _stepFromHeight = _card.rect.height;
                _stepMask.enabled = true;
                _stepContent.blocksRaycasts = _stepContent.interactable = false;
            }
            _step = step;
            ClearPasswords();
            _otp.text = "";
            ShowNotice("");
            _email.transform.parent.gameObject.SetActive(step is Step.RegistrationEmail or Step.ResetEmail);
            _otp.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.ResetOtp);
            _name.transform.parent.gameObject.SetActive(step == Step.RegistrationOtp);
            _username.transform.parent.gameObject.SetActive(step == Step.RegistrationOtp);
            _password.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
            _confirmation.transform.parent.gameObject.SetActive(step is Step.RegistrationOtp or Step.NewPassword);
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
                Step.RegistrationOtp => "",
                Step.ResetEmail => "Nhập địa chỉ email của tài khoản AlgoVenture.",
                Step.ResetOtp => _instructions,
                _ => "Ít nhất 6 ký tự, gồm một chữ hoa và một ký tự đặc biệt. Tối đa 72 byte UTF-8."
            };
            _description.gameObject.SetActive(step != Step.RegistrationOtp);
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
            MarkLayoutDirty();
        }

        private void OnDisable()
        {
            GameLanguage.Changed -= MarkLayoutDirty;
            if (_loginPanelVisibility) SetLoginPanelVisible(true);
            FinishStepMotion();
        }

        internal void CompleteScreenExit()
        {
            if (!_closeWithScreen) return;
            _closeWithScreen = false;
            gameObject.SetActive(false);
        }

        internal void SetEntryOffset(Vector2 offset)
        {
            _card.anchoredPosition += offset - _entryOffset;
            _entryOffset = offset;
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
            if (_closeWithScreen) return;
            if (_step == Step.NewPassword && !_busy && _grant.ExpiresAt <= AccountRefreshPolicy.NowFor(_api))
            {
                Show(Step.ResetEmail);
                ShowNotice("Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
            }
            if (_step == Step.RegistrationOtp && !_busy && _submit.interactable &&
                _challenge.ExpiresAt <= AccountRefreshPolicy.NowFor(_api)) RefreshActions();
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
            if (_step == Step.RegistrationOtp && _challenge.ExpiresAt <= AccountRefreshPolicy.NowFor(_api))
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
            _resend.interactable = !_busy && Time.realtimeSinceStartupAsDouble >= _resendAt;
            if (_resend.gameObject.activeSelf)
            {
                int seconds = Math.Max(0, (int)Math.Ceiling(_resendAt - Time.realtimeSinceStartupAsDouble));
                _resendText.text = seconds == 0 ? "Gửi lại mã" : $"Gửi lại mã sau {seconds} giây";
            }

        }

        private void Submit()
        {
            if (_busy || _stepStart >= 0) return;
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
                        _resendAt = Time.realtimeSinceStartupAsDouble + _challenge.ResendAfterSeconds;
                        Show(Step.RegistrationOtp);
                        break;
                    case Step.RegistrationOtp:
                        var transferred = await _api.VerifyRegistrationAsync(
                            _challenge.RegistrationId, _otp.text, _name.text.Trim(), _password.text, cancellation,
                            string.IsNullOrWhiteSpace(_username.text) ? null : _username.text.Trim(),
                            _services.GuestProgress.GuestBubbleTrialForRegistration());
                        _services.ConfirmGuestBubbleTransfer(transferred);
                        const string registered = "Đã xác thực email. Bạn có thể đăng nhập bằng tài khoản vừa tạo.";
                        if (RegistrationCompleted is { } complete)
                            Close(null, () => complete("Đăng ký thành công."), leaveWithScreen: AnimateExit);
                        else Close(registered);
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
                        if (_grant.ExpiresAt <= AccountRefreshPolicy.NowFor(_api))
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
            if (_busy || Time.realtimeSinceStartupAsDouble < _resendAt) return;
            Run(async cancellation =>
            {
                if (_step == Step.RegistrationOtp)
                {
                    _challenge = await _api.ResendRegistrationAsync(_challenge.RegistrationId, cancellation);
                    _resendAt = Time.realtimeSinceStartupAsDouble + _challenge.ResendAfterSeconds;
                    Show(Step.RegistrationOtp);
                }
                else await SendResetCode(true, cancellation);
            });
        }

        private async Task SendResetCode(bool resend, CancellationToken cancellation)
        {
            _instructions = await _api.RequestResetCodeAsync(_address, resend, cancellation);
            _resendAt = Time.realtimeSinceStartupAsDouble + 60;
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
                    if (isActiveAndEnabled && !_closeWithScreen) RefreshActions();
                }
            }
        }

        private void Close(string notice, Action cancelDestination = null, bool leaveWithScreen = false)
        {
            ClearPasswords();
            _otp.text = "";
            _grant = null;
            _challenge = null;
            _backToHome = null;
            EventSystem.current?.SetSelectedGameObject(null);
            _closeWithScreen = leaveWithScreen;
            if (!leaveWithScreen) gameObject.SetActive(false);
            if (cancelDestination != null) cancelDestination();
            else _close(notice);
        }

        private void ClearPasswords()
        {
            _password.text = "";
            _confirmation.text = "";
        }

        private void ShowNotice(string message)
        {
            if (_notice.text == message) return;
            _notice.text = message;
            _noticeBox.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
            MarkLayoutDirty();
        }

        internal void FitCard()
        {
            // Biểu mẫu đăng ký được chuẩn bị trước khi mở màn hình, lúc nhóm bố cục của nó vẫn chưa hoạt động.
            if (!isActiveAndEnabled) return;
            // Dùng cùng vị trí với biểu mẫu đăng nhập trong bố cục máy tính và bố cục dọc của dự án.
            var loginSize = _loginPanel.rect.size;
            var center = _loginPanel.anchoredPosition + Vector2.Scale(_card.pivot - _loginPanel.pivot, loginSize);
            if (_card.anchorMin != _loginPanel.anchorMin) _card.anchorMin = _loginPanel.anchorMin;
            if (_card.anchorMax != _loginPanel.anchorMax) _card.anchorMax = _loginPanel.anchorMax;
            if (_layoutDirty || !Mathf.Approximately(_card.rect.width, loginSize.x))
            {
                _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, loginSize.x);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
                _targetHeight = ContentTop + LayoutUtility.GetPreferredHeight(_content) + ContentBottom;
                _layoutDirty = false;
            }
            float height = _targetHeight;
            if (_stepStart >= 0)
            {
                float progress = Mathf.Clamp01((Time.unscaledTime - _stepStart) / .24f);
                height = Mathf.SmoothStep(_stepFromHeight, _targetHeight, progress);
                _stepContent.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 1, progress));
                if (progress >= 1) FinishStepMotion();
            }
            if (!Mathf.Approximately(_card.rect.height, height))
            {
                _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                if (_stepStart < 0) LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            }
            var stage = (RectTransform)_card.parent;
            float stageHeight = stage.rect.height;
            float scale = stageHeight > 40 ? Mathf.Min(1, (stageHeight - 40) / _card.rect.height) : 1;
            if (_portraitLogo && _portraitLogo.gameObject.activeInHierarchy && _portraitLogo.rect.height > 0)
            {
                float top = _portraitLogo.anchoredPosition.y - _portraitLogo.rect.height - 24;
                float bottom = -stageHeight + 20;
                if (top > bottom)
                {
                    scale = Mathf.Min(scale, (top - bottom) / _card.rect.height);
                    float fittedHeight = _card.rect.height * scale;
                    center.y = Mathf.Clamp(center.y, bottom + fittedHeight * _card.pivot.y,
                        top - fittedHeight * (1 - _card.pivot.y));
                }
            }
            center += _entryOffset;
            if (_card.anchoredPosition != center) _card.anchoredPosition = center;
            if (!Mathf.Approximately(_card.localScale.x, scale)) _card.localScale = Vector3.one * scale;
        }

        private void FinishStepMotion()
        {
            _stepStart = -1;
            if (_stepMask) _stepMask.enabled = false;
            if (!_stepContent) return;
            _stepContent.alpha = 1;
            _stepContent.blocksRaycasts = _stepContent.interactable = true;
        }

        private void Build(TMP_FontAsset headingFont, TMP_FontAsset bodyFont)
        {
            _heading = AddHeadingPlate(_card, headingFont);

            _content = Rect(_card, "Content");
            Fill(_content, 26);
            _content.offsetMin = new Vector2(26, ContentBottom);
            _content.offsetMax = new Vector2(-26, -ContentTop);
            _stepContent = _content.gameObject.AddComponent<CanvasGroup>();
            _stepMask = _content.gameObject.AddComponent<RectMask2D>();
            _stepMask.enabled = false;
            AddColumn(_content, 10);
            _progress = AddBodyText(_content, headingFont, 14);
            _progress.color = Plum;
            _description = AddBodyText(_content, bodyFont, 17);
            _email = AddInput(_content, headingFont, bodyFont, "Email", "you@example.com", TMP_InputField.ContentType.EmailAddress, 254);
            _otp = AddInput(_content, headingFont, bodyFont, "Mã xác thực (6 chữ số)", "", TMP_InputField.ContentType.IntegerNumber, 6);
            (_resend, _resendText) = AddAction(_content, headingFont, "ResendCode", Pale, 34, Resend, raised: false);
            _name = AddInput(_content, headingFont, bodyFont, "Họ và tên", "Your name", TMP_InputField.ContentType.Standard, 100);
            _username = AddInput(_content, headingFont, bodyFont, "Tên đăng nhập (tùy chọn)", "", TMP_InputField.ContentType.Standard, 30);
            _password = AddInput(_content, headingFont, bodyFont, "Mật khẩu", "Enter password", TMP_InputField.ContentType.Password, 100);
            _confirmation = AddInput(_content, headingFont, bodyFont, "Xác nhận mật khẩu", "Repeat password", TMP_InputField.ContentType.Password, 72);

            (_noticeBox, _notice) = AddNotice(_content, bodyFont);

            (_submit, _submitText) = AddAction(_content, headingFont, "Submit", Gold, 49, Submit);
            (_back, _backText) = AddAction(_content, headingFont, "Back", Pale, 39,
                () => Close(null, _backToHome, AnimateExit && _backToHome != null), raised: false);
            SmoothCardEdges(_card);
        }

        internal static void SmoothCardEdges(RectTransform card)
        {
            foreach (var surface in card.GetComponentsInChildren<MobileUiImage>(true))
                surface.EnableSmoothSurface();
        }

        internal static TMP_Text AddHeadingPlate(Transform parent, TMP_FontAsset font)
        {
            var plate = Outline(parent, "HeadingPlate", Gold, Ink, 3, 16, highlight: 3);
            Depth(plate, Ink, 4);
            plate.rectTransform.anchorMin = Vector2.up;
            plate.rectTransform.anchorMax = Vector2.one;
            plate.rectTransform.offsetMin = new Vector2(16, -33);
            plate.rectTransform.offsetMax = new Vector2(-16, 17);
            plate.rectTransform.localEulerAngles = new Vector3(0, 0, 1);
            var heading = Text(plate.transform, font, "", 24);
            heading.enableAutoSizing = true;
            heading.fontSizeMin = 17;
            heading.fontSizeMax = 24;
            heading.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(heading.rectTransform, 8);
            return heading;
        }

        internal static (RectTransform box, TMP_Text text) AddNotice(Transform parent, TMP_FontAsset font)
        {
            var box = Rect(parent, "Notice");
            var background = Surface(box, "Background", NoticeSurface, radius: 10);
            background.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            Fill(background.rectTransform);
            AddColumn(box, 0).padding = new RectOffset(12, 12, 9, 9);
            var text = AddBodyText(box, font, 15);
            text.color = NoticeInk;
            box.gameObject.SetActive(false);
            return (box, text);
        }

        internal static VerticalLayoutGroup AddColumn(RectTransform parent, float spacing)
        {
            var layout = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        internal static TMP_Text AddBodyText(Transform parent, TMP_FontAsset font, int size)
        {
            var text = Text(parent, font, "", size, TextAlignmentOptions.TopLeft);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        internal static TMP_InputField AddInput(Transform parent, TMP_FontAsset headingFont, TMP_FontAsset bodyFont,
            string label, string hint, TMP_InputField.ContentType type, int limit)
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
            var input = CreateInput(image, bodyFont, hint, type, limit, new Vector2(12, 4), 17, 15);
            input.textComponent.textWrappingMode = ((TMP_Text)input.placeholder).textWrappingMode = TextWrappingModes.NoWrap;
            input.onSelect.AddListener(_ => image.color = Ink);
            input.onDeselect.AddListener(_ => image.color = Plum);
            return input;
        }

        private static TMP_InputField CreateInput(Image image, TMP_FontAsset font, string hint, TMP_InputField.ContentType type,
            int limit, Vector2 padding, int textSize = 16, int hintSize = 16)
        {
            image.raycastTarget = true;
            var viewport = Rect(image.transform, "Viewport");
            Fill(viewport);
            viewport.offsetMin = padding;
            viewport.offsetMax = -padding;
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Text(viewport, font, "", textSize, TextAlignmentOptions.MidlineLeft, localize: false);
            var placeholder = Text(viewport, font, hint, hintSize, TextAlignmentOptions.MidlineLeft);
            placeholder.color = Plum;
            Fill(text.rectTransform);
            Fill(placeholder.rectTransform);
            var input = image.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = image;
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.richText = false;
            input.contentType = type;
            input.characterLimit = limit;
            return input;
        }

        internal static (Button button, TMP_Text text) AddAction(Transform parent, TMP_FontAsset font, string name,
            Color color, int height, Action run, bool raised = true)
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

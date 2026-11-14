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
        private enum Step { ResetEmail, ResetOtp, NewPassword }
        private Step _step;
        private IAccountVerification _api;
        private ApplicationServices _services;
        private Action<string> _close;
        private TMP_InputField _email, _otp, _password, _confirmation;
        private TMP_Text _heading, _description, _notice, _submitText, _resendText;
        private Button _submit, _resend, _back;
        private PasswordResetGrant _grant;
        private DateTimeOffset _resendAt;
        private string _address, _instructions;
        private bool _busy;

        internal static AccountVerificationView Create(RectTransform parent, TMP_FontAsset font, ApplicationServices services,
            IAccountVerification api, Action<string> close)
        {
            var overlay = Rect(parent, "Account verification");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 160);
            var view = overlay.gameObject.AddComponent<AccountVerificationView>();
            view._api = api;
            view._services = services;
            view._close = close;
            view.Build(overlay, font);
            return view;
        }

        internal void OpenReset(string email) => Open(Step.ResetEmail, email);

        private void Open(Step step, string email)
        {
            _address = email ?? "";
            _email.text = _address;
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
            _notice.text = "";
            _email.gameObject.SetActive(step == Step.ResetEmail);
            _otp.gameObject.SetActive(step == Step.ResetOtp);
            _password.gameObject.SetActive(step == Step.NewPassword);
            _confirmation.gameObject.SetActive(step == Step.NewPassword);
            _resend.gameObject.SetActive(step == Step.ResetOtp);
            _heading.text = step switch
            {
                Step.ResetEmail => "Quên mật khẩu",
                Step.ResetOtp => "Xác thực mã đặt lại mật khẩu",
                _ => "Đặt lại mật khẩu"
            };
            _description.text = step switch
            {
                Step.ResetEmail => "Nhập địa chỉ email của tài khoản AlgoVenture.",
                Step.ResetOtp => _instructions,
                _ => "Ít nhất 6 ký tự, gồm một chữ hoa và một ký tự đặc biệt. Tối đa 72 byte UTF-8."
            };
            _submitText.text = step switch
            {
                Step.ResetEmail => "Gửi mã xác thực",
                Step.ResetOtp => "Xác thực mã",
                _ => "Lưu mật khẩu mới"
            };
            if (step != Step.NewPassword) _grant = null;
            EventSystem.current?.SetSelectedGameObject(null);
            RefreshActions();
        }

        private void Update()
        {
            if (_step == Step.NewPassword && !_busy && _grant.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                Show(Step.ResetEmail);
                _notice.text = "Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.";
            }
            if (_resend.gameObject.activeSelf) RefreshResend();
        }

        private void RefreshActions()
        {
            _submit.interactable = !_busy;
            _back.interactable = !_busy;
            RefreshResend();
            _email.interactable = _otp.interactable =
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
                Step.ResetEmail => AccountValidator.ValidateEmail(_email.text),
                Step.ResetOtp => AccountValidator.ValidateOtp(_otp.text),
                _ => AccountValidator.ValidateResetPassword(_password.text, _confirmation.text)
            };
            if (validation != null) { _notice.text = validation; return; }
            Run(async cancellation =>
            {
                switch (_step)
                {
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
                            _notice.text = "Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.";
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
            Run(cancellation => SendResetCode(true, cancellation));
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
            _notice.text = Working;
            RefreshActions();
            try { await action(destroyCancellationToken); }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _notice.text = error.Message; }
            catch (Exception error)
            {
                Debug.LogError($"Account verification failed ({error.GetType().Name}).");
                if (this) _notice.text = "Không thể kết nối tài khoản. Hãy thử lại sau.";
            }
            finally
            {
                if (this)
                {
                    _busy = false;
                    RefreshActions();
                }
            }
        }

        private void Close(string notice)
        {
            ClearPasswords();
            _otp.text = "";
            _grant = null;
            gameObject.SetActive(false);
            _close(notice);
        }

        private void ClearPasswords()
        {
            _password.text = "";
            _confirmation.text = "";
        }

        private void Build(RectTransform overlay, TMP_FontAsset font)
        {
            var bounds = Rect(overlay, "Card bounds");
            Fill(bounds, 12);
            var card = Outline(bounds, "Verification form", Pale, Plum, 2, 20).rectTransform;
            var stage = card.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = card.sizeDelta = new Vector2(480, 516);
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
            _password = AddInput(content, font, "Mật khẩu", TMP_InputField.ContentType.Password, 100);
            _confirmation = AddInput(content, font, "Xác nhận mật khẩu", TMP_InputField.ContentType.Password, 72);
            _notice = AddText(content, font, 15, 58);
            _notice.color = new Color32(140, 38, 69, 255);
            (_submit, _submitText) = AddAction(content, font, "Submit", Gold, Submit);
            (_resend, _resendText) = AddAction(content, font, "Resend code", Lilac, Resend);
            var (back, backText) = AddAction(content, font, "Back", Pale, () => Close(null));
            _back = back;
            backText.text = "Về đăng nhập";
        }

        private static TMP_Text AddText(Transform parent, TMP_FontAsset font, int size, int height)
        {
            var text = Text(parent, font, "", size);
            text.richText = false;
            text.overflowMode = TextOverflowModes.Truncate;
            text.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private static TMP_InputField AddInput(Transform parent, TMP_FontAsset font, string label,
            TMP_InputField.ContentType type, int limit)
        {
            var field = Outline(parent, label, Color.white, Lilac, 2).rectTransform;
            field.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var image = field.GetComponent<Image>();
            image.raycastTarget = true;
            var viewport = Rect(field, "Viewport");
            Fill(viewport, 10);
            viewport.gameObject.AddComponent<RectMask2D>();
            var text = Text(viewport, font, "", 16, TextAlignmentOptions.MidlineLeft, localize: false);
            var placeholder = Text(viewport, font, label, 16, TextAlignmentOptions.MidlineLeft);
            placeholder.color = Plum;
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
            return input;
        }

        private static (Button button, TMP_Text text) AddAction(Transform parent, TMP_FontAsset font, string name, Color color, Action run)
        {
            var button = Action(parent, name, color, run, raised: false);
            button.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;
            var text = Text(button.transform, font, "", 15);
            Fill(text.rectTransform, 4);
            return (button, text);
        }
    }
}

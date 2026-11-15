using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Entry.AccountVerificationView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.Entry
{
    internal sealed class GoogleOnboardingView : MonoBehaviour
    {
        private IAccountGoogleLogin _api;
        private Func<AuthSession, CancellationToken, Task> _signedIn;
        private GoogleOnboardingGrant _grant;
        private TMP_InputField _username, _name, _password, _confirmation, _birthday, _phone, _address;
        private TMP_Text _email, _notice;
        private Button _submit, _back;
        private bool _busy;

        internal static GoogleOnboardingView Create(RectTransform parent, TMP_FontAsset font,
            IAccountGoogleLogin api, Func<AuthSession, CancellationToken, Task> signedIn)
        {
            var overlay = Rect(parent, "Google onboarding");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 160);
            var view = overlay.gameObject.AddComponent<GoogleOnboardingView>();
            view._api = api;
            view._signedIn = signedIn;
            view.Build(overlay, font);
            return view;
        }

        internal void Open(GoogleOnboardingGrant grant)
        {
            _grant = grant;
            _email.text = grant.Email;
            foreach (var field in Fields()) field.SetTextWithoutNotify("");
            SetNotice("");
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            _username.Select();
        }

        private TMP_InputField[] Fields() => new[] { _username, _name, _password, _confirmation, _birthday, _phone, _address };

        private void Build(RectTransform overlay, TMP_FontAsset font)
        {
            var bounds = Rect(overlay, "Card bounds");
            Fill(bounds, 12);
            var card = Outline(bounds, "Google profile form", Pale, Plum, 2, 20).rectTransform;
            var stage = card.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = card.sizeDelta = new Vector2(480, 568);
            stage.maximumScale = 1;
            var content = Rect(card, "Profile fields");
            Fill(content, 20);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            var title = AddText(content, font, 24, 34);
            title.text = "Hoàn thiện tài khoản Google";
            _email = AddText(content, font, 15, 30);
            _username = AddInput(content, font, "Tên đăng nhập", TMP_InputField.ContentType.Standard, 30);
            _name = AddInput(content, font, "Họ và tên", TMP_InputField.ContentType.Standard, 100);
            _password = AddInput(content, font, "Mật khẩu (ít nhất 10 ký tự)", TMP_InputField.ContentType.Password, 72);
            _confirmation = AddInput(content, font, "Xác nhận mật khẩu", TMP_InputField.ContentType.Password, 72);
            _birthday = AddInput(content, font, "Ngày sinh YYYY-MM-DD (tùy chọn)", TMP_InputField.ContentType.Standard, 10);
            _phone = AddInput(content, font, "Số điện thoại (tùy chọn)", TMP_InputField.ContentType.Standard, 20);
            _address = AddInput(content, font, "Địa chỉ (tùy chọn)", TMP_InputField.ContentType.Standard, 255);
            _notice = AddText(content, font, 14, 42);
            _notice.color = new Color32(140, 38, 69, 255);
            var (submit, submitText) = AddAction(content, font, "Complete Google profile", Gold, Submit);
            _submit = submit;
            submitText.text = "Hoàn tất đăng ký";
            var (back, backText) = AddAction(content, font, "Back to sign in", Pale, Close);
            _back = back;
            backText.text = "Về đăng nhập";
        }

        private async void Submit()
        {
            if (_busy || _grant == null) return;
            var birthday = Optional(_birthday.text);
            string error = AccountValidator.ValidateUsername(_username.text) ??
                AccountValidator.ValidateName(_name.text, 100) ??
                AccountValidator.ValidateNewPassword(_password.text, _confirmation.text);
            if (error == null && birthday != null &&
                (!DateTime.TryParseExact(birthday, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime parsed) || parsed >= DateTime.UtcNow.Date))
                error = "Ngày sinh phải là ngày quá khứ theo định dạng YYYY-MM-DD.";
            if (_grant.ExpiresAt <= DateTimeOffset.UtcNow)
                error = "Phiên thiết lập tài khoản đã hết hạn. Hãy đăng nhập lại bằng Google.";
            if (error != null) { SetNotice(error); return; }
            SetBusy(true);
            SetNotice("Đang tạo tài khoản…");

            AuthSession session;
            try
            {
                var form = new GoogleProfileForm {
                    Username = _username.text.Trim(), FullName = _name.text.Trim(), Password = _password.text,
                    DateOfBirth = birthday, Phone = Optional(_phone.text), Address = Optional(_address.text)
                };
                session = await _api.CompleteGoogleLoginAsync(_grant, form, destroyCancellationToken);
            }
            catch (OperationCanceledException) { return; }
            catch (GameServiceException failure)
            {
                if (this) SetNotice(failure.Message);
                return;
            }
            catch (Exception failure)
            {
                Debug.LogWarning($"Google profile setup failed ({failure.GetType().Name}).");
                if (this) SetNotice("Chưa tạo được tài khoản. Hãy thử lại.");
                return;
            }
            finally { if (this) SetBusy(false); }
            if (!this) return;
            Close();
            await _signedIn(session, destroyCancellationToken);
        }

        private void Close()
        {
            if (_busy) return;
            _grant = null;
            _password.SetTextWithoutNotify("");
            _confirmation.SetTextWithoutNotify("");
            gameObject.SetActive(false);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _submit.interactable = _back.interactable = !busy;
            foreach (var field in Fields()) field.interactable = !busy;
        }

        private void SetNotice(string message) => _notice.text = message;
        private static string Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

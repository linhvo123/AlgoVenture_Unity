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
        private GuestBubbleTrial _guestTrial;
        private TMP_InputField _username, _name, _password, _confirmation, _birthday, _phone, _address;
        private TMP_Text _notice, _submitText;
        private RectTransform _bounds, _card, _content, _noticeBox;
        private Button _submit, _back;
        private Vector2 _fittedSize;
        private bool _busy, _layoutDirty;

        internal static GoogleOnboardingView Create(RectTransform parent, TMP_FontAsset headingFont, TMP_FontAsset bodyFont,
            IAccountGoogleLogin api, Func<AuthSession, CancellationToken, Task> signedIn)
        {
            var overlay = Rect(parent, "Google onboarding");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 160);
            var view = overlay.gameObject.AddComponent<GoogleOnboardingView>();
            view._api = api;
            view._signedIn = signedIn;
            view.Build(overlay, headingFont, bodyFont);
            return view;
        }

        internal void Open(GoogleOnboardingGrant grant, string guestName, GuestBubbleTrial guestTrial)
        {
            _grant = grant;
            _guestTrial = guestTrial;
            foreach (var field in Fields()) field.SetTextWithoutNotify("");
            _name.SetTextWithoutNotify(guestName ?? "");
            SetNotice("");
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            FitCard();
            _username.Select();
        }

        private void OnEnable()
        {
            GameLanguage.Changed += MarkLayoutDirty;
            MarkLayoutDirty();
        }

        private void OnDisable() => GameLanguage.Changed -= MarkLayoutDirty;
        private void LateUpdate() => FitCard();
        private void MarkLayoutDirty() => _layoutDirty = true;

        private TMP_InputField[] Fields() => new[] { _username, _name, _password, _confirmation, _birthday, _phone, _address };

        private void Build(RectTransform overlay, TMP_FontAsset headingFont, TMP_FontAsset bodyFont)
        {
            _bounds = Rect(overlay, "Card bounds");
            Fill(_bounds, 18);
            var panel = Outline(_bounds, "Google profile form", Lilac, Ink, 3, 20, highlight: 4);
            Depth(panel, Ink, 6);
            _card = panel.rectTransform;
            AddHeadingPlate(_card, headingFont).text = "Hoàn thiện tài khoản Google";

            _content = Rect(_card, "Profile fields");
            Fill(_content);
            _content.offsetMin = new Vector2(22, ContentBottom);
            _content.offsetMax = new Vector2(-22, -ContentTop);
            AddColumn(_content, 10);
            var identity = AddRow(_content, "Account details");
            _username = AddInput(identity, headingFont, bodyFont, "Tên đăng nhập", "Nhập tên đăng nhập", TMP_InputField.ContentType.Standard, 30);
            _name = AddInput(identity, headingFont, bodyFont, "Họ và tên", "Your name", TMP_InputField.ContentType.Standard, 100);
            var credentials = AddRow(_content, "Passwords");
            _password = AddInput(credentials, headingFont, bodyFont, "Mật khẩu", "Enter password", TMP_InputField.ContentType.Password, 72);
            _confirmation = AddInput(credentials, headingFont, bodyFont, "Xác nhận mật khẩu", "Repeat password", TMP_InputField.ContentType.Password, 72);
            var passwordHint = AddBodyText(_content, bodyFont, 14);
            passwordHint.color = Plum;
            passwordHint.text = "Sử dụng 10-72 ký tự, bao gồm chữ hoa, chữ thường, số và ký tự đặc biệt (VD: @, #, $, !).";
            var contact = AddRow(_content, "Date of birth and phone");
            _birthday = AddInput(contact, headingFont, bodyFont, "Ngày sinh (tùy chọn)", "YYYY-MM-DD", TMP_InputField.ContentType.Standard, 10);
            _phone = AddInput(contact, headingFont, bodyFont, "Điện thoại (tùy chọn)", "", TMP_InputField.ContentType.Standard, 20);
            _address = AddInput(_content, headingFont, bodyFont, "Địa chỉ (tùy chọn)", "", TMP_InputField.ContentType.Standard, 255);

            (_noticeBox, _notice) = AddNotice(_content, bodyFont);
            (_submit, _submitText) = AddAction(_content, headingFont, "Complete Google profile", Gold, 49, Submit);
            _submitText.text = "Hoàn tất đăng ký";
            var (back, backText) = AddAction(_content, headingFont, "Back to sign in", Pale, 39, Close, raised: false);
            _back = back;
            backText.text = "Về đăng nhập";

            SmoothCardEdges(_card);
        }

        private static RectTransform AddRow(Transform parent, string name)
        {
            var row = Rect(parent, name);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            return row;
        }

        private void FitCard()
        {
            Vector2 available = _bounds.rect.size;
            if (available.x <= 0 || available.y <= 0 || (!_layoutDirty && available == _fittedSize)) return;
            _layoutDirty = false;
            _fittedSize = available;
            float width = Mathf.Clamp(available.x, 390, 520);
            _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            float height = ContentTop + LayoutUtility.GetPreferredHeight(_content) + ContentBottom;
            _card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            _card.localScale = Vector3.one * Mathf.Min(1, available.x / width, available.y / height);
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
            if (_grant.ExpiresAt <= AccountRefreshPolicy.NowFor(_api))
                error = "Phiên thiết lập tài khoản đã hết hạn. Hãy đăng nhập lại bằng Google.";
            if (error != null) { SetNotice(error); return; }
            SetBusy(true);
            SetNotice("");

            AuthSession session;
            try
            {
                var form = new GoogleProfileForm {
                    Username = _username.text.Trim(), FullName = _name.text.Trim(), Password = _password.text,
                    DateOfBirth = birthday, Phone = Optional(_phone.text), Address = Optional(_address.text),
                    GuestTrial = _guestTrial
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
            _submitText.text = busy ? "Đang xử lý…" : "Hoàn tất đăng ký";
            foreach (var field in Fields()) field.interactable = !busy;
        }

        private void SetNotice(string message)
        {
            _notice.text = message;
            _noticeBox.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
            MarkLayoutDirty();
        }
        private static string Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}

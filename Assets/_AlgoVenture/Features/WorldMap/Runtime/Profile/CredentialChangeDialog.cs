using System;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class CredentialChangeDialog : MonoBehaviour
    {
        private enum Step { Request, Code, NewEmail, NewCode, Password }

        private IAccountCredentialChange _account;
        private Func<string, Task> _afterChange;
        private bool _changeEmail, _busy;
        private Step _step;
        private string _currentEmail, _newEmail;
        private CredentialChallenge _challenge;
        private PasswordResetGrant _grant;
        private double _resendAt;
        private ReferenceStage _stage;
        private TMP_InputField _first, _second;
        private TMP_Text _firstLabel, _secondLabel, _instructions, _feedback, _submitLabel, _resendLabel;
        private Button _cancel, _submit, _resend;

        internal static CredentialChangeDialog Create(RectTransform bounds, TMP_FontAsset heading, TMP_FontAsset body,
            IAccountCredentialChange account, bool changeEmail, Func<string, Task> afterChange)
        {
            var root = Rect(bounds, changeEmail ? "Change email dialog" : "Change password dialog");
            Fill(root);
            root.gameObject.SetActive(false);
            var dialog = root.gameObject.AddComponent<CredentialChangeDialog>();
            dialog._account = account;
            dialog._changeEmail = changeEmail;
            dialog._afterChange = afterChange;
            dialog.Build(root, heading, body);
            return dialog;
        }

        private void Build(RectTransform root, TMP_FontAsset heading, TMP_FontAsset body)
        {
            var panel = Outline(root, "Credential panel", Lilac, Ink, 3, radius: 20).rectTransform;
            _stage = panel.gameObject.AddComponent<ReferenceStage>();
            _stage.maximumScale = 1.2f;
            Box(Text(panel, heading, _changeEmail ? "Đổi email" : "Đổi mật khẩu", 25).rectTransform, 24, 16, 368, 38);
            _instructions = Text(panel, body, "", 15, TextAlignmentOptions.TopLeft);
            _instructions.textWrappingMode = TextWrappingModes.Normal;
            Box(_instructions.rectTransform, 24, 63, 368, 60);

            _first = AddField(panel, body, 127, out _firstLabel);
            _second = AddField(panel, body, 200, out _secondLabel);

            _resend = Action(panel, "Resend code", Pale, Resend);
            _resendLabel = Text(_resend.transform, body, "", 15);
            Fill(_resendLabel.rectTransform, 4);
            _feedback = Text(panel, body, "", 15, TextAlignmentOptions.TopLeft);
            _feedback.richText = false;
            _feedback.textWrappingMode = TextWrappingModes.Normal;
            _cancel = Action(panel, "Cancel credential change", Pale, Hide);
            Fill(Text(_cancel.transform, heading, "Hủy", 16).rectTransform, 4);
            _submit = Action(panel, "Continue credential change", Gold, Submit);
            _submitLabel = Text(_submit.transform, heading, "", 16);
            Fill(_submitLabel.rectTransform, 4);
        }

        private TMP_InputField AddField(Transform panel, TMP_FontAsset body, float top, out TMP_Text label)
        {
            label = Text(panel, body, "", 15, TextAlignmentOptions.MidlineLeft);
            Box(label.rectTransform, 24, top, 368, 20);
            var field = Outline(panel, "Credential input", Color.white, Plum, 2, radius: 9);
            field.raycastTarget = true;
            Box(field.rectTransform, 24, top + 23, 368, 42);
            var viewport = Rect(field.transform, "Text viewport");
            Fill(viewport, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            var input = field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = field;
            input.textViewport = viewport;
            input.textComponent = Text(viewport, body, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            input.textComponent.richText = false;
            input.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(input.textComponent.rectTransform);
            return input;
        }

        internal void Show()
        {
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            RefreshScale();
            ShowStep(Step.Request);
            SelectFirst();
        }

        private void ShowStep(Step step)
        {
            _step = step;
            SetField(_second, _secondLabel, null, TMP_InputField.ContentType.Standard, 0);
            switch (step)
            {
                case Step.Request:
                    _instructions.text = _changeEmail
                        ? "Nhập email hiện tại của tài khoản để nhận mã xác thực."
                        : "Mã xác thực sẽ được gửi đến email hiện tại của tài khoản.";
                    SetField(_first, _firstLabel, _changeEmail ? "Email hiện tại" : null, TMP_InputField.ContentType.EmailAddress, 254);
                    _submitLabel.text = "Gửi mã xác thực";
                    break;
                case Step.Code:
                    _instructions.text = "Nhập mã 6 chữ số được gửi đến email hiện tại.";
                    SetField(_first, _firstLabel, _changeEmail ? "Mã gửi đến email hiện tại" : "Mã xác thực (6 chữ số)",
                        TMP_InputField.ContentType.IntegerNumber, 6);
                    _submitLabel.text = "Xác thực mã";
                    break;
                case Step.NewEmail:
                    _instructions.text = "Email hiện tại đã được xác thực. Nhập email mới để nhận mã xác thực.";
                    SetField(_first, _firstLabel, "Email mới", TMP_InputField.ContentType.EmailAddress, 254);
                    _submitLabel.text = "Gửi mã xác thực";
                    break;
                case Step.NewCode:
                    _instructions.text = "Nhập mã 6 chữ số được gửi đến email mới.";
                    SetField(_first, _firstLabel, "Mã gửi đến email mới", TMP_InputField.ContentType.IntegerNumber, 6);
                    _submitLabel.text = "Đổi email";
                    break;
                case Step.Password:
                    _instructions.text = "Ít nhất 6 ký tự, gồm một chữ hoa và một ký tự đặc biệt. Tối đa 72 byte UTF-8.";
                    SetField(_first, _firstLabel, "Mật khẩu mới", TMP_InputField.ContentType.Password, 72);
                    SetField(_second, _secondLabel, "Xác nhận mật khẩu mới", TMP_InputField.ContentType.Password, 72);
                    _submitLabel.text = "Đổi mật khẩu";
                    break;
            }
            _resend.gameObject.SetActive(step == Step.Code || step == Step.NewCode || step == Step.Password);
            float bottom = _second.gameObject.activeSelf ? 274 : _first.gameObject.activeSelf ? 201 : 127;
            if (_resend.gameObject.activeSelf)
            {
                Box((RectTransform)_resend.transform, 24, bottom, 368, 35);
                bottom += 43;
            }
            Box(_feedback.rectTransform, 24, bottom, 368, 62);
            bottom += 67;
            Box((RectTransform)_cancel.transform, 24, bottom, 168, 43);
            Box((RectTransform)_submit.transform, 204, bottom, 188, 43);
            _stage.landscapeSize = _stage.portraitSize = new Vector2(416, bottom + 65);
            _stage.Refresh(force: true);
            SetFeedback("");
            UpdateResend();
        }

        private static void SetField(TMP_InputField field, TMP_Text label, string caption, TMP_InputField.ContentType type, int limit)
        {
            field.DeactivateInputField();
            field.contentType = type;
            field.characterLimit = limit;
            field.SetTextWithoutNotify("");
            label.text = caption ?? "";
            field.gameObject.SetActive(caption != null);
            label.gameObject.SetActive(caption != null);
        }

        private async void Submit()
        {
            if (_busy) return;
            string first = _first.text, second = _second.text;
            if (_step == Step.Request)
            {
                if (_changeEmail)
                {
                    _currentEmail = first.Trim();
                    if (ShowError(AccountValidator.ValidateEmail(_currentEmail))) return;
                }
                await Run(SendCurrentCode);
            }
            else if (_step == Step.Code)
            {
                if (ShowError(AccountValidator.ValidateOtp(first))) return;
                await Run(async () =>
                {
                    if (_changeEmail)
                    {
                        await _account.VerifyCurrentEmailCodeAsync(_challenge.ChallengeId, first, destroyCancellationToken);
                        if (this && isActiveAndEnabled) ShowStep(Step.NewEmail);
                    }
                    else
                    {
                        var grant = await _account.VerifyPasswordChangeAsync(_challenge.ChallengeId, first, destroyCancellationToken);
                        if (!this || !isActiveAndEnabled) return;
                        _grant = grant;
                        ShowStep(Step.Password);
                    }
                });
            }
            else if (_step == Step.NewEmail)
            {
                _newEmail = first.Trim();
                if (ShowError(AccountValidator.ValidateEmail(_newEmail))) return;
                await Run(SendNewCode);
            }
            else if (_step == Step.NewCode)
            {
                if (ShowError(AccountValidator.ValidateOtp(first))) return;
                await Run(async () =>
                {
                    await _account.ChangeEmailAsync(_challenge.ChallengeId, first, destroyCancellationToken);
                    if (this && isActiveAndEnabled)
                        await Complete("Đã đổi email. Vui lòng đăng nhập lại bằng email mới.");
                });
            }
            else
            {
                if (ShowError(AccountValidator.ValidateResetPassword(first, second))) return;
                if (_grant.ExpiresAt <= AccountRefreshPolicy.NowFor(_account))
                {
                    SetFeedback("Phiên đổi mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
                    return;
                }
                await Run(async () =>
                {
                    await _account.ChangePasswordAsync(_grant.Token, first, second, destroyCancellationToken);
                    if (this && isActiveAndEnabled)
                        await Complete("Đã đổi mật khẩu. Vui lòng đăng nhập lại bằng mật khẩu mới.");
                });
            }
        }

        private async Task SendCurrentCode()
        {
            var challenge = _changeEmail
                ? await _account.RequestCurrentEmailCodeAsync(_currentEmail, destroyCancellationToken)
                : await _account.RequestPasswordChangeAsync(destroyCancellationToken);
            if (this && isActiveAndEnabled) ShowCodeStep(challenge, Step.Code);
        }

        private async Task SendNewCode()
        {
            var challenge = await _account.RequestNewEmailCodeAsync(_challenge.ChallengeId, _newEmail, destroyCancellationToken);
            if (this && isActiveAndEnabled) ShowCodeStep(challenge, Step.NewCode);
        }

        private void ShowCodeStep(CredentialChallenge challenge, Step step)
        {
            _challenge = challenge;
            _grant = null;
            _resendAt = Time.realtimeSinceStartupAsDouble + challenge.ResendAfterSeconds;
            ShowStep(step);
        }

        private async void Resend()
        {
            if (!_busy && Time.realtimeSinceStartupAsDouble >= _resendAt)
                await Run(_step == Step.NewCode ? SendNewCode : SendCurrentCode);
        }

        private void Update()
        {
            RefreshScale();
            UpdateResend();
        }

        private void RefreshScale()
        {
            float maximumScale = UnityEngine.Device.Application.isMobilePlatform ? 0 : 1.2f;
            if (_stage.maximumScale == maximumScale) return;
            _stage.maximumScale = maximumScale;
            _stage.Refresh(force: true);
        }

        private void UpdateResend()
        {
            if (!_resend.gameObject.activeSelf) return;
            var now = Time.realtimeSinceStartupAsDouble;
            int remaining = _resendAt > now ? (int)Math.Ceiling(_resendAt - now) : 0;
            string label = remaining > 0
                ? string.Format(GameLanguage.Text("Gửi lại mã sau {0} giây"), remaining)
                : "Gửi lại mã";
            if (_resendLabel.text != label) _resendLabel.text = label;
            _resend.interactable = !_busy && remaining <= 0;
        }

        private async Task Run(Func<Task> action)
        {
            SetBusy(true);
            SetFeedback("Đang xử lý…", error: false);
            try
            {
                await action();
                if (this && isActiveAndEnabled) SetFeedback("");
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException failure)
            {
                if (this && isActiveAndEnabled) SetFeedback(failure.Message);
            }
            catch (Exception failure)
            {
                Debug.LogWarning("Credential change failed (" + failure.GetType().Name + ").");
                if (this && isActiveAndEnabled) SetFeedback("Chưa lưu được thay đổi. Hãy thử lại.");
            }
            finally
            {
                if (this)
                {
                    SetBusy(false);
                    if (isActiveAndEnabled && string.IsNullOrEmpty(_feedback.text)) SelectFirst();
                }
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _first.interactable = _second.interactable = _cancel.interactable = _submit.interactable = !busy;
            UpdateResend();
        }

        private bool ShowError(string error)
        {
            if (error == null) return false;
            SetFeedback(error);
            return true;
        }

        private void SetFeedback(string message, bool error = true)
        {
            _feedback.text = message;
            _feedback.color = error ? new Color32(143, 39, 61, 255) : Ink;
        }

        private void SelectFirst()
        {
            if (_first.gameObject.activeSelf) _first.Select();
            else _submit.Select();
        }

        private void Hide()
        {
            if (!_busy) gameObject.SetActive(false);
        }

        private Task Complete(string notice)
        {
            gameObject.SetActive(false);
            return _afterChange(notice);
        }

        private void OnDisable()
        {
            _first.SetTextWithoutNotify("");
            _second.SetTextWithoutNotify("");
            _currentEmail = null;
            _newEmail = null;
            _challenge = null;
            _grant = null;
            _resendAt = default;
        }
    }
}

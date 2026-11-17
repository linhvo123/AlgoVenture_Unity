using System;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.WorldMap.MapBranchView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ChangePasswordDialog : MonoBehaviour
    {
        private IAccountPasswordChange _account;
        private Func<Task> _afterChange;
        private TMP_InputField _current, _password, _confirmation;
        private TMP_Text _feedback;
        private Button _cancel, _submit;
        private bool _saving;

        internal static ChangePasswordDialog Create(Transform parent, TMP_FontAsset heading, TMP_FontAsset body,
            IAccountPasswordChange account, Func<Task> afterChange)
        {
            var overlay = Rect(parent, "Change password dialog");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 180);
            var dialog = overlay.gameObject.AddComponent<ChangePasswordDialog>();
            dialog._account = account;
            dialog._afterChange = afterChange;
            dialog.Build(overlay, heading, body);
            return dialog;
        }

        private void Build(RectTransform overlay, TMP_FontAsset heading, TMP_FontAsset body)
        {
            var bounds = Rect(overlay, "Dialog bounds");
            Fill(bounds, 12);
            var panel = Outline(bounds, "Password panel", Lilac, Ink, 3, radius: 20).rectTransform;
            var stage = panel.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = new Vector2(416, 452);
            stage.maximumScale = 1.2f;
            Box(Text(panel, heading, "Đổi mật khẩu", 25).rectTransform, 24, 16, 368, 37);
            _current = AddField(panel, body, "Mật khẩu hiện tại", 61, 100);
            _password = AddField(panel, body, "Mật khẩu mới", 133, 72);
            _confirmation = AddField(panel, body, "Xác nhận mật khẩu mới", 205, 72);
            var hint = Text(panel, body, "Ít nhất 6 ký tự, gồm một chữ hoa và một ký tự đặc biệt. Tối đa 72 byte UTF-8.", 15,
                TextAlignmentOptions.MidlineLeft);
            hint.textWrappingMode = TextWrappingModes.Normal;
            Box(hint.rectTransform, 24, 275, 368, 63);
            _feedback = Text(panel, body, "", 15, TextAlignmentOptions.MidlineLeft, localize: false);
            _feedback.richText = false;
            _feedback.textWrappingMode = TextWrappingModes.Normal;
            Box(_feedback.rectTransform, 24, 340, 368, 45);

            _cancel = Action(panel, "Cancel password change", Pale, Hide);
            _submit = Action(panel, "Submit password change", Gold, Submit);
            Box((RectTransform)_cancel.transform, 24, 388, 170, 43);
            Box((RectTransform)_submit.transform, 214, 388, 178, 43);
            Fill(Text(_cancel.transform, heading, "Hủy", 16).rectTransform, 4);
            Fill(Text(_submit.transform, heading, "Đổi mật khẩu", 16).rectTransform, 4);
            _current.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = _password };
            _password.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _current, selectOnDown = _confirmation };
            _confirmation.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _password, selectOnDown = _submit };
            _cancel.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _confirmation, selectOnRight = _submit };
            _submit.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = _confirmation, selectOnLeft = _cancel };
        }

        private TMP_InputField AddField(Transform panel, TMP_FontAsset font, string label, float top, int limit)
        {
            Box(Text(panel, font, label, 16, TextAlignmentOptions.MidlineLeft).rectTransform, 24, top, 368, 20);
            var field = Outline(panel, label, Color.white, Plum, 2, radius: 9);
            field.raycastTarget = true;
            Box(field.rectTransform, 24, top + 23, 368, 42);
            var viewport = Rect(field.transform, "Text viewport");
            Fill(viewport, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            var input = field.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = field;
            input.textViewport = viewport;
            input.textComponent = Text(viewport, font, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            input.textComponent.richText = false;
            input.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
            Fill(input.textComponent.rectTransform);
            input.characterLimit = limit;
            input.contentType = TMP_InputField.ContentType.Password;
            input.onValueChanged.AddListener(_ => SetFeedback(""));
            return input;
        }

        internal void Show()
        {
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            _current.Select();
        }

        private void Hide()
        {
            if (_saving) return;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            _current.SetTextWithoutNotify("");
            _password.SetTextWithoutNotify("");
            _confirmation.SetTextWithoutNotify("");
            SetFeedback("");
        }

        private async void Submit()
        {
            if (_saving) return;
            string current = _current.text;
            string password = _password.text;
            string error = string.IsNullOrWhiteSpace(current) ? "Hãy nhập mật khẩu hiện tại."
                : AccountValidator.ValidateResetPassword(password, _confirmation.text);
            if (error == null && current == password) error = "Mật khẩu mới phải khác mật khẩu hiện tại.";
            if (error != null)
            {
                SetFeedback(error);
                return;
            }

            SetSaving(true);
            SetFeedback("Đang đổi mật khẩu…", error: false);
            try
            {
                await _account.ChangePasswordAsync(current, password, destroyCancellationToken);
            }
            catch (OperationCanceledException) when (!this) { return; }
            catch (GameServiceException failure)
            {
                if (this) SetFeedback(failure.Message);
                return;
            }
            catch (Exception failure)
            {
                Debug.LogWarning("Password change failed (" + failure.GetType().Name + ").");
                if (this) SetFeedback("Chưa đổi được mật khẩu. Hãy thử lại.");
                return;
            }
            finally
            {
                if (this) SetSaving(false);
            }
            if (!this) return;
            Hide();
            await _afterChange();
        }

        private void SetSaving(bool saving)
        {
            _saving = saving;
            _current.interactable = _password.interactable = _confirmation.interactable =
                _cancel.interactable = _submit.interactable = !saving;
        }

        private void SetFeedback(string message, bool error = true)
        {
            _feedback.text = GameLanguage.Text(message);
            _feedback.color = error ? new Color32(143, 39, 61, 255) : Ink;
        }
    }
}

using System;
using System.IO;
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
    internal sealed class EditProfileDialog : MonoBehaviour
    {
        private static readonly Color32 Destructive = new Color32(194, 49, 72, 255);
        private ApplicationServices _services;
        private Func<string, string, Task> _saveProfile;
        private Func<string, Task> _afterCredentialChange;
        private Action _afterSave;
        private CanvasGroup _profileControls;
        private RectTransform _bounds, _panel;
        private Canvas _mobileModalRoot;
        private ReferenceStage _stage, _discardStage;
        private TMP_FontAsset _heading, _body;
        private TMP_InputField _name;
        private TMP_Text _feedback;
        private ProfileAvatarView _avatar;
        private Button _photo, _email, _password, _cancel, _save;
        private GameObject _discardConfirmation;
        private Button _keepEditing;
        private CredentialChangeDialog _emailDialog, _passwordDialog;
        private GameObject _credentialDialog;
        private string _initialName, _initialAvatar, _newAvatar;
        private bool _busy;

        internal static EditProfileDialog Create(Transform parent, CanvasGroup profileControls, TMP_FontAsset heading,
            TMP_FontAsset body, ApplicationServices services, Func<string, string, Task> saveProfile,
            Func<string, Task> afterCredentialChange, Action afterSave)
        {
            var overlay = Rect(parent, "Edit profile dialog");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            var view = overlay.gameObject.AddComponent<EditProfileDialog>();
            view._profileControls = profileControls;
            view._services = services;
            view._saveProfile = saveProfile;
            view._afterCredentialChange = afterCredentialChange;
            view._afterSave = afterSave;
            view._heading = heading;
            view._body = body;
            view.Build(overlay);
            return view;
        }

        internal void Show()
        {
            if (_busy) return;
            var profile = _services.Profile;
            _initialName = profile.Name.Trim();
            _initialAvatar = profile.AvatarImage;
            _name.SetTextWithoutNotify(_initialName);
            _newAvatar = null;
            _avatar.Show(profile);
            _feedback.text = "";
            bool canChange = _services.Account?.IsSignedIn == true && _services.Authentication is IAccountCredentialChange;
            _email.gameObject.SetActive(canChange);
            _password.gameObject.SetActive(canChange);
            _panel.gameObject.SetActive(true);
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Layout();
            _name.Select();
        }

        private void OnEnable()
        {
            _profileControls.interactable = _profileControls.blocksRaycasts = false;
            GameLanguage.Changed += Layout;
        }

        private void OnDisable()
        {
            GameLanguage.Changed -= Layout;
            if (_profileControls) _profileControls.interactable = _profileControls.blocksRaycasts = true;
            _discardConfirmation.SetActive(false);
            if (_credentialDialog) _credentialDialog.SetActive(false);
            _credentialDialog = null;
            _newAvatar = null;
        }

        private void LateUpdate()
        {
            RefreshBounds();
            if (!_credentialDialog || _credentialDialog.activeSelf) return;
            _credentialDialog = null;
            _panel.gameObject.SetActive(true);
            Layout();
            _name.Select();
        }

        private void Build(RectTransform overlay)
        {
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 180);
            _bounds = Rect(overlay, "Dialog bounds");
            Fill(_bounds, 12);
            var frame = Outline(_bounds, "Edit profile panel", Lilac, Ink, 3, radius: 20, highlight: 3);
            Depth(frame, Ink, 5);
            _panel = frame.rectTransform;
            _stage = _panel.gameObject.AddComponent<ReferenceStage>();
            _stage.maximumScale = 1.2f;
            Box(Text(_panel, _heading, "Chỉnh sửa hồ sơ", 25).rectTransform, 24, 16, 368, 42);

            var avatarFrame = Outline(_panel, "Avatar frame", Pale, Plum, 2, circle: true).rectTransform;
            Box(avatarFrame, 24, 68, 72, 72);
            _avatar = ProfileAvatarView.Create(avatarFrame, _heading, 28);
            Fill((RectTransform)_avatar.transform, 3);
            _photo = AddButton(_panel, "Choose avatar", "Đổi ảnh đại diện", Pale, PickAvatar);
            Box((RectTransform)_photo.transform, 110, 82, 282, 44);

            Box(Text(_panel, _heading, "Tên hiển thị", 15, TextAlignmentOptions.MidlineLeft).rectTransform, 24, 155, 368, 22);
            var field = Outline(_panel, "Display name field", Color.white, Plum, 2, radius: 9);
            field.raycastTarget = true;
            Box(field.rectTransform, 24, 180, 368, 44);
            var viewport = Rect(field.transform, "Text viewport");
            Fill(viewport, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            _name = field.gameObject.AddComponent<TMP_InputField>();
            _name.targetGraphic = field;
            _name.textViewport = viewport;
            _name.textComponent = Text(viewport, _body, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            _name.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
            _name.richText = false;
            _name.characterLimit = 24;
            Fill(_name.textComponent.rectTransform);
            _name.onSubmit.AddListener(_ => Save());

            _email = AddButton(_panel, "Change email", "Đổi email", Pale, () => OpenCredential(changeEmail: true));
            _password = AddButton(_panel, "Change password", "Đổi mật khẩu", Pale, () => OpenCredential(changeEmail: false));
            _feedback = Text(_panel, _body, "", 14, TextAlignmentOptions.MidlineLeft);
            _feedback.textWrappingMode = TextWrappingModes.Normal;
            _feedback.richText = false;
            _cancel = AddButton(_panel, "Cancel profile editing", "Hủy", Destructive, Cancel);
            _save = AddButton(_panel, "Save profile", "Lưu thay đổi", Gold, Save);
            BuildDiscardConfirmation(_bounds);
        }

        private void BuildDiscardConfirmation(RectTransform bounds)
        {
            var frame = Outline(bounds, "Discard confirmation", Lilac, Ink, 3, radius: 20, highlight: 3);
            Depth(frame, Ink, 5);
            var card = frame.rectTransform;
            _discardConfirmation = card.gameObject;
            _discardStage = _discardConfirmation.AddComponent<ReferenceStage>();
            _discardStage.maximumScale = 1.2f;
            _discardStage.landscapeSize = _discardStage.portraitSize = new Vector2(416, 192);
            Box(Text(card, _heading, "Bỏ thay đổi?", 25).rectTransform, 24, 17, 368, 40);
            var message = Text(card, _body, "Những thay đổi chưa lưu sẽ bị mất.", 17);
            message.textWrappingMode = TextWrappingModes.Normal;
            Box(message.rectTransform, 24, 62, 368, 52);
            _keepEditing = AddButton(card, "Keep editing", "Tiếp tục chỉnh sửa", Pale, KeepEditing);
            var discard = AddButton(card, "Discard changes", "Bỏ thay đổi", Destructive, () => gameObject.SetActive(false));
            Box((RectTransform)_keepEditing.transform, 24, 125, 178, 43);
            Box((RectTransform)discard.transform, 214, 125, 178, 43);
            _keepEditing.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = discard };
            discard.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = _keepEditing };
            _discardConfirmation.SetActive(false);
        }

        private Button AddButton(RectTransform parent, string name, string label, Color color, Action click)
        {
            var button = Action(parent, name, color, click);
            var caption = Text(button.transform, _heading, label, 15);
            if (color == (Color)Destructive) caption.color = Color.white;
            Fill(caption.rectTransform, 4);
            return button;
        }

        private bool HasChanges(string name) => name != _initialName || _newAvatar != null;

        private void Cancel()
        {
            if (_busy || !_panel.gameObject.activeSelf) return;
            if (!HasChanges(_name.text.Trim()))
            {
                gameObject.SetActive(false);
                return;
            }
            _panel.gameObject.SetActive(false);
            _discardConfirmation.SetActive(true);
            _keepEditing.Select();
        }

        private void KeepEditing()
        {
            _discardConfirmation.SetActive(false);
            _panel.gameObject.SetActive(true);
            Layout();
            _cancel.Select();
        }

        private void Layout()
        {
            RefreshBounds();
            Box((RectTransform)_email.transform, 24, 242, 178, 43);
            Box((RectTransform)_password.transform, 214, 242, 178, 43);
            float buttonTop = _email.gameObject.activeSelf ? 303 : 242;
            if (_feedback.text.Length > 0)
            {
                float height = _feedback.GetPreferredValues(GameLanguage.Text(_feedback.text), 368, float.PositiveInfinity).y + 6;
                Box(_feedback.rectTransform, 24, buttonTop, 368, height);
                buttonTop += height + 8;
            }
            Box((RectTransform)_cancel.transform, 24, buttonTop, 178, 43);
            Box((RectTransform)_save.transform, 214, buttonTop, 178, 43);
            _stage.landscapeSize = _stage.portraitSize = new Vector2(416, buttonTop + 66);
            _stage.Refresh(force: true);
        }

        private void RefreshBounds()
        {
            var overlay = (RectTransform)transform;
            if (!UnityEngine.Device.Application.isMobilePlatform)
            {
                if (!_mobileModalRoot || _stage.maximumScale > 0) return;
                _stage.maximumScale = _discardStage.maximumScale = 1.2f;
                overlay.GetComponent<Canvas>().overrideSorting = false;
                Fill(overlay);
                Fill(_bounds, 12);
                return;
            }

            if (!_mobileModalRoot) _mobileModalRoot = AddMobileModalCanvas(overlay);
            if (!_mobileModalRoot || _mobileModalRoot.pixelRect.width <= 0) return;
            Vector2 available = FitMobileModal(overlay, _mobileModalRoot);
            float dpi = UnityEngine.Device.Screen.dpi;
            float unit = (dpi > 0 ? dpi / 160f : 1) * overlay.rect.width / _mobileModalRoot.pixelRect.width;
            if (unit <= 0) return;

            _stage.maximumScale = _discardStage.maximumScale = 0;
            Vector2 size = available - Vector2.one * (24 * unit);
            size.x = Mathf.Min(size.x, 480 * unit);
            Vector2 inset = (overlay.rect.size - Vector2.Max(Vector2.one, size)) * .5f;
            if (_bounds.offsetMin != inset) _bounds.offsetMin = inset;
            if (_bounds.offsetMax != -inset) _bounds.offsetMax = -inset;
        }

        private void OpenCredential(bool changeEmail)
        {
            if (_busy || _services.Account?.IsSignedIn != true || _services.Authentication is not IAccountCredentialChange account)
                return;
            ref var dialog = ref (changeEmail ? ref _emailDialog : ref _passwordDialog);
            if (!dialog)
                dialog = CredentialChangeDialog.Create(_bounds, _heading, _body, account, changeEmail, notice =>
                {
                    gameObject.SetActive(false);
                    return _afterCredentialChange(notice);
                });
            _credentialDialog = dialog.gameObject;
            _panel.gameObject.SetActive(false);
            dialog.Show();
        }

        private async void PickAvatar() => await RunAsync("Đang chọn ảnh…", async () =>
        {
            string image = await ProfileImagePicker.PickAsync();
            if (!this || !isActiveAndEnabled) return;
            if (!string.IsNullOrEmpty(image))
            {
                _newAvatar = image == _initialAvatar ? null : image;
                _avatar.Show(new PlayerProfile(_name.text, _services.Profile.Avatar, image, null));
            }
            Feedback("");
        });

        private async void Save()
        {
            if (_busy || !_panel.gameObject.activeSelf) return;
            string name = _name.text.Trim();
            string error = AccountValidator.ValidateName(name);
            if (error != null) { Feedback(error, error: true); return; }
            if (!HasChanges(name)) { gameObject.SetActive(false); return; }
            await RunAsync("Đang lưu hồ sơ…", async () =>
            {
                var current = _services.Profile;
                await _saveProfile(name == _initialName ? current.Name : name, _newAvatar ?? current.AvatarImage);
                if (!this || !isActiveAndEnabled) return;
                gameObject.SetActive(false);
                _afterSave();
            });
        }

        private async Task RunAsync(string working, Func<Task> work)
        {
            if (_busy) return;
            SetBusy(true);
            Feedback(working);
            try { await work(); }
            catch (OperationCanceledException) { if (this && isActiveAndEnabled) Feedback(""); }
            catch (Exception error) when (error is GameServiceException or IOException or InvalidDataException or PlatformNotSupportedException)
            {
                if (this && isActiveAndEnabled) Feedback(error.Message, error: true);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Profile editing failed (" + error.GetType().Name + ").");
                if (this && isActiveAndEnabled) Feedback("Chưa lưu được hồ sơ. Hãy thử lại.", error: true);
            }
            finally { if (this) SetBusy(false); }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _name.interactable = _photo.interactable = _email.interactable = _password.interactable =
                _cancel.interactable = _save.interactable = !busy;
        }

        private void Feedback(string message, bool error = false)
        {
            _feedback.text = message;
            _feedback.color = error ? new Color32(143, 39, 61, 255) : Ink;
            Layout();
        }
    }
}

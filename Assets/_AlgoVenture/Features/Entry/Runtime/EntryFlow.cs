using System;
using System.Collections.Generic;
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
    public sealed class EntryFlow : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private ScreenRouter router;
        [SerializeField] private Button play;
        [SerializeField] private Button loginButton;
        [SerializeField] private Button registerButton;
        [SerializeField] private Button guestBack;
        [SerializeField] private Button guestContinue;
        [SerializeField] private TMP_InputField guestName;
        [SerializeField] private TMP_Text guestMessage;
        [SerializeField] private AuthFormView login;
        [SerializeField] private AuthFormView register;
        private ApplicationServices _services;
        private EntryScreenMotion _motion;
        private bool _busy;
        private AccountVerificationView _verification;
        private IAccountGoogleLogin _google;
        private GoogleOnboardingView _googleOnboarding;
        private Button _googleButtonToCheck;
        private CancellationTokenSource _googleAttempt;
        private bool _checkingGoogle;
        private TMP_Text _loginButtonText;
        private string _loginLabel, _playLabel;
        private RectTransform _settingsButton;
        private GameObject _logoutConfirmation;
        private Button _cancelLogout, _confirmLogout;
        private TMP_Text _logoutMessage;
        private TMP_Text _registrationNotice;
        private bool InputLocked => _busy || (_motion && _motion.Running);

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            _motion = gameObject.AddComponent<EntryScreenMotion>();
            play.onClick.AddListener(Play);
            _playLabel = play.GetComponentInChildren<TMP_Text>()?.text;
            _loginButtonText = loginButton.GetComponentInChildren<TMP_Text>(true);
            _loginLabel = _loginButtonText ? _loginButtonText.text : "";
            loginButton.onClick.AddListener(LoginOrLogout);
            registerButton.onClick.AddListener(ShowRegister);
            guestBack.onClick.AddListener(() => Show("home"));
            guestContinue.onClick.AddListener(ContinueGuest);
            login.Submitted += SubmitLogin;
            login.AllowUsernameLogin();
            register.Submitted += SubmitRegister;
            login.BackRequested += BackFromLogin;
            register.BackRequested += ShowHome;
            login.SwitchRequested += ShowRegister;
            register.SwitchRequested += ShowLogin;
            foreach (PasswordVisibility eye in GetComponentsInChildren<PasswordVisibility>(true))
                eye.GetComponent<Button>().onClick.AddListener(_services.Audio.PlayTap);
            guestName.text = services.GuestProgress.GuestName;
            var heading = play.GetComponentInChildren<TMP_Text>(true);
            var actions = new List<(string Label, Action Run, string Icon)>();
            if (services.Authentication is IAccountVerification verification)
            {
                _verification = AccountVerificationView.Create((RectTransform)login.transform,
                    heading ? heading.font : guestMessage.font, guestMessage.font, services, verification, FinishVerification);
                _verification.RegistrationCompleted = FinishRegistration;
                _verification.AnimateExit = Application.isPlaying;
                actions.Add(("Quên mật khẩu?", () => _verification.OpenReset(login.Email.Contains("@") ? login.Email : ""), null));
            }
            _google = services.Authentication as IAccountGoogleLogin;
            if (_google != null)
            {
                _googleOnboarding = GoogleOnboardingView.Create((RectTransform)transform,
                    heading ? heading.font : guestMessage.font, guestMessage.font,
                    _google, FinishGoogleOnboarding);
                actions.Add(("Đăng nhập bằng Google", LoginWithGoogle, "google-sign-in"));
            }
            if (actions.Count > 0)
            {
                var buttons = login.AddActions(actions.ToArray());
#if UNITY_WEBGL && !UNITY_EDITOR
                if (_google != null) buttons[^1].gameObject.AddComponent<WebGoogleButton>();
#endif
                // Windows và WebGL kiểm tra cấu hình OAuth lúc bấm nút, nên yêu cầu bị lỗi có thể thử lại.
                if (_google != null && Application.platform is not (RuntimePlatform.WindowsPlayer or RuntimePlatform.WebGLPlayer))
                {
                    _googleButtonToCheck = buttons[^1];
                    _googleButtonToCheck.gameObject.SetActive(false);
                }
            }
            var settings = GameSettingsDialog.Create((RectTransform)transform, services, heading ? heading.font : guestMessage.font, guestMessage.font);
            BuildHomeSettings(settings);
            BuildRegistrationNotice(heading ? heading.font : guestMessage.font);
            BuildLogoutConfirmation(heading ? heading.font : guestMessage.font, guestMessage.font);
            RefreshAccountActions();
            if (services.Account != null) services.Account.SyncChanged += RefreshAccountActions;
            services.LoginRequested += ShowRequestedLogin;
            if (_google is IAccountGoogleRedirect { HasGoogleCallback: true })
            {
                ShowLogin();
                LoginWithGoogle();
            }
            else if (services.OpenLoginOnEntry) ShowRequestedLogin();
            else ShowHome();
        }

        private void ShowRequestedLogin()
        {
            _busy = false;
            _motion.Finish();
            RefreshAccountActions();
            ShowLogin();
            string notice = _services.TakeLoginNotice();
            if (!string.IsNullOrEmpty(notice)) login.ShowMessage(notice);
        }

        private void OnDestroy()
        {
            if (_services != null) _services.LoginRequested -= ShowRequestedLogin;
            if (_services?.Account != null) _services.Account.SyncChanged -= RefreshAccountActions;
            if (login) { login.Submitted -= SubmitLogin; login.BackRequested -= BackFromLogin; login.SwitchRequested -= ShowRegister; }
            if (register) { register.Submitted -= SubmitRegister; register.BackRequested -= ShowHome; register.SwitchRequested -= ShowLogin; }
        }

        private void ShowHome() => Show("home");
        private void ShowLogin()
        {
            if (InputLocked) return;
            Show("login");
            RefreshGoogleAvailability();
        }

        private void BackFromLogin()
        {
            if (_googleAttempt != null) _googleAttempt.Cancel();
            else ShowHome();
        }

        private async void RefreshGoogleAvailability()
        {
            if (!_googleButtonToCheck || _checkingGoogle) return;
            _checkingGoogle = true;
            try
            {
                bool available = await _google.IsGoogleLoginAvailableAsync(destroyCancellationToken);
                if (_googleButtonToCheck) _googleButtonToCheck.gameObject.SetActive(available);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException) { if (_googleButtonToCheck) _googleButtonToCheck.gameObject.SetActive(false); }
            finally { _checkingGoogle = false; }
        }
        private void ShowRegister()
        {
            if (InputLocked || _services.Account?.IsSignedIn == true) return;
            if (!_verification)
            {
                register.PrefillName(_services.GuestProgress.GuestName);
                Show("register");
                return;
            }
            bool fromHome = router.CurrentId == "home";
            Show("login", () => _verification.OpenRegistration(fromHome ? ShowHome : null));
        }

        private void FinishVerification(string notice)
        {
            ShowLogin();
            if (!string.IsNullOrEmpty(notice)) login.ShowSuccess(notice);
        }

        private void FinishRegistration(string notice)
        {
            ShowHome();
            _registrationNotice.text = notice;
            _registrationNotice.transform.parent.gameObject.SetActive(true);
        }

        private void BuildRegistrationNotice(TMP_FontAsset font)
        {
            var home = transform.Find("Screen_home");
            var banner = Outline(home, "Registration success", Lilac, Ink, 2, radius: 12);
            banner.raycastTarget = false;
            var rect = banner.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
            rect.pivot = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 8);
            rect.sizeDelta = new Vector2(320, 44);
            banner.gameObject.AddComponent<ResponsivePanelWidth>();
            _registrationNotice = Text(rect, font, "", 16);
            Fill(_registrationNotice.rectTransform, 5);
            _registrationNotice.textWrappingMode = TextWrappingModes.Normal;
            _registrationNotice.raycastTarget = false;
            banner.gameObject.SetActive(false);
        }

        private void RefreshAccountActions()
        {
            bool signedIn = _services.Account?.IsSignedIn == true;
            if (_loginButtonText) _loginButtonText.text = signedIn ? "Đăng xuất" : _loginLabel;
            registerButton.gameObject.SetActive(!signedIn);
            LayoutHomeSettings(signedIn);
            var label = play.GetComponentInChildren<TMP_Text>();
            if (label)
            {
                string platform = _services.Account?.Settings.PlatformName;
                label.text = string.IsNullOrWhiteSpace(platform) || platform == "AlgoVenture" ? _playLabel : "Chơi " + platform;
            }
        }

        private void BuildHomeSettings(GameSettingsDialog settings)
        {
            var button = Instantiate(loginButton, loginButton.transform.parent);
            button.name = "Settings";
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(settings.Show);
            _settingsButton = (RectTransform)button.transform;

            var label = button.GetComponentInChildren<TMP_Text>(true);
            label.text = "Cài đặt";
            LocalizedText.Bind(label);

            var icon = _settingsButton.Find("Icon").GetComponent<Image>();
            icon.sprite = Resources.Load<Sprite>("Leaderboard/settings");
            icon.color = label.color;
        }

        private void LayoutHomeSettings(bool signedIn)
        {
            const float rowGap = 12;
            var slot = (RectTransform)(signedIn ? registerButton : loginButton).transform;
            _settingsButton.sizeDelta = slot.sizeDelta;
            if (signedIn)
            {
                _settingsButton.anchorMin = slot.anchorMin;
                _settingsButton.anchorMax = slot.anchorMax;
                _settingsButton.pivot = slot.pivot;
                _settingsButton.anchoredPosition = slot.anchoredPosition;
                return;
            }

            float halfSpan = (slot.anchorMax.x - slot.anchorMin.x) * .5f;
            _settingsButton.anchorMin = new Vector2(.5f - halfSpan, slot.anchorMin.y);
            _settingsButton.anchorMax = new Vector2(.5f + halfSpan, slot.anchorMax.y);
            _settingsButton.pivot = new Vector2(.5f, slot.pivot.y);
            _settingsButton.anchoredPosition = new Vector2(0, slot.anchoredPosition.y - slot.sizeDelta.y - rowGap);
        }

        private void BuildLogoutConfirmation(TMP_FontAsset heading, TMP_FontAsset body)
        {
            var overlay = Rect(transform, "Logout confirmation");
            Fill(overlay);
            overlay.gameObject.SetActive(false);
            _logoutConfirmation = overlay.gameObject;
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 20, 50, 180);
            var bounds = Rect(overlay, "Card bounds");
            Fill(bounds, 12);
            var frame = Outline(bounds, "Logout card", Lilac, Ink, 3, radius: 20, highlight: 3);
            Depth(frame, Ink, 5);
            var panel = frame.rectTransform;
            var stage = panel.gameObject.AddComponent<ReferenceStage>();
            stage.landscapeSize = stage.portraitSize = new Vector2(416, 192);
            stage.maximumScale = 1.2f;
            var title = Text(panel, heading, "Đăng xuất?", 25);
            _logoutMessage = Text(panel, body, "", 17);
            _logoutMessage.textWrappingMode = TextWrappingModes.Normal;
            _cancelLogout = ProfileUi.Action(panel, "Cancel logout", Pale, () => CloseLogoutConfirmation(restoreFocus: true));
            _confirmLogout = ProfileUi.Action(panel, "Confirm logout", new Color32(194, 49, 72, 255), ConfirmLogout);
            Fill(Text(_cancelLogout.transform, heading, "Hủy", 15).rectTransform, 4);
            var confirmLabel = Text(_confirmLogout.transform, heading, "Đăng xuất", 15);
            confirmLabel.color = Color.white;
            Fill(confirmLabel.rectTransform, 4);
            _cancelLogout.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = _confirmLogout };
            _confirmLogout.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = _cancelLogout };
            stage.placements = new[] {
                Place(title.rectTransform, 24, 17, 368, 40),
                Place(_logoutMessage.rectTransform, 24, 62, 368, 52),
                Place((RectTransform)_cancelLogout.transform, 24, 125, 178, 43),
                Place((RectTransform)_confirmLogout.transform, 214, 125, 178, 43)
            };

            static ReferenceStage.Placement Place(RectTransform target, float x, float y, float width, float height)
            {
                var rect = new UnityEngine.Rect(x, y, width, height);
                return new ReferenceStage.Placement { target = target, landscape = rect, portrait = rect };
            }
        }

        private void LoginOrLogout()
        {
            if (InputLocked) return;
            if (_services.Account?.IsSignedIn != true) { ShowLogin(); return; }
            _services.Audio.Play(AudioCue.UiOpen);
            _logoutMessage.text = "Bạn có chắc muốn đăng xuất không?";
            _logoutConfirmation.transform.SetAsLastSibling();
            _logoutConfirmation.SetActive(true);
            _cancelLogout.Select();
        }

        private void CloseLogoutConfirmation(bool restoreFocus)
        {
            if (!_logoutConfirmation || !_logoutConfirmation.activeSelf) return;
            _logoutConfirmation.SetActive(false);
            if (restoreFocus)
            {
                _services.Audio.Play(AudioCue.UiClose);
                loginButton.Select();
            }
        }

        private async void ConfirmLogout()
        {
            if (_busy || !_logoutConfirmation.activeSelf) return;
            _services.Audio.PlayTap();
            _busy = true;
            _cancelLogout.interactable = _confirmLogout.interactable = false;
            try
            {
                await _services.SignOutAsync();
                if (this) CloseLogoutConfirmation(restoreFocus: true);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (this && _services.Account?.IsSignedIn != true) CloseLogoutConfirmation(restoreFocus: true);
                else if (this) _logoutMessage.text = "Chưa đăng xuất được. Hãy thử lại.";
            }
            finally
            {
                if (this)
                {
                    _cancelLogout.interactable = _confirmLogout.interactable = true;
                    RefreshAccountActions();
                    _busy = false;
                }
            }
        }

        private void Show(string id, Action prepare = null)
        {
            if (_busy || _services == null) return;
            _motion.Finish();
            _registrationNotice.transform.parent.gameObject.SetActive(false);
            CloseLogoutConfirmation(restoreFocus: false);
            _services.Audio.PlayTap();
            login.ClearSecrets(); register.ClearSecrets();
            guestMessage.text = "";
            prepare?.Invoke();
            router.Show(id, Application.isPlaying ? _motion.Begin : null);
        }
        // mở ô nhập tên nếu đây là lần đầu, gọi OpenMap() nếu đã có tên
        private async void Play()
        {
            if (InputLocked) return;
            if (_services.Account?.IsSignedIn != true && string.IsNullOrEmpty(_services.GuestProgress.GuestName)) { Show("guest"); return; }
            await OpenMap();
        }

        private async void ContinueGuest()
        {
            if (InputLocked) return;
            string error = AccountValidator.ValidateName(guestName.text);
            if (error != null) { _services.Audio.PlayTap(); guestMessage.text = error; guestName.ActivateInputField(); return; }
            try { _services.GuestProgress.SetGuestName(guestName.text); }
            catch (Exception exception) { Debug.LogException(exception); guestMessage.text = "Chưa lưu được hồ sơ. Hãy thử lại."; return; }
            guestName.DeactivateInputField();
            EventSystem.current?.SetSelectedGameObject(null);
            await OpenMap();
        }

        private async Task OpenMap()
        {
            _busy = true;
            _services.Audio.PlayTap();
            try { await _services.Navigation.NavigateAsync(AppScene.WorldMap); }
            catch (Exception exception) { Debug.LogException(exception); if (this) guestMessage.text = "Chưa mở được bản đồ. Hãy thử lại."; }
            finally { if (this) _busy = false; }
        }

        private void SubmitLogin() => Submit(false);
        private void SubmitRegister() => Submit(true);

        private async void LoginWithGoogle()
        {
            if (_busy || _google == null) return;
            _services.Audio.PlayTap();
            _busy = true;
            login.SetBusy(true, allowBack: true);
            login.ShowMessage(Application.platform == RuntimePlatform.WebGLPlayer
                ? "Hãy chọn tài khoản Google trong cửa sổ vừa mở."
                : "Hãy hoàn tất đăng nhập trong trình duyệt.");
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _googleAttempt = attempt;
            try
            {
                var result = await _google.LoginWithGoogleAsync(attempt.Token);
                if (!this) return;
                if (result.Redirecting) return;
                if (result.Onboarding != null)
                {
                    login.ClearSecrets();
                    var guest = _services.GuestProgress;
                    _googleOnboarding.Open(result.Onboarding, guest.GuestName, guest.GuestBubbleTrialForRegistration());
                }
                else await FinishLogin(result.Session, login, attempt.Token);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) login.ShowMessage(error.Message); }
            catch (Exception error)
            {
                Debug.LogError($"Google sign-in failed ({error.GetType().Name}).");
                if (this) login.ShowMessage("Không thể kết nối tài khoản. Hãy thử lại sau.");
            }
            finally
            {
                _googleAttempt = null;
                if (this)
                {
                    login.SetBusy(false);
                    _busy = false;
                    if (attempt.IsCancellationRequested) ShowHome();
                }
            }
        }

        private async Task FinishGoogleOnboarding(AuthSession session, CancellationToken cancellation)
        {
            _busy = true;
            try { await FinishLogin(session, login, cancellation, newAccount: true); }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (this) login.ShowSuccess("Đã tạo tài khoản. Hãy đăng nhập lại để mở game.");
            }
            finally { if (this) _busy = false; }
        }

        private async void Submit(bool createAccount)
        {
            if (InputLocked || _services == null) return;
            _services.Audio.PlayTap();
            AuthFormView view = createAccount ? register : login;
            string error = AccountValidator.Validate(createAccount, view.FullName, view.Email, view.Password, view.Confirmation);
            if (error != null) { view.ShowMessage(error); return; }
            _busy = true;
            view.SetBusy(true);
            bool registered = false;
            try
            {
                string identifier = view.Email.Trim().ToLowerInvariant();
                AuthSession session;
                if (!createAccount)
                    session = await _services.Authentication.LoginAsync(identifier, view.Password, destroyCancellationToken);
                else if (_services.Authentication is IGuestBubbleTransfers transfers)
                    session = await transfers.RegisterWithGuestTrialAsync(view.FullName.Trim(), identifier, view.Password,
                        _services.GuestProgress.GuestBubbleTrialForRegistration(), destroyCancellationToken);
                else
                    session = await _services.Authentication.RegisterAsync(view.FullName.Trim(), identifier, view.Password, destroyCancellationToken);
                await FinishLogin(session, view, destroyCancellationToken, newAccount: createAccount, openMap: !createAccount);
                registered = createAccount;
            }
            catch (OperationCanceledException) { }
            catch (AuthenticationUnavailableException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (GameServiceException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (Exception exception) { Debug.LogError($"Authentication failed ({exception.GetType().Name})."); if (this) view.ShowMessage("Không thể kết nối tài khoản. Hãy thử lại sau."); }
            finally
            {
                if (this)
                {
                    view.SetBusy(false);
                    _busy = false;
                    if (registered) FinishRegistration("Đăng ký thành công.");
                }
            }
        }

        private async Task FinishLogin(AuthSession session, AuthFormView view, CancellationToken cancellation,
            bool newAccount = false, bool openMap = true)
        {
            await _services.SignInAsync(session, cancellation, newAccount);
            if (!this) return;
            view.ClearSecrets();
            RefreshAccountActions();
            if (openMap) await _services.Navigation.NavigateAsync(AppScene.WorldMap);
        }
    }
}

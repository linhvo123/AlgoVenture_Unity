using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
        private bool _busy;
        private AccountVerificationView _verification;
        private IAccountGoogleLogin _google;
        private GoogleOnboardingView _googleOnboarding;
        private Button _googleButton;
        private CancellationTokenSource _googleAttempt;
        private bool _checkingGoogle;
        private TMP_Text _loginButtonText;
        private string _loginLabel, _playLabel;

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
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
<<<<<<< Updated upstream
                _verification = AccountVerificationView.Create((RectTransform)transform, guestMessage.font, services,
                    verification, FinishVerification);
                actions.Add(("Quên mật khẩu?", () => _verification.OpenReset(login.Email.Contains("@") ? login.Email : ""), null));
            }
            _google = services.Authentication as IAccountGoogleLogin;
            if (_google != null)
            {
                _googleOnboarding = GoogleOnboardingView.Create((RectTransform)transform, guestMessage.font,
                    _google, FinishGoogleOnboarding);
                actions.Add(("Đăng nhập bằng Google", LoginWithGoogle, "google-sign-in"));
            }
            if (actions.Count > 0)
            {
                var buttons = login.AddActions(actions.ToArray());
                if (_google != null)
                {
                    _googleButton = buttons[^1];
                    _googleButton.gameObject.SetActive(false);
                }
=======
                _verification = AccountVerificationView.Create((RectTransform)login.transform,
                    heading ? heading.font : guestMessage.font, guestMessage.font, services, verification, FinishVerification);
>>>>>>> Stashed changes
            }
            var settings = GameSettingsDialog.Create((RectTransform)transform, services, heading ? heading.font : guestMessage.font, guestMessage.font);
            settings.AddCornerButton((RectTransform)transform);
            RefreshAccountActions();
            if (services.Account != null) services.Account.SyncChanged += RefreshAccountActions;
            services.LoginRequested += ShowRequestedLogin;
            if (services.OpenLoginOnEntry) ShowRequestedLogin();
            else ShowHome();
        }

        private void ShowRequestedLogin()
        {
            _busy = false;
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

        private void OnGUI()
        {
            if (_services == null || !GameLanguage.BilingualEnabled) return;
            var style = new GUIStyle(GUI.skin.button);
            style.fontStyle = FontStyle.Bold;
            var before = GUI.backgroundColor;
            GUI.backgroundColor = GameLanguage.IsEnglish ? before : Color.yellow;
            if (GUI.Button(new Rect(Screen.width - 112, 16, 44, 32), "VN", style)) GameLanguage.Select(false);
            GUI.backgroundColor = GameLanguage.IsEnglish ? Color.yellow : before;
            if (GUI.Button(new Rect(Screen.width - 62, 16, 44, 32), "EN", style)) GameLanguage.Select(true);
            GUI.backgroundColor = before;
        }

        private void ShowHome() => Show("home");
        private void ShowLogin()
        {
            if (_busy) return;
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
            if (!_googleButton || _checkingGoogle) return;
            _checkingGoogle = true;
            try
            {
                bool available = await _google.IsGoogleLoginAvailableAsync(destroyCancellationToken);
                if (_googleButton) _googleButton.gameObject.SetActive(available);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException) { if (_googleButton) _googleButton.gameObject.SetActive(false); }
            finally { _checkingGoogle = false; }
        }
        private void ShowRegister()
        {
            if (_busy || _services.Account?.IsSignedIn == true) return;
            if (!_verification) { Show("register"); return; }
            ShowLogin();
            _verification.OpenRegistration();
        }

        private void FinishVerification(string notice)
        {
            ShowLogin();
            if (!string.IsNullOrEmpty(notice)) login.ShowMessage(notice);
        }

        private void RefreshAccountActions()
        {
            bool signedIn = _services.Account?.IsSignedIn == true;
            if (_loginButtonText) _loginButtonText.text = signedIn ? "Đăng xuất" : _loginLabel;
            registerButton.gameObject.SetActive(!signedIn);
            var label = play.GetComponentInChildren<TMP_Text>();
            if (label)
            {
                string platform = _services.Account?.Settings.PlatformName;
                label.text = string.IsNullOrWhiteSpace(platform) || platform == "AlgoVenture" ? _playLabel : "Chơi " + platform;
            }
        }

        private async void LoginOrLogout()
        {
            if (_busy) return;
            if (_services.Account?.IsSignedIn != true) { ShowLogin(); return; }
            _services.Audio.PlayTap();
            _busy = true;
            try { await _services.SignOutAsync(); }
            finally
            {
                if (this) { RefreshAccountActions(); _busy = false; }
            }
        }

        private void Show(string id)
        {
            if (_busy || _services == null) return;
            _services.Audio.PlayTap();
            login.ClearSecrets(); register.ClearSecrets();
            guestMessage.text = "";
            router.Show(id);
        }

        private async void Play()
        {
            if (_busy) return;
            if (_services.Account?.IsSignedIn != true && string.IsNullOrEmpty(_services.GuestProgress.GuestName)) { Show("guest"); return; }
            await OpenMap();
        }

        private async void ContinueGuest()
        {
            if (_busy) return;
            string error = AccountValidator.ValidateName(guestName.text);
            if (error != null) { _services.Audio.PlayTap(); guestMessage.text = error; guestName.ActivateInputField(); return; }
            try { _services.GuestProgress.SetGuestName(guestName.text); }
            catch (Exception exception) { Debug.LogException(exception); guestMessage.text = "Chưa lưu được hồ sơ. Hãy thử lại."; return; }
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
            login.ShowMessage("Hãy hoàn tất đăng nhập trong trình duyệt.");
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(destroyCancellationToken);
            _googleAttempt = attempt;
            try
            {
                var result = await _google.LoginWithGoogleAsync(attempt.Token);
                if (!this) return;
                if (result.Onboarding != null)
                {
                    login.ClearSecrets();
                    _googleOnboarding.Open(result.Onboarding);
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
            try { await FinishLogin(session, login, cancellation); }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (this) login.ShowMessage("Đã tạo tài khoản. Hãy đăng nhập lại để mở game.");
            }
            finally { if (this) _busy = false; }
        }

        private async void Submit(bool createAccount)
        {
            if (_busy || _services == null) return;
            _services.Audio.PlayTap();
            AuthFormView view = createAccount ? register : login;
            string error = AccountValidator.Validate(createAccount, view.FullName, view.Email, view.Password, view.Confirmation);
            if (error != null) { view.ShowMessage(error); return; }
            _busy = true;
            view.SetBusy(true);
            try
            {
                string identifier = view.Email.Trim().ToLowerInvariant();
                AuthSession session = createAccount
                    ? await _services.Authentication.RegisterAsync(view.FullName.Trim(), identifier, view.Password, destroyCancellationToken)
                    : await _services.Authentication.LoginAsync(identifier, view.Password, destroyCancellationToken);
                await FinishLogin(session, view, destroyCancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (AuthenticationUnavailableException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (GameServiceException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (Exception exception) { Debug.LogError($"Authentication failed ({exception.GetType().Name})."); if (this) view.ShowMessage("Không thể kết nối tài khoản. Hãy thử lại sau."); }
            finally { if (this) { view.SetBusy(false); _busy = false; } }
        }

        private async Task FinishLogin(AuthSession session, AuthFormView view, CancellationToken cancellation)
        {
            await _services.SignInAsync(session, cancellation);
            if (!this) return;
            view.ClearSecrets();
            RefreshAccountActions();
            await _services.Navigation.NavigateAsync(AppScene.WorldMap);
        }
    }
}

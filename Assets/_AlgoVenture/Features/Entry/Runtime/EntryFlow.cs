using System;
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
        private TMP_Text _loginButtonText;
        private string _loginLabel;

        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            play.onClick.AddListener(Play);
            _loginButtonText = loginButton.GetComponentInChildren<TMP_Text>(true);
            _loginLabel = _loginButtonText ? _loginButtonText.text : "";
            loginButton.onClick.AddListener(LoginOrLogout);
            registerButton.onClick.AddListener(() => Show("register"));
            guestBack.onClick.AddListener(() => Show("home"));
            guestContinue.onClick.AddListener(ContinueGuest);
            login.Submitted += SubmitLogin;
            register.Submitted += SubmitRegister;
            login.BackRequested += ShowHome;
            register.BackRequested += ShowHome;
            login.SwitchRequested += ShowRegister;
            register.SwitchRequested += ShowLogin;
            foreach (PasswordVisibility eye in GetComponentsInChildren<PasswordVisibility>(true))
                eye.GetComponent<Button>().onClick.AddListener(_services.Audio.PlayTap);
            guestName.text = services.GuestProgress.GuestName;
            var heading = play.GetComponentInChildren<TMP_Text>(true);
            var settings = GameSettingsDialog.Create((RectTransform)transform, services, heading ? heading.font : guestMessage.font, guestMessage.font);
            settings.AddCornerButton((RectTransform)transform);
            RefreshAccountActions();
            bool openLogin = services.OpenLoginOnEntry;
            services.OpenLoginOnEntry = false;
            Show(openLogin ? "login" : "home");
        }

        private void OnDestroy()
        {
            if (login) { login.Submitted -= SubmitLogin; login.BackRequested -= ShowHome; login.SwitchRequested -= ShowRegister; }
            if (register) { register.Submitted -= SubmitRegister; register.BackRequested -= ShowHome; register.SwitchRequested -= ShowLogin; }
        }

        private void ShowHome() => Show("home");
        private void ShowLogin() => Show("login");
        private void ShowRegister() => Show("register");

        private void RefreshAccountActions()
        {
            bool signedIn = _services.Account?.IsSignedIn == true;
            if (_loginButtonText) _loginButtonText.text = signedIn ? "Đăng xuất" : _loginLabel;
            registerButton.interactable = !signedIn;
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
                string email = view.Email.Trim().ToLowerInvariant();
                AuthSession session = createAccount
                    ? await _services.Authentication.RegisterAsync(view.FullName.Trim(), email, view.Password, destroyCancellationToken)
                    : await _services.Authentication.LoginAsync(email, view.Password, destroyCancellationToken);
                await _services.SignInAsync(session, destroyCancellationToken);
                if (!this) return;
                view.ClearSecrets();
                RefreshAccountActions();
                await _services.Navigation.NavigateAsync(AppScene.WorldMap);
            }
            catch (OperationCanceledException) { }
            catch (AuthenticationUnavailableException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (GameServiceException exception) { if (this) view.ShowMessage(exception.Message); }
            catch (Exception exception) { Debug.LogError($"Authentication failed ({exception.GetType().Name})."); if (this) view.ShowMessage("Không thể kết nối tài khoản. Hãy thử lại sau."); }
            finally { if (this) { view.SetBusy(false); _busy = false; } }
        }
    }
}

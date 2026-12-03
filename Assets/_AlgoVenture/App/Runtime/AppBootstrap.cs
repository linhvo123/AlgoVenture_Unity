using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Audio;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Persistence;
using AlgoVenture.Infrastructure.Scenes;
using UnityEngine;
using UnityEngine.SceneManagement;
using AlgoVenture.UI;

namespace AlgoVenture.App
{
    public sealed class AppBootstrap : MonoBehaviour
    {
        [SerializeField] private AppConfig config;
        [SerializeField] private UiAudioService audioService;
        [SerializeField] private UiTheme achievementTheme;
        [SerializeField, HideInInspector] private string builtBackendUrl;
        private static AppBootstrap _current;
        private ApplicationServices _services;
        private FoxLoadingScreen _sceneTransition;
        private AchievementCelebration _celebration;
        private ProgressService _achievementOwner;
        private readonly Queue<AchievementDefinition> _pendingAchievements = new();
        private string _failure;
        private float _nextAccountSync;
        private bool _refreshing;
        private string _invalidatedSessionNotice;
        private string _revocationOverlay;
        private float _previousTimeScale;
        private float _returnToLoginAt;
        private MaintenanceScreen _maintenanceScreen;
        private bool _maintenanceHeld, _maintenanceRecovering;
        private float _maintenanceTimeScale;
        private float _nextMaintenanceRecovery;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _current = null;

        private void Awake()
        {
            if (_current && _current != this) { Destroy(gameObject); return; }
            _current = this;
            DontDestroyOnLoad(gameObject);
        }

        private async void Start()
        {
            if (_current != this) return;
            try
            {
                if (!config || !audioService) throw new InvalidOperationException("Bootstrap configuration is missing.");
                if (Path.GetFileName(config.guestSaveFile) != config.guestSaveFile || string.IsNullOrWhiteSpace(config.guestSaveFile))
                    throw new InvalidOperationException("The save filename must not contain a directory.");
                Application.targetFrameRate = config.targetFrameRate;
                var progress = new ProgressService(new JsonProgressStore(Path.Combine(Application.persistentDataPath, config.guestSaveFile)));
                var scenes = new Dictionary<AppScene, string>
                {
                    [AppScene.Entry] = config.entryScene,
                    [AppScene.WorldMap] = config.worldMapScene,
                    [AppScene.Learning] = config.learningScene
                };
                audioService.Enabled = progress.SoundEnabled;
#if UNITY_WEBGL && !UNITY_EDITOR
                string backendUrl = new Uri(Application.absoluteURL).GetLeftPart(UriPartial.Authority);
#else
                string backendUrl = string.IsNullOrEmpty(builtBackendUrl) ? config.gameApiBaseUrl : builtBackendUrl;
#if UNITY_EDITOR
                backendUrl = AppConfig.ReadSharedBackendUrl() ?? backendUrl;
#endif
#endif
                var account = new GameAccountService(backendUrl, Application.persistentDataPath);
                account.RestoreConfiguration(progress);
                GameLanguage.SetBilingualEnabled(account.FeatureEnabled("bilingual"));
                account.SessionInvalidated += SessionInvalidated;
                var navigation = new SceneNavigator(scenes, ShowSceneTransition, HideSceneTransition);
                _services = new ApplicationServices(progress, navigation, account, audioService);
                _services.AchievementEarned += QueueAchievement;
                account.AchievementEarned += QueueAchievement;
                SceneManager.sceneLoaded += OnSceneLoaded;
                await _services.Navigation.NavigateAsync(AppScene.Entry);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                _failure = "Không thể khởi động AlgoVenture. Vui lòng mở lại trò chơi.";
            }
        }

        private void ShowSceneTransition(AppScene scene)
        {
            if (!_sceneTransition) _sceneTransition = FoxLoadingScreen.CreateSceneOverlay(transform);
            _sceneTransition.Show(scene == AppScene.Learning ? FoxLoadingScreen.LessonMessage : "Đang tải…");
        }

        private void HideSceneTransition()
        {
            if (_sceneTransition) _sceneTransition.Hide();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_services?.Account?.Settings?.Maintenance == true || _maintenanceHeld && !_maintenanceRecovering)
            {
                foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
                HandleMaintenance();
                return;
            }
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component is ISceneEntryPoint entryPoint) entryPoint.Initialize(_services);
        }

        private void SessionInvalidated(string message)
        {
            if (_revocationOverlay != null) return;
            _invalidatedSessionNotice = _revocationOverlay = message;
            _returnToLoginAt = Time.unscaledTime + .8f;
            _previousTimeScale = Time.timeScale;
            Time.timeScale = 0;
            _services.AccessRevoked = true;
            ClearAchievements();
            var scene = SceneManager.GetActiveScene();
            if (scene.path != config.entryScene)
                foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        }

        private void Update()
        {
            if (_services == null || _services.Navigation.IsLoading) return;
            if (_invalidatedSessionNotice != null)
            {
                if (Time.unscaledTime >= _returnToLoginAt) ReturnToLogin();
                return;
            }
            HandleMaintenance();
            if (_maintenanceHeld)
            {
                if (Time.unscaledTime >= _nextAccountSync) RefreshAccess();
                return;
            }
            UpdateAchievementCelebration();
            if (Time.unscaledTime >= _nextAccountSync) RefreshAccess();
        }

        private void QueueAchievement(string id)
        {
            if (_services.AccessRevoked || !_services.Account.FeatureEnabled("badges")) return;
            var achievement = AchievementCatalog.Definitions.FirstOrDefault(item => item.Id == id);
            if (achievement == null) return;
            if (!ReferenceEquals(_achievementOwner, _services.Progress)) ClearAchievements();
            _achievementOwner = _services.Progress;
            _pendingAchievements.Enqueue(achievement);
        }

        private void UpdateAchievementCelebration()
        {
            if (_achievementOwner == null) return;
            if (!ReferenceEquals(_achievementOwner, _services.Progress) || !_services.Account.FeatureEnabled("badges"))
            {
                ClearAchievements();
                return;
            }
            if (SceneManager.GetActiveScene().path == config.entryScene)
            {
                if (_celebration) _celebration.Hide();
                return;
            }
            if (_celebration && _celebration.IsShowing) return;
            if (!_pendingAchievements.TryDequeue(out var achievement)) return;

            if (!_celebration) _celebration = AchievementCelebration.Create(transform, achievementTheme);
            _celebration.Show(achievement);
            _services.Audio.Play(AudioCue.Achievement);
        }

        private void ClearAchievements()
        {
            _pendingAchievements.Clear();
            _achievementOwner = null;
            if (_celebration) _celebration.Hide();
        }

        private async void ReturnToLogin()
        {
            string notice = _invalidatedSessionNotice;
            _invalidatedSessionNotice = null;
            try
            {
                _ = _services.SignOutAsync();
                _services.RequestLogin(notice);
                await _services.Navigation.NavigateAsync(AppScene.Entry);
            }
            catch (Exception exception) { Debug.LogException(exception); }
            finally
            {
                Time.timeScale = _previousTimeScale;
                _revocationOverlay = null;
                _services.AccessRevoked = false;
            }
        }

        private async void RefreshAccess()
        {
            if (_refreshing || _services?.Account == null) return;
            _refreshing = true;
            _nextAccountSync = Time.unscaledTime + 10;
            var account = _services.Account;
            var progress = _services.Progress;
            var launch = _services.PendingLesson;
            try
            {
                await account.RefreshSettingsAsync(destroyCancellationToken);
                HandleMaintenance();
                if (_maintenanceHeld || account.Settings.Maintenance) return;
                _ = account.SyncAsync(refresh: true);
                await account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                GameLanguage.SetBilingualEnabled(account.FeatureEnabled("bilingual"));
                if (SceneManager.GetActiveScene().path != config.learningScene || launch == null ||
                    !ReferenceEquals(_services.PendingLesson, launch) || _services.Navigation.IsLoading) return;

                string notice = !progress.LessonPublished(launch.LessonId) ? "Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu."
                    : launch.PracticeExercise != null && !account.FeatureEnabled("practice") ? "Tính năng luyện tập đang tắt." : null;
                if (notice == null && launch.AssignmentId != null)
                {
                    try { await account.CheckAssignmentLessonAccessAsync(launch, destroyCancellationToken, starting: false); }
                    catch (GameServiceException error) when (error.StatusCode is 400 or 404 or 409) { notice = error.Message; }
                }
                if (notice != null && ReferenceEquals(_services.PendingLesson, launch) && !_services.Navigation.IsLoading)
                {
                    _services.MapNotice = notice;
                    await _services.Navigation.NavigateAsync(AppScene.WorldMap);
                }
            }
            catch (GameServiceException)
            {
                if (_maintenanceScreen) _maintenanceScreen.SetStatus("Chưa thể kết nối máy chủ. Hãy thử lại; dữ liệu đã lưu vẫn được giữ nguyên.");
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Debug.LogException(exception); }
            finally
            {
                _refreshing = false;
                HandleMaintenance();
                if (_maintenanceScreen) _maintenanceScreen.SetBusy(false);
            }
        }

        private void HandleMaintenance()
        {
            if (_services?.Account?.Settings?.Maintenance == true)
            {
                if (!_maintenanceHeld)
                {
                    _maintenanceHeld = true;
                    _nextMaintenanceRecovery = 0;
                    _maintenanceTimeScale = Time.timeScale;
                    _services.MaintenanceActive = true;
                    ClearAchievements();
                    foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                        if (root != gameObject) root.SetActive(false);
                    Time.timeScale = 0;
                    if (_sceneTransition) _sceneTransition.Hide();
                }
                if (!_maintenanceScreen) _maintenanceScreen = MaintenanceScreen.Create(transform, achievementTheme, RetryMaintenance);
                _maintenanceScreen.Show(_services.Account.Settings.MaintenanceState);
            }
            else if (_maintenanceHeld && !_maintenanceRecovering && Time.unscaledTime >= _nextMaintenanceRecovery) RecoverMaintenance();
        }

        private void RetryMaintenance()
        {
            if (_refreshing || _maintenanceRecovering) return;
            _nextMaintenanceRecovery = 0;
            _maintenanceScreen.SetBusy(true);
            _maintenanceScreen.SetStatus("Đang kiểm tra trạng thái bảo trì…");
            RefreshAccess();
        }

        private async void RecoverMaintenance()
        {
            _maintenanceRecovering = true;
            if (_maintenanceScreen) _maintenanceScreen.SetBusy(true);
            try
            {
                await _services.Account.RefreshLessonRulesAsync(_services.Progress, destroyCancellationToken);
                await _services.Account.SyncAsync(refresh: true);
                if (_services.Account.Settings.Maintenance) return;
                _services.ClearPendingLessonForMaintenance();
                if (_maintenanceScreen) _maintenanceScreen.SuspendOwnedInput();
                string scene = _services.IsSignedIn ? config.worldMapScene : config.entryScene;
                var operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
                if (operation == null) throw new InvalidOperationException("Could not reload the main screen.");
                await operation;
                if (_services.Account.Settings.Maintenance) return;
                _maintenanceHeld = false;
                _services.MaintenanceActive = false;
                Time.timeScale = _maintenanceTimeScale > 0 ? _maintenanceTimeScale : 1;
                if (_maintenanceScreen) _maintenanceScreen.Hide();
                _nextAccountSync = Time.unscaledTime + 10;
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (_maintenanceScreen)
                {
                    _maintenanceScreen.Show(_services.Account.Settings.MaintenanceState);
                    _maintenanceScreen.SetStatus("Chưa thể kết nối máy chủ. Hãy thử lại; dữ liệu đã lưu vẫn được giữ nguyên.");
                }
                _nextMaintenanceRecovery = Time.unscaledTime + 10;
                _nextAccountSync = Time.unscaledTime + 10;
            }
            finally { _maintenanceRecovering = false; if (_maintenanceScreen) _maintenanceScreen.SetBusy(false); }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) RefreshAccess();
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_services != null) _services.AchievementEarned -= QueueAchievement;
            if (_services?.Account is GameAccountService account)
            {
                account.AchievementEarned -= QueueAchievement;
                account.SessionInvalidated -= SessionInvalidated;
            }
            if (_revocationOverlay != null) Time.timeScale = _previousTimeScale;
            if (_maintenanceHeld) Time.timeScale = _maintenanceTimeScale > 0 ? _maintenanceTimeScale : 1;
            _current = null;
        }

        // A fatal startup fallback only; normal game UI is authored as uGUI prefabs.
        private void OnGUI()
        {
            if (_revocationOverlay != null)
            {
                GUI.ModalWindow(728, new Rect(16, Screen.height / 2f - 40, Screen.width - 32, 80),
                    _ => GUI.Label(new Rect(12, 26, Screen.width - 56, 48), GameLanguage.Text(_revocationOverlay)), "");
            }
            if (!string.IsNullOrEmpty(_failure)) GUI.Label(new Rect(24, 24, Screen.width - 48, 100), AlgoVenture.UI.GameLanguage.Text(_failure));
        }
    }
}

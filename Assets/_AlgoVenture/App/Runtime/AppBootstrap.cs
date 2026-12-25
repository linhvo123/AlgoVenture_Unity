using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        private IDisposable _sceneLoad;
        private AchievementCelebration _celebration;
        private ProgressService _achievementOwner;
        private readonly Queue<AchievementDefinition> _pendingAchievements = new();
        private string _failure;
        private float _nextAccountSync, _nextAssignmentCheck;
        private int _assignmentRevision;
        private bool _streamWasHealthy;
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
                // Đọc tiến trình của người chơi từ tệp JSON trong thư mục persistentDataPath. Nếu tệp không tồn tại, tiến trình mới sẽ được tạo.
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
                // Nó cũng tạo GameAccountService để game có thể đăng ký, đăng nhập và đồng bộ sau này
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

        private async Task ShowSceneTransition(AppScene scene)
        {
            if (!_sceneTransition) _sceneTransition = FoxLoadingScreen.CreateSceneOverlay(transform);
            bool fromEntryToMap = scene == AppScene.WorldMap && SceneManager.GetActiveScene().path == config.entryScene;
            _sceneLoad = _sceneTransition.BeginSceneTransition(
                scene == AppScene.Learning ? FoxLoadingScreen.LessonMessage : "Đang tải…", scene == AppScene.Learning,
                sweep: fromEntryToMap);
            if (scene == AppScene.Learning || fromEntryToMap) await _sceneTransition.WaitUntilCoveredAsync();
            else await Awaitable.NextFrameAsync();
        }

        private void HideSceneTransition()
        {
            _sceneLoad?.Dispose();
            _sceneLoad = null;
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
            var stream = _services?.Account as GameAccountService;
            stream?.TickAccountStream();
            bool healthy = stream?.StreamHealthy == true;
            if (!healthy && _streamWasHealthy) _nextAccountSync = 0;
            _streamWasHealthy = healthy;
            if (_services == null || _services.Navigation.IsLoading) return;
            if (_invalidatedSessionNotice != null)
            {
                if (Time.unscaledTime >= _returnToLoginAt) ReturnToLogin();
                return;
            }
            HandleMaintenance();
            if (!_maintenanceHeld) UpdateAchievementCelebration();
            if (_refreshing) return; // Keep pending revisions until the in-flight snapshot finishes.
            var changes = stream?.TakeAccessRefresh() ?? AccessRefresh.None;
            if (stream?.TakeProgressRefresh() == true) changes |= AccessRefresh.Progress;
            if (Time.unscaledTime >= _nextAccountSync) changes = AccessRefresh.All;
            if (_maintenanceHeld)
            {
                if (changes != AccessRefresh.None) RefreshAccess();
                return;
            }
            if (changes != AccessRefresh.None) RefreshAccess(changes);
            else if (healthy && (_assignmentRevision != stream.DataRevision || Time.unscaledTime >= _nextAssignmentCheck) &&
                _services.PendingLesson?.AssignmentId != null && SceneManager.GetActiveScene().path == config.learningScene)
                RefreshAccess(AccessRefresh.None);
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

        private async void RefreshAccess(AccessRefresh changes = AccessRefresh.All)
        {
            if (_refreshing || _services?.Account == null) return;
            _refreshing = true;
            var account = _services.Account;
            var progress = _services.Progress;
            var launch = _services.PendingLesson;
            var stream = account as IAccountStream;
            bool streaming = stream?.StreamHealthy == true;
            if (changes == AccessRefresh.All)
                _nextAccountSync = Time.unscaledTime + (streaming && !account.Settings.Maintenance
                    ? AccountRefreshPolicy.ReconcileSeconds : AccountRefreshPolicy.FallbackSeconds);
            try
            {
                if (changes != AccessRefresh.None)
                {
                    if (account is GameAccountService game)
                    {
                        if ((changes & AccessRefresh.Settings) != 0)
                            await game.RefreshConfigurationAsync(destroyCancellationToken);
                        if ((changes & AccessRefresh.Features) != 0)
                            await game.RefreshFeaturesAsync(destroyCancellationToken);
                    }
                    else await account.RefreshSettingsAsync(destroyCancellationToken);
                    if (_maintenanceScreen) _maintenanceScreen.SetStatus(null);
                    HandleMaintenance();
                    if (_maintenanceHeld || account.Settings.Maintenance) return;
                    if ((changes & AccessRefresh.Progress) != 0) _ = account.SyncAsync(refresh: true);
                    if ((changes & AccessRefresh.Rules) != 0)
                        await account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                    GameLanguage.SetBilingualEnabled(account.FeatureEnabled("bilingual"));
                }
                if (SceneManager.GetActiveScene().path != config.learningScene || launch == null ||
                    !ReferenceEquals(_services.PendingLesson, launch) || _services.Navigation.IsLoading) return;

                string notice = !progress.LessonPublished(launch.LessonId) ? "Bài học không còn được phát hành. Tiến độ trước đây của bạn vẫn được lưu."
                    : launch.PracticeExercise != null && !account.FeatureEnabled("practice") ? "Tính năng luyện tập đang tắt." : null;
                if (notice == null && launch.AssignmentId != null)
                {
                    _assignmentRevision = stream?.DataRevision ?? 0;
                    _nextAssignmentCheck = Time.unscaledTime + AccountRefreshPolicy.AssignmentInterval(
                        streaming, launch.AssignmentDeadline, DateTimeOffset.UtcNow);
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
                _nextAccountSync = Time.unscaledTime + AccountRefreshPolicy.FallbackSeconds;
                _nextAssignmentCheck = _nextAccountSync;
                if (_maintenanceScreen) _maintenanceScreen.SetStatus("Chưa kết nối được với máy chủ. Tiến độ đã lưu vẫn được giữ nguyên.");
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Debug.LogException(exception); }
            finally
            {
                _refreshing = false;
                HandleMaintenance();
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
                if (!_maintenanceScreen) _maintenanceScreen = MaintenanceScreen.Create(transform, achievementTheme);
                _maintenanceScreen.Show(_services.Account.Settings.MaintenanceState);
            }
            else if (_maintenanceHeld && !_maintenanceRecovering && Time.unscaledTime >= _nextMaintenanceRecovery) RecoverMaintenance();
        }

        private async void RecoverMaintenance()
        {
            _maintenanceRecovering = true;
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
                    _maintenanceScreen.SetStatus("Chưa kết nối được với máy chủ. Tiến độ đã lưu vẫn được giữ nguyên.");
                }
                _nextMaintenanceRecovery = Time.unscaledTime + 10;
                _nextAccountSync = Time.unscaledTime + 10;
            }
            finally { _maintenanceRecovering = false; }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
            {
                _nextAccountSync = 0;
                RefreshAccess();
            }
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_services != null) _services.AchievementEarned -= QueueAchievement;
            if (_services?.Account is GameAccountService account)
            {
                account.AchievementEarned -= QueueAchievement;
                account.StopAccountStream();
                account.SessionInvalidated -= SessionInvalidated;
            }
            if (_revocationOverlay != null) Time.timeScale = _previousTimeScale;
            if (_maintenanceHeld) Time.timeScale = _maintenanceTimeScale > 0 ? _maintenanceTimeScale : 1;
            _current = null;
        }

        // Chỉ dùng làm phương án dự phòng khi khởi động lỗi nghiêm trọng. Giao diện game thông thường được dựng bằng prefab uGUI.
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

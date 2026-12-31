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
        private float _nextAccountSync;
        private bool _refreshing, _checkingAssignment, _paused, _unfocused;
        // Simultaneous classroom launches can share a clock seed on older Mono runtimes.
        private readonly System.Random _schedule = new(Guid.NewGuid().GetHashCode());
        private int _refreshFailures;
        private long _lastRefreshError;
        private bool _maintenanceRecoveryReady;
        private int _scheduleGeneration;
        private ProgressService _syncOwner;
        private LessonLaunch _scheduledAssignment;
        private float _nextAssignmentCheck;
        private float Sample() => (float)_schedule.NextDouble();
        private float NextStatus() => Time.unscaledTime +
            AccountRefreshPolicy.RetryInterval(Sample(), _refreshFailures, _lastRefreshError);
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
                var guestStore = new JsonProgressStore(Path.Combine(Application.persistentDataPath, config.guestSaveFile), recoverGuest: true);
                var progress = new ProgressService(guestStore);
                var scenes = new Dictionary<AppScene, string>
                {
                    [AppScene.Entry] = config.entryScene,
                    [AppScene.WorldMap] = config.worldMapScene,
                    [AppScene.Learning] = config.learningScene
                };
                audioService.Enabled = progress.SoundEnabled;
                string backendUrl = string.IsNullOrEmpty(builtBackendUrl) ? config.gameApiBaseUrl : builtBackendUrl;
#if UNITY_EDITOR
                // Dùng cùng địa chỉ với bản build, kể cả khi .env chỉ cấu hình PORT.
                backendUrl = AppConfig.ReadSharedBackendUrl(useLocalPort: false) ?? backendUrl;
#endif
                // Nó cũng tạo GameAccountService để game có thể đăng ký, đăng nhập và đồng bộ sau này
                var account = new GameAccountService(backendUrl, Application.persistentDataPath);
                account.RestoreConfiguration(progress);
                GameLanguage.SetBilingualEnabled(account.FeatureEnabled("bilingual"));
                account.SessionInvalidated += SessionInvalidated;
                var navigation = new SceneNavigator(scenes, ShowSceneTransition, HideSceneTransition);
                _services = new ApplicationServices(progress, navigation, account, audioService);
                if (guestStore.GuestSaveReset)
                    _services.RequestLogin("Đã giữ riêng bản lưu khách bị lỗi. Bạn có thể đăng nhập hoặc quay lại để chơi khách từ đầu.");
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
            if (_services == null || _services.Navigation.IsLoading) return;
            if (_invalidatedSessionNotice != null)
            {
                if (Time.unscaledTime >= _returnToLoginAt) ReturnToLogin();
                return;
            }
            HandleMaintenance();
            if (!_maintenanceHeld) UpdateAchievementCelebration();
            if (_paused || _unfocused) return;
            if (!ReferenceEquals(_syncOwner, _services.Progress))
            {
                bool opening = _syncOwner == null;
                _syncOwner = _services.Progress;
                _scheduleGeneration++;
                _refreshFailures = 0;
                // Only stagger the initial automatic check. UI, manual login and queued
                // progress writes can proceed immediately, including during this window.
                if (opening && !_services.IsSignedIn)
                    _nextAccountSync = Time.unscaledTime + AccountRefreshPolicy.StartupDelay(Sample());
                else if (_services.Account is GameAccountService http && http.HasCurrentOpeningCheck(_syncOwner))
                    _nextAccountSync = NextStatus();
                else
                    _nextAccountSync = 0;
            }
            if (!_refreshing && !_maintenanceRecovering && Time.unscaledTime >= _nextAccountSync) RefreshAccess();
            if (!_maintenanceHeld) CheckAssignmentSchedule();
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
            if (_refreshing || _services?.Account == null || _paused || _unfocused) return;
            _refreshing = true;
            var account = _services.Account;
            var progress = _services.Progress;
            var launch = _services.PendingLesson;
            int generation = _scheduleGeneration;
            _nextAccountSync = NextStatus();
            try
            {
                if (account is GameAccountService http)
                    await http.RefreshChangesAsync(progress, destroyCancellationToken);
                else
                {
                    await account.RefreshSettingsAsync(destroyCancellationToken);
                    if (!account.Settings.Maintenance)
                    {
                        await account.SyncAsync(refresh: true);
                        await account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                    }
                }
                if (!this || !ReferenceEquals(_services.Progress, progress)) return;
                _refreshFailures = 0;
                if (_maintenanceScreen) _maintenanceScreen.SetStatus(null);
                _maintenanceRecoveryReady = !account.Settings.Maintenance;
                HandleMaintenance();
                if (_maintenanceHeld || account.Settings.Maintenance) return;
                GameLanguage.SetBilingualEnabled(account.FeatureEnabled("bilingual"));
                if (!ActiveLesson(launch)) return;
                string notice = !progress.LessonPublished(launch.LessonId) ? LessonRule.MaintenanceNotice
                    : launch.PracticeExercise != null && !account.FeatureEnabled("practice") ? "Tính năng luyện tập đang tắt." : null;
                if (notice != null) await LeaveLessonAsync(notice);
            }
            catch (GameServiceException error)
            {
                _lastRefreshError = error.StatusCode;
                _refreshFailures++;
                if (_maintenanceScreen) _maintenanceScreen.SetStatus("Chưa kết nối được với máy chủ. Tiến độ đã lưu vẫn được giữ nguyên.");
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Debug.LogException(exception); }
            finally
            {
                _refreshing = false;
                if (this)
                {
                    if (generation == _scheduleGeneration && _nextAccountSync != 0) _nextAccountSync = NextStatus();
                    HandleMaintenance();
                }
            }
        }

        private bool ActiveLesson(LessonLaunch launch) => this && launch != null && !_maintenanceHeld &&
            !_services.Navigation.IsLoading && ReferenceEquals(_services.PendingLesson, launch) &&
            SceneManager.GetActiveScene().path == config.learningScene;

        private async Task LeaveLessonAsync(string notice)
        {
            _services.MapNotice = notice;
            try { await _services.Navigation.NavigateAsync(AppScene.WorldMap); }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private float NextAssignmentCheck(LessonLaunch launch)
        {
            var now = AccountRefreshPolicy.NowFor(_services.Account);
            return Time.unscaledTime + AccountRefreshPolicy.AssignmentInterval(launch.AssignmentDeadline, now, Sample());
        }

        // The entry check has already run. Do not wait for a slow snapshot or a failed status request at the deadline.
        private void CheckAssignmentSchedule()
        {
            var launch = _services.PendingLesson;
            if (launch?.AssignmentId == null || !ActiveLesson(launch))
            {
                _scheduledAssignment = null;
                return;
            }
            if (!ReferenceEquals(launch, _scheduledAssignment))
            {
                _scheduledAssignment = launch;
                _nextAssignmentCheck = NextAssignmentCheck(launch);
            }
            // Do not depend on the next HTTP response to stop an offline lesson.
            if (launch.AssignmentDeadline is DateTimeOffset cutoff && AccountRefreshPolicy.NowFor(_services.Account) >= cutoff)
            {
                _ = LeaveLessonAsync(GameLanguage.IsEnglish ? "The assignment deadline has passed." : "Đã hết hạn nộp bài.");
                return;
            }
            // A newly issued board may have spent seconds in transit. A suspended scene may
            // also have missed a complete maintenance interval between scheduled polls.
            if (_checkingAssignment || (Time.unscaledTime < _nextAssignmentCheck &&
                    launch.AssignmentRound?.NeedsTimeCheck != true)) return;
            _nextAssignmentCheck = NextAssignmentCheck(launch);
            CheckAssignmentAsync(launch);
        }

        private async void CheckAssignmentAsync(LessonLaunch launch)
        {
            _checkingAssignment = true;
            var board = launch.AssignmentAttemptId;
            try
            {
                string notice = null;
                try { await _services.Account.CheckAssignmentLessonAccessAsync(launch, destroyCancellationToken, starting: false); }
                catch (GameServiceException error) when (error.StatusCode is 400 or 403 or 404 or 409) { notice = error.Message; }
                if (notice != null && board == launch.AssignmentAttemptId && ActiveLesson(launch))
                    await LeaveLessonAsync(notice);
            }
            catch (GameServiceException) { /* Keep the local draft and retry at the next check. */ }
            catch (OperationCanceledException) { }
            catch (Exception exception) { Debug.LogException(exception); }
            finally { _checkingAssignment = false; }
        }

        private void HandleMaintenance()
        {
            if (_services?.Account?.Settings?.Maintenance == true)
            {
                if (!_maintenanceHeld)
                {
                    _maintenanceHeld = true;
                    _nextMaintenanceRecovery = 0;
                    _maintenanceRecoveryReady = false;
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
            else if (_maintenanceHeld && _maintenanceRecoveryReady && !_maintenanceRecovering &&
                     Time.unscaledTime >= _nextMaintenanceRecovery) RecoverMaintenance();
        }

        private async void RecoverMaintenance()
        {
            _maintenanceRecovering = true;
            try
            {
                if (_services.Account is not GameAccountService)
                {
                    await _services.Account.RefreshLessonRulesAsync(_services.Progress, destroyCancellationToken);
                    await _services.Account.SyncAsync(refresh: true);
                }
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
                _nextAccountSync = NextStatus();
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                if (_maintenanceScreen)
                {
                    _maintenanceScreen.Show(_services.Account.Settings.MaintenanceState);
                    _maintenanceScreen.SetStatus("Chưa kết nối được với máy chủ. Tiến độ đã lưu vẫn được giữ nguyên.");
                }
                _nextMaintenanceRecovery = _nextAccountSync = NextStatus();
            }
            finally { _maintenanceRecovering = false; }
        }

        private void OnApplicationFocus(bool focused) => SetActivity(_paused, !focused);
        private void OnApplicationPause(bool paused) => SetActivity(paused, _unfocused);

        private void SetActivity(bool paused, bool unfocused)
        {
            bool wasActive = !_paused && !_unfocused;
            _paused = paused;
            _unfocused = unfocused;
            bool active = !_paused && !_unfocused;
            if (_services?.Account is GameAccountService account) account.InForeground = active;
            if (active == wasActive) return;
            if (!active)
            {
                if (_services?.IsSignedIn == true) _ = _services.Account.SyncAsync();
                return;
            }
            _scheduleGeneration++;
            _nextAssignmentCheck = 0;
            _nextAccountSync = Time.unscaledTime + Sample() * 4f;
            _refreshFailures = 0;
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

using System;
using System.Collections.Generic;
using System.IO;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Audio;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Persistence;
using AlgoVenture.Infrastructure.Scenes;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AlgoVenture.App
{
    public sealed class AppBootstrap : MonoBehaviour
    {
        [SerializeField] private AppConfig config;
        [SerializeField] private UiAudioService audioService;
        private static AppBootstrap _current;
        private ApplicationServices _services;
        private string _failure;
        private float _nextAccountSync;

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
                var account = new GameAccountService(config.gameApiBaseUrl, Application.persistentDataPath);
                _services = new ApplicationServices(progress, new SceneNavigator(scenes), account, audioService);
                SceneManager.sceneLoaded += OnSceneLoaded;
                await _services.Navigation.NavigateAsync(AppScene.Entry);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                _failure = "Không thể khởi động AlgoVenture. Vui lòng mở lại trò chơi.";
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component is ISceneEntryPoint entryPoint) entryPoint.Initialize(_services);
        }

        private void Update()
        {
            var account = _services?.Account;
            if (account?.IsSignedIn != true || Time.unscaledTime < _nextAccountSync) return;
            _nextAccountSync = Time.unscaledTime + 10;
            _ = account.SyncAsync();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused && _services?.Account?.IsSignedIn == true) _ = _services.Account.SyncAsync(refresh: true);
        }

        private void OnDestroy()
        {
            if (_current != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            _current = null;
        }

        // A fatal startup fallback only; normal game UI is authored as uGUI prefabs.
        private void OnGUI()
        {
            if (!string.IsNullOrEmpty(_failure)) GUI.Label(new Rect(24, 24, Screen.width - 48, 100), AlgoVenture.UI.GameLanguage.Text(_failure));
        }
    }
}

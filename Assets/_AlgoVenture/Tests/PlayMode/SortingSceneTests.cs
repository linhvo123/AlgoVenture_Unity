using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Scenes;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class SortingSceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private GameObject _audioListener;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_audioListener) Object.Destroy(_audioListener);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MergeChallengeCanOpenSettingsAndReplayInTheLearningScene()
        {
            _audioListener = new GameObject("Test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_audioListener);
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            services.SelectLesson("merge", "Merge Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            Assert.That(entry, Is.Not.Null);
            entry.Initialize(services);
            yield return null;

            int initialTiles = VisibleTiles();
            Assert.That(initialTiles, Is.EqualTo(7));
            ButtonNamed("Settings").onClick.Invoke();
            yield return null;
            Assert.That(ButtonNamed("Close").gameObject.activeInHierarchy, Is.True);
            ButtonNamed("Close").onClick.Invoke();
            ButtonNamed("Replay challenge").onClick.Invoke();
            yield return null;
            Assert.That(VisibleTiles(), Is.EqualTo(initialTiles));
            Assert.That(progress.IsCompleted("merge"), Is.False);
            Assert.That(progress.IsMergeLevelCompleted(0), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        private static int VisibleTiles() => Object.FindObjectsByType<Button>()
            .Count(button => button.name.StartsWith("Merge tile "));

        private static Button ButtonNamed(string name) =>
            Object.FindObjectsByType<Button>().Single(button => button.name == name);

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class SilentAudio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}

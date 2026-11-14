using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class LinkedConstructionServerTests : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            // The project's Bootstrap override must not replace the scene created by the test runner.
            var previous = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
            UnityEditor.SessionState.SetString("ConstructionServerTests.StartScene", UnityEditor.AssetDatabase.GetAssetPath(previous));
            string testScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(testScene);
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            string previous = UnityEditor.SessionState.GetString("ConstructionServerTests.StartScene", "");
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(previous);
            UnityEditor.SessionState.EraseString("ConstructionServerTests.StartScene");
#endif
        }

        [UnityTest]
        [Explicit("Requires an isolated AlgoVenture backend and disposable database at 127.0.0.1:18081.")]
        public IEnumerator AcceptedConstructionProofUnlocksNextForAllThreeStages()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var account = new GameAccountService("http://127.0.0.1:18081", directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            bool previousBackground = Application.runInBackground;
            GameObject canvas = null;
            try
            {
                Application.runInBackground = true;
                var signIn = SignInAsync(services, account);
                yield return WaitFor(() => signIn.IsCompleted, "Test account sign-in");
                signIn.GetAwaiter().GetResult();
                services.Progress.SetSoundEnabled(false);

                canvas = new GameObject("Construction server verification", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var screen = new GameObject("Construction", typeof(RectTransform));
                var rect = screen.GetComponent<RectTransform>();
                rect.SetParent(canvas.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                yield return null;
                var lesson = screen.AddComponent<LinkedConstructionLesson>();
                var font = TMP_Settings.defaultFontAsset;
                lesson.Open(services, new LessonLaunch("linked-list", "Construction", LearningMode.Challenge),
                    font, font, null, null, () => { });

                // Replay while requests are pending: an earlier stage response must not replace the current attempt.
                var begin = typeof(LinkedConstructionLesson).GetMethod("Begin", BindingFlags.Instance | BindingFlags.NonPublic);
                begin.Invoke(lesson, new object[] { 2, false });
                begin.Invoke(lesson, new object[] { 1, false });
                var attempts = new System.Collections.Generic.HashSet<Guid>();
                for (int stage = 1; stage <= 3; stage++)
                {
                    yield return WaitFor(() => !Get<bool>(lesson, "_loadingChallenge"), "Server-issued stage " + stage, lesson);
                    Assert.That(Get<bool>(lesson, "_timeout"), Is.False, "Challenge loading failed");
                    Assert.That(Get<LinkedConstruction>(lesson, "_round").Stage, Is.EqualTo(stage));
                    Assert.That(attempts.Add(Get<Guid>(lesson, "_attempt")), Is.True, "Each stage needs its own issued attempt");
                    Assert.That(Get<Guid>(lesson, "_attempt"), Is.Not.EqualTo(Guid.Empty));
                    var targets = Get<IEnumerable>(lesson, "_targets").Cast<object>().ToArray();
                    foreach (LinkedConcept concept in Enum.GetValues(typeof(LinkedConcept)))
                    {
                        if (stage != 1 && concept == LinkedConcept.Node) continue;
                        int index = stage != 1 && concept == LinkedConcept.Data ? stage + 2 : 0;
                        object target = targets.Single(item => Get<LinkedConcept>(item, "Concept") == concept && Get<int>(item, "Index") == index);
                        if (stage != 1) Get<Button[]>(lesson, "_tags")[(int)concept - 1].onClick.Invoke();
                        Get<Button>(target, "Button").onClick.Invoke();
                    }
                    Assert.That(Get<LinkedConstruction>(lesson, "_round").Finished, Is.True);
                    int completedStage = stage;
                    yield return WaitFor(() => services.Progress.IsLinkedConstructionStageCompleted(completedStage),
                        "Accepted completion for stage " + stage, lesson);
                    var next = Get<Button>(Get<object>(lesson, "_result"), "_next");
                    if (stage < 3)
                    {
                        Assert.That(next.gameObject.activeSelf, Is.True);
                        Assert.That(next.interactable, Is.True, account.SyncStatus);
                        next.onClick.Invoke();
                        Assert.That(Get<LinkedConstruction>(lesson, "_round").Stage, Is.EqualTo(stage + 1));
                    }
                    else
                    {
                        Assert.That(services.Progress.IsCompleted("linked-list"), Is.True);
                        Assert.That(next.gameObject.activeSelf, Is.False);
                    }
                }
                var refresh = account.SyncAsync(refresh: true);
                yield return WaitFor(() => refresh.IsCompleted, "Progress refresh", lesson);
                refresh.GetAwaiter().GetResult();
                Assert.That(services.Progress.IsCompleted("linked-list"), Is.True);
            }
            finally
            {
                if (canvas) UnityEngine.Object.DestroyImmediate(canvas);
                Application.runInBackground = previousBackground;
                string ownedRoot = Path.GetFullPath(directory);
                string expectedPrefix = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "av-test-");
                if (ownedRoot.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(ownedRoot))
                    Directory.Delete(ownedRoot, true);
            }
        }

        private static async Task SignInAsync(ApplicationServices services, GameAccountService account)
        {
            string suffix = Guid.NewGuid().ToString("N");
            var session = await account.RegisterAsync("Construction QA", "construction-" + suffix + "@example.test",
                "Construction-QA!" + suffix, CancellationToken.None);
            await services.SignInAsync(session, CancellationToken.None);
        }

        private static IEnumerator WaitFor(Func<bool> ready, string operation, LinkedConstructionLesson lesson = null)
        {
            float deadline = Time.realtimeSinceStartup + 25;
            while (!ready())
            {
                if (lesson) lesson.SendMessage("OnApplicationFocus", true);
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), operation + " timed out");
                yield return null;
            }
            if (lesson) lesson.SendMessage("OnApplicationFocus", true);
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(owner);

        private sealed class MemoryStore : IProgressStore
        {
            private ProgressSnapshot _snapshot = new();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }

        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }

        private sealed class Audio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}

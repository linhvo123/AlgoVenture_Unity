using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
#if UNITY_EDITOR
using AlgoVenture.App;
#endif
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class LinkedConstructionServerTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string EntryScene = "Assets/_AlgoVenture/Features/Entry/Scenes/01_Entry.unity";
        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private string _roleDirectory;
        private bool _roleOriginalBackground;
        private GameObject _roleListener;

        [UnityTearDown]
        public IEnumerator ResetRoleFixture()
        {
            if (_roleDirectory == null) yield break;
            Application.runInBackground = _roleOriginalBackground;
            if (_roleListener) UnityEngine.Object.Destroy(_roleListener);
            var directory = _roleDirectory;
            _roleDirectory = null;
            yield return null;
            DeleteTestDirectory(directory);
        }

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
                    CompleteStage(lesson, stage);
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
                DeleteTestDirectory(directory);
            }
        }

        [UnityTest]
        [Explicit("Requires ALGOVENTURE_UNITY_ROLES_FIXTURE and an isolated Backend with a disposable database.")]
        public IEnumerator AllActiveRolesCanSignInAndPlayAndLearnerRestoresProgress()
        {
            var fixturePath = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_ROLES_FIXTURE");
            Assert.That(fixturePath, Is.Not.Null.And.Not.Empty);
            var fixture = JsonUtility.FromJson<RoleFixture>(File.ReadAllText(fixturePath));
            Assert.That(Uri.TryCreate(fixture.baseUrl, UriKind.Absolute, out var endpoint) && endpoint.IsLoopback, Is.True);
            // Keep room for the server hash, account ID and pending filename on Windows.
            _roleDirectory = Path.Combine(Path.GetTempPath(), "av-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            _roleOriginalBackground = Application.runInBackground;
            _roleListener = new GameObject("Role verification audio listener", typeof(AudioListener));
            UnityEngine.Object.DontDestroyOnLoad(_roleListener);
            Application.runInBackground = true;
            string backendUrl = fixture.baseUrl;
#if UNITY_EDITOR
            backendUrl = ReadFixtureBackendUrl(endpoint.Port);
            Assert.That(backendUrl, Is.EqualTo(fixture.baseUrl));
#endif
            foreach (var (role, email) in new[]
            {
                ("ADMIN", fixture.admin), ("INSTRUCTOR", fixture.instructor), ("LEARNER", fixture.learner)
            })
            {
                var account = new GameAccountService(backendUrl, Path.Combine(_roleDirectory, role));
                var navigation = new Navigation();
                var services = new ApplicationServices(new ProgressService(new MemoryStore()), navigation, account, new Audio());
                yield return SignInThroughEntry(services, navigation, email, fixture.password, role);
                Assert.That(account.CanJoinClassrooms, Is.EqualTo(role == "LEARNER"), role);
                Assert.That(services.Progress.CanPlayLesson("linked-list", Array.Empty<string>()), Is.True, role);
                Assert.That(services.Progress.IsLinkedConstructionStageCompleted(1), Is.False, role);

                services.SelectLesson("linked-list", "Linked List Construction", LearningMode.Challenge);
                yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
                var entry = UnityEngine.Object.FindAnyObjectByType<LearningSceneEntry>();
                Assert.That(entry, Is.Not.Null);
                entry.Initialize(services);
                var lesson = entry.GetComponentInChildren<LinkedConstructionLesson>(true);
                Assert.That(lesson, Is.Not.Null, role);

                for (int stage = 1; stage <= 3; stage++)
                {
                    yield return WaitFor(() => !Get<bool>(lesson, "_loadingChallenge"), $"{role} challenge {stage}", lesson);
                    Assert.That(Get<bool>(lesson, "_timeout"), Is.False, role);
                    Assert.That(Get<Guid>(lesson, "_attempt"), Is.Not.EqualTo(Guid.Empty), role);
                    Assert.That(Get<LinkedConstruction>(lesson, "_round").Stage, Is.EqualTo(stage), role);
                    CompleteStage(lesson, stage);
                    int completedStage = stage;
                    yield return WaitFor(() => services.Progress.IsLinkedConstructionStageCompleted(completedStage),
                        $"{role} completion {stage}", lesson);
                    if (stage < 3) Click(Get<Button>(Get<object>(lesson, "_result"), "_next"));
                }

                Assert.That(services.Progress.IsCompleted("linked-list"), Is.True, role);
                var signOut = services.SignOutAsync();
                yield return WaitFor(() => signOut.IsCompleted, $"{role} sign-out");
                signOut.GetAwaiter().GetResult();
                Assert.That(account.IsSignedIn, Is.False, role);
                Debug.Log($"{role} signed in via Entry and completed all three linked-list stages using the lesson buttons.");
            }

            var freshAccount = new GameAccountService(backendUrl, Path.Combine(_roleDirectory, "fresh-learner"));
            var freshNavigation = new Navigation();
            var freshServices = new ApplicationServices(new ProgressService(new MemoryStore()), freshNavigation,
                freshAccount, new Audio());
            yield return SignInThroughEntry(freshServices, freshNavigation, fixture.learner, fixture.password, "LEARNER");
            Assert.That(freshServices.Progress.IsCompleted("linked-list"), Is.True);
            for (int stage = 1; stage <= 3; stage++)
                Assert.That(freshServices.Progress.IsLinkedConstructionStageCompleted(stage), Is.True);
            var close = freshServices.SignOutAsync();
            yield return WaitFor(() => close.IsCompleted, "Fresh learner sign-out");
            close.GetAwaiter().GetResult();

            var suspended = new GameAccountService(backendUrl, Path.Combine(_roleDirectory, "suspended"));
            var denied = suspended.LoginAsync(fixture.suspended, fixture.password, CancellationToken.None);
            yield return WaitFor(() => denied.IsCompleted, "Suspended login response");
            var error = Assert.Throws<GameServiceException>(() => denied.GetAwaiter().GetResult());
            Assert.That(error.StatusCode, Is.EqualTo(403));
            Assert.That(suspended.IsSignedIn, Is.False);
        }

#if UNITY_EDITOR
        private string ReadFixtureBackendUrl(int backendPort)
        {
            string backend = Path.Combine(_roleDirectory, "Backend");
            string assets = Path.Combine(_roleDirectory, "Unity", "AlgoVenture_Unity", "Assets");
            Directory.CreateDirectory(backend);
            Directory.CreateDirectory(assets);
            File.WriteAllText(Path.Combine(backend, ".env"), $"PORT={backendPort}\n");

            string previousUrl = Environment.GetEnvironmentVariable("BACKEND_URL");
            string previousPort = Environment.GetEnvironmentVariable("PORT");
            try
            {
                Environment.SetEnvironmentVariable("BACKEND_URL", null);
                Environment.SetEnvironmentVariable("PORT", null);
                return AppConfig.ReadSharedBackendUrl(assets);
            }
            finally
            {
                Environment.SetEnvironmentVariable("BACKEND_URL", previousUrl);
                Environment.SetEnvironmentVariable("PORT", previousPort);
            }
        }
#endif

        private static IEnumerator SignInThroughEntry(ApplicationServices services, Navigation navigation,
            string email, string password, string role)
        {
            yield return SceneManager.LoadSceneAsync(EntryScene, LoadSceneMode.Single);
            var entry = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .OfType<ISceneEntryPoint>().Single();
            entry.Initialize(services);
            Click(Get<Button>(entry, "loginButton"));
            yield return null;
            var form = Get<MonoBehaviour>(entry, "login");
            Get<TMP_InputField>(form, "email").text = email;
            Get<TMP_InputField>(form, "password").text = password;
            Click(Get<Button>(form, "submit"));
            yield return WaitFor(() => services.Account.IsSignedIn && navigation.LastScene == AppScene.WorldMap,
                role + " login and world-map navigation");
            Assert.That(Get<AuthSession>(services.Account, "_session").Role, Is.EqualTo(role));
        }

        private static void CompleteStage(LinkedConstructionLesson lesson, int stage)
        {
            var targets = Get<IEnumerable>(lesson, "_targets").Cast<object>().ToArray();
            foreach (LinkedConcept concept in Enum.GetValues(typeof(LinkedConcept)))
            {
                if (stage != 1 && concept == LinkedConcept.Node) continue;
                int index = stage != 1 && concept == LinkedConcept.Data ? stage + 2 : 0;
                object target = targets.Single(item => Get<LinkedConcept>(item, "Concept") == concept && Get<int>(item, "Index") == index);
                if (stage != 1) Click(Get<Button[]>(lesson, "_tags")[(int)concept - 1]);
                Click(Get<Button>(target, "Button"));
            }
            Assert.That(Get<LinkedConstruction>(lesson, "_round").Finished, Is.True);
        }

        private static void Click(Button button)
        {
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, button.name);
            button.onClick.Invoke();
        }

        private static void DeleteTestDirectory(string directory)
        {
            string ownedRoot = Path.GetFullPath(directory);
            string expectedPrefix = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "av-test-");
            if (ownedRoot.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(ownedRoot))
                Directory.Delete(ownedRoot, true);
        }

        [Serializable]
        private sealed class RoleFixture
        {
            public string baseUrl, password, admin, instructor, learner, suspended;
        }

        private static async Task SignInAsync(ApplicationServices services, GameAccountService account)
        {
            string suffix = Guid.NewGuid().ToString("N");
            var session = await account.RegisterAsync("Construction QA", "construction-" + suffix + "@example.test",
                "Construction-QA1!" + suffix, CancellationToken.None);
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
            public AppScene? LastScene { get; private set; }

            public Task NavigateAsync(AppScene scene)
            {
                LastScene = scene;
                return Task.CompletedTask;
            }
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

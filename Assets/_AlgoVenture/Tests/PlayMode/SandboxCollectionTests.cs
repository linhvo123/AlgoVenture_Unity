using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class SandboxCollectionTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type ScreenType = typeof(WorldMapFlow).Assembly.GetType(
            "AlgoVenture.Features.WorldMap.SandboxScreen");
        private static readonly (string Id, string Input, string Correct, string Wrong)[] Cases =
        {
            ("stack", "1, -2", "-2,1", "1,-2"),
            ("queue", "dequeue; enqueue -2\nfront, enqueue 4, dequeue", "-2", "4")
        };

        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        [UnityTest]
        public IEnumerator GuestsGradeBothSequencesWithoutAReachableServer()
        {
            var services = Services(new GameAccountService("http://127.0.0.1:1", TestDirectory()));
            var canvas = Canvas();
            try {
                yield return null;
                var screen = Open(canvas.transform, services);
                foreach (var exercise in Cases) {
                    SelectChallenge(screen, exercise.Id, exercise.Input);
                    Assert.That(Check(screen, exercise.Wrong).interactable, Is.True);
                    Assert.That(Field<string>(screen, "_feedbackText"), Is.EqualTo("Chưa đúng."));
                    Assert.That(Check(screen, exercise.Correct).interactable, Is.True);
                    Assert.That(Field<string>(screen, "_feedbackText"), Is.EqualTo("Chính xác!"));
                    Assert.That(Field<HashSet<int>>(screen, "_solved"), Does.Contain(0));
                }
                Assert.That(services.Account.IsSignedIn, Is.False);
            } finally {
                UnityEngine.Object.Destroy(canvas);
            }
        }

        [UnityTest, Explicit("Requires the disposable test backend at 127.0.0.1:18081.")]
        public IEnumerator SignedInLearnerChecksBothSequencesWithoutChangingProgress()
        {
            string directory = TestDirectory();
            var account = new GameAccountService("http://127.0.0.1:18081", directory);
            var services = Services(account);
            var canvas = Canvas();
            try {
                string suffix = Guid.NewGuid().ToString("N");
                string email = "sandbox-" + suffix + "@example.test", password = "Sandbox-QA!" + suffix;
                var register = account.RegisterAsync("Sandbox QA", email, password, CancellationToken.None);
                yield return WaitFor(register, "Registration");
                yield return WaitFor(SignIn(services, email, password), "Sign in");

                var screen = Open(canvas.transform, services);
                foreach (var exercise in Cases) {
                    SelectChallenge(screen, exercise.Id, exercise.Input);
                    foreach (var attempt in new[] { (Answer: exercise.Wrong, Correct: false), (Answer: exercise.Correct, Correct: true) }) {
                        Check(screen, attempt.Answer);
                        Assert.That(Field<CancellationTokenSource>(screen, "_grading"), Is.Not.Null);
                        Assert.That(Button(screen, "Kiểm tra").interactable, Is.False);
                        yield return WaitForGrade(screen);
                        Assert.That(Field<bool>(screen, "_correct"), Is.EqualTo(attempt.Correct), Field<string>(screen, "_feedbackText"));
                    }

                    Button(screen, "Câu tiếp").onClick.Invoke();
                    Button(screen, "Độ phức tạp O(1)").onClick.Invoke();
                    Button(screen, "Kiểm tra").onClick.Invoke();
                    Assert.That(Field<CancellationTokenSource>(screen, "_grading"), Is.Not.Null);
                    yield return WaitForGrade(screen);
                    Assert.That(Field<HashSet<int>>(screen, "_solved"), Is.EquivalentTo(new[] { 0, 1 }));
                }

                yield return WaitFor(services.SignOutAsync(), "Sign out");
                yield return WaitFor(SignIn(services, email, password), "Sign in again");
                foreach (string lesson in new[] { "stack", "stack-push", "stack-pop", "stack-peek",
                    "queue", "queue-enqueue", "queue-dequeue", "queue-peek" }) {
                    Assert.That(services.Progress.IsCompleted(lesson), Is.False, lesson);
                }
            } finally {
                UnityEngine.Object.Destroy(canvas);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static async Task SignIn(ApplicationServices services, string email, string password)
        {
            var session = await services.Account.LoginAsync(email, password, CancellationToken.None);
            Assert.That(session.Role, Is.EqualTo("LEARNER"));
            await services.SignInAsync(session, CancellationToken.None);
        }

        private static IEnumerator WaitFor(Task task, string label)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(task.IsCompleted, Is.True, label);
            task.GetAwaiter().GetResult();
        }

        private static IEnumerator WaitForGrade(MonoBehaviour screen)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (Field<CancellationTokenSource>(screen, "_grading") != null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(Field<CancellationTokenSource>(screen, "_grading"), Is.Null, "Sandbox grading did not finish.");
        }

        private static string TestDirectory() => Path.Combine(Path.GetTempPath(), "av-sandbox-" + Guid.NewGuid().ToString("N"));
        private static ApplicationServices Services(GameAccountService account) =>
            new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());

        private static GameObject Canvas()
        {
            var canvas = new GameObject("Sandbox test", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(AudioListener));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            return canvas;
        }

        private static MonoBehaviour Open(Transform parent, ApplicationServices services)
        {
            var font = TMP_Settings.defaultFontAsset;
            var screen = (MonoBehaviour)ScreenType.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { parent, services, font, font, (Action)(() => { }) });
            ScreenType.GetMethod("Show", Instance).Invoke(screen, null);
            return screen;
        }

        private static void SelectChallenge(MonoBehaviour screen, string id, string input)
        {
            Field<Dictionary<string, string>>(screen, "_inputs")[id] = input;
            ScreenType.GetMethod("OpenSettings", Instance).Invoke(screen, null);
            ScreenType.GetField("_draftMode", Instance).SetValue(screen, "challenge");
            ScreenType.GetField("_draftAlgorithm", Instance).SetValue(screen, id);
            Button(screen, "Áp dụng").onClick.Invoke();
        }

        private static Button Check(MonoBehaviour screen, string answer)
        {
            Field<TMP_InputField>(screen, "_answer").text = answer;
            var button = Button(screen, "Kiểm tra");
            button.onClick.Invoke();
            return Button(screen, "Kiểm tra");
        }

        private static Button Button(MonoBehaviour screen, string name) =>
            screen.GetComponentsInChildren<Button>().Single(button => button.name == name);

        private static T Field<T>(MonoBehaviour screen, string name) => (T)ScreenType.GetField(name, Instance).GetValue(screen);

        private sealed class MemoryStore : IProgressStore
        {
            private ProgressSnapshot _data = new ProgressSnapshot();
            public ProgressSnapshot Load() => _data.Copy();
            public void Save(ProgressSnapshot data) => _data = data.Copy();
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

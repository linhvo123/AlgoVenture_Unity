using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Entry;
using AlgoVenture.Features.Learning;
using Newtonsoft.Json.Linq;
using TMPro;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Persistence;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class AccountVerificationTests
    {
#if UNITY_EDITOR
        [TestCase("login", "LoginPanel")]
        [TestCase("register", "RegisterPanel")]
        public void PortraitAuthFormsShowTheFullLogoAboveTheHeading(string screen, string panel)
        {
            const string path = "Assets/_AlgoVenture/Features/Entry/Prefabs/PF_EntryScreen.prefab";
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var viewport = new GameObject("Portrait viewport", typeof(RectTransform));
            try
            {
                var viewportRect = (RectTransform)viewport.transform;
                viewportRect.sizeDelta = new Vector2(390, 740);
                var entry = UnityEngine.Object.Instantiate(prefab, viewportRect, false);
                var form = entry.transform.Find($"Screen_{screen}/FormStage");
                form.parent.gameObject.SetActive(true);
                form.GetComponent<AlgoVenture.UI.ReferenceStage>().Refresh(force: true);

                var logo = form.Find("PortraitBrandLogo").GetComponent<Image>();
                var heading = (RectTransform)form.Find($"{panel}/HeadingPlate");
                Assert.That(logo.gameObject.activeInHierarchy && logo.preserveAspect, Is.True);
                Assert.That(logo.sprite, Is.SameAs(form.Find("BrandLogo").GetComponent<Image>().sprite));

                var viewportCorners = new Vector3[4];
                var logoCorners = new Vector3[4];
                var headingCorners = new Vector3[4];
                viewportRect.GetWorldCorners(viewportCorners);
                logo.rectTransform.GetWorldCorners(logoCorners);
                heading.GetWorldCorners(headingCorners);
                Assert.That(logoCorners.Min(corner => corner.y), Is.GreaterThan(headingCorners.Max(corner => corner.y)));
                Assert.That(logoCorners.Max(corner => corner.y), Is.LessThan(viewportCorners[1].y));
                Assert.That(logoCorners.Min(corner => corner.x), Is.GreaterThan(viewportCorners[0].x));
                Assert.That(logoCorners.Max(corner => corner.x), Is.LessThan(viewportCorners[2].x));
            }
            finally { UnityEngine.Object.DestroyImmediate(viewport); }
        }

        [Test]
        public void VerificationBackUsesTheRegistrationReturnActionAndResetsForPasswordRecovery()
        {
            var viewport = new GameObject("Entry viewport", typeof(RectTransform), typeof(Canvas));
            try
            {
                var viewportRect = (RectTransform)viewport.transform;
                viewportRect.sizeDelta = new Vector2(390, 740);
                var loginPanel = (RectTransform)Screen(viewportRect, "Sign in").transform;
                var account = new GameAccountService(null, Path.GetTempPath());
                var services = new ApplicationServices(new ProgressService(new MemoryProgress()),
                    new GuestNavigation(), account, new GuestAudio());
                string destination = null;
                var type = typeof(EntryFlow).Assembly.GetType("AlgoVenture.Features.Entry.AccountVerificationView", true);
                var verification = (MonoBehaviour)type.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { loginPanel, TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset,
                        services, account, (Action<string>)(_ => destination = "login") });
                Action goHome = () => destination = "home";
                Call(verification, "OpenRegistration", goHome);
                AssertBack("Về trang chủ", "home");

                Call(verification, "OpenRegistration", (Action)null);
                type.GetField("_challenge", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(verification,
                    new EmailChallenge { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) });
                Call(verification, "Show", Enum.Parse(type.GetNestedType("Step", BindingFlags.NonPublic), "RegistrationOtp"));
                Assert.That(Field<TMP_Text>(verification, "_description").gameObject.activeSelf, Is.False);
                Assert.That(Field<TMP_InputField>(verification, "_otp").gameObject.activeInHierarchy, Is.True);
                AssertBack("Về đăng nhập", "login");

                Call(verification, "OpenRegistration", goHome);
                Call(verification, "OpenReset", "");
                Assert.That(Field<TMP_Text>(verification, "_description").gameObject.activeSelf, Is.True);
                AssertBack("Về đăng nhập", "login");

                void AssertBack(string label, string expectedDestination)
                {
                    destination = null;
                    Assert.That(verification.gameObject.activeInHierarchy, Is.True);
                    Assert.That(Field<TMP_Text>(verification, "_backText").text, Is.EqualTo(label));
                    Field<Button>(verification, "_back").onClick.Invoke();
                    Assert.That(destination, Is.EqualTo(expectedDestination));
                    Assert.That(verification.gameObject.activeSelf, Is.False);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(viewport); }
        }
#endif

        [Test]
        public void VerifiedRegistrationAndOtpRulesRemainCompatible()
        {
            Assert.That(AccountValidator.ValidateOtp("012345"), Is.Null);
            Assert.That(AccountValidator.ValidateOtp("01234"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateOtp("１２３４５６"), Is.Not.Null);
            Assert.That(AccountValidator.ValidateNewPassword("123456789", "123456789"), Is.Not.Null);
            string atLimit = "A1!a" + new string('é', 34);
            string overLimit = atLimit + "é";
            Assert.That(AccountValidator.ValidateNewPassword(atLimit, atLimit), Is.Null);
            Assert.That(AccountValidator.ValidateNewPassword(overLimit, overLimit), Does.Contain("72 byte"));
            Assert.That(AccountValidator.ValidateNewPassword("LongPassword1!", "Mismatch"), Does.Contain("chưa khớp"));
        }

        [TestCase("identifierProvided: Hãy nhập một email hoặc tên đăng nhập.", "Hãy nhập một email hoặc tên đăng nhập.")]
        [TestCase("Dữ liệu không hợp lệ.", "Dữ liệu không hợp lệ.")]
        public void ServerValidationUsesTheMessageWithoutAnInternalFieldName(string message, string expected)
        {
            var type = typeof(GameAccountService);
            var payload = new JObject
            {
                ["Message"] = message,
                ["Errors"] = new JObject { ["identifierProvided"] = "Hãy nhập một email hoặc tên đăng nhập." }
            };
            var error = payload.ToObject(type.GetNestedType("ApiError", BindingFlags.NonPublic));
            var normalize = type.GetMethod("ErrorMessage", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(normalize.Invoke(null, new[] { error }), Is.EqualTo(expected));
        }

        [UnityTest]
        public IEnumerator RealBackendRegistersResetsAndReopensTheSameAccountProgress()
        {
            string api = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_API");
            string mailDirectory = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_MAIL");
            if (string.IsNullOrEmpty(api) || string.IsNullOrEmpty(mailDirectory))
                Assert.Ignore("Set the isolated Backend URL and SMTP fixture directory to run this integration test.");

            string save = Path.Combine(Path.GetTempPath(), "AlgoVenture-Unity-Test-" + Guid.NewGuid().ToString("N"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var run = VerifyAsync(api, mailDirectory, save, timeout.Token);
            try
            {
                while (!run.IsCompleted) yield return null;
                run.GetAwaiter().GetResult();
            }
            finally
            {
                timeout.Cancel();
                if (Directory.Exists(save)) Directory.Delete(save, true);
            }
        }

        [UnityTest]
        public IEnumerator GuestBubbleProgressAndLogsOnlyFollowNewRegistration()
        {
            string api = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_API");
            string mailbox = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_TEST_MAIL");
            if (string.IsNullOrEmpty(api) || string.IsNullOrEmpty(mailbox))
                Assert.Ignore("Set the isolated Backend URL and SMTP fixture directory.");

            string save = Path.Combine(Path.GetTempPath(), "av-guest-" + Guid.NewGuid().ToString("N"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var token = timeout.Token;
            var account = new GameAccountService(api, save);
            var guestStore = new JsonProgressStore(Path.Combine(save, "guest-progress.json"));
            var services = new ApplicationServices(new ProgressService(guestStore), new GuestNavigation(), account, new GuestAudio());
            var canvas = new GameObject("Guest Bubble verification", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            const string password = "Guest-Bubble-Test-42!";
            string oldEmail = "av-old-" + Guid.NewGuid().ToString("N") + "@example.test";
            string newEmail = "av-new-" + Guid.NewGuid().ToString("N") + "@example.test";
            bool background = Application.runInBackground;
            try
            {
                Application.runInBackground = true;
                var oldSignup = SignUpFixture(account, mailbox, oldEmail, password, token);
                while (!oldSignup.IsCompleted) yield return null;
                oldSignup.GetAwaiter().GetResult();
                var oldLogin = SignInFixture(account, services, oldEmail, password, token);
                while (!oldLogin.IsCompleted) yield return null;
                AuthSession existing = oldLogin.GetAwaiter().GetResult();
                // Create independent account progress before the guest trial.
                services.Progress.CompleteBubbleLevel(0, recordGuestPractice: false);
                var logout = services.SignOutAsync();
                while (!logout.IsCompleted) yield return null;
                logout.GetAwaiter().GetResult();

                var refresh = account.RefreshLessonRulesAsync(services.GuestProgress, token);
                while (!refresh.IsCompleted) yield return null;
                refresh.GetAwaiter().GetResult();
                services.GuestProgress.SetGuestName("Khách Bubble");
                services.GuestProgress.SetSoundEnabled(false);
                string fixtureTimes = Environment.GetEnvironmentVariable("ALGOVENTURE_UNITY_EXPECT_BUBBLE_TIMES");
                int[] limits = Enumerable.Range(0, 3).Select(level => services.GuestProgress.LessonTimeLimit("bubble", 300, level)).ToArray();
                if (!string.IsNullOrEmpty(fixtureTimes))
                    Assert.That(limits, Is.EqualTo(fixtureTimes.Split(',').Select(int.Parse).ToArray()));
                var screen = Screen(canvas.transform, "Bubble guest");
                var entry = screen.AddComponent<LearningSceneEntry>();
                LessonMember.Set(entry, "bubbleHeading", TMP_Settings.defaultFontAsset);
                LessonMember.Set(entry, "bubbleBody", TMP_Settings.defaultFontAsset);
                services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge);
                entry.Initialize(services);
                yield return null;
                var bubble = entry.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == "BubbleLesson");
                Assert.That(Field<int>(bubble, "_level"), Is.Zero);
                Assert.That(Field<float>(bubble, "_timeLimit"), Is.EqualTo(limits[0]));
                Guid easy = PlayBubble(bubble);
                Assert.That(services.Progress.NextBubbleLevel, Is.EqualTo(1));
                bubble.GetComponentsInChildren<Button>().Single(button => button.name == "Tăng độ khó").onClick.Invoke();
                yield return null;
                Assert.That(Field<int>(bubble, "_level"), Is.EqualTo(1));
                Assert.That(Field<float>(bubble, "_timeLimit"), Is.EqualTo(limits[1]));
                Guid medium = PlayBubble(bubble);
                Assert.That(services.Progress.NextBubbleLevel, Is.EqualTo(2));
                var trial = new ProgressService(guestStore).GuestBubbleTrialForRegistration();
                Assert.That(trial.CompletedLevels, Is.EqualTo(3));
                string archived = Path.Combine(save, "guest-bubble", trial.Id.ToString("D"));
                Assert.That(Directory.GetFiles(archived, "*.guest-bubble.pending.json").Length, Is.EqualTo(2));
                UnityEngine.Object.Destroy(screen);
                yield return null;

                var existingLogin = SignInFixture(account, services, oldEmail, password, token);
                while (!existingLogin.IsCompleted) yield return null;
                Assert.That(existingLogin.GetAwaiter().GetResult().UserId, Is.EqualTo(existing.UserId));
                Assert.That(services.Progress.NextBubbleLevel, Is.EqualTo(1));
                Assert.That(account.RegisteredGuestTrialId, Is.Null);
                var sync = account.SyncAsync();
                while (!sync.IsCompleted) yield return null;
                sync.GetAwaiter().GetResult();
                yield return CheckLearningLog(api, existing, easy, false);
                yield return CheckLearningLog(api, existing, medium, false);
                Assert.That(Directory.GetFiles(archived, "*.guest-bubble.pending.json").Length, Is.EqualTo(2));
                logout = services.SignOutAsync();
                while (!logout.IsCompleted) yield return null;
                logout.GetAwaiter().GetResult();
                Assert.That(services.Progress.NextBubbleLevel, Is.EqualTo(2));

                var loginPanel = (RectTransform)Screen(canvas.transform, "Sign in").transform;
                string notice = null;
                var registrationType = typeof(EntryFlow).Assembly.GetType("AlgoVenture.Features.Entry.AccountVerificationView", true);
                var registration = registrationType.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { loginPanel, TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset,
                        services, account, (Action<string>)(message => notice = message) });
                Call(registration, "OpenRegistration", (Action)null);
                Field<TMP_InputField>(registration, "_email").text = newEmail;
                Field<Button>(registration, "_submit").onClick.Invoke();
                var readOtp = ReadOtpAsync(mailbox, newEmail, token);
                while (!readOtp.IsCompleted || Field<bool>(registration, "_busy"))
                {
                    token.ThrowIfCancellationRequested();
                    yield return null;
                }
                Assert.That(Field<TMP_InputField>(registration, "_name").text, Is.EqualTo("Khách Bubble"));
                Assert.That(Field<TMP_Text>(registration, "_description").gameObject.activeSelf, Is.False);
                Assert.That(Field<TMP_InputField>(registration, "_otp").gameObject.activeInHierarchy, Is.True);
                Field<TMP_InputField>(registration, "_name").text = "Learner Bubble QA";
                Field<TMP_InputField>(registration, "_otp").text = readOtp.GetAwaiter().GetResult();
                Field<TMP_InputField>(registration, "_password").text = password;
                Field<TMP_InputField>(registration, "_confirmation").text = password;
                Field<Button>(registration, "_submit").onClick.Invoke();
                while (Field<bool>(registration, "_busy")) yield return null;
                Assert.That(notice, Does.Contain("Đã xác thực"), Field<TMP_Text>(registration, "_notice").text);

                var newLogin = SignInFixture(account, services, newEmail, password, token);
                while (!newLogin.IsCompleted) yield return null;
                AuthSession learner = newLogin.GetAwaiter().GetResult();
                Assert.That(learner.DisplayName, Is.EqualTo("Learner Bubble QA"));
                Assert.That(learner.UserId, Is.Not.EqualTo(existing.UserId));
                Assert.That(services.Progress.IsBubbleLevelCompleted(0), Is.True);
                Assert.That(services.Progress.IsBubbleLevelCompleted(1), Is.True);
                Assert.That(services.Progress.HasMapLessonAccess("selection"), Is.True);
                Assert.That(services.Progress.NextBubbleLevel, Is.EqualTo(2));
                Assert.That(account.RegisteredGuestTrialId, Is.EqualTo(trial.Id));
                while (Directory.Exists(archived) && Directory.GetFiles(archived, "*.guest-bubble.pending.json").Any())
                {
                    token.ThrowIfCancellationRequested();
                    yield return null;
                }
                yield return CheckLearningLog(api, learner, easy, true);
                yield return CheckLearningLog(api, learner, medium, true);

                var challengeScreen = Screen(canvas.transform, "Bubble learner");
                var hard = AllLessonsServerTests.Open(challengeScreen, "bubble", services);
                while (Field<bool>(hard, "_waitingForChallenge"))
                {
                    token.ThrowIfCancellationRequested();
                    yield return null;
                }
                Assert.That(Field<int>(hard, "_level"), Is.EqualTo(2));
                Assert.That(Field<float>(hard, "_timeLimit"), Is.EqualTo(limits[2]));
                Assert.That(Field<BubbleAttempt>(hard, "_attempt").ServerIssuedDifficulty, Is.True);
                // Each incorrect swap is scored from the original clock and the fifth ends the attempt.
                var model = Field<BubbleSort>(hard, "_model");
                var attempt = Field<BubbleAttempt>(hard, "_attempt");
                for (int error = 1; error <= 5; error++)
                {
                    Call(hard, "Move", model.Items[0].Id, model.Pair == 0 ? 2 : 1, "keyboard");
                    if (error < 5) Call(hard, "UpdateFlight", 2f);
                }
                Assert.That(model.Mistakes, Is.EqualTo(5));
                Assert.That(Field<bool>(hard, "_timedOut"), Is.True);
                Assert.That(attempt.Log.Events.Last().Kind, Is.EqualTo("timed_out"));
                Assert.That(attempt.Log.Events.Last().ElapsedMs, Is.LessThan(10000));
                sync = account.SyncAsync();
                while (!sync.IsCompleted) yield return null;
                sync.GetAwaiter().GetResult();
                yield return CheckLearningLog(api, learner, Guid.Parse(attempt.ClientAttemptId), true, false);
            }
            finally
            {
                Application.runInBackground = background;
                UnityEngine.Object.DestroyImmediate(canvas);
                if (Directory.Exists(save)) Directory.Delete(save, true);
            }
        }

        private static Guid PlayBubble(MonoBehaviour lesson)
        {
            var model = Field<BubbleSort>(lesson, "_model");
            var attempt = Field<BubbleAttempt>(lesson, "_attempt");
            Assert.That(model.Finished, Is.False);
            while (!model.Finished)
            {
                int swaps = model.Swaps;
                Call(lesson, "Move", model.Items[model.Pair].Id, model.Pair + 1, "mouse");
                Assert.That(model.Swaps, Is.EqualTo(swaps + 1));
                Call(lesson, "UpdateFlight", 2f);
            }
            Call(lesson, "ShowResult");
            return Guid.Parse(attempt.ClientAttemptId);
        }

        private static IEnumerator CheckLearningLog(string api, AuthSession session, Guid id, bool exists, bool imported = true)
        {
            using var request = UnityWebRequest.Get($"{api.TrimEnd('/')}/api/game/me/learning-attempts/{id:D}");
            request.SetRequestHeader("Authorization", "Bearer " + session.AccessToken);
            request.timeout = 10;
            yield return request.SendWebRequest();
            if (!exists)
            {
                Assert.That(request.responseCode, Is.EqualTo(404));
                yield break;
            }
            Assert.That(request.responseCode, Is.EqualTo(200), request.downloadHandler.text);
            var log = JObject.Parse(request.downloadHandler.text);
            Assert.That(log.Value<string>("status"), Is.EqualTo(imported ? "completed" : "timed_out"));
            var move = log["events"].First(row => (string)row["event"]["kind"] == "move");
            Assert.That((string)move["evaluation"]["inputProvenance"], Is.EqualTo(imported ? "guest_import" : "server_challenge"));
        }

        private static async Task<AuthSession> SignInFixture(GameAccountService account, ApplicationServices services,
            string email, string password, CancellationToken token)
        {
            var session = await account.LoginAsync(email, password, token);
            await services.SignInAsync(session, token);
            return session;
        }

        private static async Task SignUpFixture(GameAccountService account, string mailbox, string email,
            string password, CancellationToken token)
        {
            var challenge = await account.StartRegistrationAsync(email, token);
            var otp = await ReadOtpAsync(mailbox, email, token);
            await account.VerifyRegistrationAsync(challenge.RegistrationId, otp, "Existing Bubble QA", password, token);
        }

        private static GameObject Screen(Transform parent, string name)
        {
            var screen = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)screen.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return screen;
        }

        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Field<T>(object owner, string name) => (T)LessonMember.Get(owner, name);
        private static void Call(object owner, string method, params object[] arguments) =>
            owner.GetType().GetMethod(method, Members).Invoke(owner, arguments);

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class GuestNavigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }

        private sealed class GuestAudio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }

        private static async Task VerifyAsync(string api, string mailbox, string save, CancellationToken cancellation)
        {
            string email = "unity-" + Guid.NewGuid().ToString("N") + "@example.test";
            const string original = "Original-Test-Password-42";
            const string updated = "Ábc12!";
            var account = new GameAccountService(api, save);

            var challenge = await account.StartRegistrationAsync(email, cancellation);
            string otp = await ReadOtpAsync(mailbox, email, cancellation);
            await ExpectFailureAsync(() => account.VerifyRegistrationAsync(challenge.RegistrationId, Wrong(otp),
                "Unity Test", original, cancellation), 400);
            await account.VerifyRegistrationAsync(challenge.RegistrationId, otp, "Unity Test", original, cancellation);

            var first = await account.LoginAsync(email, original, cancellation);
            var progress = await account.OpenAsync(first, cancellation);
            Assert.That(first.Role, Is.EqualTo("LEARNER"));
            progress.CompleteBubbleLevel(0, recordGuestPractice: false);
            await account.CloseAsync();

            File.Delete(Path.Combine(mailbox, email + ".otp"));
            await account.RequestResetCodeAsync(email, false, cancellation);
            string resetOtp = await ReadOtpAsync(mailbox, email, cancellation);
            await ExpectFailureAsync(() => account.VerifyResetCodeAsync(email, Wrong(resetOtp), cancellation), 400);
            var grant = await account.VerifyResetCodeAsync(email, resetOtp, cancellation);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "Ab1!d", cancellation), 400);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "abc12!", cancellation), 400);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, "Abc123 ", cancellation), 400);
            await account.ResetPasswordAsync(grant.Token, updated, cancellation);
            await ExpectFailureAsync(() => account.ResetPasswordAsync(grant.Token, updated, cancellation), 400);
            await ExpectFailureAsync(() => account.LoginAsync(email, original, cancellation), 401);

            var second = await account.LoginAsync(email, updated, cancellation);
            Assert.That(second.UserId, Is.EqualTo(first.UserId));
            Assert.That((await account.OpenAsync(second, cancellation)).IsBubbleLevelCompleted(0), Is.True);
            await account.CloseAsync();
        }

        private static async Task ExpectFailureAsync(Func<Task> action, long expectedStatus)
        {
            try { await action(); }
            catch (GameServiceException error)
            {
                Assert.That(error.StatusCode, Is.EqualTo(expectedStatus));
                return;
            }
            Assert.Fail($"Expected HTTP {expectedStatus}.");
        }

        private static string Wrong(string otp) => otp == "012345" ? "987654" : "012345";

        private static async Task<string> ReadOtpAsync(string mailbox, string email, CancellationToken cancellation)
        {
            string path = Path.Combine(mailbox, email + ".otp");
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                if (File.Exists(path))
                {
                    string code = File.ReadAllText(path).Trim();
                    if (AccountValidator.ValidateOtp(code) == null) return code;
                }
                await Awaitable.NextFrameAsync(cancellation);
            }
        }
    }
}

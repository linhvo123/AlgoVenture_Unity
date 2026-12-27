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
        [TestCase("guest", "GuestPanel")]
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

        [TestCase(1280, 720, 0)]
        [TestCase(1920, 1080, 0)]
        [TestCase(320, 540, 0)]
        [TestCase(390, 766, 0)]
        [TestCase(320, 540, 258)]
        [TestCase(390, 766, 306)]
        public void GuestFormFitsTextAndControlsInTheUsableArea(int width, int safeHeight, int coveredHeight)
        {
            const string path = "Assets/_AlgoVenture/Features/Entry/Prefabs/PF_EntryScreen.prefab";
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var viewport = new GameObject("Guest safe area", typeof(RectTransform));
            try
            {
                var safe = (RectTransform)viewport.transform;
                safe.sizeDelta = new Vector2(width, safeHeight);
                var entry = UnityEngine.Object.Instantiate(prefab, safe, false);
                var form = entry.transform.Find("Screen_guest/FormStage");
                form.parent.gameObject.SetActive(true);
                var stage = form.GetComponent<AlgoVenture.UI.ReferenceStage>();
                var input = form.GetComponentInChildren<TMP_InputField>();
                var submit = (RectTransform)form.Find("GuestPanel/Continue");
                var logo = form.Find("PortraitBrandLogo");
                Assert.That(form.Find("Fox"), Is.Null);
                stage.SetBottomInset((float)coveredHeight / safeHeight);

                Assert.That(logo.gameObject.activeInHierarchy, Is.EqualTo(coveredHeight == 0 && width < safeHeight));
                float keyboardTop = safe.TransformPoint(0, safe.rect.yMin + coveredHeight, 0).y;
                foreach (RectTransform control in new[] { (RectTransform)input.transform, submit })
                {
                    var corners = new Vector3[4];
                    control.GetWorldCorners(corners);
                    Assert.That(corners[0].y, Is.GreaterThan(keyboardTop));
                    Assert.That(corners[1].y, Is.LessThan(safe.TransformPoint(0, safe.rect.yMax, 0).y));
                }

                AssertTextFits(form.Find("GuestPanel/HeadingPlate/Title").GetComponent<TMP_Text>(), "Your profile", "Hồ sơ của bạn");
                AssertTextFits(form.Find("GuestPanel/GuestNameField/Label").GetComponent<TMP_Text>(), "Display name", "Tên hiển thị");
                AssertTextFits((TMP_Text)input.placeholder, "What should we call you?", "Bạn muốn được gọi là gì?");
                AssertTextFits(submit.Find("Label").GetComponent<TMP_Text>(), "Enter game", "Vào trò chơi");
                AssertTextFits(form.Find("GuestPanel/Message").GetComponent<TMP_Text>(),
                    "Could not save your profile. Try again.", "Chưa lưu được hồ sơ. Hãy thử lại.");

                if (coveredHeight > 0)
                {
                    var keyboard = form.GetComponent<GuestEntryKeyboard>();
                    Call(keyboard, "Awake");
                    Call(keyboard, "ObserveInset", (float)coveredHeight / safeHeight, 0f);
                    Call(keyboard, "ObserveInset", 0f, .1f);
                    Assert.That(logo.gameObject.activeInHierarchy, Is.False);
                    Call(keyboard, "ObserveInset", 0f, .4f);
                    Assert.That(logo.gameObject.activeInHierarchy, Is.True);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(viewport); }
        }

        private static void AssertTextFits(TMP_Text label, params string[] translations)
        {
            Vector2 size = label.rectTransform.rect.size;
            foreach (string translation in translations)
            {
                Vector2 preferred = label.GetPreferredValues(translation, size.x, 0);
                Assert.That(preferred.x, Is.LessThanOrEqualTo(size.x), translation);
                Assert.That(preferred.y, Is.LessThanOrEqualTo(size.y), translation);
            }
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
                Call(verification, "Show", Enum.Parse(type.GetNestedType("Step", BindingFlags.NonPublic), "RegistrationOtp"), false);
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

        [UnityTest]
        public IEnumerator EntryTransitionsCoverAllThreeRoutesInBothLayouts()
        {
            const string path = "Assets/_AlgoVenture/Features/Entry/Prefabs/PF_EntryScreen.prefab";
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (Vector2 size in new[] {
                new Vector2(1222, 670), new Vector2(1280, 720), new Vector2(1920, 1080),
                new Vector2(320, 568), new Vector2(390, 844) })
            {
                var viewport = new GameObject("Entry motion viewport", typeof(RectTransform), typeof(Canvas));
                viewport.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                try
                {
                    var rect = (RectTransform)viewport.transform;
                    rect.sizeDelta = size;
                    var entry = UnityEngine.Object.Instantiate(prefab, rect, false).GetComponent<EntryFlow>();
                    var progress = new ProgressService(new MemoryProgress());
                    var navigation = new EntryNavigation();
                    var account = new EntryAccount(progress);
                    entry.Initialize(new ApplicationServices(progress, navigation, account, new GuestAudio()));
                    var router = Field<AlgoVenture.UI.ScreenRouter>(entry, "router");
                    var play = Field<Button>(entry, "play");
                    var login = Field<Button>(entry, "loginButton");
                    var register = Field<Button>(entry, "registerButton");

                    play.onClick.Invoke();
                    Assert.That(router.CurrentId, Is.EqualTo("guest"));
                    Assert.That(entry.transform.Find("Screen_guest").GetComponent<CanvasGroup>().interactable, Is.False);
                    login.onClick.Invoke();
                    Assert.That(router.CurrentId, Is.EqualTo("guest"), "A second button press changed the destination mid-transition.");
                    yield return WaitForEntryMotion(entry);
                    Assert.That(entry.transform.Find("Screen_guest").GetComponent<CanvasGroup>().interactable, Is.True);
                    Field<TMP_InputField>(entry, "guestName").text = "Guest motion QA";
                    Field<Button>(entry, "guestContinue").onClick.Invoke();
                    Assert.That(navigation.OpenedMap, Is.EqualTo(1));
                    Field<Button>(entry, "guestBack").onClick.Invoke();
                    yield return WaitForEntryMotion(entry);

                    register.onClick.Invoke();
                    var verification = Field<MonoBehaviour>(entry, "_verification");
                    Assert.That(verification.gameObject.activeInHierarchy, Is.True);
                    AssertVerificationRowsFit(verification);
                    yield return WaitForEntryMotion(entry);
                    AssertVerificationRowsFit(verification);
                    Field<TMP_InputField>(verification, "_email").text = "entry-motion@example.test";
                    Field<Button>(verification, "_submit").onClick.Invoke();
                    Assert.That(Field<TMP_InputField>(verification, "_otp").gameObject.activeInHierarchy, Is.True);
                    var stepContent = Field<CanvasGroup>(verification, "_stepContent");
                    Assert.That(stepContent.blocksRaycasts, Is.False);
                    float deadline = Time.realtimeSinceStartup + 2;
                    while (!stepContent.blocksRaycasts && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(stepContent.blocksRaycasts, Is.True);
                    AssertVerificationRowsFit(verification);
                    if (size.x < size.y)
                    {
                        var logo = (RectTransform)verification.transform.parent.Find("PortraitBrandLogo");
                        var heading = (RectTransform)verification.transform.Find("HeadingPlate");
                        var corners = new Vector3[4];
                        logo.GetWorldCorners(corners);
                        float logoBottom = corners.Min(point => point.y);
                        heading.GetWorldCorners(corners);
                        Assert.That(corners.Max(point => point.y), Is.LessThan(logoBottom));
                    }
                    Field<TMP_InputField>(verification, "_otp").text = "123456";
                    Field<TMP_InputField>(verification, "_name").text = "Entry QA";
                    Field<TMP_InputField>(verification, "_password").text = "MotionTest19!";
                    Field<TMP_InputField>(verification, "_confirmation").text = "MotionTest19!";
                    Field<Button>(verification, "_submit").onClick.Invoke();
                    Assert.That(router.CurrentId, Is.EqualTo("home"));
                    Assert.That(navigation.OpenedMap, Is.EqualTo(1), "Registration opened the map.");
                    yield return WaitForEntryMotion(entry);
                    Assert.That(verification.gameObject.activeSelf, Is.False);
                    Assert.That(Field<TMP_Text>(entry, "_registrationNotice").gameObject.activeInHierarchy, Is.True);

                    login.onClick.Invoke();
                    yield return WaitForEntryMotion(entry);
                    var loginForm = Field<AuthFormView>(entry, "login");
                    Field<TMP_InputField>(loginForm, "email").text = "entry-motion@example.test";
                    Field<TMP_InputField>(loginForm, "password").text = "MotionTest19!";
                    Call(entry, "SubmitLogin");
                    Assert.That(navigation.OpenedMap, Is.EqualTo(2));
                }
                finally { UnityEngine.Object.DestroyImmediate(viewport); }
            }
        }

        private static void AssertVerificationRowsFit(MonoBehaviour verification)
        {
            Canvas.ForceUpdateCanvases();
            var content = Field<RectTransform>(verification, "_content");
            var card = (RectTransform)verification.transform;
            Assert.That(content.rect.height, Is.GreaterThan(180), "Registration card collapsed before laying out its fields.");
            float previousBottom = card.rect.yMax;
            var corners = new Vector3[4];
            foreach (RectTransform row in content)
            {
                if (!row.gameObject.activeSelf) continue;
                Assert.That(row.rect.height, Is.GreaterThan(0), row.name);
                row.GetWorldCorners(corners);
                float rowTop = card.InverseTransformPoint(corners[1]).y;
                float rowBottom = card.InverseTransformPoint(corners[0]).y;
                Assert.That(rowTop, Is.LessThanOrEqualTo(previousBottom + .5f), row.name + " overlaps the row above.");
                Assert.That(rowBottom, Is.GreaterThanOrEqualTo(card.rect.yMin - .5f), row.name + " extends past the card.");
                previousBottom = rowBottom;
            }
        }

        private static IEnumerator WaitForEntryMotion(EntryFlow entry)
        {
            var motion = Field<MonoBehaviour>(entry, "_motion");
            var running = motion.GetType().GetProperty("Running", Members);
            Assert.That((bool)running.GetValue(motion), Is.True);
            float deadline = Time.realtimeSinceStartup + 2;
            while ((bool)running.GetValue(motion) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That((bool)running.GetValue(motion), Is.False);
        }

        private sealed class EntryNavigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public int OpenedMap { get; private set; }
            public Task NavigateAsync(AppScene scene)
            {
                if (scene == AppScene.WorldMap) OpenedMap++;
                return Task.CompletedTask;
            }
        }

        private sealed class EntryAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame, IAccountVerification
        {
            private readonly ProgressService _progress;
            public EntryAccount(ProgressService progress)
            {
                _progress = progress;
                IsSignedIn = false;
            }

            Task<AuthSession> IAuthenticationService.LoginAsync(string email, string password, CancellationToken cancellation) =>
                Task.FromResult(new AuthSession(AccountId, "Entry QA", "test"));
            Task<ProgressService> IAccountGame.OpenAsync(AuthSession session, CancellationToken cancellation)
            {
                IsSignedIn = true;
                return Task.FromResult(_progress);
            }
            public Task<EmailChallenge> StartRegistrationAsync(string email, CancellationToken cancellation) =>
                Task.FromResult(new EmailChallenge { RegistrationId = Guid.NewGuid(), ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) });
            public Task<Guid?> VerifyRegistrationAsync(Guid id, string otp, string fullName, string password,
                CancellationToken cancellation, string username = null, GuestBubbleTrial guestTrial = null) =>
                Task.FromResult<Guid?>(null);
            public Task<EmailChallenge> ResendRegistrationAsync(Guid id, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation) => throw new NotSupportedException();
            public Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation) => throw new NotSupportedException();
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
                // Tạo tiến độ độc lập cho tài khoản trước khi thử chế độ khách.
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
                while (!readOtp.IsCompleted || Field<bool>(registration, "_busy") ||
                       Field<float>(registration, "_stepStart") >= 0)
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
                while (Field<bool>(registration, "_busy"))
                {
                    token.ThrowIfCancellationRequested();
                    yield return null;
                }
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
                // Mỗi lần đổi chỗ sai bị tính phạt dựa trên thời gian ban đầu. Lỗi thứ năm kết thúc lượt.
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
                    try
                    {
                        string code = File.ReadAllText(path).Trim();
                        if (AccountValidator.ValidateOtp(code) == null) return code;
                    }
                    catch (IOException error) when (error is FileNotFoundException || (error.HResult & 0xffff) == 32)
                    {
                        // The local mail fixture may still be replacing the OTP file on Windows.
                    }
                }
                await Awaitable.NextFrameAsync(cancellation);
            }
        }
    }
}

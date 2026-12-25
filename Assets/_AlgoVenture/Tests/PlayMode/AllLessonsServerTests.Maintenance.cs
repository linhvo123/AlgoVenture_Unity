using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.App;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AllLessonsServerTests
    {
        [UnityTest, Timeout(240_000), Explicit("Requires the isolated availability fixture and PostgreSQL QA API.")]
        public IEnumerator MaintenanceStopsAnActiveGameAndReactivationKeepsVerifiedProgress()
        {
            string file = Environment.GetEnvironmentVariable("ALGOVENTURE_AVAILABILITY_FIXTURE");
            Assert.That(File.Exists(file), Is.True);
            var fixture = JsonConvert.DeserializeObject<AvailabilityFixture>(File.ReadAllText(file));
            var address = new Uri(fixture.ApiUrl);
            Assert.That(address.IsLoopback && address.Port == 18081 && fixture.Email.EndsWith("@example.test", StringComparison.Ordinal), Is.True);
            var directory = Path.Combine(Path.GetTempPath(), "av-maint-live-" + Guid.NewGuid().ToString("N"));
            var account = new GameAccountService(fixture.ApiUrl, directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            using var admin = new HttpClient(new HttpClientHandler {CookieContainer = new CookieContainer()})
                {BaseAddress = new Uri(fixture.ApiUrl + "/api/"), Timeout = TimeSpan.FromSeconds(30)};
            using var game = new HttpClient {BaseAddress = new Uri(fixture.ApiUrl + "/api/game/")};
            GameObject canvas = null, owner = null;
            AppConfig config = null;
            JObject original = null;
            string userId = null;
            UnityAction<Scene, LoadSceneMode> loaded = null;
            var loginAdmin = AvailabilityWrite(admin, "auth/login", new {email = fixture.AdminEmail, password = fixture.AdminPassword}, HttpMethod.Post);
            yield return Wait(() => loginAdmin.IsCompleted, "QA Admin login");
            loginAdmin.GetAwaiter().GetResult();
            try
            {
                var disable = AvailabilityWrite(admin, "admin/settings", new {maintenance = false});
                yield return Wait(() => disable.IsCompleted, "Ensure isolated maintenance is off"); disable.GetAwaiter().GetResult();
                var users = AvailabilityRead(admin, "admin/users");
                yield return Wait(() => users.IsCompleted, "Read isolated QA learner");
                userId = (string)users.GetAwaiter().GetResult().Single(row => (string)row["email"] == fixture.Email)["id"];
                var lessons = AvailabilityRead(admin, "admin/algorithms");
                yield return Wait(() => lessons.IsCompleted, "Read lesson configuration");
                original = (JObject)lessons.GetAwaiter().GetResult().Single(row => (string)row["id"] == "bubble");
                var publish = AvailabilityWrite(admin, "admin/algorithms/bubble", new {difficulty = "Hard", status = "Publish", config = original["config"]});
                yield return Wait(() => publish.IsCompleted, "Publish QA lesson"); publish.GetAwaiter().GetResult();
                var signIn = LogIn(services, account, fixture.Email, fixture.Password);
                yield return Wait(() => signIn.IsCompleted, "Learner login"); signIn.GetAwaiter().GetResult();
                game.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Get<AuthSession>(account, "_session").AccessToken);
                services.Progress.SetSoundEnabled(false);
                yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity", LoadSceneMode.Single);
                canvas = new GameObject("Maintenance gameplay QA", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                services.SelectLesson("bubble", "Bubble QA", LearningMode.Challenge, bubbleLevel: 0);
                var lesson = OpenLearningScreen(canvas, services);
                yield return Ready(lesson, "bubble"); lesson.enabled = false;
                Solve(lesson, "bubble"); Invoke(lesson, "Finish");
                var completed = Get<BubbleLessonRound>(lesson, "_round");
                yield return Wait(() => completed.OfficialResultAttempt != Guid.Empty && account.SyncStateFor(completed.OfficialResultAttempt) == AttemptSyncState.Confirmed,
                    "Official result saved before maintenance", account);
                var score = account.ResultFor(completed.OfficialResultAttempt).AttemptScore;
                Assert.That(score.Stars, Is.GreaterThan(0));
                UnityEngine.Object.Destroy(lesson.gameObject); yield return null;
                services.SelectLesson("bubble", "Bubble QA", LearningMode.Challenge, bubbleLevel: 0);
                var pending = OpenLearningScreen(new GameObject("Interrupted QA", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)), services);
                yield return Ready(pending, "bubble"); pending.enabled = false;
                var interrupted = Get<BubbleLessonRound>(pending, "_round");
                string interruptedId = interrupted.Attempt.ClientAttemptId;

                owner = new GameObject("Maintenance bootstrap QA"); owner.SetActive(false);
                var bootstrap = owner.AddComponent<AppBootstrap>(); bootstrap.enabled = false;
                config = ScriptableObject.CreateInstance<AppConfig>();
                Set(bootstrap, "config", config); Set(bootstrap, "_services", services);
                loaded = (UnityAction<Scene, LoadSceneMode>)Delegate.CreateDelegate(typeof(UnityAction<Scene, LoadSceneMode>), bootstrap,
                    typeof(AppBootstrap).GetMethod("OnSceneLoaded", BindingFlags.Instance | BindingFlags.NonPublic));
                SceneManager.sceneLoaded += loaded;
                owner.SetActive(true);
                const string reason = "QA maintenance while playing";
                var enable = AvailabilityWrite(admin, "admin/settings", new {maintenance = true, maintenanceReason = reason});
                yield return Wait(() => enable.IsCompleted, "Enable maintenance during the active round"); enable.GetAwaiter().GetResult();
                Invoke(bootstrap, "RefreshAccess");
                yield return Wait(() => Get<bool>(bootstrap, "_maintenanceHeld"), "Active player reaches maintenance screen");
                var screen = UnityEngine.Object.FindAnyObjectByType<MaintenanceScreen>();
                Assert.That(screen, Is.Not.Null);
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(text => text.text.Contains(reason)), Is.True);
                Assert.That(services.IsSignedIn, Is.True, "Maintenance must not force logout.");
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(services.MaintenanceActive, Is.True);
                Assert.That(services.CanAccessLesson("bubble"), Is.False);
                Assert.That(services.Progress.IsBubbleLevelCompleted(0), Is.True);
                var bypass = game.PostAsync("me/bubble-challenges?difficulty=easy", new StringContent(""));
                yield return Wait(() => bypass.IsCompleted, "Direct API bypass is rejected");
                Assert.That(bypass.GetAwaiter().GetResult().StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
                string capture = Environment.GetEnvironmentVariable("ALGOVENTURE_MAINTENANCE_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(capture) && capture.Contains(".runtime", StringComparison.OrdinalIgnoreCase)
                    && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    Directory.CreateDirectory(capture);
                    ScreenCapture.CaptureScreenshot(Path.Combine(capture, "maintenance.png"));
                    yield return null; yield return null;
                }
                disable = AvailabilityWrite(admin, "admin/settings", new {maintenance = false});
                yield return Wait(() => disable.IsCompleted, "Disable maintenance"); disable.GetAwaiter().GetResult();
                Invoke(bootstrap, "RefreshAccess");
                yield return Wait(() => !Get<bool>(bootstrap, "_maintenanceHeld"), "Recover to a fresh main screen");
                Assert.That(services.IsSignedIn, Is.True);
                Assert.That(services.MaintenanceActive, Is.False);
                Assert.That(services.PendingLesson, Is.Null, "The interrupted round must not resume.");
                Assert.That(Time.timeScale, Is.GreaterThan(0));
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(config.worldMapScene));
                var uncompleted = game.GetAsync("me/completions/" + interruptedId);
                yield return Wait(() => uncompleted.IsCompleted, "Interrupted attempt has no official completion");
                Assert.That(uncompleted.GetAwaiter().GetResult().StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

                var close = services.SignOutAsync(); yield return Wait(() => close.IsCompleted, "Sign out before reactivation check"); close.GetAwaiter().GetResult();
                var deactivate = AvailabilityWrite(admin, "admin/users/" + userId + "/deactivate", new {});
                yield return Wait(() => deactivate.IsCompleted, "Deactivate QA learner"); deactivate.GetAwaiter().GetResult();
                var reactivate = AvailabilityWrite(admin, "admin/users/" + userId + "/reactivate", new {});
                yield return Wait(() => reactivate.IsCompleted, "Reactivate same QA learner"); reactivate.GetAwaiter().GetResult();
                var fresh = new GameAccountService(fixture.ApiUrl, Path.Combine(directory, "fresh"));
                var login = fresh.LoginAsync(fixture.Email, fixture.Password, CancellationToken.None);
                yield return Wait(() => login.IsCompleted, "Login after reactivation");
                var opened = fresh.OpenAsync(login.GetAwaiter().GetResult(), CancellationToken.None);
                yield return Wait(() => opened.IsCompleted, "Read progress after reactivation");
                Assert.That(opened.GetAwaiter().GetResult().IsBubbleLevelCompleted(0), Is.True);
                game.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.GetAwaiter().GetResult().AccessToken);
                var result = AvailabilityRead(game, "me/completions/" + completed.OfficialResultAttempt.ToString("D"));
                yield return Wait(() => result.IsCompleted, "Read the same official result after reactivation");
                Assert.That((int?)result.GetAwaiter().GetResult()["attemptScore"]["timeScore"], Is.EqualTo(score.TimeScore));
                Assert.That((int)result.GetAwaiter().GetResult()["attemptScore"]["stars"], Is.EqualTo(score.Stars));
            }
            finally
            {
                if (loaded != null) SceneManager.sceneLoaded -= loaded;
                if (owner) UnityEngine.Object.DestroyImmediate(owner);
                if (config) UnityEngine.Object.DestroyImmediate(config);
                if (canvas) UnityEngine.Object.Destroy(canvas);
                Time.timeScale = 1;
                // Phần dọn dẹp bằng HTTP không được giữ SynchronizationContext của Unity trong khi finally đang chặn trình chạy.
                Task.Run(async () =>
                {
                    await AvailabilityWrite(admin, "admin/settings", new {maintenance = false});
                    if (userId != null) await AvailabilityWrite(admin, "admin/users/" + userId + "/reactivate", new {});
                    if (original != null) await AvailabilityWrite(admin, "admin/algorithms/bubble", new {difficulty = (string)original["difficulty"], status = (string)original["status"], config = original["config"]});
                }).GetAwaiter().GetResult();
            }
        }
    }
}

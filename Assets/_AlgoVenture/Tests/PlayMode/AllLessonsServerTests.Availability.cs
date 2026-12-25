using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AllLessonsServerTests
    {
        // Bộ dữ liệu thử nghiệm do trình chạy QA cung cấp và không được commit. Đích phải là một API cục bộ cô lập.
        [UnityTest, Timeout(180_000), Explicit("Requires ALGOVENTURE_AVAILABILITY_FIXTURE and an isolated PostgreSQL backend.")]
        public IEnumerator AvailabilityNotificationsAndProgressSurviveRelogin()
        {
            string file = Environment.GetEnvironmentVariable("ALGOVENTURE_AVAILABILITY_FIXTURE");
            Assert.That(File.Exists(file), Is.True, "Supply the isolated QA fixture file.");
            var fixture = JsonConvert.DeserializeObject<AvailabilityFixture>(File.ReadAllText(file));
            var address = new Uri(fixture.ApiUrl);
            Assert.That(address.IsLoopback && address.Port == 18081, Is.True, "Only the isolated localhost API is allowed.");
            string directory = Path.Combine(Path.GetTempPath(), "av-avail-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var account = new GameAccountService(fixture.ApiUrl, directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            using var admin = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() })
                { BaseAddress = new Uri(fixture.ApiUrl + "/api/"), Timeout = TimeSpan.FromSeconds(30) };
            GameObject canvas = null;
            try
            {
                if (Environment.GetEnvironmentVariable("ALGOVENTURE_VERIFY_PORTAL_FLAGS") == "1")
                {
                    var portalFlags = VerifyPortalFlags(fixture, Path.Combine(directory, "portal"));
                    yield return Wait(() => portalFlags.IsCompleted, "Read the flags saved by the real Portal");
                    portalFlags.GetAwaiter().GetResult();
                }
                var loginAdmin = AvailabilityWrite(admin, "auth/login", new { email = fixture.AdminEmail, password = fixture.AdminPassword }, HttpMethod.Post);
                yield return Wait(() => loginAdmin.IsCompleted, "QA administrator sign in");
                loginAdmin.GetAwaiter().GetResult();
                var originals = AvailabilityRead(admin, "admin/algorithms");
                yield return Wait(() => originals.IsCompleted, "Read original lesson configuration");
                var original = (JObject)originals.GetAwaiter().GetResult().Single(row => (string)row["id"] == "bubble");
                var config = new JObject { ["name"] = original["name"], ["difficulty"] = "Hard", ["status"] = "Publish", ["config"] = original["config"].DeepClone() };
                var open = AvailabilityWrite(admin, "admin/algorithms/bubble", config);
                yield return Wait(() => open.IsCompleted, "Open all difficulty choices");
                open.GetAwaiter().GetResult();
                var login = LogIn(services, account, fixture.Email, fixture.Password);
                yield return Wait(() => login.IsCompleted, "Learner sign in");
                login.GetAwaiter().GetResult();
                for (int level = 0; level < 3; level++) Assert.That(services.Progress.CanSelectDifficulty("bubble", level), Is.True);
                services.Progress.SetSoundEnabled(false);
                canvas = new GameObject("Availability QA", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                services.SelectLesson("bubble", "Bubble QA", LearningMode.Challenge, bubbleLevel: 0);
                var lesson = OpenLearningScreen(canvas, services);
                yield return Ready(lesson, "bubble");
                lesson.enabled = false;
                Solve(lesson, "bubble");
                Invoke(lesson, "Finish");
                var round = Get<BubbleLessonRound>(lesson, "_round");
                yield return Wait(() => services.Progress.IsBubbleLevelCompleted(0) && round.OfficialResultAttempt != Guid.Empty
                    && account.SyncStateFor(round.OfficialResultAttempt) == AttemptSyncState.Confirmed,
                    "Verified Bubble Easy saved", account);
                var official = account.ResultFor(round.OfficialResultAttempt).AttemptScore;
                Assert.That(official.Stars, Is.GreaterThan(0));
                Assert.That(official.TimeScore, Is.GreaterThan(0));
                UnityEngine.Object.Destroy(lesson.gameObject);
                yield return null;

                config["status"] = "Unpublished";
                var hide = AvailabilityWrite(admin, "admin/algorithms/bubble", config);
                yield return Wait(() => hide.IsCompleted, "Unpublish previously played lesson");
                hide.GetAwaiter().GetResult();
                var refreshRules = account.RefreshLessonRulesAsync(services.Progress, CancellationToken.None);
                yield return Wait(() => refreshRules.IsCompleted, "Refresh publication rules");
                refreshRules.GetAwaiter().GetResult();
                Assert.That(services.Progress.LessonPublished("bubble"), Is.False);
                var feed = account.LoadGameNotificationsAsync(CancellationToken.None);
                yield return Wait(() => feed.IsCompleted, "Read Unpublished notice");
                Assert.That(feed.GetAwaiter().GetResult().Any(row => row.Kind == "lesson_unpublished" && row.LessonId == "bubble"), Is.True);

                var roomType = typeof(WorldMapFlow).Assembly.GetType("AlgoVenture.Features.WorldMap.ClassroomScreen", true);
                var room = (MonoBehaviour)roomType.GetMethod("Create", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new object[] { canvas.transform,
                    services, LoadTestCatalog(), TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset, (Action)(() => { }) });
                yield return Wait(() => Get<LearnerClassroom[]>(room, "_classes") != null, "Read learner classrooms");
                var classroom = Get<LearnerClassroom[]>(room, "_classes").Single(row => row.Id == fixture.ClassroomId);
                var enter = (Task)room.GetType().GetMethod("OpenClassroomAsync", Fields).Invoke(room, new object[] { classroom });
                yield return Wait(() => enter.IsCompleted, "Open classroom history");
                enter.GetAwaiter().GetResult();
                var archive = AvailabilityWrite(admin, "admin/classes/" + fixture.ClassroomId + "/lock", new { locked = true });
                yield return Wait(() => archive.IsCompleted, "Archive classroom");
                archive.GetAwaiter().GetResult();
                var poll = (Task)room.GetType().GetMethod("PollAvailabilityAsync", Fields).Invoke(room, null);
                yield return Wait(() => poll.IsCompleted, "Refresh archived classroom without dropping history");
                poll.GetAwaiter().GetResult();
                Assert.That(Get<LearnerClassroom>(room, "_classroom").ArchivedAt, Is.Not.Null);
                var archivedAssignments = Get<ClassroomAssignment[]>(room, "_assignments");
                Assert.That(archivedAssignments, Is.Not.Empty);
                foreach (var item in archivedAssignments)
                    Assert.That((bool)room.GetType().GetMethod("ReadOnly", Fields).Invoke(room, new object[] { item }), Is.True);
                feed = account.LoadGameNotificationsAsync(CancellationToken.None);
                yield return Wait(() => feed.IsCompleted, "Learner archive notice");
                Assert.That(feed.GetAwaiter().GetResult().Any(row => row.Kind == "classroom_archived" && row.ClassroomId == fixture.ClassroomId), Is.True);

                var teacher = new GameAccountService(fixture.ApiUrl, Path.Combine(directory, "instructor"));
                var instructorLogin = teacher.LoginAsync(fixture.InstructorEmail, fixture.InstructorPassword, CancellationToken.None);
                yield return Wait(() => instructorLogin.IsCompleted, "Instructor sign in");
                var instructorOpen = teacher.OpenAsync(instructorLogin.GetAwaiter().GetResult(), CancellationToken.None);
                yield return Wait(() => instructorOpen.IsCompleted, "Read instructor state");
                instructorOpen.GetAwaiter().GetResult();
                var teacherFeed = teacher.LoadGameNotificationsAsync(CancellationToken.None);
                yield return Wait(() => teacherFeed.IsCompleted, "Instructor archive notice");
                Assert.That(teacherFeed.GetAwaiter().GetResult().Any(row => row.Kind == "classroom_archived" && row.ClassroomId == fixture.ClassroomId), Is.True);
                var preview = teacher.LoadPreviewAssignmentsAsync(fixture.ClassroomId, CancellationToken.None);
                yield return Wait(() => preview.IsCompleted, "Archived instructor history remains readable");
                Assert.That(preview.GetAwaiter().GetResult(), Is.Not.Empty);
                Assert.That(preview.GetAwaiter().GetResult().All(item => item.ArchivedAt != null), Is.True);
                var restore = AvailabilityWrite(admin, "admin/classes/" + fixture.ClassroomId + "/lock", new { locked = false });
                yield return Wait(() => restore.IsCompleted, "Restore classroom");
                restore.GetAwaiter().GetResult();
                poll = (Task)room.GetType().GetMethod("PollAvailabilityAsync", Fields).Invoke(room, null);
                yield return Wait(() => poll.IsCompleted, "Refresh restored classroom");
                poll.GetAwaiter().GetResult();
                Assert.That(Get<LearnerClassroom>(room, "_classroom").ArchivedAt, Is.Null);
                foreach (var item in Get<ClassroomAssignment[]>(room, "_assignments"))
                    Assert.That((bool)room.GetType().GetMethod("ReadOnly", Fields).Invoke(room, new object[] { item }), Is.False);
                var logout = services.SignOutAsync();
                yield return Wait(() => logout.IsCompleted, "Learner sign out");
                logout.GetAwaiter().GetResult();
                var fresh = new GameAccountService(fixture.ApiUrl, Path.Combine(directory, "fresh"));
                var freshLogin = fresh.LoginAsync(fixture.Email, fixture.Password, CancellationToken.None);
                yield return Wait(() => freshLogin.IsCompleted, "Fresh learner login");
                var freshOpen = fresh.OpenAsync(freshLogin.GetAwaiter().GetResult(), CancellationToken.None);
                yield return Wait(() => freshOpen.IsCompleted, "Reload persisted progress");
                Assert.That(freshOpen.GetAwaiter().GetResult().IsBubbleLevelCompleted(0), Is.True);
                using var resultClient = new HttpClient { BaseAddress = new Uri(fixture.ApiUrl + "/api/game/") };
                resultClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                    "Bearer", freshLogin.GetAwaiter().GetResult().AccessToken);
                var persisted = AvailabilityRead(resultClient, "me/completions/" + round.OfficialResultAttempt.ToString("D"));
                yield return Wait(() => persisted.IsCompleted, "Reload persisted official score and stars");
                var persistedScore = persisted.GetAwaiter().GetResult()["attemptScore"];
                Assert.That((int?)persistedScore["timeScore"], Is.EqualTo(official.TimeScore));
                Assert.That((int)persistedScore["stars"], Is.EqualTo(official.Stars));
                var restoreLesson = AvailabilityWrite(admin, "admin/algorithms/bubble", new {
                    name = (string)original["name"], difficulty = (string)original["difficulty"], status = (string)original["status"], config = original["config"] });
                yield return Wait(() => restoreLesson.IsCompleted, "Restore QA configuration");
                restoreLesson.GetAwaiter().GetResult();
            }
            finally { if (canvas) UnityEngine.Object.Destroy(canvas); }
        }

        private static async Task VerifyPortalFlags(AvailabilityFixture fixture, string directory)
        {
            var client = new GameAccountService(fixture.ApiUrl, directory);
            var login = await client.LoginAsync(fixture.Email, fixture.Password, CancellationToken.None);
            var progress = await client.OpenAsync(login, CancellationToken.None);
            Assert.That(progress.LessonPublished("bubble"), Is.False, "Portal Unpublished did not reach Unity.");
            Assert.That(progress.IsBubbleLevelCompleted(0), Is.True, "Unpublished discarded saved progress.");
            var classrooms = await client.LoadClassroomsAsync(CancellationToken.None);
            Assert.That(classrooms.Single(item => item.Id == fixture.ClassroomId).ArchivedAt, Is.Not.Null,
                "Portal Archive did not reach Unity.");
            var notifications = await client.LoadGameNotificationsAsync(CancellationToken.None);
            Assert.That(notifications.Any(item => item.Kind == "lesson_unpublished" && item.LessonId == "bubble"), Is.True);
            Assert.That(notifications.Any(item => item.Kind == "classroom_archived" && item.ClassroomId == fixture.ClassroomId), Is.True);
            await client.CloseAsync();
        }

        private static async Task<JToken> AvailabilityRead(HttpClient client, string path)
        {
            using var response = await client.GetAsync(path);
            response.EnsureSuccessStatusCode();
            return JToken.Parse(await response.Content.ReadAsStringAsync());
        }

        private static async Task AvailabilityWrite(HttpClient client, string path, object body, HttpMethod method = null)
        {
            var csrf = await AvailabilityRead(client, "auth/csrf");
            using var request = new HttpRequestMessage(method ?? HttpMethod.Put, path);
            request.Headers.Add((string)csrf["headerName"], (string)csrf["token"]);
            request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
        }

        private sealed class AvailabilityFixture
        {
            public string ApiUrl { get; set; }
            public string AdminEmail { get; set; }
            public string AdminPassword { get; set; }
            public string Email { get; set; }
            public string Password { get; set; }
            public string InstructorEmail { get; set; }
            public string InstructorPassword { get; set; }
            public string ClassroomId { get; set; }
        }
    }
}

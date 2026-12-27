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
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.Networking;

namespace AlgoVenture.Tests
{
    public sealed class RedisBackendContractTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        [UnityTest]
        public IEnumerator LeaderboardAndSharedConfigurationKeepConfirmedProgressAfterNewClientLogin()
        {
            string api = Environment.GetEnvironmentVariable("ALGOVENTURE_REDIS_TEST_API");
            if (string.IsNullOrEmpty(api)) Assert.Ignore("Set ALGOVENTURE_REDIS_TEST_API to a disposable Backend with Redis enabled.");
            Assert.That(Uri.TryCreate(api, UriKind.Absolute, out var endpoint) && endpoint.IsLoopback, Is.True,
                "This fixture must never run against the real database.");
            string directory = Path.Combine(Path.GetTempPath(), "av-redis-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string suffix = Guid.NewGuid().ToString("N");
            string email = "redis-unity-" + suffix + "@example.test";
            string password = "Redis-Test-42!" + suffix;
            var account = new GameAccountService(api, directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            bool background = Application.runInBackground;
            GameObject canvas = null;
            try
            {
                Application.runInBackground = true;
                // Chỉ môi trường kiểm thử Backend cô lập được tạo dữ liệu theo cách cũ. OTP của production vẫn giữ nguyên.
                var registration = account.RegisterAsync("Redis integration QA", email, password, CancellationToken.None);
                yield return Done(registration, account);
                var session = registration.GetAwaiter().GetResult();
                var signIn = services.SignInAsync(session, CancellationToken.None);
                yield return Done(signIn, account);
                signIn.GetAwaiter().GetResult();
                Assert.That(account.CanJoinClassrooms, Is.True);
                var settings = account.RefreshSettingsAsync(CancellationToken.None);
                var rules = account.RefreshLessonRulesAsync(services.Progress, CancellationToken.None);
                yield return Done(Task.WhenAll(settings, rules), account);
                settings.GetAwaiter().GetResult(); rules.GetAwaiter().GetResult();
                Assert.That(account.LeaderboardEnabled, Is.True);

                var offline = new ProgressService(new MemoryStore());
                new GameAccountService(api, directory).RestoreConfiguration(offline);
                foreach (string lessonId in new[] { "bubble", "linear", "queue-peek" })
                {
                    Assert.That(offline.LessonName(lessonId, null), Is.Not.Null.And.Not.Empty, lessonId);
                    Assert.That(offline.LessonName(lessonId, null), Is.EqualTo(services.Progress.LessonName(lessonId, null)), lessonId);
                    for (int level = 0; level < 3; level++)
                        Assert.That(offline.LessonTimeLimit(lessonId, 300, level),
                            Is.EqualTo(services.Progress.LessonTimeLimit(lessonId, 300, level)), lessonId);
                }

                var before = account.LoadLeaderboardAsync(LeaderboardPeriod.AllTime, CancellationToken.None);
                yield return Done(before, account);
                Assert.That(before.GetAwaiter().GetResult().Player.Score, Is.EqualTo(0));

                services.Progress.SetSoundEnabled(false);
                canvas = new GameObject("Redis backend gameplay verification", typeof(RectTransform), typeof(Canvas),
                    typeof(GraphicRaycaster), typeof(AudioListener));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var screen = new GameObject("Bubble", typeof(RectTransform));
                screen.transform.SetParent(canvas.transform, false);
                var rect = (RectTransform)screen.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                yield return null;
                var lesson = AllLessonsServerTests.Open(screen, "bubble", services);
                Invoke(lesson, "StartChallenge", 2);
                yield return Until(() => !Get<bool>(lesson, "_waitingForChallenge"), account);
                lesson.enabled = false;
                AllLessonsServerTests.Solve(lesson, "bubble");
                Invoke(lesson, "Finish");
                yield return Until(() => services.Progress.IsCompleted("bubble") && string.IsNullOrEmpty(account.SyncStatus), account);
                Guid attempt = Get<Guid>(lesson, "_officialResultAttempt");
                var official = account.ResultFor(attempt)?.AttemptScore;
                Assert.That(official, Is.Not.Null);
                Assert.That(official.Stars, Is.InRange(1, 3));
                Assert.That(official.TimeScore.HasValue, Is.True);
                int expectedRanking = official.TimeScore.Value;
                Assert.That(expectedRanking, Is.InRange(0, 1000));

                LeaderboardResult ranked = null;
                for (int retry = 0; retry < 50; retry++)
                {
                    var read = account.LoadLeaderboardAsync(LeaderboardPeriod.AllTime, CancellationToken.None);
                    yield return Done(read, account);
                    ranked = read.GetAwaiter().GetResult();
                    if (ranked.Player?.Score == expectedRanking) break;
                    yield return new WaitForSecondsRealtime(.2f);
                }
                Assert.That(ranked?.Player?.Score, Is.EqualTo(expectedRanking), "Ranking follows verified stage time score from Backend");
                var close = services.SignOutAsync();
                yield return Done(close, account);
                close.GetAwaiter().GetResult();

                var fresh = new GameAccountService(api, Path.Combine(directory, "fresh"));
                var reopened = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), fresh, new Audio());
                var login = fresh.LoginAsync(email, password, CancellationToken.None);
                yield return Done(login, fresh);
                var reopen = reopened.SignInAsync(login.GetAwaiter().GetResult(), CancellationToken.None);
                yield return Done(reopen, fresh);
                reopen.GetAwaiter().GetResult();
                Assert.That(reopened.Progress.IsCompleted("bubble"), Is.True, "Progress must come from PostgreSQL on a fresh client");
                using var proof = UnityWebRequest.Get(api + "/api/game/me/completions/" + attempt.ToString("D"));
                proof.SetRequestHeader("Authorization", "Bearer " + login.GetAwaiter().GetResult().AccessToken);
                yield return proof.SendWebRequest();
                Assert.That(proof.result, Is.EqualTo(UnityWebRequest.Result.Success));
                var wireJson = (JsonSerializerSettings)typeof(GameAccountService)
                    .GetField("Json", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                var restoredResult = JsonConvert.DeserializeObject<ServerAttemptResult>(proof.downloadHandler.text, wireJson);
                Assert.That(restoredResult.Status, Is.EqualTo("CONFIRMED"));
                Assert.That(restoredResult.AttemptScore.Stars, Is.EqualTo(official.Stars));
                Assert.That(restoredResult.AttemptScore.Score, Is.EqualTo(official.Score));
                Assert.That(restoredResult.AttemptScore.TimeScore, Is.EqualTo(official.TimeScore));
                var board = fresh.LoadLeaderboardAsync(LeaderboardPeriod.Weekly, CancellationToken.None);
                yield return Done(board, fresh);
                Assert.That(board.GetAwaiter().GetResult().Player.Score, Is.EqualTo(expectedRanking));
                Assert.That(board.GetAwaiter().GetResult().Player.Id, Is.EqualTo(account.AccountId ?? session.UserId));
                string evidence = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".runtime", "redis-live-result.json"));
                Directory.CreateDirectory(Path.GetDirectoryName(evidence));
                File.WriteAllText(evidence, JsonConvert.SerializeObject(new {
                    lesson = "bubble", rankingPoints = expectedRanking, official.Score, official.TimeScore, official.Stars,
                    progressRestored = true, scoreFieldMatchesBackend = true, numericGameplayScoreAvailable = official.Score.HasValue, starsRestored = true,
                    freshClient = true
                }, Formatting.Indented));
                var signOut = reopened.SignOutAsync();
                yield return Done(signOut, fresh);
                signOut.GetAwaiter().GetResult();
            }
            finally
            {
                if (canvas) UnityEngine.Object.DestroyImmediate(canvas);
                Application.runInBackground = background;
                string owned = Path.GetFullPath(directory);
                string prefix = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "av-redis-");
                if (owned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(owned))
                    Directory.Delete(owned, true);
            }
        }

        private static IEnumerator Done(Task task, IAccountGame account)
        {
            yield return Until(() => task.IsCompleted, account);
            task.GetAwaiter().GetResult();
        }
        private static IEnumerator Until(Func<bool> done, IAccountGame account)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), account.SyncStatus);
                yield return null;
            }
            yield return null;
        }
        private static T Get<T>(object value, string name) => (T)LessonMember.Get(value, name);
        private static void Invoke(object value, string method, params object[] args) =>
            value.GetType().GetMethods(Fields).Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(value, args);
        private sealed class MemoryStore : IProgressStore
        {
            private ProgressSnapshot data = new();
            public ProgressSnapshot Load() => data.Copy();
            public void Save(ProgressSnapshot value) => data = value.Copy();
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

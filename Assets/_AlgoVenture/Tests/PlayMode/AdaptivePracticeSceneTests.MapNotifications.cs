using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private sealed class MapAccount : GameplaySceneTelemetryTests.TestAccount,
            IAccountGame, IAccountRevisions, INextPlayAccount, IChallengeFeedbackAccount, IClassroomNoticeReader
        {
            internal int FeedReads, Suggestions;
            internal GameNotification[] Feed = Array.Empty<GameNotification>();
            internal NextPlaySuggestion Suggestion;
            internal bool FeedError, SuggestionError;
            internal TaskCompletionSource<GameNotification[]> Pending;
            internal TaskCompletionSource<NextPlaySuggestion> PendingSuggestion;
            internal TaskCompletionSource<bool> ReadReply;
            internal int ReadPosts;
            public int NotificationRevision { get; set; }
            public int ClassroomRevision => 0;
            public DateTimeOffset ServerNow => DateTimeOffset.UtcNow;
            public bool InForeground { get; set; } = true;

            public Task MarkNoticeReadAsync(string id, CancellationToken cancellation)
            {
                ReadPosts++;
                return ReadReply?.Task ?? Task.CompletedTask;
            }

            Task<LearnerClassroom[]> IAccountGame.LoadClassroomsAsync(CancellationToken cancellation) =>
                Task.FromResult(Array.Empty<LearnerClassroom>());

            Task<ProgressService> IAccountGame.OpenAsync(AuthSession session, CancellationToken cancellation)
            {
                AccountId = session.UserId;
                IsSignedIn = true;
                return Task.FromResult(new ProgressService(new Memory()));
            }

            Task IAccountGame.CloseAsync()
            {
                IsSignedIn = false;
                return Task.CompletedTask;
            }

            public Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation)
            {
                FeedReads++;
                if (FeedError) throw new GameServiceException("feed", 503);
                return Pending?.Task ?? Task.FromResult(Feed);
            }

            public Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation)
            {
                Suggestions++;
                if (SuggestionError) throw new GameServiceException("suggestion", 503);
                return PendingSuggestion?.Task ?? Task.FromResult(Suggestion);
            }

            public Task<LessonChallenge> IssueRecommendedExerciseAsync(string lessonId, int level, string exerciseId,
                CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation) =>
                throw new NotSupportedException();
            public Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation) =>
                throw new NotSupportedException();
        }

        private const string WorldMapScene = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
        private static MapAccount NoticeAccount() => new()
        {
            AccountId = "map-qa-" + Guid.NewGuid().ToString("N"),
            Feed = new[] { new GameNotification
                { Kind = "map_timed_out", LessonId = "merge", Level = 0, AttemptId = Guid.NewGuid().ToString() } }
        };

        private static WorldMapFlow StartMap(MapAccount account) => StartMap(Services(account));

        private static WorldMapFlow StartMap(ApplicationServices services)
        {
            services.Progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "merge" }, Array.Empty<string>());
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(services);
            return map;
        }

        private static void ClearMapPreferences(string id)
        {
            PlayerPrefs.DeleteKey("AlgoVenture.Notifications.Seen." + id);
            PlayerPrefs.DeleteKey("AlgoVenture.AiRecommendation.Read." + id);
            PlayerPrefs.DeleteKey("AlgoVenture.AiRecommendation.Announced." + id);
        }

        private sealed class PendingWinAccount : GameplaySceneTelemetryTests.TestAccount, IMapLessonResume
        {
            internal readonly TaskCompletionSource<bool> Confirmed = new();
            internal int Reads;
            public bool HasPendingMapWin(string lessonId) => lessonId == "bubble" && !Confirmed.Task.IsCompleted;
            public Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation)
            {
                Reads++;
                return Confirmed.Task;
            }
        }

        [UnityTest]
        public IEnumerator MapWaitsForPendingWinBeforeBuildingDifficultyChoices()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = new PendingWinAccount { AccountId = "map-qa-" + Guid.NewGuid().ToString("N") };
            var services = Services(account);
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            try
            {
                map.Initialize(services);
                var catalog = (CurriculumCatalog)LessonMember.Get(map, "catalog");
                var open = (Task)typeof(WorldMapFlow).GetMethod("OpenLesson", Hidden).Invoke(map,
                    new object[] { catalog.FindLesson("bubble"), LearningMode.Challenge, null, null });
                Assert.That(account.Reads, Is.EqualTo(1));
                Assert.That(map.GetComponentInChildren<AlgoVenture.UI.ChallengeDifficultyPicker>(), Is.Null);
                services.Progress.CompleteBubbleLevel(0, false);
                account.Confirmed.SetResult(true);
                yield return null;
                var picker = map.GetComponentInChildren<AlgoVenture.UI.ChallengeDifficultyPicker>();
                Assert.That(picker, Is.Not.Null);
                var choices = (UnityEngine.UI.Button[])LessonMember.Get(picker, "_buttons");
                Assert.That(choices[1].interactable, Is.True);
                Assert.That(choices[2].interactable, Is.False);
                choices[1].onClick.Invoke();
                yield return new WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                Assert.That(services.PendingLesson?.DifficultyLevel, Is.EqualTo(1));
                Assert.That(account.Reads, Is.EqualTo(1));
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator MapCachesEmptyRepliesAndRetriesFailedSuggestions()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            try
            {
                var map = StartMap(account);
                void Poll() => typeof(WorldMapFlow).GetMethod("PollNotificationsAsync", Hidden).Invoke(map, null);
                Assert.That(account.Suggestions, Is.EqualTo(1));
                Poll();
                Assert.That(account.Suggestions, Is.EqualTo(1), "204 is a valid cached reply");
                account.NotificationRevision++;
                account.SuggestionError = true;
                Poll();
                Assert.That(account.Suggestions, Is.EqualTo(2));
                account.SuggestionError = false;
                Poll();
                Assert.That(account.Suggestions, Is.EqualTo(3));
                Poll();
                Assert.That(account.Suggestions, Is.EqualTo(3));
                account.Feed[0].AttemptId = Guid.NewGuid().ToString();
                Poll();
                Assert.That(account.Suggestions, Is.EqualTo(4));
                var previous = LessonMember.Get(map, "_gameNotifications");
                account.FeedError = true;
                Poll();
                Assert.That(LessonMember.Get(map, "_gameNotifications"), Is.SameAs(previous));
                Assert.That(LessonMember.Get(map, "_gameNotificationsUnavailable"), Is.True);
                account.FeedError = false;
                Poll();
                Assert.That(LessonMember.Get(map, "_gameNotificationsUnavailable"), Is.False);
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator MapIgnoresOverlappingPollsAndRechecksRevisionAfterReturningToForeground()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            try
            {
                var pending = account.Pending = new TaskCompletionSource<GameNotification[]>();
                var map = StartMap(account);
                typeof(WorldMapFlow).GetMethod("PollNotificationsAsync", Hidden).Invoke(map, null);
                Assert.That(account.FeedReads, Is.EqualTo(1));
                account.NotificationRevision++;
                account.InForeground = false;
                account.Pending = null;
                pending.SetResult(account.Feed);
                yield return null;
                yield return null;
                Assert.That(account.FeedReads, Is.EqualTo(1));
                account.InForeground = true;
                yield return null;
                yield return null;
                Assert.That(account.FeedReads, Is.EqualTo(2));
                Assert.That(account.Suggestions, Is.EqualTo(2));
                yield return null;
                Assert.That(account.FeedReads, Is.EqualTo(2), "No periodic map-only reload");
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator MapDropsOldResponsesOnAccountChange()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            var first = account.AccountId;
            try
            {
                var pending = account.Pending = new TaskCompletionSource<GameNotification[]>();
                var map = StartMap(account);
                account.AccountId = "new-" + first;
                account.Pending = null;
                pending.SetResult(account.Feed);
                yield return null;
                Assert.That(LessonMember.Get(map, "_gameNotificationOwner"), Is.Not.EqualTo(first));
                Assert.That(account.Suggestions, Is.Zero);
            }
            finally
            {
                ClearMapPreferences(first);
                ClearMapPreferences(account.AccountId);
            }
        }

        [UnityTest]
        public IEnumerator MapOnlyPublishesLatestRequestAndKeepsItsCache()
        {
            var account = NoticeAccount();
            var services = Services(account);
            var loader = new MapNotificationLoader(() => 10f);
            int count = 0;
            MapNotificationLoader.Result shown = default;
            void Publish(MapNotificationLoader.Result result) { shown = result; count++; }

            var pending = account.PendingSuggestion = new TaskCompletionSource<NextPlaySuggestion>();
            var old = loader.PollAsync(services, shown, () => true, Publish, default);
            Assert.That(account.Suggestions, Is.EqualTo(1));
            account.PendingSuggestion = null;
            account.Feed = NoticeAccount().Feed;
            account.Suggestion = new NextPlaySuggestion { ExerciseId = "latest" };
            var latest = loader.LoadAsync(services, shown, () => true, Publish, default, refreshProgress: true);
            yield return new WaitUntil(() => latest.IsCompleted);
            latest.GetAwaiter().GetResult();
            pending.SetResult(new NextPlaySuggestion { ExerciseId = "obsolete" });
            yield return new WaitUntil(() => old.IsCompleted);
            old.GetAwaiter().GetResult();
            Assert.That(count, Is.EqualTo(1));
            Assert.That(shown.Feed, Is.SameAs(account.Feed));
            Assert.That(shown.Suggestion, Is.SameAs(account.Suggestion));
            var again = loader.PollAsync(services, shown, () => true, Publish, default);
            yield return new WaitUntil(() => again.IsCompleted);
            again.GetAwaiter().GetResult();
            Assert.That(count, Is.EqualTo(2));
            Assert.That(account.Suggestions, Is.EqualTo(2));
            Assert.That(shown.Suggestion, Is.SameAs(account.Suggestion));
        }

        [UnityTest]
        public IEnumerator MapDropsPendingSuggestionAndCanPollAgain([Values(false, true)] bool cancel)
        {
            var account = NoticeAccount();
            var services = Services(account);
            var loader = new MapNotificationLoader(() => 0f);
            using var lifetime = new CancellationTokenSource();
            int count = 0;
            var pending = account.PendingSuggestion = new TaskCompletionSource<NextPlaySuggestion>();
            var task = loader.PollAsync(services, default, () => true, _ => count++, lifetime.Token);
            if (cancel) lifetime.Cancel();
            else account.AccountId = "new-" + account.AccountId;
            pending.SetResult(new NextPlaySuggestion { ExerciseId = "obsolete" });
            yield return new WaitUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
            Assert.That(count, Is.Zero);
            account.PendingSuggestion = null;
            var next = loader.PollAsync(services, default, () => true, _ => count++, default);
            yield return new WaitUntil(() => next.IsCompleted);
            next.GetAwaiter().GetResult();
            Assert.That(count, Is.EqualTo(1));
            Assert.That(account.Suggestions, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator MapRejectsResponsesFromPreviousSessionEvenOnSameAccount([Values(true, false)] bool reopen)
        {
            var account = NoticeAccount();
            var services = Services(account);
            var session = new AuthSession(account.AccountId, "Test", "local", long.MaxValue);
            services.SignInAsync(session, default).GetAwaiter().GetResult();
            var progress = services.Progress;
            var pending = account.Pending = new TaskCompletionSource<GameNotification[]>();
            var loader = new MapNotificationLoader(() => 1f);
            int count = 0;
            var task = loader.PollAsync(services, default, () => true, _ => count++, default);
            Assert.That(account.FeedReads, Is.EqualTo(1));
            services.SignOutAsync().GetAwaiter().GetResult();
            Assert.That(account.IsSignedIn, Is.False);
            if (reopen) services.SignInAsync(session, default).GetAwaiter().GetResult();
            Assert.That(services.Progress, Is.Not.SameAs(progress));
            pending.SetResult(account.Feed);
            yield return new WaitUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
            Assert.That(count, Is.Zero);
            Assert.That(account.Suggestions, Is.Zero);
        }

        [Test]
        public void MapDoesNotPollWhileSignedOutInBackgroundOrUnderMaintenance()
        {
            var account = NoticeAccount();
            var services = Services(account);
            var loader = new MapNotificationLoader(() => 0f);
            void CheckBlocked()
            {
                Assert.That(loader.RefreshDue(services), Is.False);
                loader.PollAsync(services, default, () => true, _ => Assert.Fail("Unexpected refresh"), default)
                    .GetAwaiter().GetResult();
                Assert.That(account.FeedReads, Is.Zero);
            }
            services.MaintenanceActive = true;
            CheckBlocked();
            services.MaintenanceActive = false;
            account.InForeground = false;
            CheckBlocked();
            account.InForeground = true;
            account.IsSignedIn = false;
            CheckBlocked();
            account.IsSignedIn = true;
            Assert.That(loader.RefreshDue(services), Is.True);
        }

        [UnityTest]
        public IEnumerator OpeningAMakeupRetriesAFailedReadAfterClosingTheBell()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            var notice = new GameNotification
            {
                Id = "19", ClassroomId = "old", AssignmentId = "child", Kind = "WORK_CANCELED",
                Title = "Đợt bù • Bubble • Lớp SE1", Message = "Đã hủy • Câu hỏi sai"
            };
            account.Feed = new[] { notice };
            var reply = account.ReadReply = new TaskCompletionSource<bool>();
            var services = Services(account);
            try
            {
                var map = StartMap(services);
                typeof(WorldMapFlow).GetMethod("OpenNotifications", Hidden).Invoke(map, null);
                var panel = (NextActionsScreen)LessonMember.Get(map, "_nextActions");
                var labels = panel.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text);
                Assert.That(labels.Any(text => text.Contains(notice.Title)), Is.True);
                Assert.That(labels.Any(text => text.Contains(notice.Message)), Is.True);
                Assert.That(LessonMember.Get(map, "_notificationCount"), Is.EqualTo(1));
                typeof(WorldMapFlow).GetMethod("OpenNotificationAssignment", Hidden).Invoke(map, new object[] { notice });
                Assert.That(LessonMember.Get(map, "_nextActions"), Is.Null);
                Assert.That(LessonMember.Get(map, "_classroom"), Is.Not.Null);
                Assert.That(account.ReadPosts, Is.EqualTo(1));
                reply.SetException(new GameServiceException("Offline", 503));
                yield return null;
                yield return null;
                Assert.That(services.Notifications.HasPendingReads, Is.True);
                Assert.That(notice.Read, Is.False);
                account.ReadReply = null;
                var retry = typeof(WorldMapFlow).GetMethod("RetryNoticeReads", Hidden);
                LessonMember.Set(map, "_nextNoticeRetry", 0f);
                account.InForeground = false;
                retry.Invoke(map, null);
                Assert.That(account.ReadPosts, Is.EqualTo(1));
                account.InForeground = true;
                retry.Invoke(map, null);
                retry.Invoke(map, null);
                Assert.That(account.ReadPosts, Is.EqualTo(2));
                Assert.That(notice.Read, Is.True);
                Assert.That(services.Notifications.HasPendingReads, Is.False);
                Assert.That(LessonMember.Get(map, "_notificationCount"), Is.Zero);
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator MapRepeatedBellOpenAndCloseLeavesNoCardsAndReusesSuggestion()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            try
            {
                var map = StartMap(account);
                var open = typeof(WorldMapFlow).GetMethod("OpenNotifications", Hidden);
                var close = typeof(WorldMapFlow).GetMethod("CloseNotifications", Hidden);
                for (int i = 0; i < 50; i++)
                {
                    open.Invoke(map, null);
                    Assert.That(LessonMember.Get(map, "_nextActions"), Is.Not.Null);
                    close.Invoke(map, null);
                    yield return null;
                }
                Assert.That(map.GetComponentsInChildren<NextActionsScreen>(true), Is.Empty);
                Assert.That(account.Suggestions, Is.EqualTo(1));
                Assert.That(account.FeedReads, Is.EqualTo(51));
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator MapBellAndAiUseIndependentCards([Values(1920, 1440, 1366, 960, 390, 844, 320)] int width)
        {
            int height = width switch
            {
                1920 => 1080, 1440 => 810, 1366 => 768, 960 => 540, 390 => 844, 844 => 390, _ => 640
            };
            bool mobile = width < 960;
            using var display = mobile ? new ReviewPhone(width, height, 160) : null;
            display?.ApplyDisplayMetrics(width, height);
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            account.Suggestion = new NextPlaySuggestion
            {
                LessonId = "merge", ExerciseId = "qa-merge", ModelVersion = "test", ReasonCode = "review_ai"
            };
            var map = StartMap(account);
            var camera = CameraForCapture(map.GetComponentInParent<Canvas>().rootCanvas, width, height);
            // Thanh điều hướng định vị theo pixel của Canvas Overlay. Giữ 1 đơn vị thế giới = 1 pixel khi chụp.
            camera.orthographic = true;
            camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(width / 2f, height / 2f, -10f);
            try
            {
                yield return null;
                Assert.That(LessonMember.Get(map, "_notificationCount"), Is.Zero, "Practice hints are separate from notices.");
                typeof(WorldMapFlow).GetMethod("OpenNotifications", Hidden).Invoke(map, null);
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(LessonMember.Get(map, "_notificationCount"), Is.Zero);
                Assert.That(LessonMember.Get(map, "_nextActions"), Is.Not.Null);
                WriteCapture(camera, $"map-{width}-bell");
                typeof(WorldMapFlow).GetMethod("OpenAiRecommendation", Hidden).Invoke(map, null);
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(LessonMember.Get(map, "_nextActions"), Is.Null);
                Assert.That(((LessonLaunch)LessonMember.Get(map, "_aiRecommendation")).MapExerciseId, Is.EqualTo("qa-merge"));
                Assert.That(account.Suggestions, Is.EqualTo(1));
                if (mobile)
                {
                    var nav = (RectTransform)LessonMember.Get(map, "_bottomNav");
                    var panel = (RectTransform)LessonMember.Get(map, "_aiPanel");
                    var navTop = nav.TransformPoint(nav.rect.max).y;
                    Assert.That(navTop, Is.InRange(40f, 100f), "Bottom navigation must stay at the bottom");
                    Assert.That(panel.TransformPoint(panel.rect.min).y, Is.GreaterThanOrEqualTo(navTop));
                }
                WriteCapture(camera, $"map-{width}-ai");
            }
            finally
            {
                DisposeCapture(camera);
                ClearMapPreferences(account.AccountId);
            }
        }
#endif
    }
}

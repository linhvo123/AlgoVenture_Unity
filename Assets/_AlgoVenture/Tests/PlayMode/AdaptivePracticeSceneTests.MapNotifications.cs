using System;
using System.Collections;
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
            IAccountRevisions, INextPlayAccount, IChallengeFeedbackAccount
        {
            internal int FeedReads, Suggestions;
            internal GameNotification[] Feed = Array.Empty<GameNotification>();
            internal NextPlaySuggestion Suggestion;
            internal bool FeedError, SuggestionError;
            internal TaskCompletionSource<GameNotification[]> Pending;
            public int NotificationRevision { get; set; }
            public int ClassroomRevision => 0;
            public bool InForeground { get; set; } = true;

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
                return Task.FromResult(Suggestion);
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

        private static WorldMapFlow StartMap(MapAccount account)
        {
            var services = Services(account);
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

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator MapBellAndAiUseIndependentCards([Values(false, true)] bool mobile)
        {
            int width = mobile ? 390 : 1366, height = mobile ? 844 : 768;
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
            try
            {
                yield return null;
                Assert.That(LessonMember.Get(map, "_notificationCount"), Is.EqualTo(1));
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

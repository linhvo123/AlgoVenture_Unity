using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private sealed class LaunchAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            internal int Refreshes;
            internal readonly TaskCompletionSource<bool> Rules = new();

            public override Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation)
            {
                Refreshes++;
                return Rules.Task;
            }

            Task<ProgressService> IAccountGame.OpenAsync(AuthSession session, CancellationToken cancellation) =>
                Task.FromResult(new ProgressService(new Memory()));
        }

        private sealed class LaunchNavigator : ISceneNavigator
        {
            internal int Loads;
            public bool IsLoading { get; set; }

            public Task NavigateAsync(AppScene scene)
            {
                Assert.That(scene, Is.EqualTo(AppScene.Learning));
                Loads++;
                return Task.CompletedTask;
            }
        }

        private static Task OpenBubbleFromMap(WorldMapFlow map, int? level)
        {
            var catalog = (CurriculumCatalog)LessonMember.Get(map, "catalog");
            return (Task)typeof(WorldMapFlow).GetMethod("OpenLesson", Hidden).Invoke(map,
                new object[] { catalog.FindLesson("bubble"), LearningMode.Challenge, level, null });
        }

        [UnityTest]
        public IEnumerator MapOpensOnceAndDropsStaleRules([Values("ok", "sameAccount", "navigating", "offline")] string scenario)
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = new LaunchAccount { AccountId = Guid.NewGuid().ToString("N") };
            var navigation = new LaunchNavigator();
            var services = new ApplicationServices(new ProgressService(new Memory()), navigation, account, new Audio());
            var map = StartMap(services);
            try
            {
                var first = OpenBubbleFromMap(map, 0);
                Assert.That(first.IsCompleted, Is.False);
                Assert.That(OpenBubbleFromMap(map, 0).IsCompleted, Is.True);
                Assert.That(account.Refreshes, Is.EqualTo(1));
                Assert.That(navigation.Loads, Is.Zero);
                if (scenario == "sameAccount")
                {
                    services.SignOutAsync().GetAwaiter().GetResult();
                    services.SignInAsync(new AuthSession(account.AccountId, "Test", "local"), default).GetAwaiter().GetResult();
                }
                if (scenario == "navigating") navigation.IsLoading = true;
                if (scenario == "offline") account.Rules.SetException(new GameServiceException("offline", 0));
                else account.Rules.SetResult(true);
                yield return new UnityEngine.WaitUntil(() => first.IsCompleted);
                first.GetAwaiter().GetResult();
                bool opened = scenario is "ok" or "offline";
                Assert.That(navigation.Loads, Is.EqualTo(opened ? 1 : 0));
                Assert.That(services.PendingLesson?.LessonId, Is.EqualTo(opened ? "bubble" : null));
                Assert.That(LessonMember.Get(map, "_openingLesson"), Is.False);
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator MapCancellingDifficultyRestoresLessonWithoutStartingRound()
        {
            yield return SceneManager.LoadSceneAsync(WorldMapScene);
            var account = NoticeAccount();
            var services = Services(account);
            var map = StartMap(services);
            try
            {
                var layout = (MapJourneyLayout)LessonMember.Get(map, "journeyLayout");
                layout.SetExpanded(0);
                var bubble = Array.Find(map.GetComponentsInChildren<MapLessonView>(), node => node.lessonId == "bubble");
                Assert.That(bubble, Is.Not.Null);
                bubble.GetComponent<Button>().onClick.Invoke();
                var popup = (MapLessonPopup)LessonMember.Get(map, "lessonPopup");
                Assert.That(popup.IsShowingLesson, Is.True);
                Assert.That(popup.challenge.interactable, Is.True);
                var open = OpenBubbleFromMap(map, null);
                var picker = map.GetComponentInChildren<ChallengeDifficultyPicker>();
                Assert.That(popup.IsShowingLesson, Is.False);
                ((Button)LessonMember.Get(picker, "_close")).onClick.Invoke();
                yield return new UnityEngine.WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                Assert.That(popup.IsShowingLesson, Is.True);
                Assert.That(popup.challenge.isActiveAndEnabled && popup.challenge.interactable, Is.True);
                Assert.That(services.PendingLesson, Is.Null);
                Assert.That(LessonMember.Get(map, "_openingLesson"), Is.False);
            }
            finally { ClearMapPreferences(account.AccountId); }
        }
    }
}

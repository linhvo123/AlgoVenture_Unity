#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private static readonly string[] AllMapLessons = {
            "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
            "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs",
            "linked-list", "linked-traversal", "linked-search", "linked-insertion", "linked-deletion", "linked-reversal",
            "stack-push", "stack-pop", "stack-peek", "stack-mixed", "queue-enqueue", "queue-dequeue", "queue-peek", "queue-mixed",
            "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete", "graph-basics", "bfs", "dfs", "dijkstra"
        };
        private static readonly string[] LevelAdviceLessons = {
            "bubble", "selection", "insertion", "merge", "quick", "linear", "binary", "stack-mixed", "queue-mixed",
            "graph-basics", "bfs", "dfs", "dijkstra"
        };

        [UnityTest] public IEnumerator EasyOpensTheNextLessonOrFinishesTheTopic([ValueSource(nameof(AllMapLessons))] string id) =>
            VerifyFirstStageResult(id);

        [UnityTest] public IEnumerator ReplayingEasyOffersNoSecondUnlock([ValueSource(nameof(AllMapLessons))] string id) =>
            VerifyFirstStageResult(id, replay: true, hard: true);

        [UnityTest] public IEnumerator BubbleEasyReplayHidesLockedHardRecommendation() =>
            VerifyFirstStageResult("bubble", replay: true, hard: true, bubbleHardLocked: true);

        [UnityTest] public IEnumerator AllSelectableGamesCanPlayTheRecommendedMedium([ValueSource(nameof(LevelAdviceLessons))] string id) =>
            VerifyFirstStageResult(id, replay: true);

        [UnityTest]
        public IEnumerator MergeMediumOffersReplayHardAndTheLatestUnlockedDemo([Values("quick", "linear", "")] string destination)
        {
            var catalog = MainCurriculum;
            var services = Services(new TopicAccount());
            services.FindNextJourneyDemo = catalog.NextJourneyDemo;
            int passed = destination == "" ? AllMapLessons.Length - 1 : Array.IndexOf(AllMapLessons, destination);
            services.Progress.ApplyServerMapProgress(AllMapLessons.Take(passed),
                AllMapLessons.Take(destination == "" ? passed : passed + 1), Array.Empty<string>());
            services.SelectLesson("merge", "Merge Sort", LearningMode.Challenge, bubbleLevel: 1);

            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var merge = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "MergeLesson");
            var result = LessonMember.Get(merge, "_result");
            FinishFirstMapLesson(merge, "merge");
            yield return null;

            var replay = (Button)LessonMember.Get(result, "_retry");
            var hard = (Button)LessonMember.Get(result, "_next");
            AssertLocalizedLabel(replay, "Chơi thêm một vòng", "Play another round");
            AssertLocalizedLabel(hard, "Chơi mức Khó", "Play on Hard");
            Assert.That(ResultLabels(result), Does.Not.Contain(GameLanguage.Text("Thử thêm một vòng với Cáo nhé?")));
            var demo = (Button)LessonMember.Get(result, "_topicDemo");
            if (destination == "")
            {
                Assert.That(demo, Is.Null);
                LessonConfirmationSceneTests.Confirm(replay);
                yield return null;
                Assert.That((bool)LessonMember.Get(result, "IsOpen"), Is.False);
                Assert.That((int)LessonMember.Get(merge, "_level"), Is.EqualTo(1));
                yield break;
            }
            var title = catalog.topics.SelectMany(t => t.lessons).Single(l => l.id == destination).title;
            Assert.That(demo.IsInteractable(), Is.True);
            Assert.That(VisibleLabel(demo), Is.EqualTo(GameLanguage.Text($"Xem demo {title}")));
            if (destination == "linear")
            {
                hard.onClick.Invoke();
                yield return null;
                Assert.That((int)LessonMember.Get(merge, "_level"), Is.EqualTo(2));
                yield break;
            }
            demo.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo("quick"));
            Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Demo));
            Assert.That(services.PendingLesson.ProgressionDemo, Is.True);
            var quick = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "QuickLesson");
            Assert.That((bool)LessonMember.Get(quick, "_demo"), Is.True);
        }

        [UnityTest]
        public IEnumerator FoxFollowsTheWholeMapFromEasyToMediumToHard([Values(0, 1, 2, 3)] int nextLevel)
        {
            var catalog = MainCurriculum;
            var services = Services(new TopicAccount());
            services.FindNextJourneyDemo = catalog.NextJourneyDemo;
            services.IsCurriculumComplete = catalog.IsComplete;
            var progress = services.Progress;
            var topics = catalog.topics.Skip(1).Select(t => t.id);
            const string quick = "quick";
            string source = nextLevel == 1 ? "dijkstra" : quick;
            string destination = nextLevel == 0 ? "linear" : "bubble";
            int length = nextLevel == 0 ? Array.IndexOf(AllMapLessons, destination) : AllMapLessons.Length;
            var easy = AllMapLessons.Take(length).Where(id => nextLevel != 1 || id != source);
            progress.ApplyServerMapProgress(easy, AllMapLessons.Take(length + 1), topics);
            if (nextLevel >= 2)
            {
                var firstTwo = new[] { 1, 2 };
                var staged = AllMapLessons.Where(id => ChallengeProgression.ForLesson(id) == ChallengeProgression.Kind.SequentialStages);
                progress.ApplyServerCompletions(nextLevel == 3 ? staged : Array.Empty<string>(),
                    firstTwo, firstTwo, firstTwo, firstTwo, firstTwo, firstTwo);
                progress.ApplyServerCourseStages(staged.ToDictionary(id => id, _ => 2));
                progress.ApplyServerMapDifficulties(LevelAdviceLessons.Where(id => nextLevel == 3 || id != source)
                    .ToDictionary(id => id, _ => nextLevel == 3 ? new[] { "medium", "hard" } : new[] { "medium" }));
            }
            if (nextLevel == 0) progress.ApplyServerMapDifficulties(new System.Collections.Generic.Dictionary<string, string[]>
            {
                ["merge"] = new[] { "medium" }
            });
            services.SelectLesson(source, source == quick ? "Quick Sort" : "Dijkstra", LearningMode.Challenge,
                bubbleLevel: nextLevel == 1 ? 0 : 1);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
            FinishFirstMapLesson(lesson, source);
            if (nextLevel == 1) progress.ApplyServerMapProgress(AllMapLessons, AllMapLessons, topics);
            yield return null;

            var result = LessonMember.GetIfPresent(lesson, "_result") ?? LessonMember.Get(LessonMember.Get(lesson, "_view"), "_result");
            if (nextLevel == 3)
            {
                Assert.That(catalog.IsComplete(progress), Is.True);
                Assert.That(LessonMember.Get(result, "_topicDemo"), Is.Null);
                yield break;
            }
            Assert.That(progress.IsMapRoundCleared(source, nextLevel == 1 ? 0 : 1), Is.True);
            var demo = (Button)LessonMember.Get(result, "_topicDemo");
            Assert.That(demo.IsInteractable(), Is.True);
            var levelLabel = new[] { "Dễ", "Thường", "Khó" }[nextLevel];
            if (nextLevel == 0)
                Assert.That(VisibleLabel(demo), Does.Not.Contain(GameLanguage.Text(levelLabel)));
            else
                Assert.That(VisibleLabel(demo), Does.Contain(GameLanguage.Text(levelLabel)));
            demo.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo(destination));
            Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Demo));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(nextLevel));
            var playback = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name ==
                (nextLevel == 0 ? "SearchLesson" : "BubbleLesson"));
            DemoComplexitySceneTests.SeekPenultimate(playback)();
            var play = playback.GetComponentsInChildren<Button>().Single(b => b.name is "Play demo" or "Phát demo");
            float deadline = Time.realtimeSinceStartup + 10;
            while (!play.IsInteractable() || !VisibleLabel(play).Contains(GameLanguage.Text(levelLabel)))
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Demo did not reach the play button.");
                yield return null;
            }
            play.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Challenge));
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo(destination));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(nextLevel));
        }

        [TestCase("linked-list", 1)]
        [TestCase("linked-list", 2)]
        [TestCase("matrix", 1)]
        [TestCase("matrix", 2)]
        [TestCase("tree-basics", 1)]
        [TestCase("tree-basics", 2)]
        public void JourneyResumesTheExactStage(string lessonId, int level)
        {
            var catalog = MainCurriculum;
            var progress = Services(new TopicAccount()).Progress;
            progress.ApplyServerMapProgress(AllMapLessons, AllMapLessons, catalog.topics.Select(t => t.id));
            progress.ApplyServerMapDifficulties(LevelAdviceLessons.ToDictionary(id => id, _ => new[] { "medium", "hard" }));
            var stages = Enumerable.Range(1, level).ToArray();
            progress.ApplyServerCompletions(AllMapLessons.Where(id => id != lessonId), linkedConstructionStages: stages);
            progress.ApplyServerCourseStages(new System.Collections.Generic.Dictionary<string, int> { [lessonId] = level });
            var demo = catalog.NextJourneyDemo(progress);
            Assert.That(demo.LessonId, Is.EqualTo(lessonId));
            Assert.That(demo.DifficultyLevel, Is.EqualTo(level));
            Assert.That(demo.Mode, Is.EqualTo(LearningMode.Demo));
            Assert.That(catalog.IsComplete(progress), Is.False);
        }

        private static readonly string[] LegacyCourses = {
            "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs",
            "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete"
        };
        [UnityTest] public IEnumerator StageOneCanUnlockTheNextLessonBeforeALegacyCourseEnds([ValueSource(nameof(LegacyCourses))] string id) =>
            VerifyFirstStageResult(id, separateCourseAttempts: false);

        private static readonly string[] OutOfOrderWins = { "merge", "linked-search", "stack-pop", "queue-dequeue", "bst-search", "bfs" };
        [UnityTest] public IEnumerator TheLastMissingEasyCompletesItsTopicOutOfOrder([ValueSource(nameof(OutOfOrderWins))] string id) =>
            VerifyFirstStageResult(id, lastMissing: true);

        [UnityTest] public IEnumerator OldAccessToLinkedListStillAnnouncesItsNewlyEarnedTopic() =>
            VerifyFirstStageResult("merge", lastMissing: true, legacyTopicPreviouslyOpen: false);

        [UnityTest] public IEnumerator OldAccessToTheLinkedTopicDoesNotAnnounceItTwice() =>
            VerifyFirstStageResult("merge", lastMissing: true, legacyTopicPreviouslyOpen: true);

        private static readonly string[] FinalLessons = { "matrix-dfs", "linked-reversal", "stack-mixed", "queue-mixed", "bst-delete", "dijkstra" };
        [UnityTest] public IEnumerator LastListedLessonDoesNotFinishATopicWithAnEarlierEasyMissing([ValueSource(nameof(FinalLessons))] string id) =>
            VerifyFirstStageResult(id, earlierMissing: true);

        [UnityTest] public IEnumerator BubbleCanOpenSelectionWhileFullCompletionAndAiAreUnavailable() =>
            VerifyFirstStageResult("bubble", learner: false);

        [UnityTest] public IEnumerator PendingLevelAdviceShowsTheFirstRouteSuggestionWithoutAnAiCardOrBadge()
        {
            var account = new TopicAccount();
            account.Advice.AttemptId = account.Issued.ToString();
            var services = Services(account);
            services.Progress.ApplyServerMapProgress(Array.Empty<string>(), new[] { "bubble" }, Array.Empty<string>());
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            flow.Initialize(services);
            yield return null;
            flow.GetType().GetMethod("OpenNotifications", Hidden).Invoke(flow, null);
            yield return null;
            var bell = (MonoBehaviour)LessonMember.Get(flow, "_nextActions");
            Assert.That(bell, Is.Not.Null);
            Assert.That((int)LessonMember.Get(flow, "_notificationCount"), Is.Zero);
            var badge = (Button)LessonMember.Get(flow, "_notificationAction");
            Assert.That(VisibleLabel(badge), Is.EqualTo(GameLanguage.Text("Thông báo")));
            var labels = bell.GetComponentsInChildren<TMP_Text>().Select(t => GameLanguage.Text(t.text)).ToArray();
            Assert.That(labels, Does.Contain(GameLanguage.IsEnglish ? "Recommended next lesson" : "Bài nên chơi tiếp theo"));
            Assert.That(labels.Any(t => t.Contains("%") || t.Contains("Extra practice") || t.Contains("Keep practicing") ||
                t.Contains("Mở luyện tập") || t.Contains("Open practice") || t.Contains("AI")), Is.False);
            var play = bell.GetComponentsInChildren<Button>().Single(button =>
                VisibleLabel(button) == (GameLanguage.IsEnglish ? "Play this lesson" : "Chơi bài này"));
            play.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson?.LessonId, Is.EqualTo("bubble"));
        }

        [UnityTest]
        public IEnumerator MapAiBannerOpensSeparateBilingualSuggestionAndChimesOnce()
        {
            var account = new TopicAccount { AccountId = "ai-map-test-" + Guid.NewGuid().ToString("N") };
            var audio = new ReviewAudio();
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), account, audio);
            services.Progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "merge" }, Array.Empty<string>());
            bool wasEnglish = GameLanguage.IsEnglish;
            string exercise = "map-v1-merge-easy-" + Guid.NewGuid().ToString("N");
            try
            {
                GameLanguage.Select(false);
                yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
                var flow = Object.FindAnyObjectByType<WorldMapFlow>();
                flow.Initialize(services);
                yield return null;
                var ai = (Button)LessonMember.Get(flow, "_aiAction");
                var bell = (Button)LessonMember.Get(flow, "_notificationAction");
                var badge = (RectTransform)LessonMember.Get(flow, "_aiBadge");
                Assert.That(ai.transform.parent, Is.EqualTo(bell.transform.parent));
                var aiRect = (RectTransform)ai.transform;
                var bellRect = (RectTransform)bell.transform;
                Assert.That(aiRect.anchoredPosition.y, Is.EqualTo(bellRect.anchoredPosition.y));
                Assert.That(aiRect.anchoredPosition.x, Is.GreaterThan(bellRect.anchoredPosition.x + bellRect.rect.width));
                Assert.That(aiRect.rect.width, Is.GreaterThanOrEqualTo(44));
                LessonMember.Set(flow, "_gameNotificationOwner", account.AccountId);
                LessonMember.Set(flow, "_nextPlaySuggestion", new NextPlaySuggestion {
                    LessonId = "merge", Level = 0, ReasonCode = "review_ai", ExerciseId = exercise, ModelVersion = "test"
                });
                var refresh = flow.GetType().GetMethod("RefreshNotifications", Hidden);
                refresh.Invoke(flow, null);
                yield return null;
                var banner = flow.GetComponentInChildren<AiRecommendationToast>();
                Assert.That(banner, Is.Not.Null);
                Assert.That(badge.gameObject.activeSelf, Is.True);
                Assert.That(audio.AiNotifications, Is.EqualTo(1));
                Assert.That((int)LessonMember.Get(flow, "_notificationCount"), Is.Zero);
                banner.GetComponent<Button>().onClick.Invoke();
                Assert.That(badge.gameObject.activeSelf, Is.False);
                var panel = (RectTransform)LessonMember.Get(flow, "_aiPanel");
                var play = (Button)LessonMember.Get(flow, "_aiPlay");
                var title = (TMP_Text)LessonMember.Get(flow, "_aiTitle");
                Assert.That(title.text, Is.EqualTo("Sắp xếp trộn · Dễ"));
                Assert.That(VisibleLabel(play), Is.EqualTo("Luyện bài này"));
                GameLanguage.Select(true);
                Assert.That(title.text, Is.EqualTo("Merge Sort · Easy"));
                Assert.That(VisibleLabel(play), Is.EqualTo("Practice this lesson"));
                refresh.Invoke(flow, null);
                yield return null;
                Assert.That(audio.AiNotifications, Is.EqualTo(1));
                Assert.That(flow.GetComponentInChildren<AiRecommendationToast>(), Is.Null);
                bell.onClick.Invoke();
                var notifications = (MonoBehaviour)LessonMember.Get(flow, "_nextActions");
                Assert.That(panel.gameObject.activeSelf, Is.False);
                Assert.That(notifications.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("Merge Sort")), Is.False);
                ai.onClick.Invoke();
                play.onClick.Invoke();
                yield return null;
                Assert.That(services.PendingLesson?.MapExerciseId, Is.EqualTo(exercise));

                flow.GetType().GetMethod("CloseAiRecommendation", Hidden).Invoke(flow, null);
                audio.Enabled = false;
                LessonMember.Set(flow, "_nextPlaySuggestion", new NextPlaySuggestion {
                    LessonId = "merge", Level = 0, ReasonCode = "review_ai", ExerciseId = exercise + "-new", ModelVersion = "test"
                });
                refresh.Invoke(flow, null);
                yield return null;
                Assert.That(flow.GetComponentInChildren<AiRecommendationToast>(), Is.Not.Null);
                Assert.That(audio.AiNotifications, Is.EqualTo(1));
            }
            finally
            {
                GameLanguage.Select(wasEnglish);
                PlayerPrefs.DeleteKey("AlgoVenture.AiRecommendation.Read." + account.AccountId);
                PlayerPrefs.DeleteKey("AlgoVenture.AiRecommendation.Announced." + account.AccountId);
            }
        }

        [UnityTest] public IEnumerator BellSuggestsRetryingTheLatestQueueRoundBeforeOlderBubbleAdvice()
        {
            var account = new TopicAccount();
            var services = Services(account);
            const string queue = "queue-dequeue";
            services.Progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection", queue }, new[] { "queue" });
            services.Progress.SetBubbleNextAction(new BubbleNextAction
            {
                attemptId = Guid.NewGuid().ToString(), kind = "demo", targetDifficulty = "easy"
            });
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            flow.Initialize(services);
            yield return null;
            flow.GetType().GetMethod("OpenNotifications", Hidden).Invoke(flow, null);
            yield return null;
            var result = new GameNotification { Kind = "map_timed_out", LessonId = queue, Level = 0, AttemptId = Guid.NewGuid().ToString() };
            LessonMember.Set(flow, "_gameNotificationOwner", account.AccountId);
            LessonMember.Set(flow, "_gameNotifications", new[] { result });
            flow.GetType().GetMethod("RefreshNotifications", Hidden).Invoke(flow, null);
            yield return null;
            var bell = (MonoBehaviour)LessonMember.Get(flow, "_nextActions");
            var labels = bell.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
            Assert.That(labels, Does.Contain(GameLanguage.IsEnglish
                ? "You ran out of time here. Try this round again." : "Bạn vừa hết giờ ở màn này. Thử lại để tiếp tục."));
            Assert.That(labels, Does.Not.Contain(GameLanguage.Text("Chơi lại mức Dễ")));
            var play = bell.GetComponentsInChildren<Button>().Single(button =>
                VisibleLabel(button) == (GameLanguage.IsEnglish ? "Play this lesson" : "Chơi bài này"));
            play.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo(queue));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.Zero);
        }

        private static readonly string[] BellReceipts = { "nextLesson", "nextTopic", "historical" };
        [UnityTest] public IEnumerator BellUsesTheUnlockedLessonFromTheSpecificMergeAttempt([ValueSource(nameof(BellReceipts))] string scenario)
        {
            var account = new TopicAccount();
            var services = Services(account);
            bool completesArray = scenario == "nextTopic";
            bool hasReceipt = scenario != "historical";
            string target = completesArray ? "linked-list" : "quick";
            var passed = AllMapLessons.Take(completesArray ? Array.IndexOf(AllMapLessons, "linked-list") : 4).ToArray();
            services.Progress.ApplyServerMapProgress(passed, passed.Append(target), completesArray ? new[] { "linked" } : Array.Empty<string>());
            services.Progress.ApplyServerMapUnlock(hasReceipt ? account.Issued : Guid.NewGuid(), target, completesArray ? "linked" : null);
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            flow.Initialize(services);
            yield return null;
            flow.GetType().GetMethod("OpenNotifications", Hidden).Invoke(flow, null);
            yield return null;
            var item = new GameNotification { Kind = "map_completed", LessonId = "merge", Level = 0, AttemptId = account.Issued.ToString() };
            LessonMember.Set(flow, "_gameNotificationOwner", account.AccountId);
            LessonMember.Set(flow, "_gameNotifications", new[] { item });
            flow.GetType().GetMethod("RefreshNotifications", Hidden).Invoke(flow, null);
            yield return null;
            var bell = (MonoBehaviour)LessonMember.Get(flow, "_nextActions");
            var action = hasReceipt ? (GameLanguage.IsEnglish ? "Watch introduction" : "Xem giới thiệu")
                : (GameLanguage.IsEnglish ? "Reopen lesson" : "Mở lại bài");
            var chosen = bell.GetComponentsInChildren<Button>().Single(button => VisibleLabel(button) == action);
            Assert.That(chosen.IsInteractable(), Is.True);
            chosen.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo(hasReceipt ? target : "merge"));
            Assert.That(services.PendingLesson.Mode, Is.EqualTo(hasReceipt ? LearningMode.Demo : LearningMode.Challenge));
            Assert.That(services.PendingLesson.ProgressionDemo, Is.EqualTo(hasReceipt));
            Assert.That(services.Progress.HasPassedMapEasy(target), Is.False);
        }

        [Test] public void LegacyStageKeepsItsLogIdOnlyUntilTheNextBoardBegins()
        {
            var account = new TopicAccount();
            var session = new GameplayAttemptSession(account, () => 0f, error => Assert.Fail(error.Message));
            var attempt = session.Begin("tree-basics", 0, 1, null, account.Issued, new { stage = 1 }, serverIssued: true);
            session.CompleteStage(2f, 100);
            Assert.That(session.CompletedLogId, Is.EqualTo(attempt));
            Assert.That(session.CompletedAttempt, Is.EqualTo(Guid.Empty));
            session.Stage(new { stage = 2 }, 2f);
            Assert.That(session.CompletedLogId, Is.EqualTo(Guid.Empty));
            Assert.That(session.CompletedAttempt, Is.EqualTo(Guid.Empty));
        }

        [UnityTest] public IEnumerator RejectedBubbleWinDiscardsALaterAiRecommendation() =>
            RejectBubbleWin(rejectFirst: true);

        [UnityTest] public IEnumerator RejectedBubbleWinRemovesAnAlreadyVisibleAiRecommendation() =>
            RejectBubbleWin(rejectFirst: false);

        private IEnumerator RejectBubbleWin(bool rejectFirst)
        {
            var account = new TopicAccount { State = AttemptSyncState.Syncing, Pending = new TaskCompletionSource<LevelRecommendation>() };
            account.Advice.LessonId = "bubble";
            var services = Services(account);
            services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "easy", "medium" } });
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge, bubbleLevel: 0);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "BubbleLesson");
            FinishFirstMapLesson(lesson, "bubble");
            yield return null;
            Assert.That(account.Advice.AttemptId, Is.EqualTo(account.Issued.ToString()));
            var result = LessonMember.Get(lesson, "_result");
            Button Advice() => entry.GetComponentsInChildren<Button>().SingleOrDefault(b =>
                VisibleLabel(b) == GameLanguage.Text("Thử mức Khó") || VisibleLabel(b) == GameLanguage.Text("Chơi tiếp mức Thường"));
            if (rejectFirst) account.SetState(AttemptSyncState.Rejected);
            account.Pending.SetResult(account.Advice);
            yield return null;
            if (!rejectFirst)
            {
                var offered = Advice();
                Assert.That(offered != null && offered.IsInteractable(), Is.True);
                account.SetState(AttemptSyncState.Rejected);
                yield return null;
            }
            Assert.That((AttemptSyncState?)LessonMember.Get(result, "_officialState"), Is.EqualTo(AttemptSyncState.Rejected));
            Assert.That(Advice(), Is.Null);
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo("bubble"));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(0));
        }

        private IEnumerator VerifyFirstStageResult(string id, bool replay = false, bool hard = false, bool separateCourseAttempts = true,
            bool lastMissing = false, bool learner = true, bool earlierMissing = false, bool? legacyTopicPreviouslyOpen = null,
            bool bubbleHardLocked = false)
        {
            var catalog = MainCurriculum;
            var topics = catalog.topics;
            var playable = topics.SelectMany(t => t.lessons).Where(l => l.hasPlayableContent).ToArray();
            CollectionAssert.AreEqual(AllMapLessons, playable.Select(l => l.id));
            var source = playable.Single(l => l.id == id);
            int sourceIndex = Array.IndexOf(playable, source);
            int topicIndex = Array.FindIndex(topics, t => t.lessons.Contains(source));
            var topic = topics[topicIndex];
            bool isLastInOrder = topic.lessons.Last(l => l.hasPlayableContent) == source;
            bool completesTopic = !earlierMissing && (lastMissing || isLastInOrder);
            var followingTopic = topicIndex + 1 < topics.Length ? topics[topicIndex + 1] : null;
            var destination = completesTopic ? followingTopic?.lessons.First(l => l.hasPlayableContent) :
                isLastInOrder ? null : playable[sourceIndex + 1];
            var passed = playable.Take(sourceIndex).Select(l => l.id).ToList();
            var open = playable.Take(sourceIndex + 1).Select(l => l.id).ToList();
            var earnedTopics = topics.Skip(1).Take(topicIndex).Select(t => t.id).ToList();
            if (earlierMissing) passed.Remove(topic.lessons.First(l => l.hasPlayableContent).id);
            if (lastMissing)
            {
                var rest = topic.lessons.Where(l => l.hasPlayableContent && l != source && !passed.Contains(l.id)).Select(l => l.id);
                passed.AddRange(rest);
                open.AddRange(passed.Where(lesson => !open.Contains(lesson)));
            }
            if (legacyTopicPreviouslyOpen.HasValue)
            {
                open.Add(destination.id);
                if (legacyTopicPreviouslyOpen.Value) earnedTopics.Add(followingTopic.id);
            }
            var account = new TopicAccount {
                SeparateCourseAttempts = separateCourseAttempts, Learner = learner,
                State = learner ? AttemptSyncState.Confirmed : AttemptSyncState.Syncing
            };
            account.Advice.LessonId = id;
            account.Advice.RecommendedDifficulty = hard ? "hard" : "medium";
            account.Advice.MediumProbability = hard ? .90 : .70;
            account.Advice.HardProbability = hard ? .71 : .45;
            var services = Services(account);
            services.FindMapDemoForLesson = catalog.MapDemoForLesson;
            services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
            void RecordWin()
            {
                passed.Add(id);
                if (destination != null && !open.Contains(destination.id)) open.Add(destination.id);
                if (completesTopic && followingTopic != null) earnedTopics.Add(followingTopic.id);
            }
            if (replay) RecordWin();
            services.Progress.ApplyServerMapProgress(passed, open, earnedTopics);
            Assert.That(catalog.CanPlayLesson(services.Progress, source), Is.True, id);
            Assert.That(services.Progress.HasPassedMapEasy(id), Is.EqualTo(replay));
            if (id == "bubble" && hard && !bubbleHardLocked)
                services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { [id] = new[] { "medium" } });
            services.SelectLesson(id, source.title, LearningMode.Challenge, bubbleLevel: 0);
            yield return SceneManager.LoadSceneAsync(LearningScene);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var lesson = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
            var result = LessonMember.GetIfPresent(lesson, "_result") ?? LessonMember.Get(LessonMember.Get(lesson, "_view"), "_result");
            FinishFirstMapLesson(lesson, id);
            var receipt = id == "bubble" ? account.Bubble.ClientAttemptId : account.Attempts.Values.Single(a => a.Log.LessonId == id).ClientAttemptId;
            var eventKinds = id == "bubble" ? account.Bubble.Log.Events.Select(e => e.Kind) : account.Attempts[receipt].Log.Events.Select(e => e.Kind);
            Assert.That(eventKinds.Last(), Is.EqualTo(separateCourseAttempts ? "completed" : "stage_completed"), id);
            bool hasInvitation = !replay && destination != null && legacyTopicPreviouslyOpen != true;
            if (!replay)
            {
                RecordWin();
                services.Progress.ApplyServerMapProgress(passed, open, earnedTopics);
                if (destination != null) services.Progress.ApplyServerMapUnlock(Guid.Parse(receipt), destination.id, completesTopic ? followingTopic.id : null);
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That((bool)LessonMember.Get(result, "IsOpen"), Is.True, id);
            if (followingTopic != null && earlierMissing)
            {
                Assert.That(services.Progress.HasEarnedTopicAccess(followingTopic.id), Is.False);
                Assert.That(catalog.CanPlayLesson(services.Progress, followingTopic.lessons.First(l => l.hasPlayableContent)), Is.False);
            }
            var fox = (Image)LessonMember.Get(result, "_fox");
            Assert.That(fox.isActiveAndEnabled && fox.sprite, Is.True, id);
            var buttons = entry.GetComponentsInChildren<Button>();
            var demo = (Button)LessonMember.Get(result, "_topicDemo");
            Assert.That(demo && demo.gameObject.activeInHierarchy, Is.EqualTo(hasInvitation), id);
            var advice = buttons.SingleOrDefault(b => VisibleLabel(b) == GameLanguage.Text(hard ? "Thử mức Khó" : "Chơi tiếp mức Thường"));
            bool requested = learner && LevelAdviceLessons.Contains(id);
            bool selectable = requested && !bubbleHardLocked;
            Assert.That(advice != null, Is.EqualTo(selectable), id);
            Assert.That(account.Advice.AttemptId, Is.EqualTo(requested ? receipt : null), id);
            if (selectable)
            {
                AssertRecommendationButton(result, hard);
                Assert.That(advice.IsInteractable(), Is.True);
            }
            if (bubbleHardLocked)
                Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(0));
            if (hasInvitation)
            {
                Assert.That(demo.IsInteractable(), Is.True);
                Assert.That(VisibleLabel(demo), Is.EqualTo(GameLanguage.Text($"Xem demo {destination.title}")));
                if (id == "merge" && !lastMissing)
                {
                    AssertLocalizedLabel(demo, "Xem minh họa Sắp xếp nhanh", "Watch the Quick Sort demo");
                    AssertPortraitResultFits(result, demo, advice);
                }
                Assert.That(catalog.CanPlayLesson(services.Progress, destination), Is.True);
                demo.onClick.Invoke();
                yield return null;
                Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Demo));
                Assert.That(services.PendingLesson.LessonId, Is.EqualTo(destination.id));
                Assert.That(services.PendingLesson.LevelRecommendation, Is.Null);
                Assert.That(services.Progress.IsCompleted(destination.id), Is.False);
                var opened = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
                Assert.That((bool)LessonMember.Get(opened, "_demo"), Is.True);
                if (id == "merge" && !lastMissing) yield return PlayFromQuickDemo(entry, opened, services, account);
            }
            else if (selectable)
            {
                advice.onClick.Invoke();
                yield return null;
                Assert.That(services.PendingLesson.LessonId, Is.EqualTo(id));
                Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(hard ? 2 : 1));
                var reopened = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
                string attached = id == "bubble" ? ((BubbleLessonRound)LessonMember.Get(reopened, "_round")).Attempt.Log.DifficultyRecommendationId :
                    account.Attempts.Values.Single(a => a.Log.Difficulty == account.Advice.RecommendedDifficulty).Log.DifficultyRecommendationId;
                Assert.That(attached, Is.EqualTo(account.Advice.Id), id);
            }
        }

        private static IEnumerator PlayFromQuickDemo(LearningSceneEntry entry, MonoBehaviour quick, ApplicationServices services, TopicAccount account)
        {
            Assert.That(quick.GetType().Name, Is.EqualTo("QuickLesson"));
            Assert.That(account.Attempts.Values.Any(a => a.Log.LessonId == "quick" && a.Log.Mode == "play"), Is.False);
            DemoComplexitySceneTests.SeekPenultimate(quick)();
            float deadline = Time.realtimeSinceStartup + 8f;
            var play = quick.GetComponentsInChildren<Button>().Single(b => b.name == "Demo primary action");
            while (!play.IsInteractable() || LessonMember.Get(quick, "_phase").ToString() != "Result")
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Quick demo did not finish its final frame.");
                yield return null;
            }
            AssertLocalizedLabel(play, "Chơi Sắp xếp nhanh · Dễ", "Play Quick Sort · Easy");
            play.onClick.Invoke();
            yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo("quick"));
            Assert.That(services.PendingLesson.Mode, Is.EqualTo(LearningMode.Challenge));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(0));
            Assert.That(entry.GetComponentInChildren<ChallengeDifficultyPicker>(), Is.Null);
            var game = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "QuickLesson");
            Assert.That((bool)LessonMember.Get(game, "_demo"), Is.False);
            Assert.That((int)LessonMember.Get(game, "_level"), Is.Zero);
            var attempt = account.Attempts.Values.Single(a => a.Log.LessonId == "quick" && a.Log.Mode == "play");
            Assert.That(attempt.Log.Difficulty, Is.EqualTo("easy"));
            Assert.That(attempt.Log.DifficultyRecommendationId, Is.Null);
            Assert.That(services.Progress.HasPassedMapEasy("quick") || services.Progress.IsCompleted("quick"), Is.False);
        }
    }
}
#endif

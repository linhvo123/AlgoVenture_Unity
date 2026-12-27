using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private GameObject _canvas, _listener;
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private class CompletionAccount : GameplaySceneTelemetryTests.TestAccount, ILevelRecommendations
        {
            public readonly LevelRecommendation Advice = new() { Id = Guid.NewGuid().ToString(), LessonId = "selection",
                Source = "ai", ModelVersion = "research", RecommendedDifficulty = "hard", PredictionTarget = "attempt_pass",
                TargetCorrectness = .7, MediumProbability = .96, HardProbability = .69 };
            public TaskCompletionSource<LevelRecommendation> Pending;

            public Task<LevelRecommendation> GetLevelRecommendationAsync(Guid easyAttempt, CancellationToken cancellation)
            {
                Advice.AttemptId = easyAttempt.ToString();
                Advice.OwnerAccountId = AccountId;
                return Pending?.Task ?? Task.FromResult(Advice);
            }
            public Task<LevelRecommendation[]> LoadPendingLevelRecommendationsAsync(CancellationToken cancellation) =>
                Task.FromResult(new[] { Advice });
        }

        private sealed class TopicAccount : CompletionAccount, IMapCourseAccount, IBubbleDifficultyChallenges, IAccountGame
        {
            public IReadOnlyList<EarnedAchievement> Achievements => Array.Empty<EarnedAchievement>();
            public ServerAttemptResult RecentResult { get; } = new();
            public ServerAttemptResult ResultFor(Guid attemptId) => attemptId == Issued ? RecentResult : null;
            public AttemptSyncState State = AttemptSyncState.Confirmed;
            public void SetState(AttemptSyncState state)
            {
                State = state;
                NotifySyncChanged();
            }
            public bool Learner = true;
            public bool PracticeEnabled = true, AdaptiveEnabled = true;
            bool IAccountGame.FeatureEnabled(string id) => id switch
            {
                "adaptive" => AdaptiveEnabled,
                "practice" => PracticeEnabled,
                _ => true
            };
            public bool SeparateCourseAttempts = true;
            bool IAccountGame.CanJoinClassrooms => Learner;
            public AttemptSyncState SyncStateFor(Guid attemptId) =>
                attemptId == Issued ? State : AttemptSyncState.Unknown;

            public Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false) =>
                Task.FromResult(new BubbleChallenge { ClientAttemptId = (level == 0 ? Issued : Guid.NewGuid()).ToString(),
                    Difficulty = new[] { "easy", "medium", "hard" }[level], SortOrder = "ascending", TimeLimitSeconds = 300,
                    Input = Enumerable.Range(1, new[] { 5, 6, 8 }[level]).Reverse().ToArray() });

            public bool CanResumeMapCourse(string lessonId) => SeparateCourseAttempts &&
                (TreeLessonRound.TryGetLesson(lessonId, out _) || MatrixExercise.TryGetAlgorithm(lessonId, out _));
            public int ClearedMapCourseStages(string lessonId) => 0;
            public async Task<LessonChallenge> IssueMapCourseChallengeAsync(string lessonId, CancellationToken cancellation, int? stage = null)
            {
                var challenge = await IssueLessonChallengeAsync(lessonId, 0, null, cancellation);
                challenge.MapStage = stage ?? 1;
                return challenge;
            }
            public void QueueMapCourseWin(Guid attemptId, string lessonId, int stage)
            {
                Assert.That(attemptId, Is.EqualTo(Issued));
                Assert.That(stage, Is.EqualTo(1));
            }
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void PracticeAndNextDifficultyFollowIndependentFlags(bool adaptive, bool practice)
        {
            var account = new TopicAccount { AdaptiveEnabled = adaptive, PracticeEnabled = practice };
            account.Advice.LessonId = "bubble";
            account.Advice.AttemptId = Guid.NewGuid().ToString();
            var services = Services(account);
            services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "easy", "medium" } });
            Assert.That(services.CanSelectLevelRecommendation(account.Advice), Is.EqualTo(adaptive));
            Assert.That(AdaptivePractice.IsEnabled(account), Is.EqualTo(practice));
            Assert.That(BubbleLessonSetup.CanUseAdaptiveReplay(account), Is.EqualTo(practice));
        }

        [Test] public void RecommendedBubbleLevelKeepsItsOwnIdSeparateFromSupplementaryReplay()
        {
            var account = new CompletionAccount();
            account.Advice.LessonId = "bubble";
            account.Advice.AttemptId = Guid.NewGuid().ToString();
            var services = Services(account);
            services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "easy", "medium" } });
            Assert.That(services.SelectLevelRecommendation(account.Advice, "Bubble"), Is.True);
            var setup = new BubbleLessonSetup(2, null, null, null, _ => 300);
            var issued = new BubbleChallenge { ClientAttemptId = Guid.NewGuid().ToString(), Difficulty = "hard",
                SortOrder = "ascending", TimeLimitSeconds = 300, Input = new[] { 4, 1, 3, 2, 5, 6, 8, 7 } };
            setup.Resolve(issued, () => "ascending");
            var round = new BubbleLessonRound(setup, services);
            round.StartAttempt(issued, true, null, services.PendingLesson);
            Assert.That(round.Attempt.Log.DifficultyRecommendationId, Is.EqualTo(account.Advice.Id));
            Assert.That(round.Attempt.Log.RecommendationId, Is.Null);
            Assert.That(round.Attempt.Log.Activity, Is.Null);
        }

        [UnityTest] public IEnumerator EasyResultOpensRecommendedHardAndLinksOnlyTheChosenAttempt() =>
            OpenRecommendedLevel(hard: true);

        [TestCase(false)]
        [TestCase(true)]
        public void BubbleReplayRecommendationBelowMinimumRequiresAClearedLevel(bool mediumCleared)
        {
            var account = new CompletionAccount();
            var advice = account.Advice;
            advice.LessonId = "bubble";
            advice.AttemptId = Guid.NewGuid().ToString();
            advice.OwnerAccountId = account.AccountId;
            advice.RecommendedDifficulty = "medium";
            var services = Services(account);
            services.Progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = "bubble", Published = true, Difficulty = "Hard" } });
            services.Progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties:
                mediumCleared ? new[] { "easy", "medium", "hard" } : new[] { "easy", "hard" });
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge, bubbleLevel: 0);

            Assert.That(services.CanSelectLevelRecommendation(advice), Is.EqualTo(mediumCleared));
            Assert.That(services.SelectLevelRecommendation(advice, "Bubble Sort"), Is.EqualTo(mediumCleared));
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(mediumCleared ? 1 : 0));
        }

        [UnityTest] public IEnumerator AiOffersMediumAndLinksItsOwnRecommendedAttempt() =>
            OpenRecommendedLevel(hard: false);

        [UnityTest] public IEnumerator RulesOfferMediumOnTheResultAndLinkOnlyTheChosenAttempt() =>
            OpenRecommendedLevel(hard: false, useRules: true);

        private IEnumerator OpenRecommendedLevel(bool hard, bool useRules = false)
        {
            var account = new CompletionAccount { Pending = new TaskCompletionSource<LevelRecommendation>() };
            if (!hard)
            {
                account.Advice.RecommendedDifficulty = "medium";
                account.Advice.MediumProbability = .69;
                account.Advice.HardProbability = .45;
            }
            if (useRules)
            {
                account.Advice.Source = "rules";
                account.Advice.MediumProbability = account.Advice.HardProbability = null;
            }
            var services = Services(account);
            services.SelectLesson("selection", "Selection Sort", LearningMode.Challenge, bubbleLevel: 0);
            _listener = new GameObject("Completion advice listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "SelectionLesson");
            var telemetry = LessonMember.Get(controller, "_telemetry");
            var result = LessonMember.Get(controller, "_result");
            telemetry.GetType().GetMethod("Complete", Hidden).Invoke(telemetry, new object[] { 5f, (int?)100, false });
            services.Progress.CompleteSelectionLevel(0, false);
            result.GetType().GetMethod("SetChallenge", Hidden).Invoke(result, new object[] { 0 });
            result.GetType().GetMethod("Show", Hidden).Invoke(result, new object[] { "Selection", 5f, 3, false, 0, null });
            yield return null;
            Assert.That(services.Progress.CanSelectDifficulty("selection", 2), Is.False);
            var summary = (TMP_Text)LessonMember.Get(result, "_nextActionMessage");
            Assert.That(summary.gameObject.activeInHierarchy, Is.True);
            string waiting = summary.text;
            Assert.That(waiting, Is.Not.Null.And.Not.Empty);
            Assert.That(waiting, Does.Not.Contain("%"));
            string label = GameLanguage.Text(hard ? "Thử mức Khó" : "Chơi tiếp mức Thường");
            Assert.That(entry.GetComponentsInChildren<Button>().Any(b => VisibleLabel(b) == label), Is.False);
            account.Pending.SetResult(account.Advice);
            yield return null;
            Assert.That(summary.text, Is.Not.EqualTo(waiting));
            Assert.That(summary.text, Does.Not.Contain("%").And.Not.Contain("70"));
            AssertRecommendationButton(result, hard);
            if (useRules) Assert.That(summary.text, Does.Not.Contain("AI"));
            var play = entry.GetComponentsInChildren<Button>().Single(b => VisibleLabel(b) == label);
            Assert.That(play.IsInteractable(), Is.True);
            if (hard) AssertLocalizedLabel(play, "Thử mức Khó", "Try Hard");
            else AssertLocalizedLabel(play, "Tiếp: Thường", "Play Medium");
            Assert.That(entry.GetComponentsInChildren<Button>().Any(b => VisibleLabel(b) ==
                (GameLanguage.IsEnglish ? "Watch new topic demo" : "Xem demo chủ đề mới")), Is.False);
            play.onClick.Invoke();
            yield return null;
            int level = hard ? 2 : 1;
            Assert.That(services.PendingLesson.DifficultyLevel, Is.EqualTo(level));
            Assert.That(services.Progress.IsSelectionLevelCompleted(1), Is.False);
            var attempt = account.Attempts.Values.Single(a => a.Log.Difficulty == account.Advice.RecommendedDifficulty);
            Assert.That(attempt.Log.DifficultyRecommendationId, Is.EqualTo(account.Advice.Id));
            Assert.That(attempt.Log.ServerChallengeId, Is.Not.Null);
            var session = new GameplayAttemptSession(account, () => 0f, e => Assert.Fail(e.Message));
            var retry = session.Begin("selection", level, 1, null, Guid.NewGuid(), new { }, serverIssued: true, launch: services.PendingLesson);
            Assert.That(account.Attempts[retry.ToString()].Log.DifficultyRecommendationId, Is.Null);
            account.AccountId = "another-learner";
            Assert.That(services.SelectLevelRecommendation(account.Advice, "Selection Sort"), Is.False);
        }

#if UNITY_EDITOR
        private static CurriculumCatalog MainCurriculum => UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
            "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");

        internal static void FinishFirstMapLesson(MonoBehaviour lesson, string id)
        {
            void Call(string method, params object[] args) => lesson.GetType().GetMethod(method, Hidden).Invoke(lesson, args);
            if (id == "linked-list")
            {
                var model = (LinkedConstruction)LessonMember.Get(lesson, "_round");
                Assert.That(model.Stage, Is.EqualTo(1));
                var targets = ((IEnumerable)LessonMember.Get(lesson, "_targets")).Cast<object>();
                foreach (var group in targets.GroupBy(t => (LinkedConcept)LessonMember.Get(t, "Concept")))
                    Call("TapTarget", group.First());
                Assert.That(model.Finished, Is.True);
                Call("ShowWin");
            }
            else if (CollectionExercise.OperationFor(id).HasValue)
            {
                var model = (CollectionExercise)LessonMember.Get(lesson, "_state");
                for (int i = 0; i < model.TotalSteps && !model.Finished; i++)
                {
                    var action = model.NextDemoOperation;
                    Call("Act", action);
                    Call("Land", action);
                }
                Assert.That(model.Finished, Is.True);
                LessonMember.Set(lesson, "_wave", (float)LessonMember.Get(lesson, "WaveDuration") - .000001f);
                Call("Update");
            }
            else if (id.StartsWith("linked-", StringComparison.Ordinal))
            {
                AllLessonsServerTests.SolveLinked(lesson, id);
                Call("ShowWin");
            }
            else if (MatrixExercise.TryGetAlgorithm(id, out _))
            {
                var model = (MatrixExercise)LessonMember.Get(lesson, "_round");
                for (int step = 0; !model.PhaseComplete && step < 200; step++)
                    AllLessonsServerTests.PlayMatrixMove(lesson, model);
                Assert.That(model.PhaseComplete, Is.True);
                Call("ShowCompletionResult");
            }
            else if (TreeLessonRound.TryGetLesson(id, out _))
            {
                var model = (TreeLessonRound)LessonMember.Get(lesson, "_state");
                Assert.That((int)LessonMember.Get(lesson, "_round"), Is.Zero);
                for (int step = 0; step < 120 && !model.Finished; step++)
                {
                    if (id == "bst-delete")
                        AllLessonsServerTests.PlayBstDeletionMove(lesson, LessonMember.Get(lesson, "_view"), model, model.Expected);
                    else Call("Attempt", model.Expected, null);
                    if (LessonMember.Get(lesson, "_move") != null) Call("Land");
                }
                Assert.That(model.Finished, Is.True);
                Call("ShowResult");
            }
            else if (CollectionMixedExercise.Supports(id))
            {
                AllLessonsServerTests.SolveMixed(lesson);
                Call("AnimateChallengeFeedback", 4f);
                Call("AnimateChallengeFeedback", 4f);
            }
            else if (GraphLessonData.TryGetLesson(id, out _))
            {
                if (id == "dfs" && ((GraphTraversalExercise)LessonMember.Get(lesson, "_traversal")).ManualDepthFirst)
                    AllLessonsServerTests.PlayStackDfs(lesson);
                else AllLessonsServerTests.Solve(lesson, id);
                Call("StartWin");
                Call("ShowResult");
            }
            else
            {
                AllLessonsServerTests.Solve(lesson, id, testInsertionRecovery: false);
                Call(id == "bubble" ? "Finish" : id == "selection" ? "Win" : "SaveWin");
                Call("ShowResult");
            }
        }

        [UnityTest] public IEnumerator TopicAccessOnlyAnnouncesTheWinningMapAttempt()
        {
            var catalog = MainCurriculum;
            foreach (string scenario in new[] { "timeout", "classroom", "replay", "other-attempt" })
            {
                var account = new TopicAccount();
                var services = Services(account);
                services.FindMapDemoForLesson = catalog.MapDemoForLesson;
                bool replay = scenario == "replay";
                services.Progress.ApplyServerMapProgress(replay ? new[] { "bubble", "selection" } : new[] { "bubble" },
                    replay ? new[] { "bubble", "selection", "insertion" } : new[] { "bubble", "selection" }, Array.Empty<string>());
                services.SelectLesson("selection", "Selection Sort", LearningMode.Challenge,
                    assignmentId: scenario == "classroom" ? "class-fixture" : null, bubbleLevel: 0);
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "SelectionLesson");
                var result = LessonMember.Get(controller, "_result");
                result.GetType().GetMethod("SetChallenge", Hidden).Invoke(result, new object[] { 0 });
                if (!replay)
                {
                    services.Progress.ApplyServerMapProgress(new[] { "bubble", "selection" },
                        new[] { "bubble", "selection", "insertion" }, Array.Empty<string>());
                    services.Progress.ApplyServerMapUnlock(scenario == "other-attempt" ? Guid.NewGuid() : account.Issued, "insertion", null);
                }
                result.GetType().GetMethod("WatchOfficialResult", Hidden).Invoke(result, new object[] { account, account.Issued });
                bool timedOut = scenario == "timeout";
                result.GetType().GetMethod("Show", Hidden).Invoke(result, new object[] {
                    timedOut ? "Hết giờ" : "Selection Sort", 5f, timedOut ? 0 : 3, false, 0, null });
                yield return null;
                Assert.That(entry.GetComponentsInChildren<Button>().Any(b => VisibleLabel(b) == GameLanguage.Text("Xem demo chủ đề mới") ||
                    VisibleLabel(b) == GameLanguage.Text("Xem demo Insertion Sort")), Is.False, scenario);
            }
        }

#endif

        [UnityTearDown] public IEnumerator TearDown()
        {
#if UNITY_EDITOR
            RestoreDijkstraInputTest();
#endif
            if (_canvas) Object.Destroy(_canvas);
            if (_listener) Object.Destroy(_listener);
            yield return null;
        }

        private static string VisibleLabel(Button button) =>
            GameLanguage.Text(button.GetComponentInChildren<TMP_Text>()?.text);

        private static string[] ResultLabels(object result) =>
            ((RectTransform)LessonMember.Get(result, "_panel")).GetComponentsInChildren<TMP_Text>()
                .Select(label => GameLanguage.Text(label.text)).ToArray();

        private static void AssertRecommendationButton(object result, bool hard)
        {
            Canvas.ForceUpdateCanvases();
            var fox = (Image)LessonMember.Get(result, "_fox");
            Assert.That(fox.isActiveAndEnabled && fox.sprite, Is.True);
            var prompt = (TMP_Text)LessonMember.Get(result, "_nextActionMessage");
            Assert.That(prompt.isActiveAndEnabled, Is.False);
            var primary = (Button)LessonMember.Get(result, "_nextActionPrimary");
            Assert.That(VisibleLabel(primary),
                Is.EqualTo(GameLanguage.Text(hard ? "Thử mức Khó" : "Chơi tiếp mức Thường")));
        }

        private static void AssertPortraitResultFits(object result, Button demo, Button level)
        {
            var overlay = (RectTransform)LessonMember.Get(result, "_overlay");
            var backdrop = (RectTransform)LessonMember.Get(result, "_backdrop");
            var panel = (RectTransform)LessonMember.Get(result, "_panel");
            var canvas = (RectTransform)overlay.GetComponentInParent<Canvas>().rootCanvas.transform;
            var items = new[] { (RectTransform)demo.transform, (RectTransform)level.transform };
            var size = overlay.sizeDelta;
            var position = overlay.anchoredPosition;
            void Layout()
            {
                result.GetType().GetMethod("Layout", Hidden).Invoke(result, null);
                Canvas.ForceUpdateCanvases();
            }
            try
            {
                overlay.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 390);
                overlay.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 844);
                overlay.anchoredPosition = position + new Vector2(0, -20);
                Layout();
                Assert.That(overlay.rect.size, Is.EqualTo(new Vector2(390, 844)));
                var covered = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas, backdrop);
                Assert.That(Vector2.Distance(covered.min, canvas.rect.min), Is.LessThan(.01f));
                Assert.That(Vector2.Distance(covered.max, canvas.rect.max), Is.LessThan(.01f));
                float previousBottom = float.PositiveInfinity;
                foreach (var item in items)
                {
                    var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, item);
                    Assert.That(bounds.size.y, Is.GreaterThan(0), item.name);
                    Assert.That(bounds.max.y, Is.LessThanOrEqualTo(previousBottom + 1), item.name);
                    var screen = RectTransformUtility.CalculateRelativeRectTransformBounds(overlay, item);
                    Assert.That(overlay.rect.Contains(new Vector2(screen.min.x + .1f, screen.min.y + .1f)) &&
                        overlay.rect.Contains(new Vector2(screen.max.x - .1f, screen.max.y - .1f)), Is.True, item.name);
                    previousBottom = bounds.min.y;
                }
            }
            finally
            {
                overlay.sizeDelta = size;
                overlay.anchoredPosition = position;
                Layout();
            }
        }

        private static void AssertLocalizedLabel(Button button, string vietnamese, string english)
        {
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(false);
                Assert.That(VisibleLabel(button), Is.EqualTo(vietnamese));
                GameLanguage.Select(true);
                Assert.That(VisibleLabel(button), Is.EqualTo(english));
            }
            finally
            {
                GameLanguage.Select(wasEnglish);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        [UnityTest] public IEnumerator RecommendedExerciseLaunchesRealBubbleAndRetainsRecommendationTelemetry()
        {
            var account = Account(); var services = Services(account);
            CreateScreen(services); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeInHierarchy, Is.True);
            Assert.That(_canvas.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("70%")), Is.True);
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_CAPTURE_UI") == "true")
            {
                CapturePractice(390, 844, "practice-mobile.png");
                CapturePractice(1280, 720, "practice-desktop.png");
            }
            Named("Play AI recommendation").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.PracticeExercise.Id, Is.EqualTo("bubble-short-v1"));
            Assert.That(services.PendingLesson.RecommendationId, Is.EqualTo(RecommendationId));

            _listener = new GameObject("Practice telemetry listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services); yield return null;
            var controller = Object.FindAnyObjectByType<LearningSceneEntry>().GetComponentsInChildren<MonoBehaviour>()
                .Single(component => component.GetType().Name == "BubbleLesson");
            controller.GetType().GetField("_focused", Hidden).SetValue(controller, true);
            controller.GetType().GetField("_applicationPaused", Hidden).SetValue(controller, false);
            controller.GetType().GetMethod("MoveAdjacent", Hidden).Invoke(controller, new object[] { 0, 1 });
            Assert.That(account.Bubble, Is.Not.Null);
            Assert.That(account.Bubble.Log.Activity, Is.EqualTo("supplementary"));
            Assert.That(account.Bubble.Log.ExerciseId, Is.EqualTo("bubble-short-v1"));
            Assert.That(account.Bubble.Log.RecommendationId, Is.EqualTo(RecommendationId));
            Assert.That(account.Bubble.Log.Input, Is.EqualTo(account.PracticeExercises[0].Input));
        }

        [UnityTest] public IEnumerator ColdStartKeepsManualPracticeAvailableAndNeverDisplaysAProbability()
        {
            var account = Account();
            account.Knowledge = new KnowledgeState { SchemaVersion = 1, LessonId = "bubble", KnowledgeComponents = Array.Empty<KnowledgeComponentState>() };
            account.PracticeReply = _ => Task.FromResult(new PracticeRecommendation { Id = RecommendationId, Status = "insufficient_history", ReasonCode = "no_known_history" });
            var services = Services(account); CreateScreen(services); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeSelf, Is.False);
            Named("Play bubble-short-v1").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.PracticeExercise.Id, Is.EqualTo("bubble-short-v1"));
            Assert.That(services.PendingLesson.RecommendationId, Is.Null);
        }

        [UnityTest] public IEnumerator RetryUsesSameRequestIdAndAccountSwitchClearsTheRecommendation()
        {
            var account = Account(); var calls = 0;
            account.PracticeReply = _ => ++calls == 1
                ? Task.FromException<PracticeRecommendation>(new GameServiceException("Temporary network failure"))
                : Task.FromResult(Reply());
            CreateScreen(Services(account)); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Named("Request AI practice").onClick.Invoke(); yield return null;
            Assert.That(account.PracticeRequests.Count, Is.EqualTo(2));
            Assert.That(account.PracticeRequests[0], Is.EqualTo(account.PracticeRequests[1]));
            account.AccountId = "different-user"; yield return null;
            Assert.That(Named("Play AI recommendation").gameObject.activeSelf, Is.False);
            Assert.That(Named("Request AI practice").interactable, Is.False);
        }

        [UnityTest] public IEnumerator MinigameHistoryActionDoesNotTagTheAttemptAsSupplementary()
        {
            var services = Services(Account()); CreateScreen(services); yield return null;
            Named("Play Bubble minigame").onClick.Invoke(); yield return null;
            Assert.That(services.PendingLesson.LessonId, Is.EqualTo("bubble"));
            Assert.That(services.PendingLesson.PracticeExercise, Is.Null);
            Assert.That(services.PendingLesson.RecommendationId, Is.Null);
        }

        private const string RecommendationId = "cd4e1235-1d01-4df1-a453-bbeb80aaa5b4";
        private static PracticeRecommendation Reply() => new() { Id = RecommendationId, Status = "ready", LessonId = "bubble",
            ExerciseId = "bubble-short-v1", PredictedCorrectness = .68, PolicyVersion = AdaptivePractice.Policy,
            PredictionTarget = AdaptivePractice.Target, EncodingVersion = "bubble-board-v1", ReasonCode = "experimental_target_correctness",
            ModelVersion = "test-fixture-only", ModelArchitecture = "simplekt", Experimental = true, HistoryUsed = 4, HistorySkipped = 2 };

        private static GameplaySceneTelemetryTests.TestAccount Account() => new() {
            PracticeExercises = new[] { new PracticeExercise { Id = "bubble-short-v1", LessonId = "bubble", Title = "Bubble practice",
                CandidateKind = "playable_exercise", Version = 1, Difficulty = "easy", Input = new[] { 4, 1, 3, 2 } } },
            PracticeReply = _ => Task.FromResult(Reply()),
            Knowledge = new KnowledgeState { SchemaVersion = 1, LessonId = "bubble", ObservationCount = 6, ModelObservationCount = 6,
                KnowledgeComponents = new[] { new KnowledgeComponentState { KcId = "bubble.next_swap.v1", ObservationCount = 6,
                    CorrectCount = 4, ObservedCorrectnessRate = 4d / 6, PredictedCorrectnessMean = .66, ReferenceExerciseCount = 3 } } } };
        private static ApplicationServices Services(IAccountGame account) => new(new ProgressService(new Memory()), new Navigation(), account, new Audio());

        private void CreateScreen(ApplicationServices services)
        {
            _canvas = new GameObject("Adaptive practice test", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var font = TMP_Settings.defaultFontAsset;
            var type = typeof(WorldMapFlow).Assembly.GetType("AlgoVenture.Features.WorldMap.AdaptivePracticeScreen", true);
            Func<PracticeExercise, string, Task> open = (exercise, id) => { services.SelectPracticeLesson(exercise, id); return Task.CompletedTask; };
            Func<Task> minigame = () => { services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge); return Task.CompletedTask; };
            type.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { _canvas.transform, services, font, font, (Action)(() => Object.Destroy(_canvas)), open, minigame });
            Canvas.ForceUpdateCanvases();
        }
        private Button Named(string name) => _canvas.GetComponentsInChildren<Button>(true).Single(b => b.name == name && b.gameObject.activeSelf || b.name == name && name == "Play AI recommendation");

        private void CapturePractice(int width, int height, string filename)
        {
            var cameraObject = new GameObject("Practice screenshot camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.orthographicSize = height / 2f;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            var target = new RenderTexture(width, height, 24);
            target.Create(); camera.targetTexture = target;
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            var screen = _canvas.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == "AdaptivePracticeScreen");
            screen.GetType().GetMethod("Layout", Hidden).Invoke(screen, null);
            Canvas.ForceUpdateCanvases();
            var request = new RenderPipeline.StandardRequest { destination = target };
            Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
            RenderPipeline.SubmitRenderRequest(camera, request);
            var old = RenderTexture.active; RenderTexture.active = target;
            var capture = new Texture2D(width, height, TextureFormat.RGB24, false);
            capture.ReadPixels(new Rect(0, 0, width, height), 0, 0); capture.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath(".runtime/adaptive-unity/" + filename), capture.EncodeToPNG());
            RenderTexture.active = old;
            canvas.worldCamera = null; canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            camera.targetTexture = null; target.Release();
            Object.Destroy(target); Object.Destroy(capture); Object.Destroy(cameraObject);
            Canvas.ForceUpdateCanvases(); screen.GetType().GetMethod("Layout", Hidden).Invoke(screen, null);
        }
        private sealed class Memory : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

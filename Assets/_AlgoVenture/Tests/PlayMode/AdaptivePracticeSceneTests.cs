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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private GameObject _listener;
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private static readonly string[] SelectableLessons = {
            "bubble", "selection", "insertion", "merge", "quick", "linear", "binary", "stack-mixed", "queue-mixed",
            "graph-basics", "bfs", "dfs", "dijkstra"
        };

        private sealed class TopicAccount : GameplaySceneTelemetryTests.TestAccount, IMapCourseAccount, IBubbleDifficultyChallenges, IAccountGame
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
            public bool PracticeEnabled = true;
            bool IAccountGame.FeatureEnabled(string id) => id != "practice" || PracticeEnabled;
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

        [TestCase(true)]
        [TestCase(false)]
        public void PlayOnUsesUnlockedLevelsRegardlessOfPractice(bool practice)
        {
            var account = new TopicAccount { PracticeEnabled = practice };
            Assert.That(AdaptivePractice.IsEnabled(account), Is.EqualTo(practice));
            Assert.That(BubbleLessonSetup.CanUseAdaptiveReplay(account), Is.EqualTo(practice));
            foreach (string id in SelectableLessons)
            {
                var services = Services(account);
                services.Progress.ApplyServerMapProgress(new[] { id }, new[] { id }, Array.Empty<string>());
                services.SelectLesson(id, id, LearningMode.Challenge, bubbleLevel: 0);
                Assert.That(services.SuggestedDifficulty(0, false), Is.EqualTo(1), id);
                services.Progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { [id] = new[] { "medium" } });
                Assert.That(services.SuggestedDifficulty(0, false), Is.EqualTo(2), id);
                Assert.That(services.SuggestedDifficulty(1, false), Is.EqualTo(2), id);
            }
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
                var controller = entry.GetComponentsInChildren<SelectionLesson>().Single();
                var result = (LessonResultView)LessonMember.Get(controller, "_result");
                result.SetChallenge(0);
                if (!replay)
                {
                    services.Progress.ApplyServerMapProgress(new[] { "bubble", "selection" },
                        new[] { "bubble", "selection", "insertion" }, Array.Empty<string>());
                    services.Progress.ApplyServerMapUnlock(scenario == "other-attempt" ? Guid.NewGuid() : account.Issued, "insertion", null);
                }
                result.WatchOfficialResult(account, account.Issued);
                bool timedOut = scenario == "timeout";
                result.Show(timedOut ? "Hết giờ" : "Selection Sort", 5f, timedOut ? 0 : 3, false, 0);
                yield return null;
                Assert.That(entry.GetComponentsInChildren<Button>().Any(b => VisibleLabel(b) == GameLanguage.Text("Xem demo chủ đề mới") ||
                    VisibleLabel(b) == GameLanguage.Text("Xem demo Insertion Sort")), Is.False, scenario);
            }
        }

#endif

        [UnityTearDown] public IEnumerator TearDown()
        {
#if UNITY_EDITOR
            ReviewPhone.RestoreAll();
            RestoreDijkstraInputTest();
#endif
            if (_listener) Object.Destroy(_listener);
            yield return null;
        }

        private static string VisibleLabel(Button button) =>
            GameLanguage.Text(button.GetComponentInChildren<TMP_Text>()?.text);

        private static string[] ResultLabels(object result) =>
            ((RectTransform)LessonMember.Get(result, "_panel")).GetComponentsInChildren<TMP_Text>()
                .Select(label => GameLanguage.Text(label.text)).ToArray();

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

        [Test]
        public void LessonLabelsHandleNestedValuesRepeatedIndicesAndLineBreaks() =>
            WithBilingualLabels(() =>
            {
                GameLanguage.Select(true);
                Assert.That(GameLanguage.Text("Thông báo ()"), Is.EqualTo("Notifications ()"));
                Assert.That(GameLanguage.Text("Chơi mức Dễ\r\nKhó"), Is.EqualTo("Play on Easy\nHard"));
                Assert.That(GameLanguage.Text("1 phút 23 giây"), Is.EqualTo("1 min 23 sec"));
                Assert.That(GameLanguage.Text("A[2][3] thành ô [3][2] của ma trận kết quả."),
                    Is.EqualTo("A[2][3] moves to cell [3][2] in the result matrix."));
                Assert.That(GameLanguage.Text("A[2][3] thành ô [1][2] của ma trận kết quả."),
                    Is.EqualTo("A[2][3] becomes cell [1][2] in the resulting matrix."));
                GameLanguage.Select(false);
                Assert.That(GameLanguage.Text("Bubble Sort – Dễ"), Is.EqualTo("Sắp xếp nổi bọt – Dễ"));
            });

        private static void AssertLocalizedLabel(Button button, string vietnamese, string english) =>
            WithBilingualLabels(() =>
            {
                GameLanguage.Select(false);
                Assert.That(VisibleLabel(button), Is.EqualTo(vietnamese));
                GameLanguage.Select(true);
                Assert.That(VisibleLabel(button), Is.EqualTo(english));
            });

        private static void WithBilingualLabels(Action check)
        {
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool wasEnglish = GameLanguage.IsEnglish;
            try { check(); }
            finally
            {
                GameLanguage.Select(wasEnglish);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        private static ApplicationServices Services(IAccountGame account) => new(new ProgressService(new Memory()), new Navigation(), account, new Audio());

        private static MapAccount BubbleAccount()
        {
            var replay = new BubbleReplay
            {
                exerciseId = "bubble-right-5-v1", version = 1, difficulty = "easy", input = new[] { 4, 1, 3, 2, 5 },
                recommendationId = Guid.NewGuid().ToString(), modelArchitecture = "simplekt",
                policyVersion = AdaptivePractice.Policy, predictionTarget = AdaptivePractice.Target,
                predictedCorrectness = .68, practiceFocus = "right"
            };
            var account = NoticeAccount();
            account.Suggestion = new NextPlaySuggestion
            {
                LessonId = "bubble", Level = 0, ReasonCode = "review_ai", ExerciseId = replay.exerciseId,
                ModelVersion = "test", BubbleReplay = replay
            };
            return account;
        }

        private static void ClickMapButton(WorldMapFlow map, string field)
        {
            var button = (Button)LessonMember.Get(map, field);
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, field);
            button.onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator RecommendedExerciseLaunchesRealBubbleAndRetainsRecommendationTelemetry([Values(false, true)] bool savedReplay)
        {
            var account = BubbleAccount();
            var replay = account.Suggestion.BubbleReplay;
            try
            {
                yield return SceneManager.LoadSceneAsync(WorldMapScene);
                var services = Services(account);
                if (savedReplay)
                {
                    account.Suggestion = null;
                    account.Feed = Array.Empty<GameNotification>();
                    services.Progress.SetBubbleNextAction(new BubbleNextAction
                    {
                        attemptId = Guid.NewGuid().ToString(), replay = replay
                    });
                }
                var map = StartMap(services);
                yield return null;
                ClickMapButton(map, "_aiAction");
                yield return null;
                ClickMapButton(map, "_aiPlay");
                yield return null;
                Assert.That(services.PendingLesson?.PracticeExercise?.Id, Is.EqualTo(replay.exerciseId));
                Assert.That(services.PendingLesson.RecommendationId, Is.EqualTo(replay.recommendationId));

                _listener = new GameObject("Practice telemetry listener", typeof(AudioListener));
                Object.DontDestroyOnLoad(_listener);
                yield return SceneManager.LoadSceneAsync(LearningScene);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var lesson = entry.GetComponentInChildren<BubbleLesson>();
                LessonMember.Set(lesson, "_focused", true);
                LessonMember.Set(lesson, "_applicationPaused", false);
                Assert.That(lesson.CanMove, Is.True);
                lesson.MoveAdjacent(0, 1);
                Assert.That(account.Bubble, Is.Not.Null);
                var log = account.Bubble.Log;
                Assert.That(log.Activity, Is.EqualTo("supplementary"));
                Assert.That(log.ExerciseId, Is.EqualTo(replay.exerciseId));
                Assert.That(log.RecommendationId, Is.EqualTo(replay.recommendationId));
                Assert.That(log.Input, Is.EqualTo(replay.input));
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        [UnityTest]
        public IEnumerator EmptyAiCardHidesPlayAndKeepsOrdinaryBubbleAvailable([Values(false, true)] bool english)
        {
            var account = new MapAccount { AccountId = "map-qa-" + Guid.NewGuid().ToString("N") };
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool previous = GameLanguage.IsEnglish;
            try
            {
                GameLanguage.Select(english);
                yield return SceneManager.LoadSceneAsync(WorldMapScene);
                var services = Services(account);
                var map = Object.FindAnyObjectByType<WorldMapFlow>();
                map.Initialize(services);
                yield return null;
                ClickMapButton(map, "_aiAction");
                yield return null;
                var expected = english ? "No AI suggestions yet." : "Chưa có gợi ý AI.";
                Assert.That(((TMP_Text)LessonMember.Get(map, "_aiTitle")).text, Is.EqualTo(expected));
                Assert.That(((Button)LessonMember.Get(map, "_aiPlay")).gameObject.activeInHierarchy, Is.False);
                var panel = (RectTransform)LessonMember.Get(map, "_aiPanel");
                Assert.That(panel.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("%")), Is.False);
                ClickMapButton(map, "_aiAction");
                yield return OpenOrdinaryBubble(services);
            }
            finally
            {
                GameLanguage.Select(previous);
                GameLanguage.SetBilingualEnabled(bilingual);
                ClearMapPreferences(account.AccountId);
            }
        }

        [UnityTest]
        public IEnumerator AiCardRetriesAfterFailureAndClearsThePreviousLearnersRecommendation()
        {
            var account = BubbleAccount();
            string first = account.AccountId;
            account.SuggestionError = true;
            try
            {
                yield return SceneManager.LoadSceneAsync(WorldMapScene);
                var map = StartMap(account);
                yield return null;
                Assert.That(account.Suggestions, Is.EqualTo(1));
                Assert.That(LessonMember.Get(map, "_aiRecommendation"), Is.Null);
                account.SuggestionError = false;
                ClickMapButton(map, "_aiAction");
                yield return null;
                Assert.That(account.Suggestions, Is.EqualTo(2));
                var launch = (LessonLaunch)LessonMember.Get(map, "_aiRecommendation");
                Assert.That(launch.RecommendationId, Is.EqualTo(account.Suggestion.BubbleReplay.recommendationId));
                Assert.That(((Button)LessonMember.Get(map, "_aiPlay")).gameObject.activeInHierarchy, Is.True);

                account.AccountId = "map-qa-" + Guid.NewGuid().ToString("N");
                account.Suggestion = null;
                typeof(WorldMapFlow).GetMethod("RefreshNotifications", Hidden).Invoke(map, null);
                Assert.That(((RectTransform)LessonMember.Get(map, "_aiPanel")).gameObject.activeSelf, Is.False);
                ClickMapButton(map, "_aiAction");
                yield return null;
                Assert.That(LessonMember.Get(map, "_aiRecommendation"), Is.Null);
                Assert.That(((Button)LessonMember.Get(map, "_aiPlay")).gameObject.activeInHierarchy, Is.False);
            }
            finally
            {
                ClearMapPreferences(first);
                ClearMapPreferences(account.AccountId);
            }
        }

        [UnityTest]
        public IEnumerator OrdinaryBubbleIgnoresAnAvailableAiRecommendation()
        {
            var account = BubbleAccount();
            try
            {
                yield return SceneManager.LoadSceneAsync(WorldMapScene);
                var services = Services(account);
                var map = StartMap(services);
                yield return null;
                Assert.That(LessonMember.Get(map, "_aiRecommendation"), Is.Not.Null);
                yield return OpenOrdinaryBubble(services);
            }
            finally { ClearMapPreferences(account.AccountId); }
        }

        private static IEnumerator OpenOrdinaryBubble(ApplicationServices services)
        {
            var node = Object.FindObjectsByType<Button>(FindObjectsInactive.Include).Single(b => b.name == "Lesson_bubble");
            if (!node.gameObject.activeInHierarchy)
                Object.FindObjectsByType<Button>().Single(b => b.name == "Topic_array").onClick.Invoke();
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!node.isActiveAndEnabled || !node.IsInteractable())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Bubble node did not finish opening");
                yield return null;
            }
            node.onClick.Invoke();
            Object.FindAnyObjectByType<MapLessonPopup>().challenge.onClick.Invoke();
            yield return null;
            var easy = Object.FindObjectsByType<Button>().Single(b => b.name == "Difficulty 0");
            Assert.That(easy.IsInteractable(), Is.True);
            easy.onClick.Invoke();
            yield return null;
            var launch = services.PendingLesson;
            Assert.That(launch?.LessonId, Is.EqualTo("bubble"));
            Assert.That(launch.Mode, Is.EqualTo(LearningMode.Challenge));
            Assert.That(launch.DifficultyLevel, Is.Zero);
            Assert.That(launch.IsMapLesson, Is.True);
            Assert.That(launch.MapExerciseId, Is.Null);
            Assert.That(launch.PracticeExercise, Is.Null);
            Assert.That(launch.RecommendationId, Is.Null);
        }

        private sealed class Memory : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

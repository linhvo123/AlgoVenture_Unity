#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AllLessonsServerTests
    {
        [UnityTest, Timeout(600_000), Explicit("Requires the isolated local backend and the real map exercise model.")]
        public IEnumerator SimpleKtOpensAndCompletesExactBoardsForAll31NewLessons()
        {
            const string endpoint = "http://127.0.0.1:18081";
            var directory = Path.Combine(Path.GetTempPath(), "av-map-ai-" + Path.GetRandomFileName());
            var account = new GameAccountService(endpoint, directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            var route = LoadTestCatalog().topics.SelectMany(t => t.lessons.Where(l => l.hasPlayableContent)).ToArray();
            var previous = new[] { "bubble", "stack-push", "stack-pop", "queue-enqueue", "queue-dequeue" };
            int tested = 0;
            bool background = Application.runInBackground;
            try
            {
                Application.runInBackground = true;
                string suffix = Guid.NewGuid().ToString("N");
                var login = SignIn(services, account, "map-ai-" + suffix + "@example.test", "Map-QA1!" + suffix);
                yield return Wait(() => login.IsCompleted, "register the AI map learner");
                login.GetAwaiter().GetResult();
                services.Progress.SetSoundEnabled(false);

                foreach (var item in route)
                {
                    string id = item.id;
                    if (previous.Contains(id))
                    {
                        var suggestion = account.LoadNextPlayAsync(CancellationToken.None);
                        yield return Wait(() => suggestion.IsCompleted, id + " route suggestion", account);
                        var routed = suggestion.GetAwaiter().GetResult();
                        Assert.That(routed?.LessonId, Is.EqualTo(id));
                        if (id == "bubble") Assert.That(routed.ExerciseId, Is.Null, "cold-start route");
                        services.SelectLesson(id, item.title, LearningMode.Challenge, bubbleLevel: 0);
                    }
                    else
                    {
                        yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
                        var flow = UnityEngine.Object.FindAnyObjectByType<WorldMapFlow>();
                        flow.Initialize(services);
                        yield return null;
                        Invoke(flow, "OpenNotifications");
                        NextPlaySuggestion suggestion = null;
                        string playLabel = GameLanguage.IsEnglish ? "Play this lesson" : "ChÆ¡i bÃ i nÃ y";
                        Button Play() => Get<MonoBehaviour>(flow, "_nextActions").GetComponentsInChildren<Button>()
                            .FirstOrDefault(button => button.GetComponentInChildren<TMP_Text>()?.text == playLabel);
                        yield return Wait(() => (suggestion = Get<NextPlaySuggestion>(flow, "_nextPlaySuggestion")) != null &&
                            Play() != null, id + " map card", account);
                        Assert.That(suggestion.LessonId, Is.EqualTo(id));
                        Assert.That(suggestion.Level, Is.Zero);
                        Assert.That(suggestion.ModelVersion, Does.StartWith("game-experimental-"));
                        Assert.That(suggestion.CandidateScores.Length, Is.GreaterThanOrEqualTo(3), id);
                        var nearest = suggestion.CandidateScores.OrderBy(s => Math.Round(Math.Abs(s.PredictedCorrectness - 0.70), 12))
                            .ThenBy(s => s.ExerciseId, StringComparer.Ordinal).First();
                        Assert.That(suggestion.ExerciseId, Is.EqualTo(nearest.ExerciseId));
                        Assert.That(suggestion.PredictedCorrectness, Is.EqualTo(nearest.PredictedCorrectness));
                        Play().onClick.Invoke();
                        yield return Wait(() => services.PendingLesson?.MapExerciseId == suggestion.ExerciseId, id + " exact launch", account);
                        tested++;
                        Debug.Log("[Exact Map AI] " + id + " " + suggestion.ExerciseId + " " + suggestion.PredictedCorrectness);
                    }

                    yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity");
                    var entry = UnityEngine.Object.FindAnyObjectByType<LearningSceneEntry>();
                    entry.Initialize(services);
                    yield return null;
                    var lesson = MapLessonController(entry);
                    yield return Ready(lesson, id);
                    AdaptivePracticeSceneTests.FinishFirstMapLesson(lesson, id);
                    yield return Wait(() => services.Progress.HasPassedMapEasy(id), id + " server-verified win", account);
                }
                Assert.That(tested, Is.EqualTo(31));
            }
            finally { Application.runInBackground = background; }
        }


        [UnityTest, Timeout(600_000), Explicit("Requires the isolated local backend on 18081.")]
        public IEnumerator EasyMapOpensEachSuccessorAndPlaysQuickAfterItsDemo()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-map-" + Path.GetRandomFileName());
            var account = new GameAccountService("http://127.0.0.1:18081", directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            var catalog = LoadTestCatalog();
            var route = catalog.topics.SelectMany(topic => topic.lessons.Where(row => row.hasPlayableContent)
                .Select(lesson => (Topic: topic, Lesson: lesson))).ToArray();
            Assert.That(route.Select(row => row.Lesson.id), Is.EquivalentTo(Lessons));
            bool background = Application.runInBackground;
            try
            {
                Application.runInBackground = true;
                string suffix = Guid.NewGuid().ToString("N");
                string email = "map-easy-" + suffix + "@example.test";
                string password = "Map-QA1!" + suffix;
                var login = SignIn(services, account, email, password);
                yield return Wait(() => login.IsCompleted, "Register isolated learner");
                login.GetAwaiter().GetResult();
                services.Progress.SetSoundEnabled(false);
                yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
                UnityEngine.Object.FindAnyObjectByType<WorldMapFlow>().Initialize(services);
                Assert.That(route.Where(row => catalog.CanPlayLesson(services.Progress, row.Lesson))
                    .Select(row => row.Lesson.id), Is.EqualTo(new[] { "bubble" }), "Fresh map");

                LearningSceneEntry entry = null;
                MonoBehaviour lesson = null;
                for (int index = 0; index < route.Length; index++)
                {
                    var current = route[index];
                    string id = current.Lesson.id;
                    Assert.That(catalog.CanPlayLesson(services.Progress, current.Lesson), Is.True, id);
                    Assert.That(services.Progress.HasPassedMapEasy(id), Is.False, id);
                    Assert.That(route.Skip(index + 1).Where(row => catalog.CanPlayLesson(services.Progress, row.Lesson))
                        .Select(row => row.Lesson.id), Is.Empty, id + " opened a later lesson before the win");
                    var suggestion = account.LoadNextPlayAsync(CancellationToken.None);
                    yield return Wait(() => suggestion.IsCompleted, id + " next-play recommendation", account);
                    var recommended = suggestion.GetAwaiter().GetResult();
                    Assert.That(recommended?.LessonId, Is.EqualTo(id), id + " route recommendation");
                    Assert.That(recommended.Level, Is.Zero, id + " opens the first map round");
                    if (id != "quick")
                    {
                        services.SelectLesson(recommended.LessonId, current.Lesson.title, LearningMode.Challenge,
                            bubbleLevel: recommended.Level);
                        yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity");
                        entry = UnityEngine.Object.FindAnyObjectByType<LearningSceneEntry>();
                        entry.Initialize(services);
                        yield return null;
                        lesson = MapLessonController(entry);
                    }
                    yield return Ready(lesson, id);
                    var result = LessonMember.GetIfPresent(lesson, "_result") ?? Get<object>(Get<object>(lesson, "_view"), "_result");
                    AdaptivePracticeSceneTests.FinishFirstMapLesson(lesson, id);
                    yield return Wait(() => services.Progress.HasPassedMapEasy(id), id + " verified Easy", account);
                    yield return Wait(() => Get<bool>(result, "IsOpen"), id + " result", account);
                    if (id == "merge")
                    {
                        Assert.That(services.Progress.IsMergeLevelCompleted(1), Is.False);
                        Assert.That(services.Progress.IsMergeLevelCompleted(2), Is.False);
                        Assert.That(services.Progress.HasEarnedTopicAccess("linked"), Is.False);
                    }

                    var next = route.ElementAtOrDefault(index + 1);
                    var panel = Get<RectTransform>(result, "_panel");
                    Button Explore() => panel.GetComponentsInChildren<Button>().SingleOrDefault(b =>
                        b.GetComponentsInChildren<TMP_Text>().Any(t => t.text.IndexOf("demo", StringComparison.OrdinalIgnoreCase) >= 0));
                    if (next.Lesson == null)
                    {
                        yield return Wait(() => Explore()?.IsInteractable() == true, "All Easy wins offer Bubble Medium", account);
                        Explore().onClick.Invoke();
                        yield return Wait(() => services.PendingLesson is { LessonId: "bubble", Mode: LearningMode.Demo, DifficultyLevel: 1 },
                            "Bubble Medium demo after the last Easy win", account);
                        var bubble = MapLessonController(entry);
                        DemoComplexitySceneTests.SeekPenultimate(bubble)();
                        var playMedium = Get<Button>(bubble, "_play");
                        yield return Wait(() => playMedium.IsInteractable() && GameLanguage.Text(playMedium.GetComponentInChildren<TMP_Text>().text)
                            .Contains(GameLanguage.Text("Thường")), "Bubble Medium demo play button", account);
                        playMedium.onClick.Invoke();
                        yield return Wait(() => services.PendingLesson is { LessonId: "bubble", Mode: LearningMode.Challenge, DifficultyLevel: 1 },
                            "Bubble Medium challenge", account);
                        yield return Ready(MapLessonController(entry), "bubble");
                        Assert.That(Get<int>(MapLessonController(entry), "_level"), Is.EqualTo(1));
                        Debug.Log("[Easy map] Last Easy win -> Bubble demo -> Bubble Medium");
                        continue;
                    }
                    Assert.That(catalog.CanPlayLesson(services.Progress, next.Lesson), Is.True, next.Lesson.id);
                    Assert.That(route.Skip(index + 2).Where(row => catalog.CanPlayLesson(services.Progress, row.Lesson))
                        .Select(row => row.Lesson.id), Is.Empty, id + " unlocked more than one new lesson");
                    if (next.Topic != current.Topic)
                    {
                        Assert.That(current.Topic.lessons.Where(row => row.hasPlayableContent)
                            .All(row => services.Progress.HasPassedMapEasy(row.id)), Is.True, current.Topic.id);
                        Assert.That(services.Progress.HasEarnedTopicAccess(next.Topic.id), Is.True, next.Topic.id);
                    }
                    yield return Wait(() => Explore() is { } button && button.IsInteractable(), id + " demo invitation", account);
                    if (id == "merge")
                    {
                        var texts = panel.GetComponentsInChildren<TMP_Text>().Where(t => t.isActiveAndEnabled).Select(t => t.text).ToArray();
                        Assert.That(texts.Any(s => GameLanguage.Text(s).Contains(GameLanguage.Text("Quick Sort"))), Is.True);
                        Assert.That(texts.Any(s => s.Contains("Cáo") || s.Contains("Fox")), Is.True);
                        Assert.That(texts.Any(s => s.Contains("%")), Is.False);
                    }
                    Explore().onClick.Invoke();
                    yield return Wait(() => services.PendingLesson.Mode == LearningMode.Demo &&
                        services.PendingLesson.LessonId == next.Lesson.id, "Demo " + next.Lesson.id, account);
                    lesson = MapLessonController(entry);
                    Assert.That(Get<bool>(lesson, "_demo"), Is.True, next.Lesson.id);
                    Assert.That(services.Progress.HasPassedMapEasy(next.Lesson.id), Is.False, next.Lesson.id + " demo awarded progress");
                    Debug.Log("[Easy map] " + id + " -> demo " + next.Lesson.id);
                    if (id == "quick")
                    {
                        services.SelectLesson("quick", current.Lesson.title, LearningMode.Challenge, bubbleLevel: 1);
                        yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity");
                        entry = UnityEngine.Object.FindAnyObjectByType<LearningSceneEntry>();
                        entry.Initialize(services);
                        yield return null;
                        lesson = MapLessonController(entry);
                        yield return Ready(lesson, "quick");
                        Assert.That(Get<int>(lesson, "_level"), Is.EqualTo(1));
                        AdaptivePracticeSceneTests.FinishFirstMapLesson(lesson, "quick");
                        panel = Get<RectTransform>(Get<object>(lesson, "_result"), "_panel");
                        yield return Wait(() => Explore()?.IsInteractable() == true, "Quick Medium offers Linear Easy", account);
                        Explore().onClick.Invoke();
                        yield return Wait(() => services.PendingLesson is { LessonId: "linear", Mode: LearningMode.Demo, DifficultyLevel: 0 },
                            "Linear Easy demo after Quick Medium", account);
                        Debug.Log("[Medium map] Quick Medium -> Linear Easy demo");
                    }
                    if (id != "merge") continue;

                    services.SelectLesson(id, current.Lesson.title, LearningMode.Challenge, bubbleLevel: 1);
                    yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity");
                    entry = UnityEngine.Object.FindAnyObjectByType<LearningSceneEntry>();
                    entry.Initialize(services);
                    yield return null;
                    lesson = MapLessonController(entry);
                    yield return Ready(lesson, id);
                    Assert.That(Get<int>(lesson, "_level"), Is.EqualTo(1));
                    AdaptivePracticeSceneTests.FinishFirstMapLesson(lesson, id);
                    result = Get<object>(lesson, "_result");
                    panel = Get<RectTransform>(result, "_panel");
                    yield return Wait(() => Explore()?.IsInteractable() == true, "Merge Medium also offers Quick demo", account);
                    var replay = Get<Button>(result, "_retry");
                    Assert.That(replay.IsInteractable(), Is.True);
                    Assert.That(GameLanguage.Text(replay.GetComponentInChildren<TMP_Text>().text),
                        Is.EqualTo(GameLanguage.Text("Chơi thêm một vòng")));
                    Assert.That(Get<Button>(result, "_next").IsInteractable(), Is.True);
                    Assert.That(services.Progress.HasEarnedTopicAccess("linked"), Is.False);
                    Explore().onClick.Invoke();
                    yield return Wait(() => services.PendingLesson is { LessonId: "quick", Mode: LearningMode.Demo },
                        "Quick demo from Merge Medium", account);
                    lesson = MapLessonController(entry);
                    Debug.Log("[Medium map] Merge Medium -> Quick demo with Play another round and Hard available");

                    Assert.That(lesson.GetType().Name, Is.EqualTo("QuickLesson"));
                    var advance = Get<Button>(lesson, "_next");
                    int frames = Get<ICollection>(lesson, "_frames").Count;
                    for (int frame = 1; frame < frames; frame++)
                    {
                        Assert.That(advance.IsInteractable(), Is.True, "Quick demo frame " + frame);
                        advance.onClick.Invoke();
                    }
                    var play = Get<Button>(lesson, "_play");
                    yield return Wait(() => Get<bool>(lesson, "DemoDone") && play.IsInteractable(), "Quick demo finished");
                    string caption = play.GetComponentInChildren<TMP_Text>().text;
                    Assert.That(GameLanguage.Text(caption), Does.Contain(GameLanguage.Text("Quick Sort")));
                    Assert.That(caption.Contains("Dễ") || caption.IndexOf("Easy", StringComparison.OrdinalIgnoreCase) >= 0, Is.True, caption);
                    play.onClick.Invoke();
                    yield return Wait(() => services.PendingLesson.Mode == LearningMode.Challenge &&
                        services.PendingLesson.LessonId == "quick" && entry.GetComponentsInChildren<MonoBehaviour>()
                            .Any(c => c.GetType().Name == "QuickLesson" && !Get<bool>(c, "_demo")), "Quick Easy from demo", account);
                    lesson = MapLessonController(entry);
                    yield return Ready(lesson, "quick");
                    Assert.That(Get<int>(lesson, "_level"), Is.EqualTo(0));
                    Assert.That(Get<bool>(Get<object>(lesson, "_challenge"), "ServerIssued"), Is.True);
                    Debug.Log("[Easy map] Quick demo play -> server-issued Quick Easy");
                    // The next iteration wins this same board, without reopening Quick from the map.
                }

                var refresh = account.SyncAsync(refresh: true);
                yield return Wait(() => refresh.IsCompleted, "Refresh saved Easy route", account);
                refresh.GetAwaiter().GetResult();
                Assert.That(route.All(r => services.Progress.HasPassedMapEasy(r.Lesson.id)), Is.True);
                Debug.Log("[Next play] Backend returned a playable Easy route for all " + route.Length + " lessons.");

                string freshDirectory = Path.Combine(directory, "new-device");
                var fresh = new GameAccountService("http://127.0.0.1:18081", freshDirectory);
                var freshServices = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), fresh, new Audio());
                var freshLogin = LogIn(freshServices, fresh, email, password);
                yield return Wait(() => freshLogin.IsCompleted, "Download map difficulty progress to a clean profile", fresh);
                freshLogin.GetAwaiter().GetResult();
                Assert.That(freshServices.Progress.IsMapRoundCleared("merge", 1), Is.True);
                Assert.That(freshServices.Progress.IsMapRoundCleared("quick", 1), Is.True);
                Assert.That(freshServices.Progress.IsMapRoundCleared("bubble", 1), Is.False);
                Assert.That(catalog.NextJourneyDemo(freshServices.Progress), Has.Property("LessonId").EqualTo("bubble")
                    .And.Property("DifficultyLevel").EqualTo(1));

                // Check the real bell with saved recommendations already present on this account.
                var pending = account.LoadPendingLevelRecommendationsAsync(CancellationToken.None);
                yield return Wait(() => pending.IsCompleted, "Load saved recommendations", account);
                Assert.That(pending.GetAwaiter().GetResult(), Is.Not.Empty);
                yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
                var map = UnityEngine.Object.FindAnyObjectByType<WorldMapFlow>();
                map.Initialize(services);
                Get<Button>(map, "_notificationAction").onClick.Invoke();
                var reload = (Task)typeof(WorldMapFlow).GetMethod("ReloadGameNotificationsAsync", Fields)
                    .Invoke(map, new object[] { true });
                yield return Wait(() => reload.IsCompleted, "Refresh real bell", account);
                reload.GetAwaiter().GetResult();
                var bell = Get<MonoBehaviour>(map, "_nextActions");
                Assert.That(bell.isActiveAndEnabled, Is.True);
                Assert.That(bell.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Bubble practice" ||
                    t.name == "Open adaptive practice" || t.name.StartsWith("Luyện tiếp ·") || t.name.StartsWith("Keep practicing ·")), Is.False);
                Debug.Log("[Easy map] Bell hides both practice cards with saved level recommendations");
            }
            finally
            {
                Application.runInBackground = background;
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        private static MonoBehaviour MapLessonController(LearningSceneEntry entry) =>
            entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
    }
}
#endif

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Scenes;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class SortingSceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

        private const string LearningScene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";

        private GameObject _audioListener;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_audioListener) Object.Destroy(_audioListener);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MergeChallengeCanOpenSettingsAndReplayInTheLearningScene()
        {
            _audioListener = new GameObject("Test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_audioListener);
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            services.SelectLesson("merge", "Merge Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            Assert.That(entry, Is.Not.Null);
            entry.Initialize(services);
            yield return null;

            int initialTiles = VisibleTiles();
            Assert.That(initialTiles, Is.EqualTo(7));
            ButtonNamed("Settings").onClick.Invoke();
            yield return null;
            Assert.That(ButtonNamed("Close").gameObject.activeInHierarchy, Is.True);
            ButtonNamed("Close").onClick.Invoke();
            ButtonNamed("Replay challenge").onClick.Invoke();
            yield return null;
            Assert.That(VisibleTiles(), Is.EqualTo(initialTiles));
            Assert.That(progress.IsCompleted("merge"), Is.False);
            Assert.That(progress.IsMergeLevelCompleted(0), Is.False);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator BubbleResultOffersTheNextAlgorithmWhenProgressUnlocksIt()
        {
            _audioListener = new GameObject("Test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_audioListener);
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            try
            {
                catalog.topics = new[] { new TopicDefinition { lessons = new[] {
                    new LessonDefinition { id = "bubble", title = "Bubble Sort", hasPlayableContent = true },
                    new LessonDefinition { id = "selection", title = "Selection Sort", hasPlayableContent = true,
                        prerequisites = new[] { "bubble" } }
                } } };
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge);
                yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;

                var learning = typeof(LearningSceneEntry).Assembly;
                var bubbleType = learning.GetType("AlgoVenture.Features.Learning.BubbleLesson", true);
                var selectionType = learning.GetType("AlgoVenture.Features.Learning.SelectionLesson", true);
                var bubble = Object.FindAnyObjectByType(bubbleType);
                const BindingFlags nonPublic = BindingFlags.NonPublic | BindingFlags.Instance;
                var showResult = bubbleType.GetMethod("ShowResult", nonPublic);
                var level = bubbleType.GetField("_level", nonPublic);
                showResult.Invoke(bubble, null);
                Assert.That(ButtonNamed("Tăng độ khó").gameObject.activeInHierarchy, Is.True);
                Assert.That(Object.FindObjectsByType<Button>().Any(b => b.name == "Thuật toán tiếp theo"), Is.False);

                // An earlier completion must not let a replay skip difficulty levels.
                progress.ApplyServerCompletions(new[] { "bubble" });
                Assert.That(Object.FindObjectsByType<Button>().Any(b => b.name == "Thuật toán tiếp theo"), Is.False);
                progress.ApplyServerCompletions(System.Array.Empty<string>());

                level.SetValue(bubble, 2);
                showResult.Invoke(bubble, null);
                Assert.That(Object.FindObjectsByType<Button>().Any(b => b.name == "Thuật toán tiếp theo"), Is.False);

                // A signed-in completion can arrive after the final result is already open.
                progress.ApplyServerCompletions(new[] { "bubble" });
                var next = ButtonNamed("Thuật toán tiếp theo");
                Assert.That(next.transform.position.y, Is.EqualTo(ButtonNamed("Chơi lại").transform.position.y).Within(.01f));
                next.onClick.Invoke();
                yield return null;

                Assert.That(services.PendingLesson.LessonId, Is.EqualTo("selection"));
                Assert.That(Object.FindAnyObjectByType(selectionType), Is.Not.Null);
                Assert.That(Object.FindAnyObjectByType(bubbleType), Is.Null);
            }
            finally { Object.Destroy(catalog); }
        }

        [UnityTest]
        public IEnumerator SelectionWrongMovesClearTheirRedOutlineWithoutAnotherInput()
        {
            _audioListener = new GameObject("Test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_audioListener);
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = LearningScene });
            var services = new ApplicationServices(progress, navigation, new UnavailableAuthenticationService(), new SilentAudio());
            services.SelectLesson("selection", "Selection Sort", LearningMode.Challenge);
            yield return SceneManager.LoadSceneAsync(LearningScene, LoadSceneMode.Single);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            const BindingFlags nonPublic = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(LearningSceneEntry).Assembly.GetType("AlgoVenture.Features.Learning.SelectionLesson", true);
            var lesson = Object.FindAnyObjectByType(type);
            var model = (SelectionSort)type.GetField("_model", nonPublic).GetValue(lesson);
            int first = model.SettledCount;
            int wrong = model.Items[first].Id;
            var outline = ButtonNamed("Selection tile " + wrong).transform.Find("Drop outline").gameObject;
            var attempt = type.GetMethod("Attempt", nonPublic);
            foreach (bool drag in new[] { false, true })
            {
                attempt.Invoke(lesson, new object[] { wrong, first + 1, drag });
                Assert.That(outline.activeSelf, Is.True);
                yield return new WaitForSecondsRealtime(drag ? 1.6f : .8f);
                Assert.That(outline.activeSelf, Is.False);
            }
        }

#if UNITY_EDITOR
        [Test]
        public void CurriculumUnlocksOneLessonAtATimeStartingWithSorting()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
            string[] expected =
            {
                "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
                "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs",
                "linked-list", "linked-traversal", "linked-search", "linked-insertion", "linked-deletion", "linked-reversal",
                "stack-push", "stack-pop", "stack-peek", "queue-enqueue", "queue-dequeue", "queue-peek",
                "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete",
                "graph-basics", "bfs", "dfs", "dijkstra"
            };
            Assert.That(lessons.Select(lesson => lesson.id), Is.EqualTo(expected));
            var progress = new ProgressService(new MemoryProgress());

            for (int i = 0; i < lessons.Length; i++)
            {
                string id = lessons[i].id;
                Assert.That(lessons.Skip(i).Where(lesson => catalog.CanPlayLesson(progress, lesson))
                    .Select(lesson => lesson.id), Is.EqualTo(new[] { id }));
                Assert.That(catalog.NextPlayableLesson(progress, id), Is.Null);
                if (id == "quick")
                {
                    progress.CompleteQuickLevel(0, guest: true);
                    progress.CompleteQuickLevel(1, guest: true);
                    Assert.That(catalog.CanPlayLesson(progress, lessons[i + 1]), Is.False);
                    Assert.That(catalog.NextPlayableLesson(progress, id), Is.Null);
                    progress.CompleteQuickLevel(2, guest: true);
                }
                else progress.CompleteLesson(id);
                Assert.That(catalog.NextPlayableLesson(progress, id)?.LessonId,
                    Is.EqualTo(i + 1 < lessons.Length ? lessons[i + 1].id : null));
            }
        }
#endif

        private static int VisibleTiles() => Object.FindObjectsByType<Button>()
            .Count(button => button.name.StartsWith("Merge tile "));

        private static Button ButtonNamed(string name) =>
            Object.FindObjectsByType<Button>().Single(button => button.name == name);

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class SilentAudio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}

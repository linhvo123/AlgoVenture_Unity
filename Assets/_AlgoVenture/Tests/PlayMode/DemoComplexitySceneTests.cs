using System;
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
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed class DemoComplexitySceneTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string Scene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

#if UNITY_EDITOR
        [Test]
        public void AllDemoFootersMatchLinkedListAndBoardsStayUpright()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons)
                // Mixed collection demos use action buttons instead of playback controls.
                .Where(lesson => lesson.hasPlayableContent && !CollectionMixedExercise.Supports(lesson.id))
                .OrderBy(lesson => lesson.id == "linked-list" ? 0 : 1).ToArray();
            Assert.That(lessons[0].id, Is.EqualTo("linked-list"));
            var progress = new ProgressService(new MemoryProgress());
            progress.SetSoundEnabled(false);
            var services = new ApplicationServices(progress, new SceneNavigator(new Dictionary<AppScene, string>()),
                new UnavailableAuthenticationService(), new SilentAudio());
            var canvas = new GameObject("Demo footer test canvas", typeof(RectTransform), typeof(Canvas));
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Members);
            try
            {
                foreach (var size in new[] { new Vector2(1440, 810), new Vector2(960, 540),
                    new Vector2(390, 844), new Vector2(844, 390), new Vector2(1756, 988) })
                {
                    Vector3[] reference = null;
                    foreach (var lesson in lessons)
                    {
                        var entry = new GameObject(lesson.id, typeof(RectTransform)).AddComponent<LearningSceneEntry>();
                        var viewport = (RectTransform)entry.transform;
                        viewport.SetParent(canvas.transform, false);
                        viewport.sizeDelta = size;
                        try
                        {
                            foreach (string field in new[] { "bubbleHeading", "bubbleBody" })
                                typeof(LearningSceneEntry).GetField(field, Members).SetValue(entry, TMP_Settings.defaultFontAsset);
                            var content = (RectTransform)open.Invoke(entry,
                                new object[] { services, new LessonLaunch(lesson.id, lesson.title, LearningMode.Demo) });
                            Canvas.ForceUpdateCanvases();
                            string context = lesson.id + " at " + size;
                            var visibleRects = content.GetComponentsInChildren<RectTransform>();
                            foreach (var rect in visibleRects)
                            {
                                Assert.That(rect.localScale.x, Is.Positive, context + " / " + rect.name);
                                Assert.That(rect.localScale.y, Is.Positive, context + " / " + rect.name);
                            }
                            var footer = visibleRects.Single(rect =>
                                rect.name is "Demo controls" or "Điều khiển demo");
                            var controls = footer.Cast<RectTransform>().Where(rect =>
                                rect.GetComponent<UnityEngine.UI.Button>() && rect.name != "Start challenge").ToArray();
                            var track = footer.Cast<RectTransform>().Single(rect =>
                                rect.name is "Progress track" or "Thanh tiến trình");
                            var bounds = new Vector3[4];
                            footer.GetWorldCorners(bounds);
                            Assert.That((bounds[0].x + bounds[2].x) / 2,
                                Is.EqualTo(viewport.position.x).Within(.1f), context);
                            Assert.That(bounds[0].x, Is.GreaterThanOrEqualTo(viewport.position.x - size.x / 2), context);
                            Assert.That(bounds[2].x, Is.LessThanOrEqualTo(viewport.position.x + size.x / 2), context);
                            Assert.That(bounds[0].y, Is.GreaterThanOrEqualTo(viewport.position.y - size.y / 2), context);
                            Assert.That(controls.Length, Is.EqualTo(4), context);
                            if (lesson.id == "selection")
                            {
                                var board = visibleRects.Single(rect => rect.name == "Selection board");
                                var narration = visibleRects.Single(rect => rect.name == "Narration");
                                var boardBounds = new Vector3[4];
                                var narrationBounds = new Vector3[4];
                                board.GetWorldCorners(boardBounds);
                                narration.GetWorldCorners(narrationBounds);
                                Assert.That(boardBounds[1].y, Is.LessThan(narrationBounds[0].y), context);
                                Assert.That(boardBounds[0].y, Is.GreaterThan(bounds[1].y), context);
                            }
                            if (size.x == 1440)
                            {
                                Assert.That(footer.rect.width, Is.EqualTo(500).Within(.1f), context);
                                Assert.That(controls.Count(rect => rect.rect.size == new Vector2(44, 44)), Is.EqualTo(2), context);
                                Assert.That(track.rect.height, Is.EqualTo(12).Within(.1f), context);
                            }
                            var metrics = controls.OrderBy(rect => rect.anchoredPosition.x)
                                .Prepend(track).Prepend(footer).Select(rect => new Vector3(
                                    rect.rect.width * rect.lossyScale.x, rect.rect.height * rect.lossyScale.y,
                                    rect.position.y - viewport.position.y)).ToArray();
                            reference ??= metrics;
                            for (int i = 0; i < metrics.Length; i++)
                                Assert.That(Vector3.Distance(metrics[i], reference[i]), Is.LessThan(.15f), context);
                        }
                        finally { Object.DestroyImmediate(entry.gameObject); }
                    }
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        [UnityTest]
        public IEnumerator EveryPlayableLessonHasADedicatedComplexityStepAtTheEnd()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent);
            foreach (var lesson in lessons)
            {
                var progress = new ProgressService(new MemoryProgress());
                progress.SetSoundEnabled(false);
                var navigation = new SceneNavigator(new Dictionary<AppScene, string> { [AppScene.Learning] = Scene });
                var services = new ApplicationServices(progress, navigation, new GameplaySceneTelemetryTests.TestAccount(), new SilentAudio());
                services.SelectLesson(lesson.id, lesson.title, LearningMode.Demo);
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                Assert.That(entry, Is.Not.Null, lesson.id);
                entry.Initialize(services);
                yield return null;

                var type = typeof(LearningSceneEntry).Assembly.GetType("AlgoVenture.Features.Learning." + LessonType(lesson.id), true);
                var demo = Object.FindAnyObjectByType(type);
                Assert.That(demo, Is.Not.Null, lesson.id);
                Action next = SeekPenultimate(demo);
                var captions = type.Assembly.GetType("AlgoVenture.Features.Learning.DemoComplexity", true);
                string expected = (string)captions.GetMethod("Text", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { lesson.id });
                Assert.That(expected, Does.Contain("O("), lesson.id);
                bool ShowsSummary() => Object.FindObjectsByType<TextMeshProUGUI>().Any(label => label.text == expected);
                Assert.That(ShowsSummary(), Is.False, lesson.id);
                next();
                Assert.That(ShowsSummary(), Is.True, lesson.id);
            }
        }
#endif

        private static string LessonType(string id) => id switch
        {
            "bubble" => "BubbleLesson",
            "selection" => "SelectionLesson",
            "insertion" => "InsertionLesson",
            "merge" => "MergeLesson",
            "quick" => "QuickLesson",
            "linear" or "binary" => "SearchLesson",
            "linked-list" => "LinkedConstructionLesson",
            "linked-traversal" or "linked-search" => "LinkedTraversalLesson",
            "linked-insertion" or "linked-deletion" or "linked-reversal" => "LinkedInsertionLesson",
            "graph-basics" or "bfs" or "dfs" or "dijkstra" => "GraphLesson",
            "stack-mixed" or "queue-mixed" => "CollectionMixedLesson",
            _ when id.StartsWith("matrix", StringComparison.Ordinal) => "MatrixLesson",
            _ when id.StartsWith("stack-", StringComparison.Ordinal) || id.StartsWith("queue-", StringComparison.Ordinal) => "CollectionLesson",
            _ => "TreeLesson"
        };

        private static Action SeekPenultimate(Object demo)
        {
            var type = demo.GetType();
            object Get(string name) => type.GetField(name, Members).GetValue(demo);
            int Count(string name) => ((ICollection)Get(name)).Count;
            object Property(string name) => type.GetProperty(name, Members).GetValue(demo);
            void Set(string name, object value) => type.GetField(name, Members).SetValue(demo, value);
            void Call(string name, params object[] args) => type.GetMethod(name, Members).Invoke(demo, args);

            switch (type.Name)
            {
                case "BubbleLesson":
                    Call("ShowFrame", (int)Property("LastDemoStep") - 1, false);
                    break;
                case "SelectionLesson":
                case "InsertionLesson":
                    Call("ShowFrame", Count("_frames") - 2, false);
                    break;
                case "MergeLesson":
                case "QuickLesson":
                    Call("ShowFrame", Count("_frames") - 2);
                    break;
                case "SearchLesson":
                    Set("_frame", Count("_frames") - 3);
                    Call("AdvanceDemo");
                    return () => Call("StepDemo", 1);
                case "MatrixLesson":
                    Call("SeekDemo", Count("_demoFrames") - 2);
                    return () => Call("StepDemo", 1);
                case "GraphLesson":
                    Call("ShowFrame", Count("_demoFrames") - 2);
                    break;
                case "LinkedConstructionLesson":
                    int frames = ((ICollection)type.GetField("DemoFrames", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;
                    Call("Step", frames - 2, false);
                    return () => Call("Step", 1, false);
                case "LinkedTraversalLesson":
                    Call("Step", Count("_frames") - 2, false);
                    return () => Call("Step", 1, false);
                case "LinkedInsertionLesson":
                    Call("Step", (int)Property("DemoCount") - 2, false);
                    return () => Call("Step", 1, false);
                case "CollectionLesson":
                    int steps = ((CollectionExercise)Get("_state")).TotalSteps;
                    Call("RestoreDemo", steps);
                    Set("_cursor", steps);
                    Set("_wave", Property("WaveDuration"));
                    Call("RenderDemo");
                    break;
                case "CollectionMixedLesson":
                    var board = (CollectionMixedExercise)Get("_board");
                    Set("_focused", true);
                    for (int step = 0; step < board.TotalSteps - 1; step++)
                    {
                        Call("Act", board.Expected);
                        Assert.That(board.Steps, Is.EqualTo(step + 1));
                    }
                    return () => Call("Act", board.Expected);
                case "TreeLesson":
                    int moves = Count("_demoSteps");
                    Call("RestoreDemo", moves);
                    Set("_demoPosition", moves);
                    Call("Render");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(demo));
            }
            return () => Call("Step", 1);
        }

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new();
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

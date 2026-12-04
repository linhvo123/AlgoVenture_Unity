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

        internal static void AssertVerticalTraversal(RectTransform content, string context, bool showsPending, GraphBoard layersFrom = null)
        {
            var rects = content.GetComponentsInChildren<RectTransform>();
            var board = rects.Single(rect => rect.name == "Graph board");
            var output = rects.Single(rect => rect.name == "Output label");
            var memory = rects.SingleOrDefault(rect => rect.name == "Memory label");
            Assert.That(memory != null, Is.EqualTo(showsPending), context);
            var nodes = rects.Where(rect => rect.name.Length == 8 &&
                rect.name.StartsWith("Vertex ", StringComparison.Ordinal)).ToArray();
            var start = nodes.Single(node => node.name == "Vertex A");
            Assert.That(nodes.Length, Is.GreaterThan(1), context);
            var boardBounds = new Vector3[4];
            var nodeBounds = new Vector3[4];
            board.GetWorldCorners(boardBounds);
            content.GetWorldCorners(nodeBounds);
            float center = (nodeBounds[0].x + nodeBounds[2].x) / 2;
            Assert.That((nodes.Min(node => node.position.x) + nodes.Max(node => node.position.x)) / 2,
                Is.EqualTo(center).Within(.1f), context);
            foreach (var node in nodes)
            {
                if (node != start) Assert.That(node.position.y, Is.LessThan(start.position.y), context + " / " + node.name);
                node.GetWorldCorners(nodeBounds);
                Assert.That(nodeBounds[0].x, Is.GreaterThanOrEqualTo(boardBounds[0].x - .1f), context);
                Assert.That(nodeBounds[0].y, Is.GreaterThanOrEqualTo(boardBounds[0].y - .1f), context);
                Assert.That(nodeBounds[2].x, Is.LessThanOrEqualTo(boardBounds[2].x + .1f), context);
                Assert.That(nodeBounds[2].y, Is.LessThanOrEqualTo(boardBounds[2].y + .1f), context);
            }
            output.GetWorldCorners(nodeBounds);
            Assert.That(nodeBounds[1].y, Is.LessThan(boardBounds[0].y), context);
            if (memory)
            {
                memory.GetWorldCorners(nodeBounds);
                Assert.That(nodeBounds[1].y, Is.LessThan(boardBounds[0].y), context);
                Assert.That(memory.position.y, Is.GreaterThan(output.position.y), context);
            }

            if (layersFrom == null) return;
            var distances = new Dictionary<char, int> { ['A'] = 0 };
            var queue = new Queue<char>();
            queue.Enqueue('A');
            while (queue.Count > 0)
            {
                char from = queue.Dequeue();
                foreach (var edge in layersFrom.From(from))
                {
                    char to = edge.Other(from);
                    if (!distances.TryAdd(to, distances[from] + 1)) continue;
                    queue.Enqueue(to);
                }
            }
            var rows = nodes.GroupBy(node => distances[node.name[^1]]).OrderBy(group => group.Key).ToArray();
            float lastRow = float.PositiveInfinity;
            foreach (var row in rows)
            {
                float y = row.First().position.y;
                Assert.That(y, Is.LessThan(lastRow), context);
                foreach (var node in row) Assert.That(node.position.y, Is.EqualTo(y).Within(.1f), context);
                lastRow = y;
            }
        }

#if UNITY_EDITOR
        [TestCase("bfs", LearningMode.Demo, 0)]
        [TestCase("dfs", LearningMode.Demo, 0)]
        [TestCase("bfs", LearningMode.Challenge, 0)]
        [TestCase("bfs", LearningMode.Challenge, 1)]
        [TestCase("bfs", LearningMode.Challenge, 2)]
        [TestCase("dfs", LearningMode.Challenge, 0)]
        [TestCase("dfs", LearningMode.Challenge, 1)]
        [TestCase("dfs", LearningMode.Challenge, 2)]
        public void GraphTraversalKeepsNodesLargerThanMemoryCards(string id, LearningMode mode, int level)
        {
            var services = new ApplicationServices(new ProgressService(new MemoryProgress()),
                new SceneNavigator(new Dictionary<AppScene, string>()), new UnavailableAuthenticationService(), new SilentAudio());
            var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Members);
            var canvas = new GameObject("Graph traversal layout test", typeof(RectTransform), typeof(Canvas));
            try
            {
                foreach (var size in new[] { new Vector2(1440, 810), new Vector2(800, 480),
                    new Vector2(390, 844), new Vector2(320, 640), new Vector2(844, 390), new Vector2(640, 360) })
                {
                    var entry = new GameObject(id, typeof(RectTransform)).AddComponent<LearningSceneEntry>();
                    var viewport = (RectTransform)entry.transform;
                    viewport.SetParent(canvas.transform, false);
                    viewport.sizeDelta = size;
                    try
                    {
                        foreach (string field in new[] { "bubbleHeading", "bubbleBody" })
                            typeof(LearningSceneEntry).GetField(field, Members).SetValue(entry, TMP_Settings.defaultFontAsset);
                        var content = (RectTransform)open.Invoke(entry, new object[] { services, new LessonLaunch(id, id.ToUpperInvariant(), mode) });
                        var lesson = content.GetComponentInChildren<GraphLesson>();
                        if (mode == LearningMode.Challenge)
                            lesson.StartChallenge(level);
                        var view = (GraphLessonView)LessonMember.Get(lesson, "_view");
                        var frame = (GraphFrame)LessonMember.Get(lesson, "_frame");
                        char[] vertices = frame.Board.Vertices.Select(vertex => vertex.Id).ToArray();
                        var fullRails = new GraphFrame { Board = frame.Board, Waiting = vertices.Take(id == "bfs" ? 6 : 7).ToArray(),
                            Visited = vertices, DfsStack = id == "dfs" };
                        view.Board(fullRails, mode == LearningMode.Challenge, false);
                        view.DfsAction(id == "dfs" && mode == LearningMode.Challenge, true);
                        Canvas.ForceUpdateCanvases();

                        string context = $"{id} {mode} {level + 1} {size}";
                        AssertVerticalTraversal(content, context, showsPending: true);
                        var rects = content.GetComponentsInChildren<RectTransform>();
                        float nodeSize = rects.Single(rect => rect.name == "Vertex A").rect.width;
                        var cards = rects.Where(rect => rect.name.StartsWith("Waiting ", StringComparison.Ordinal) ||
                            rect.name.StartsWith("Visited ", StringComparison.Ordinal)).ToArray();
                        Assert.That(cards.Length, Is.EqualTo(fullRails.Waiting.Length + fullRails.Visited.Length), context);
                        Assert.That(cards.Max(card => card.rect.width), Is.LessThan(nodeSize), context);
                        Assert.That(cards.Max(card => card.rect.width), Is.LessThanOrEqualTo(47), context);
                        float left = viewport.position.x - size.x / 2;
                        float right = viewport.position.x + size.x / 2;
                        var bounds = new Vector3[4];
                        var board = rects.Single(rect => rect.name == "Graph board");
                        board.GetWorldCorners(bounds);
                        float boardBottom = bounds[0].y;
                        float bottom = viewport.position.y - size.y / 2;
                        var footer = rects.SingleOrDefault(rect => rect.name is "Demo controls" or "DFS path action");
                        if (footer)
                        {
                            footer.GetWorldCorners(bounds);
                            bottom = bounds[1].y;
                        }
                        foreach (var card in cards)
                        {
                            card.GetWorldCorners(bounds);
                            Assert.That(bounds[0].x, Is.GreaterThanOrEqualTo(left - .1f), context);
                            Assert.That(bounds[2].x, Is.LessThanOrEqualTo(right + .1f), context);
                            Assert.That(bounds[0].y, Is.GreaterThan(bottom), context);
                            Assert.That(bounds[1].y, Is.LessThan(boardBottom), context);
                        }
                        if (id == "bfs")
                        {
                            var front = rects.Single(rect => rect.name == "Memory end");
                            var firstCard = rects.Single(rect => rect.name == "Waiting 0");
                            var queue = rects.Single(rect => rect.name == "Memory label");
                            Assert.That(front.GetComponent<TMP_Text>().fontSize, Is.GreaterThanOrEqualTo(13), context);
                            front.GetWorldCorners(bounds);
                            var frontBounds = (Left: bounds[0].x, Right: bounds[2].x, Top: bounds[2].y);
                            firstCard.GetWorldCorners(bounds);
                            Assert.That(frontBounds.Right, Is.LessThan(bounds[0].x), context);
                            Assert.That(frontBounds.Left, Is.GreaterThanOrEqualTo(left), context);
                            queue.GetWorldCorners(bounds);
                            Assert.That(frontBounds.Top, Is.LessThan(bounds[0].y), context);
                        }
                    }
                    finally { Object.DestroyImmediate(entry.gameObject); }
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void DijkstraWeightsStayCenteredOnTheirRenderedEdges()
        {
            var services = new ApplicationServices(new ProgressService(new MemoryProgress()),
                new SceneNavigator(new Dictionary<AppScene, string>()), new UnavailableAuthenticationService(), new SilentAudio());
            var canvas = new GameObject("Dijkstra layout test", typeof(RectTransform), typeof(Canvas));
            try
            {
                var entry = new GameObject("Dijkstra", typeof(RectTransform)).AddComponent<LearningSceneEntry>();
                var viewport = (RectTransform)entry.transform;
                viewport.SetParent(canvas.transform, false);
                foreach (string field in new[] { "bubbleHeading", "bubbleBody" })
                    LessonMember.Set(entry, field, TMP_Settings.defaultFontAsset);
                var open = typeof(LearningSceneEntry).GetMethod("OpenLesson", Members);
                viewport.sizeDelta = new Vector2(1440, 810);
                var content = (RectTransform)open.Invoke(entry, new object[] { services,
                    new LessonLaunch("dijkstra", "Dijkstra", LearningMode.Demo) });
                var lesson = content.GetComponentInChildren<GraphLesson>();
                AssertMidpoints("demo");

                foreach (var size in new[] { new Vector2(1440, 810), new Vector2(320, 640), new Vector2(844, 390) })
                {
                    viewport.sizeDelta = size;
                    for (int level = 0; level < 3; level++)
                    {
                        lesson.StartChallenge(level);
                        AssertMidpoints($"level {level + 1} / {size}");
                    }
                }

                void AssertMidpoints(string context)
                {
                    Canvas.ForceUpdateCanvases();
                    var board = ((GraphFrame)LessonMember.Get(lesson, "_frame")).Board;
                    var paths = content.GetComponentsInChildren<GraphLinkGraphic>().Where(path => path.name.StartsWith("Edge ", StringComparison.Ordinal));
                    var weights = content.GetComponentsInChildren<GraphCostBadge>().Where(weight => weight.name.StartsWith("Weight ", StringComparison.Ordinal));
                    Assert.That(weights.Count(), Is.EqualTo(board.Edges.Count), context);
                    foreach (var edge in board.Edges)
                    {
                        var path = paths.Single(item => item.name == "Edge " + edge.Id);
                        var badge = weights.Single(item => item.name == "Weight " + edge.Id);
                        Vector2 center = badge.rectTransform.anchoredPosition;
                        center.y = -center.y;
                        Assert.That(Vector2.Distance(center, path.PointAt(.5f)), Is.LessThan(.01f), context + " / " + edge.Id);
                        Assert.That(badge.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(edge.Weight.ToString()), context);
                    }
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        [Test]
        public void AllDemoFootersMatchLinkedListAndBoardsStayUpright()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons)
                .Where(lesson => lesson.hasPlayableContent)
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
                            if (CollectionMixedExercise.Supports(lesson.id))
                            {
                                var mixed = content.GetComponentInChildren<CollectionMixedLesson>();
                                var actions = (UnityEngine.UI.Button[])LessonMember.Get(mixed, "_actions");
                                var actionBounds = new Vector3[4];
                                foreach (var action in actions)
                                {
                                    ((RectTransform)action.transform).GetWorldCorners(actionBounds);
                                    Assert.That(actionBounds[0].y, Is.GreaterThanOrEqualTo(bounds[1].y), context);
                                }
                            }
                            if (lesson.id is "bfs" or "dfs")
                                AssertVerticalTraversal(content, context, true,
                                    GraphDemo.Create(lesson.id == "bfs" ? GraphLessonKind.Bfs : GraphLessonKind.Dfs)[0].Board);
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
                var content = ((Component)demo).transform;
                if (lesson.id == "tree-bfs")
                {
                    var levels = content.GetComponentsInChildren<TextMeshProUGUI>()
                        .Where(label => label.name == "Guide label")
                        .Select(label => int.Parse(label.text.Split(' ')[^1]));
                    Assert.That(levels, Is.EqualTo(Enumerable.Range(0, 3)));
                }
                if (demo is CollectionLesson)
                {
                    LessonMember.Set(demo, "_focused", true);
                    var step = type.GetMethod("Step", Members);
                    for (int i = 1; i < CollectionLessonView.DemoIntroCount; i++)
                    {
                        step.Invoke(demo, new object[] { 1 });
                        Assert.That(((CollectionExercise)LessonMember.Get(demo, "_state")).Steps, Is.Zero, lesson.id);
                    }
                    step.Invoke(demo, new object[] { 1 });
                    Assert.That(LessonMember.Get(demo, "_action"), Is.Not.Null, lesson.id);
                }
                var footerLabels = content.GetComponentsInChildren<TextMeshProUGUI>()
                    .Where(label => label.name is "Complexity" or "Độ phức tạp");
                var playback = content.GetComponentsInChildren<UnityEngine.UI.Button>()
                    .Single(button => button.name is "Play demo" or "Phát demo" or "Demo primary action");
                if (lesson.id == "linked-list")
                {
                    Assert.That(footerLabels, Is.Empty, lesson.id);
                }
                else
                {
                    var complexity = footerLabels.Single();
                    Assert.That(complexity.text, Does.Contain("O("), lesson.id);
                    var labelBounds = new Vector3[4];
                    var buttonBounds = new Vector3[4];
                    complexity.rectTransform.GetWorldCorners(labelBounds);
                    ((RectTransform)playback.transform).GetWorldCorners(buttonBounds);
                    Assert.That(labelBounds[0].y, Is.GreaterThanOrEqualTo(buttonBounds[1].y - .1f), lesson.id);
                }
                Action next = SeekPenultimate(demo);
                string expected = DemoComplexity.Text(lesson.id);
                Assert.That(expected, Does.Contain("O("), lesson.id);
                bool ShowsSummary() => Object.FindObjectsByType<TextMeshProUGUI>().Any(label => label.text == expected);
                Assert.That(ShowsSummary(), Is.False, lesson.id);
                next();
                Assert.That(ShowsSummary(), Is.True, lesson.id);
                if (lesson.id is "linked-insertion" or "linked-deletion" or "linked-reversal")
                {
                    // The summary shows the fully painted board even if the preceding wave was skipped.
                    if (lesson.id == "linked-reversal")
                        Assert.That(((UnityEngine.UI.Image)LessonMember.Get(demo, "_reversePulse")).gameObject.activeSelf, Is.False);
                    else
                        Assert.That(((UnityEngine.UI.Image)LessonMember.Get(demo, "_nullArt")).sprite,
                            Is.SameAs(((Sprite[])LessonMember.Get(demo, "_nullSkins"))[1]));
                }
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

        internal static Action SeekPenultimate(Object demo)
        {
            var type = demo.GetType();
            object Get(string name) => LessonMember.Get(demo, name);
            int Count(string name) => ((ICollection)Get(name)).Count;
            object Property(string name) => type.GetProperty(name, Members).GetValue(demo);
            void Set(string name, object value) => LessonMember.Set(demo, name, value);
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
                    int steps = (int)Property("LastDemoStep") - 1;
                    Call("RestoreDemo", steps);
                    Set("_cursor", steps);
                    Set("_wave", Property("WaveDuration"));
                    Call("RenderDemo");
                    break;
                case "CollectionMixedLesson":
                    Set("_focused", true);
                    Call("StepDemo", (int)Property("LastDemoStep") - 1);
                    return () => Call("StepDemo", 1);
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

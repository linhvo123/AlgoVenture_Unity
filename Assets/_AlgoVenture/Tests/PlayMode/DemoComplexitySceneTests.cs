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
using AlgoVenture.UI;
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

        [TestCase("Duyệt <b>A</b> và đưa ô này lên đỉnh ngăn xếp. Đi tiếp qua ô kề chưa duyệt <b>B</b>.",
            "Ô <b>A</b> vừa lên trên cùng của ngăn xếp. Tiếp theo là ô kề chưa thăm <b>B</b>.",
            "Cell <b>A</b> is now on top of the stack. Next we’ll visit its unvisited neighbor <b>B</b>.")]
        [TestCase("Hàng trước đã duyệt hết. Duyệt hàng 2 từ cột 0. Xét <b>A[2][0]</b>.",
            "Ta bắt đầu hàng 2 ở ô <b>A[2][0]</b>.",
            "We start row 2 at <b>A[2][0]</b>.")]
        [TestCase("<b>A[1][2] → A<sup>T</sup>[2][1]</b>. Hàng 1 của A trở thành cột 1 của A<sup>T</sup>. Giá trị của ô được giữ nguyên.",
            "<b>A[1][2] → A<sup>T</sup>[2][1]</b>. Hàng 1 của A trở thành cột 1 của A<sup>T</sup>.",
            "<b>A[1][2] → A<sup>T</sup>[2][1]</b>. Row 1 of A becomes column 1 of A<sup>T</sup>.")]
        [TestCase("Inorder (trái, gốc, phải)\nChọn nút con bên phải của 61 để thêm vào ngăn xếp.",
            "Trung thứ tự (trái, gốc, phải)\nChọn nút con bên phải của 61 để thêm vào ngăn xếp.",
            "Inorder (left, root, right)\nSelect the right child of 61 to push it onto the stack.")]
        [TestCase("Postorder (trái, phải, gốc)\nChưa đúng. Chọn thẻ 24 ở đỉnh ngăn xếp để ghi vào kết quả.",
            "Hậu thứ tự (trái, phải, gốc)\nChưa đúng. Chọn thẻ 24 ở đỉnh ngăn xếp để ghi vào kết quả.",
            "Postorder (left, right, root)\nTry again. Select card 24 on top of the stack to add it to the result.")]
        [TestCase("Thêm nút con bên trái vào hàng đợi.",
            "Thêm nút con bên trái vào hàng đợi.", "Add the left child to the queue.")]
        [TestCase("Gắn nhãn theo vai trò của nút. Độ sâu là số cạnh tính từ gốc.",
            "Một nút có thể nhận nhiều nhãn. Để tìm độ sâu, đếm số cạnh từ gốc đến nút đó.",
            "A node can have several labels. To find its depth, count the edges from the root to that node.")]
        [TestCase("35 nhỏ hơn 50 nên ta đi sang trái.",
            "35 nhỏ hơn 50 nên ta đi sang trái.", "Since 35 is smaller than 50, we go left.")]
        [TestCase("Bấm ô cách vị trí đầu 1 bước hoặc kéo quân tới đó.",
            "Cộng 1 vào số ban đầu. Chọn ô có kết quả đó hoặc kéo quân đến đó.",
            "Add 1 to the starting value. Select the matching cell or drag the token there.")]
        [TestCase("Tự đoán: Gặp một đỉnh đã phát hiện qua cạnh khác, có cần đưa vào Queue lần nữa không?",
            "Ta đã phát hiện đỉnh này rồi. Có cần thêm vào hàng đợi lần nữa không?",
            "We’ve already discovered this vertex. Should we add it to the queue again?")]
        [TestCase("Xếp số từ lớn đến nhỏ. Đọc từ trái sang phải.",
            "Xếp các thẻ theo thứ tự giảm dần từ trái sang phải.", "Sort the cards in descending order from left to right.")]
        [TestCase("Dời mốc Trái hoặc Phải để thu hẹp vùng tìm kiếm.",
            "Dời mốc Trái hoặc Phải để thu hẹp vùng tìm kiếm.", "Move the Left or Right marker to narrow the search range.")]
        [TestCase("Xóa nút đầu 8. Hãy tìm mũi tên đi vào nút này và nút kế tiếp 6.",
            "Ta sẽ xóa nút đầu 8. Nút 6 đứng ngay sau nó.", "We’ll remove the first node, 8. Node 6 comes right after it.")]
        [TestCase("Front là 1, Rear là 4. Thẻ 1 vào trước nên sẽ ra trước. Đó là FIFO.",
            "Thẻ 1 đứng đầu hàng, thẻ 4 đứng cuối. Thẻ 1 vào trước nên sẽ ra trước.",
            "Card 1 is at the front and card 4 is at the rear. Card 1 arrived first, so it will leave first.")]
        [TestCase("Stack · Tổng hợp", "Ngăn xếp tổng hợp", "Stack Operations")]
        [TestCase("Queue · Tổng hợp", "Hàng đợi tổng hợp", "Queue Operations")]
        [TestCase("Tổng số bước: <b>7 bước</b>", "Số bước: <b>7</b>", "Total steps: <b>7</b>")]
        [TestCase("Tổng số bước: <b>7</b> bước", "Số bước: <b>7</b>", "Total steps: <b>7</b>")]
        [TestCase("Xếp đủ 4 thẻ từ nhỏ đến lớn, đọc từ đỉnh xuống đáy. Bấm PEEK để xem số.",
            "Xếp đủ 4 thẻ sao cho các số tăng dần từ đỉnh xuống đáy. Chọn Xem phần tử để lật thẻ trên cùng.",
            "Arrange all 4 cards in ascending order from top to bottom. Select PEEK to reveal the top card.")]
        [TestCase("4 thao tác  ·  Còn lại  <b>04:55</b>  ·  <b>983 điểm</b>",
            "4 thao tác  ·  Còn lại  <b>04:55</b>  ·  <b>983 điểm</b>",
            "4 moves  ·  Time left  <b>04:55</b>  ·  <b>983 points</b>")]
        public void LessonTextUsesTheSelectedLanguage(string source, string vietnamese, string english)
        {
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool wasEnglish = GameLanguage.IsEnglish;
            var root = new GameObject("Lesson label", typeof(RectTransform), typeof(TextMeshProUGUI));
            try
            {
                var label = root.GetComponent<TextMeshProUGUI>();
                label.text = source;
                LocalizedText.Bind(label);
                GameLanguage.Select(false);
                Assert.That(label.textPreprocessor.PreprocessText(label.text), Is.EqualTo(vietnamese));
                GameLanguage.Select(true);
                Assert.That(label.textPreprocessor.PreprocessText(label.text), Is.EqualTo(english));
                GameLanguage.Select(false);
                Assert.That(label.textPreprocessor.PreprocessText(label.text), Is.EqualTo(vietnamese));
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameLanguage.Select(wasEnglish);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();

#if UNITY_EDITOR
        [Test]
        public void EveryPlayableLessonExplainsItsComplexityInBothLanguages()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
            var lessons = catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
            Assert.That(lessons, Is.Not.Empty);
            bool bilingual = GameLanguage.BilingualEnabled;
            GameLanguage.SetBilingualEnabled(true);
            bool wasEnglish = GameLanguage.IsEnglish;
            try
            {
                foreach (bool english in new[] { false, true })
                {
                    GameLanguage.Select(english);
                    foreach (var lesson in lessons)
                    {
                        string source = DemoComplexity.Text(lesson.id);
                        string text = GameLanguage.Text(source);
                        Assert.That(text, Does.Contain("O("), lesson.id);
                        Assert.That(text, Does.Not.Contain("{"), lesson.id);
                        if (english) Assert.That(text, Is.Not.EqualTo(source), lesson.id);
                        else Assert.That(text, Is.EqualTo(source), lesson.id);
                    }
                }
            }
            finally
            {
                GameLanguage.Select(wasEnglish);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

#endif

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
                        bool stack = id == "dfs";
                        var end = rects.Single(rect => rect.name == "Memory end");
                        int endIndex = stack ? fullRails.Waiting.Length - 1 : 0;
                        var cardAtEnd = rects.Single(rect => rect.name == "Waiting " + endIndex);
                        Assert.That(end.GetComponent<TMP_Text>().text, Is.EqualTo(stack ? "Top" : "Front"), context);
                        Assert.That(end.anchoredPosition.x, Is.EqualTo(cardAtEnd.anchoredPosition.x).Within(.01f), context);
                        end.GetWorldCorners(bounds);
                        float labelBottom = bounds[0].y;
                        cardAtEnd.GetWorldCorners(bounds);
                        Assert.That(labelBottom, Is.GreaterThan(bounds[1].y), context);

                        var remaining = stack ? fullRails.Waiting.Take(fullRails.Waiting.Length - 1) : fullRails.Waiting.Skip(1);
                        var after = new GraphFrame { Board = fullRails.Board, DfsStack = stack,
                            Waiting = remaining.ToArray(), Visited = fullRails.Visited };
                        float startX = end.anchoredPosition.x;
                        view.Board(after, false, false);
                        view.Transfer(after, fullRails, .11f);
                        float duringX = end.anchoredPosition.x;
                        view.Transfer(after, fullRails, GraphLessonView.MemoryDuration(after, fullRails));
                        float finalX = end.anchoredPosition.x;
                        Assert.That(end.gameObject.activeSelf, Is.True, context);
                        if (stack) Assert.That(duringX, Is.InRange(finalX + .01f, startX - .01f), context);
                        else Assert.That(duringX, Is.GreaterThan(finalX), context);
                        var newEnd = rects.Single(rect => rect.name == "Waiting " + (stack ? after.Waiting.Length - 1 : 0));
                        Assert.That(finalX, Is.EqualTo(newEnd.anchoredPosition.x).Within(.01f), context);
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
                    float bfsDiameter = 0, dfsDiameter = 0;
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
                            if (lesson.id is "tree-dfs" or "tree-bfs")
                            {
                                AssertTreeDemoLayout(content, visibleRects, lesson.id, size, context);
                                var root = visibleRects.Single(rect => rect.name == "Node 0");
                                float diameter = root.rect.width * root.lossyScale.x;
                                if (lesson.id == "tree-bfs") bfsDiameter = diameter;
                                else dfsDiameter = diameter;
                                AssertTreeDemoRailsCentered(content, context);
                                var tree = content.GetComponentInChildren<TreeLesson>();
                                var steps = (IReadOnlyList<TreeDemoStep>)LessonMember.Get(tree, "_demoSteps");
                                int midway = steps.Select((step, index) => (step, index))
                                    .Where(item => item.step.Commits).Skip(1).First().index + 1;
                                typeof(TreeLesson).GetMethod("RestoreDemo", Members).Invoke(tree, new object[] { midway });
                                typeof(TreeLesson).GetMethod("Render", Members).Invoke(tree, null);
                                AssertTreeDemoRailsCentered(content, context);
                                if (lesson.id == "tree-bfs") AssertBfsDemoArrow(tree, steps, context);
                            }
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
                    Assert.That(dfsDiameter, Is.Positive, size.ToString());
                    Assert.That(bfsDiameter, Is.EqualTo(dfsDiameter).Within(.01f), size.ToString());
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        private static void AssertTreeDemoLayout(Transform content, RectTransform[] rects, string id, Vector2 size, string context)
        {
            if (id == "tree-dfs")
            {
                var order = rects.Single(rect => rect.name == "DFS order").GetComponent<TMP_Text>();
                var instruction = rects.Single(rect => rect.name == "Tree instruction").GetComponent<TMP_Text>();
                string expected = GameLanguage.IsEnglish ? "Root → Left → Right" : "Gốc → Trái → Phải";
                Assert.That(order.textPreprocessor.PreprocessText(order.text), Is.EqualTo(expected), context);
                Assert.That(order.fontSize, Is.EqualTo(instruction.fontSize).Within(.01f), context);
                Assert.That(order.fontStyle, Is.EqualTo(FontStyles.Bold), context);
                Assert.That(order.color, Is.EqualTo(Color.black), context);
                Assert.That(rects.Any(rect => rect.name == "Traversal step"), Is.False, context);
                return;
            }

            var nodes = rects.Where(rect => rect.name.StartsWith("Node ", StringComparison.Ordinal)).ToArray();
            Assert.That(nodes.Length, Is.EqualTo(7), context);
            foreach (var node in nodes)
            foreach (var other in nodes.Where(other => other != node))
                Assert.That(Vector2.Distance(node.anchoredPosition, other.anchoredPosition),
                    Is.GreaterThan((node.rect.width + other.rect.width) / 2), context);

            var bounds = new Vector3[4];
            rects.Single(rect => rect.name == "Tree board").GetWorldCorners(bounds);
            float boardLeft = bounds[0].x;
            var labels = rects.Where(rect => rect.name == "Guide label").ToArray();
            Assert.That(labels.Length, Is.EqualTo(3), context);
            foreach (var label in labels)
            {
                int depth = int.Parse(label.GetComponent<TMP_Text>().text.Split(' ')[^1]);
                var firstNode = nodes.Where(node => BinaryTreeSlots.Depth(int.Parse(node.name["Node ".Length..])) == depth)
                    .OrderBy(node => node.position.x).First();
                firstNode.GetWorldCorners(bounds);
                float nodeLeft = bounds[0].x;
                label.GetWorldCorners(bounds);
                Assert.That(bounds[0].x, Is.GreaterThanOrEqualTo(boardLeft), context);
                Assert.That(bounds[2].x, Is.LessThan(nodeLeft), context);
                Assert.That((bounds[0].y + bounds[2].y) / 2, Is.EqualTo(firstNode.position.y).Within(.01f), context);
                foreach (var node in nodes)
                {
                    Vector2 nearest = new(Mathf.Clamp(node.position.x, bounds[0].x, bounds[2].x),
                        Mathf.Clamp(node.position.y, bounds[0].y, bounds[2].y));
                    Assert.That(Vector2.Distance(node.position, nearest), Is.GreaterThan(node.rect.width * node.lossyScale.x / 2), context);
                }
            }

            if (size.x == 1440)
            {
                var edge = content.GetComponentsInChildren<GraphLinkGraphic>().First(path => path.name == "Parent–child wire");
                Assert.That(Vector2.Distance(edge.PointAt(0), edge.PointAt(1)), Is.LessThan(150), context);
            }
        }

        private static void AssertBfsDemoArrow(TreeLesson tree, IReadOnlyList<TreeDemoStep> steps, string context)
        {
            // Tái hiện đoạn chuyển động cong từ 50 đến 70 trong ví dụ BFS.
            int follow = steps.Select((step, index) => (step, index))
                .Single(item => item.step.Cue == TreeDemoCue.Follow && item.step.From == 5 && item.step.To == 6).index + 1;
            typeof(TreeLesson).GetMethod("RestoreDemo", Members).Invoke(tree, new object[] { follow - 1 });
            typeof(TreeLesson).GetMethod("StartDemoStep", Members).Invoke(tree, new object[] { follow });
            var arrow = tree.GetComponentsInChildren<GraphLinkGraphic>().Single(link => link.name == "Demo direction");

            using var mesh = new UnityEngine.UI.VertexHelper();
            typeof(GraphLinkGraphic).GetMethod("OnPopulateMesh", Members | BindingFlags.DeclaredOnly).Invoke(arrow, new object[] { mesh });
            var vertices = new List<UIVertex>();
            mesh.GetUIVertexStream(vertices);
            Vector2 Local(Vector2 point) => new(arrow.rectTransform.rect.xMin + point.x, arrow.rectTransform.rect.yMax - point.y);
            Vector2 tip = Local(arrow.PointAt(1));
            Vector2 forward = (tip - Local(arrow.PointAt(.99f))).normalized;
            Vector2 side = new(-forward.y, forward.x);
            var nearTip = vertices.Where(vertex => vertex.color.a > 0 && Vector2.Dot((Vector2)vertex.position - tip, forward) >= -.5f).ToArray();
            Assert.That(nearTip, Is.Not.Empty, context);
            foreach (var vertex in nearTip)
                Assert.That(Mathf.Abs(Vector2.Dot((Vector2)vertex.position - tip, side)), Is.LessThan(.6f), context);
        }

        private static void AssertTreeDemoRailsCentered(Transform content, string context)
        {
            var rects = content.GetComponentsInChildren<RectTransform>();
            var corners = new Vector3[4];
            (float Left, float Right) Span(string name)
            {
                rects.Single(rect => rect.name == name).GetWorldCorners(corners);
                return (corners[0].x, corners[2].x);
            }

            var board = Span("Tree board");
            float center = (board.Left + board.Right) / 2;
            var pending = Span("Pending label");
            var result = Span("Output label");
            float pendingEnd = Span("Pending baseline").Right;
            float resultEnd = Span("Result baseline").Right;
            var view = LessonMember.Get(content.GetComponentInChildren<TreeLesson>(), "_view");
            if ((float)LessonMember.Get(view, "_railStep") == 0)
                Assert.That((pending.Left + resultEnd) / 2, Is.EqualTo(center).Within(.05f), context);
            else
            {
                Assert.That((pending.Left + pendingEnd) / 2, Is.EqualTo(center).Within(.05f), context);
                Assert.That((result.Left + resultEnd) / 2, Is.EqualTo(center).Within(.05f), context);
            }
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
                    // Phần tổng kết hiển thị bàn đã tô đủ kể cả khi đợt tô trước đó bị bỏ qua.
                    if (lesson.id == "linked-reversal")
                        Assert.That(((UnityEngine.UI.Image)LessonMember.Get(demo, "_reversePulse")).gameObject.activeSelf, Is.False);
                    else
                        Assert.That(((UnityEngine.UI.Image)LessonMember.Get(demo, "_nullArt")).sprite,
                            Is.SameAs(((Sprite[])LessonMember.Get(demo, "_nullSkins"))[1]));
                }
            }
        }
#endif

        internal static string LessonType(string id) => id switch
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

        internal static Action SeekPenultimate(Object demo) => SeekDemoFrame(demo, halfway: false);

        internal static Action SeekDemoFrame(Object demo, bool halfway)
        {
            int Target(int last) => halfway ? last / 2 : last - 1;
            var type = demo.GetType();
            object Get(string name) => LessonMember.Get(demo, name);
            int Count(string name) => ((ICollection)Get(name)).Count;
            object Property(string name) => type.GetProperty(name, Members).GetValue(demo);
            void Set(string name, object value) => LessonMember.Set(demo, name, value);
            void Call(string name, params object[] args) => type.GetMethod(name, Members).Invoke(demo, args);

            switch (type.Name)
            {
                case "BubbleLesson":
                    Call("ShowFrame", Target((int)Property("LastDemoStep")), false);
                    break;
                case "SelectionLesson":
                case "InsertionLesson":
                    Call("ShowFrame", Target(Count("_frames") - 1), false);
                    break;
                case "MergeLesson":
                case "QuickLesson":
                    Call("ShowFrame", Target(Count("_frames") - 1));
                    break;
                case "SearchLesson":
                    Set("_frame", Target(Count("_frames") - 1) - 1);
                    Call("AdvanceDemo");
                    return () => Call("StepDemo", 1);
                case "MatrixLesson":
                    Call("SeekDemo", Target(Count("_demoFrames") - 1));
                    return () => Call("StepDemo", 1);
                case "GraphLesson":
                    Call("ShowFrame", Target(Count("_demoFrames") - 1));
                    break;
                case "LinkedConstructionLesson":
                    int frames = ((ICollection)type.GetField("DemoFrames", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;
                    Call("Step", Target(frames - 1) - (int)Get("_step"), false);
                    return () => Call("Step", 1, false);
                case "LinkedTraversalLesson":
                    Call("Step", Target(Count("_frames") - 1) - (int)Get("_step"), false);
                    return () => Call("Step", 1, false);
                case "LinkedInsertionLesson":
                    Call("Step", Target((int)Property("DemoCount") - 1) - (int)Get("_step"), false);
                    return () => Call("Step", 1, false);
                case "CollectionLesson":
                    int steps = Target((int)Property("LastDemoStep"));
                    Call("RestoreDemo", steps);
                    Set("_cursor", steps);
                    Set("_wave", Property("WaveDuration"));
                    Call("RenderDemo");
                    break;
                case "CollectionMixedLesson":
                    Set("_focused", true);
                    Call("StepDemo", Target((int)Property("LastDemoStep")) - (int)Get("_demoStep"));
                    return () => Call("StepDemo", 1);
                case "TreeLesson":
                    int moves = Target(Count("_demoSteps") + 1);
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

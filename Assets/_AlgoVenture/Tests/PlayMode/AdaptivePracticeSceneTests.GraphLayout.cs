using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private static GraphLessonView OpenGraphForLayout(GameObject host, GraphLessonKind kind, out RectTransform root)
        {
            var lesson = new GameObject("Graph", typeof(RectTransform)).AddComponent<GraphLesson>();
            root = (RectTransform)lesson.transform;
            root.SetParent(host.transform, false);
            root.sizeDelta = new Vector2(960, 600);
            var font = TMP_Settings.defaultFontAsset;
            var launch = new LessonLaunch(GraphLessonData.LessonId(kind), kind.ToString(), LearningMode.Demo);
            lesson.Open(Services(new TopicAccount()), kind, launch, font, font, null, null, () => { });
            return (GraphLessonView)LessonMember.Get(lesson, "_view");
        }

        [Test]
        public void GraphDfsBacktrackFadesTopCardAndShortensRail()
        {
            var host = new GameObject("Graph layout", typeof(RectTransform), typeof(Canvas));
            try
            {
                var view = OpenGraphForLayout(host, GraphLessonKind.Dfs, out var root);
                var frames = GraphDemo.Create(GraphLessonKind.Dfs);
                int step = Enumerable.Range(1, frames.Count - 1)
                    .First(i => frames[i].Waiting.Length < frames[i - 1].Waiting.Length);
                var before = frames[step - 1];
                var after = frames[step];
                view.Layout(root.sizeDelta, true, 0);
                view.Board(before, false, false);
                var waiting = (List<TextMeshProUGUI>)LessonMember.Get(view, "_waiting");
                var line = ((Image)LessonMember.Get(view, "_pendingLine")).rectTransform;
                var start = ((RectTransform)waiting[before.Waiting.Length - 1].transform.parent).anchoredPosition;
                float full = line.rect.width;
                view.Board(after, false, false);
                float reduced = line.rect.width;
                view.Transfer(after, before, 0);
                var card = (CanvasGroup)LessonMember.Get(view, "_poppedCard");
                var rect = (RectTransform)card.transform;
                Assert.That(card.gameObject.activeSelf, Is.True);
                Assert.That(card.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(before.Waiting.Last().ToString()));
                Assert.That(card.blocksRaycasts, Is.False);
                Assert.That(rect.anchoredPosition, Is.EqualTo(start));
                Assert.That(line.rect.width, Is.EqualTo(full));
                view.Transfer(after, before, .11f);
                Assert.That(rect.anchoredPosition.y, Is.GreaterThan(start.y));
                Assert.That(card.alpha, Is.GreaterThan(0).And.LessThan(1));
                Assert.That(line.rect.width, Is.GreaterThan(reduced).And.LessThan(full));
                view.Transfer(after, before, GraphLessonView.MemoryDuration(after, before));
                Assert.That(card.gameObject.activeSelf, Is.False);
                Assert.That(line.rect.width, Is.EqualTo(reduced));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [TestCase(GraphLessonKind.Bfs)]
        [TestCase(GraphLessonKind.Dfs)]
        [TestCase(GraphLessonKind.Dijkstra)]
        public void GraphResizeRestoresVerticesAndWeightAnchors(GraphLessonKind kind)
        {
            var host = new GameObject("Graph layout", typeof(RectTransform), typeof(Canvas));
            try
            {
                var view = OpenGraphForLayout(host, kind, out var root);
                var frame = new GraphFrame { Board = GraphLessonData.Challenge(kind, 2), ShowUnknownDistance = kind == GraphLessonKind.Dijkstra };
                Dictionary<char, Vector2> PositionAt(Vector2 size)
                {
                    root.sizeDelta = size;
                    view.Layout(size, true, 0);
                    view.Board(frame, false, false);
                    var points = (Dictionary<char, Vector2>)LessonMember.Get(view, "_points");
                    Assert.That(points.Keys, Is.EquivalentTo(frame.Board.Vertices.Select(v => v.Id)));
                    if (kind == GraphLessonKind.Dijkstra)
                    {
                        var edges = root.GetComponentsInChildren<GraphLinkGraphic>().ToDictionary(e => e.name);
                        var labels = root.GetComponentsInChildren<GraphCostBadge>().ToDictionary(b => b.name);
                        foreach (var edge in frame.Board.Edges)
                        {
                            var point = edges["Edge " + edge.Id].PointAt(.5f);
                            var label = labels["Weight " + edge.Id].rectTransform;
                            Assert.That(label.anchoredPosition, Is.EqualTo(new Vector2(point.x, -point.y)), edge.Id);
                        }
                    }
                    return new Dictionary<char, Vector2>(points);
                }

                var original = PositionAt(new Vector2(960, 600));
                var narrow = PositionAt(new Vector2(320, 640));
                Assert.That(narrow['A'], Is.Not.EqualTo(original['A']));
                PositionAt(new Vector2(640, 360));
                Assert.That(PositionAt(new Vector2(960, 600)), Is.EquivalentTo(original));
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}

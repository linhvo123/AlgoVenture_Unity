using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        [TestCase(GraphLessonKind.Bfs)]
        [TestCase(GraphLessonKind.Dfs)]
        [TestCase(GraphLessonKind.Dijkstra)]
        public void GraphResizeRestoresVerticesAndWeightAnchors(GraphLessonKind kind)
        {
            var host = new GameObject("Graph layout", typeof(RectTransform), typeof(Canvas));
            try
            {
                var lesson = new GameObject("Graph", typeof(RectTransform)).AddComponent<GraphLesson>();
                var root = (RectTransform)lesson.transform;
                root.SetParent(host.transform, false);
                root.sizeDelta = new Vector2(960, 600);
                var font = TMP_Settings.defaultFontAsset;
                var launch = new LessonLaunch(GraphLessonData.LessonId(kind), kind.ToString(), LearningMode.Demo);
                lesson.Open(Services(new TopicAccount()), kind, launch, font, font, null, null, () => { });
                var view = (GraphLessonView)LessonMember.Get(lesson, "_view");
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

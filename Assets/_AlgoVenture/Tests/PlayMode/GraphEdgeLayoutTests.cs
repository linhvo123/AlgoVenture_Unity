using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;
using static AlgoVenture.Features.Learning.GraphEdgeGeometry;

namespace AlgoVenture.Tests
{
    public sealed class GraphEdgeLayoutTests
    {
        [Test]
        public void QuadraticStrokeIncludesEndpointsAndAvoidsOtherWeights()
        {
            var from = new Vector2(0, 0);
            var bend = new Vector2(50, 100);
            var to = new Vector2(100, 0);
            var (bounds, samples) = SampleEdge(from, bend, to, 0);
            Assert.That(samples.Length, Is.EqualTo(33));
            Assert.That(samples[0], Is.EqualTo(from));
            Assert.That(samples[16], Is.EqualTo(new Vector2(50, 50)));
            Assert.That(samples[^1], Is.EqualTo(to));
            Assert.That(bounds, Is.EqualTo(new Rect(0, 0, 100, 50)));
            var labels = new List<Vector2> { new(50, 70) };
            Assert.That(AvoidsCenteredWeights(from, bend, to, labels, 10), Is.True);
            labels.Add(samples[16]);
            Assert.That(AvoidsCenteredWeights(from, bend, to, labels, 10), Is.False);
        }

        [Test]
        public void ClippingIncludesBadgeBordersButAllowsTangencyToCircularWeights()
        {
            var rect = new Rect(20, 20, 20, 20);
            Assert.That(SegmentTouchesBounds(new Vector2(0, 20), new Vector2(60, 20), rect), Is.True);
            Assert.That(SegmentTouchesBounds(new Vector2(30, 50), new Vector2(30, 10), rect), Is.True);
            Assert.That(SegmentTouchesBounds(new Vector2(0, 30), new Vector2(30, 0), rect), Is.False);
            Assert.That(SegmentTouchesBounds(rect.center, rect.center, rect), Is.True);
            Assert.That(SegmentNearWeight(new Vector2(0, 20), new Vector2(60, 20), rect.center, 100), Is.False);
            Assert.That(SegmentNearWeight(rect.center, rect.center, rect.center, 100), Is.True);
        }

        [Test]
        public void DijkstraRecomputesTheBendAndClearsObstaclesAfterResizing()
        {
            var board = new GraphBoard(new[] { new GraphVertex('A', 50, 100), new GraphVertex('B', 250, 100),
                new GraphVertex('C', 150, 155) }, new[] { new GraphEdge('A', 'B', 3) }, GraphStyle.Weighted);
            var positions = new Dictionary<char, Vector2>();
            foreach (var vertex in board.Vertices) positions.Add(vertex.Id, new Vector2(vertex.X, vertex.Y));
            var layout = new GraphEdgeLayout(GraphLessonKind.Dijkstra, positions);
            var center = new Vector2(150, 100);
            void Arrange(float height) =>
                layout.Arrange(board, new Vector2(300, height), 1, 40, 0, new Vector2(22, 22), false, false);

            Arrange(200);
            var first = layout.DistancePoint('A');
            Assert.That(layout.ControlPoint("AB"), Is.EqualTo(center));
            Assert.That(layout.HasLabelSpace(center, Vector2.one, 0), Is.False);
            positions['C'] = center;
            Arrange(220);
            var (_, points) = SampleEdge(positions['A'], layout.ControlPoint("AB"), positions['B'], layout.EdgeTrim);
            Assert.That(Vector2.Distance(points[16], center), Is.GreaterThanOrEqualTo(32));
            positions['C'] = new Vector2(150, 155);
            Arrange(200);
            Assert.That(layout.ControlPoint("AB"), Is.EqualTo(center));
            Assert.That(layout.DistancePoint('A'), Is.EqualTo(first));
        }
    }
}

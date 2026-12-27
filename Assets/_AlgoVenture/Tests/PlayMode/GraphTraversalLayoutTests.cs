using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed class GraphTraversalLayoutTests
    {
        [Test]
        public void EqualCostKeepsTheFirstAlphabeticOrderAndFitsTheViewport()
        {
            var board = new GraphBoard(new[] { new GraphVertex('A', 0, 0), new GraphVertex('C', 0, 0), new GraphVertex('B', 0, 0) },
                new[] { new GraphEdge('A', 'C'), new GraphEdge('A', 'B') }, GraphStyle.Undirected);
            var layout = new GraphTraversalLayout();
            var points = new Dictionary<char, Vector2>();
            var (scale, diameter) = layout.Fit(board, true, false, 228, 176, points);
            Assert.That(scale, Is.EqualTo(1));
            Assert.That(diameter, Is.EqualTo(76));
            Assert.That(points['A'], Is.EqualTo(new Vector2(114, 46)));
            Assert.That(points['B'], Is.EqualTo(new Vector2(50, 130)));
            Assert.That(points['C'], Is.EqualTo(new Vector2(178, 130)));

            layout.Fit(board, true, false, 126, 96, points);
            Assert.That(points['B'], Is.EqualTo(new Vector2(31, 69)));
            Assert.That(points['C'], Is.EqualTo(new Vector2(95, 69)));
        }

        [Test]
        public void LayeredCircularAndCompactOrdersAreRebuiltWhenTheirInputsChange()
        {
            var layout = new GraphTraversalLayout();
            var points = new Dictionary<char, Vector2>();
            var board = GraphLessonData.Challenge(GraphLessonKind.Dfs, 0);
            layout.Fit(board, true, false, 960, 600, points);
            Assert.That(points['B'].x, Is.EqualTo(points['A'].x));
            layout.Fit(board, true, true, 960, 600, points);
            Assert.That(points['B'].x, Is.GreaterThan(points['A'].x));
            layout.Fit(board, false, false, 960, 600, points);
            var circle = new Dictionary<char, Vector2>(points);
            layout.Fit(board, true, false, 960, 600, points);
            Assert.That(points['B'].x, Is.EqualTo(points['A'].x));
            layout.Fit(board, false, false, 960, 600, points);
            Assert.That(points, Is.EquivalentTo(circle));
            layout.Fit(GraphLessonData.Challenge(GraphLessonKind.Bfs, 0), false, false, 960, 600, points);
            Assert.That(points.Keys, Is.EquivalentTo(new[] { 'A', 'B', 'C', 'D' }));
        }
    }
}

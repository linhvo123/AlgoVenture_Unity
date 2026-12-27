using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed class TreeBoardLayoutTests
    {
        [TestCase(320, 640, 42.2f, 28.714286f, 296)]
        [TestCase(599, 500, 40, 32, 336)]
        [TestCase(600, 500, 34.333333f, 28.333333f, 600)]
        [TestCase(600, 501, 72, 62, 546)]
        [TestCase(650, 501, 72, 62, 546)]
        [TestCase(651, 501, 72, 62, 585)]
        public void TraversalCardSizesAtScreenBreakpoints(int width, int height, float pending, float result, float span)
        {
            var cards = TreeBoardLayout.MeasureTraversalCards(width, height);
            Assert.That(cards.Pending, Is.EqualTo(pending).Within(.001f));
            Assert.That(cards.Result, Is.EqualTo(result).Within(.001f));
            Assert.That(cards.Width, Is.EqualTo(span).Within(.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SparseDeletionKeepsAncestorPathAndClearsStalePoints(bool portrait)
        {
            var area = new TreeBoardLayout.Area
            {
                Kind = TreeLessonKind.Delete, TouchPortrait = portrait, CenterX = 160, Span = 304,
                SafeTop = 140, SafeBottom = 520, Diameter = 108
            };
            var points = new Dictionary<int, Vector2>();
            var labels = new Dictionary<int, float>();
            var size = TreeBoardLayout.PlaceNodes(area, new[] { 3, 10 }, labels, points);
            Assert.That(size, Is.Positive);
            var expected = portrait ? new[] { 0, 1, 3, 4, 10 } : new[] { 0, 1, 2, 3, 4, 9, 10 };
            Assert.That(points.Keys, Is.EquivalentTo(expected));
            foreach (var (slot, point) in points)
            {
                if (slot == 0) continue;
                var parent = points[BinaryTreeSlots.Parent(slot)];
                Assert.That(point.y, Is.GreaterThan(parent.y));
                Assert.That((point.x - parent.x) * (slot % 2 == 0 ? 1 : -1), Is.Positive);
            }

            Assert.That(TreeBoardLayout.PlaceNodes(area, System.Array.Empty<int>(), labels, points), Is.Null);
            Assert.That(points, Is.Empty);
        }

        [Test]
        public void InsertionDemoReservesRoomForNewSubtrees()
        {
            var area = new TreeBoardLayout.Area
            {
                Kind = TreeLessonKind.Insert, Demo = true, CenterX = 460, Span = 720, Diameter = 98,
                SafeTop = 120, SafeBottom = 590
            };
            var before = new Dictionary<int, Vector2>();
            var after = new Dictionary<int, Vector2>();
            var labels = new Dictionary<int, float>();
            var size = TreeBoardLayout.PlaceNodes(area, new[] { 0, 1, 2, 3 }, labels, before);
            Assert.That(TreeBoardLayout.PlaceNodes(area, new[] { 0, 1, 2, 3, 5 }, labels, after), Is.EqualTo(size));
            foreach (var (slot, point) in before) Assert.That(after[slot], Is.EqualTo(point));
            Assert.That(after[5].x, Is.EqualTo(550));
        }
    }
}

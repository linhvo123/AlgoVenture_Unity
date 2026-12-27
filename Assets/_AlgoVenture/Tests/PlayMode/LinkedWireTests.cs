using System.Collections.Generic;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed class LinkedWireTests
    {
        [TestCase(true, 1f, 21f)]
        [TestCase(true, .5f, 10.5f)]
        [TestCase(false, 1f, 8f)]
        public void CableCornersPreserveEndpointsAndUseTheConfiguredRadius(bool cable, float scale, float radius)
        {
            var wire = new GameObject("Cable", typeof(RectTransform)).AddComponent<LinkedConstructionWire>();
            try
            {
                wire.CableStyle = cable;
                wire.CableScale = scale;
                var start = Vector2.zero;
                var corner = new Vector2(90, 0);
                var end = new Vector2(90, 90);
                wire.Add(true, false, start, corner, end);
                wire.Add(false, start, end);
                wire.Add(false, start, corner, corner, end);

                var paths = (List<(Vector2[] Points, bool Highlight, bool Arrow)>)LessonMember.Get(wire, "_paths");
                var rounded = paths[0];
                Assert.That(rounded.Highlight, Is.True);
                Assert.That(rounded.Arrow, Is.False);
                Assert.That(rounded.Points.Length, Is.EqualTo(7));
                Assert.That(rounded.Points[0], Is.EqualTo(start));
                Assert.That(rounded.Points[1], Is.EqualTo(new Vector2(90 - radius, 0)));
                Assert.That(rounded.Points[3], Is.EqualTo(new Vector2(90 - radius / 4, radius / 4)));
                Assert.That(rounded.Points[5], Is.EqualTo(new Vector2(90, radius)));
                Assert.That(rounded.Points[^1], Is.EqualTo(end));
                Assert.That(paths[1].Arrow, Is.True);
                Assert.That(paths[1].Points, Is.EqualTo(new[] { start, end }));
                Assert.That(paths[2].Points, Is.EqualTo(new[] { start, end }));
                wire.Clear();
                Assert.That(paths, Is.Empty);
            }
            finally { Object.DestroyImmediate(wire.gameObject); }
        }
    }
}

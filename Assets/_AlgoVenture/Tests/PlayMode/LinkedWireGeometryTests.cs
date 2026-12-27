using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using NUnit.Framework;
using UnityEngine;
using static AlgoVenture.Core.LinkedReversal;
using static AlgoVenture.Features.Learning.LinkedWireGeometry;

namespace AlgoVenture.Tests
{
    public sealed class LinkedWireGeometryTests
    {
        [Test]
        public void ShortCornerIsSkippedAndArrowStopsAtTheLastBend()
        {
            var corner = new Vector2(100, 0);
            var tip = new Vector2(100, 8);
            var path = new[] { Vector2.zero, corner, tip };
            var rounded = RoundCorners(new[] { Vector2.zero, Vector2.right, tip }, true, 1);
            Assert.That(rounded, Is.EqualTo(new[] { Vector2.zero, tip }));
            var profile = CableProfile(new Vector2(5, 20), path, true, .5f);
            Assert.That(profile[0].Half, Is.EqualTo(3));
            Assert.That(profile[2].Point, Is.EqualTo(new Vector2(105, 20)));
            Assert.That(profile[^1].Point, Is.EqualTo(new Vector2(105, 12)));
            Assert.That(profile[^1].Half, Is.Zero);
            Assert.That(CableProfile(Vector2.zero, new[] { tip, tip }, true, 1).Count, Is.EqualTo(1));
        }

        [Test]
        public void HitAndPulseUseThePolylineIncludingItsLastShortSegment()
        {
            var path = new[] { Vector2.zero, Vector2.zero, new Vector2(30, 0), new Vector2(30, 10) };
            Assert.That(HitTest(path, new Vector2(10, 4), 4), Is.True);
            Assert.That(HitTest(path, new Vector2(10, 4.1f), 4), Is.False);
            Assert.That(HitTest(path, new Vector2(33, 8), 4), Is.True);
            Assert.That(HitTest(path, new Vector2(30, 15), 4), Is.False);
            Assert.That(PointAlong(path, .5f), Is.EqualTo(new Vector2(20, 0)));
            Assert.That(PointAlong(path, .875f), Is.EqualTo(new Vector2(30, 5)));
            Assert.That(PointAlong(path, 1), Is.EqualTo(path[^1]));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReversalKeepsBothNullTargetsAndMirrorsThePorts(bool portrait)
        {
            var layout = new LinkedReversalLayout(portrait);
            var state = new LinkedReversal(1, new[] { 8, 3, 6 });
            var forward = layout.Path(state, 6);
            Assert.That(forward.Length, Is.EqualTo(2));
            Assert.That(forward[0], Is.EqualTo(layout.Point(6, state) +
                (portrait ? new Vector2(0, 45) : new Vector2(51, -2))));
            Assert.That(forward[1], Is.EqualTo(layout.Point(LinkedReversalLayout.RightNull, state) +
                (portrait ? new Vector2(0, -31) : new Vector2(-47, -2))));

            var changed = state.Try(new Move(8, null)).State;
            var reversed = layout.Path(changed, 8);
            Assert.That(reversed.Length, Is.EqualTo(2));
            Assert.That(reversed[0], Is.EqualTo(layout.Point(8, changed) +
                (portrait ? new Vector2(0, -43) : new Vector2(-51, -2))));
            Assert.That(reversed[1], Is.EqualTo(layout.Point(LinkedReversalLayout.LeftNull, changed) +
                (portrait ? new Vector2(0, 31) : new Vector2(47, -2))));

            var skipped = state.Try(new Move(8, 6)).State;
            var bypass = layout.Path(skipped, 8);
            Assert.That(bypass.Length, Is.EqualTo(6));
            Assert.That(bypass[^1], Is.EqualTo(layout.Port(6, skipped, false) +
                (portrait ? new Vector2(0, -12) : new Vector2(-12, 0))));
        }

        [Test]
        public void PointerSlotsAllowStackingAndChooseTheClosestOverlappingTarget()
        {
            var state = new LinkedReversal(1, new[] { 8, 3, 6 });
            var layout = new LinkedReversalLayout(true);
            var slot = layout.PointerSlot(state, 8);
            Assert.That(slot.Contains(layout.PointerPoint(state, (int)Pointer.Prev)), Is.True);
            Assert.That(slot.Contains(layout.PointerPoint(state, (int)Pointer.Curr)), Is.True);
            Assert.That(slot.Contains(layout.PointerPoint(state, (int)Pointer.Next)), Is.False);
            var boxes = new Dictionary<int, Rect> { [8] = new Rect(0, 0, 40, 40), [3] = new Rect(10, 0, 40, 40) };
            Assert.That(LinkedReversalLayout.TargetAt(new Vector2(29, 19), boxes), Is.EqualTo(3));
            Assert.That(LinkedReversalLayout.TargetAt(new Vector2(20, 19), boxes), Is.EqualTo(8));
            Assert.That(LinkedReversalLayout.TargetAt(new Vector2(50, 19), boxes), Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InsertionTargetsIncludeSocketEdgesAndRejectOutsideDrops(bool portrait)
        {
            var layout = new LinkedInsertionLayout(portrait);
            var headEdge = layout.HeadInputOffset + new Vector2(0, -31);
            Assert.That(layout.HitsNode(headEdge, true), Is.True);
            Assert.That(layout.HitsNode(headEdge, false), Is.False);
            Assert.That(layout.HitsNode(headEdge + Vector2.down, true), Is.False);
            Assert.That(LinkedInsertionLayout.HitsNull(new Vector2(65, 41)), Is.True);
            Assert.That(LinkedInsertionLayout.HitsNull(new Vector2(66, 41)), Is.False);
            Assert.That(LinkedInsertionLayout.HitsBypass(new Vector2(-31, -30)), Is.True);
            Assert.That(LinkedInsertionLayout.HitsBypass(new Vector2(-31, -31)), Is.False);

            var end = new Vector2(350, 200) + layout.BypassOffset(1);
            var path = layout.BypassLink(3, layout.OutputOffset, end, 13, new Vector2(330, 350));
            Assert.That(path[0], Is.EqualTo(layout.OutputOffset));
            Assert.That(path[^1], Is.EqualTo(end + (portrait ? Vector2.right : Vector2.up) * 13));
            Assert.That(portrait ? path[2].x : path[2].y, Is.EqualTo(portrait ? 312 : 340));
        }
    }
}

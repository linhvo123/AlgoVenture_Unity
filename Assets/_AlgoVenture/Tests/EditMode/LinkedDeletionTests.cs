using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;
using static AlgoVenture.Core.LinkedInsertion;

namespace AlgoVenture.Tests
{
    public sealed class LinkedDeletionTests
    {
        [TestCase(8)]
        [TestCase(8, 1)]
        [TestCase(1, 8)]
        [TestCase(8, 1, 3)]
        [TestCase(8, 3, 1)]
        [TestCase(1, 8, 3)]
        [TestCase(1, 3, 8)]
        [TestCase(3, 8, 1)]
        [TestCase(3, 1, 8)]
        public void RedirectsThePredecessorAndDiscardsTargetsInAnyOrder(params int[] order)
        {
            int stage = order.Length;
            var game = new LinkedInsertion(stage, deletion: true);
            var original = new[] { 8, 1, 3, 6 };
            var remaining = original.ToList();
            Assert.That(game.RemovalTargets, Is.EqualTo(original.Take(stage)));
            foreach (int value in order)
            {
                int index = remaining.IndexOf(value);
                int source = index == 0 ? HeadSource : remaining[index - 1];
                int next = remaining[index + 1];
                Assert.That(game.DeletionPredecessor(value), Is.EqualTo(source));
                Assert.That(game.DeletionBypassTarget(source), Is.EqualTo(next));
                Assert.That(game.Discard(value).Error, Does.Contain("Vẫn có mũi tên"));
                Assert.That(game.Discard(6).Error, Does.Contain("không phải"));
                Assert.That(game.Connect(6, value).Error, Does.Contain("không trỏ vào nút cần xóa"));
                Assert.That(game.Connect(source, null).Error, Does.Contain("phần phía sau"));
                Assert.That(game.Destination(source), Is.EqualTo(value));
                Assert.That(game.Slots, Is.EqualTo(remaining));

                Assert.That(game.Connect(source, next).Changed, Is.True);
                Assert.That(game.Destination(source), Is.EqualTo(next));
                Assert.That(game.Destination(value), Is.EqualTo(next));
                Assert.That(game.Slots, Does.Contain(value));
                Assert.That(game.Finished, Is.False);
                Assert.That(game.Discard(value).Changed, Is.True);
                remaining.RemoveAt(index);
                Assert.That(game.Slots, Is.EqualTo(remaining));
            }

            Assert.That(game.Mistakes, Is.EqualTo(stage * 4));
            Assert.That(game.Head, Is.EqualTo(remaining[0]));
            Assert.That(game.Destination(6), Is.Null);
            Assert.That(game.Finished, Is.True);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DemoRedirectsTheIncomingLinkBeforeDiscardingEachExample(int stage)
        {
            var frames = Demo(stage, deletion: true);
            var warnings = frames.Where(frame => frame.Cue == DemoCue.EarlyDiscard).ToArray();
            Assert.That(warnings.Length, Is.EqualTo(stage == 1 ? 1 : 2));
            foreach (var warning in warnings)
            {
                Assert.That(warning.State.Destination(warning.Source), Is.EqualTo(warning.Value));
                Assert.That(warning.State.Destination(warning.Value), Is.EqualTo(warning.Successor));
                Assert.That(warning.State.Slots, Does.Contain(warning.Value));
            }
            var drag = frames.First(frame => frame.Motion == Gesture.DragNode);
            Assert.That(drag.Value, Is.EqualTo(8));
            Assert.That(drag.Source, Is.EqualTo(HeadSource));
            Assert.That(drag.State.Head, Is.EqualTo(1));
            Assert.That(drag.State.Slots, Does.Contain(8));
            Assert.That(drag.State.DeletionPredecessor(8), Is.Null);
            Assert.That(frames.First(frame => frame.Motion == Gesture.DropNode).Value, Is.EqualTo(8));
            Assert.That(frames[^1].Operations, Is.EqualTo(warnings.Length * 2));
            Assert.That(frames[^1].State.Slots, Is.EqualTo(stage switch
            {
                1 => new[] { 1, 3, 6 },
                2 => new[] { 8, 3, 6 },
                _ => new[] { 8, 1, 6 }
            }));
            if (stage > 1)
            {
                var middle = frames.Last(frame => frame.Motion == Gesture.DragNode);
                Assert.That(middle.State.Head, Is.EqualTo(8));
                Assert.That(middle.State.Destination(middle.Source), Is.EqualTo(middle.Successor));
                Assert.That(middle.State.Slots, Does.Contain(middle.Value));
            }
            Assert.That(frames[0].State.Slots, Is.EqualTo(new[] { 8, 1, 3, 6 }));
        }

        [Test]
        public void DeletionRestoresItsOwnStagesAndCompletesOnlyAfterStageThree()
        {
            var progress = new ProgressService(new Store());
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedStage(DeletionLessonId, 2));
            progress.ApplyServerCompletions(new[] { LessonId }, linkedDeletionStages: new[] { 1, 2 });
            Assert.That(progress.NextLinkedStage(DeletionLessonId), Is.EqualTo(3));
            Assert.That(progress.IsCompleted(LessonId), Is.True);
            Assert.That(progress.IsCompleted(DeletionLessonId), Is.False);
            progress.CompleteGuestLinkedStage(DeletionLessonId, 3);
            Assert.That(progress.IsCompleted(DeletionLessonId), Is.True);
            progress.ApplyServerCompletions(Array.Empty<string>(), linkedDeletionStages: Array.Empty<int>());
            Assert.That(progress.NextLinkedStage(DeletionLessonId), Is.EqualTo(1));
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;
using static AlgoVenture.Core.LinkedInsertion;

namespace AlgoVenture.Tests
{
    public sealed class LinkedInsertionTests
    {
        [Test]
        public void InsertingInTheMiddleKeepsBothIncomingLinksUntilTheOldOneIsMoved()
        {
            var game = new LinkedInsertion(1);
            Assert.That(game.Place(2, 2), Is.True);
            Assert.That(game.Slots, Is.EqualTo(new[] { 8, 1, 2, 3, 6 }));
            Assert.That(game.Destination(1), Is.EqualTo(3));
            Assert.That(game.Destination(2), Is.Null);

            var rejected = game.Connect(1, 2);
            Assert.That(rejected.Lost, Is.EqualTo(new[] { 3, 6 }));
            Assert.That(rejected.Retained, Is.EqualTo(new[] { 8, 1, 2 }));
            Assert.That(game.Destination(1), Is.EqualTo(3));
            Assert.That(game.Connect(2, 3).Changed, Is.True);
            Assert.That(game.Destination(1), Is.EqualTo(3));
            Assert.That(game.Finished, Is.False);
            Assert.That(game.Connect(1, 2).Changed, Is.True);
            Assert.That(game.Finished, Is.True);
        }

        [Test]
        public void ChangingHeadEarlyIsRejectedAndTailUsesTheExistingNull()
        {
            var game = new LinkedInsertion(2);
            Assert.That(game.Place(2, 0), Is.True);
            Assert.That(game.Connect(HeadSource, 2).Lost, Is.EqualTo(new[] { 8, 1, 3, 6 }));
            Assert.That(game.Head, Is.EqualTo(8));
            Assert.That(game.Connect(2, 8).Changed, Is.True);
            Assert.That(game.Connect(HeadSource, 2).Changed, Is.True);
            Assert.That(game.Place(5, game.Slots.Count), Is.True);
            Assert.That(game.Destination(5), Is.Null);
            Assert.That(game.Connect(6, 5).Changed, Is.True);
            Assert.That(game.Finished, Is.True);
        }

        [Test]
        public void MultiplePendingInsertionsCanBeWiredFromTheSuccessorBack()
        {
            var game = new LinkedInsertion(3);
            Assert.That(game.Place(9, 2), Is.True);
            Assert.That(game.Place(5, 2), Is.True);
            Assert.That(game.Place(2, 2), Is.True);
            Assert.That(game.Place(2, 0), Is.False);
            Assert.That(game.Connect(2, 2).Error, Is.Not.Null);
            Assert.That(game.Connect(2, 5).Error, Is.Not.Null);
            Assert.That(game.Mistakes, Is.EqualTo(3));
            Assert.That(game.Connect(9, 3).Changed, Is.True);
            Assert.That(game.Connect(5, 9).Changed, Is.True);
            Assert.That(game.Connect(2, 5).Changed, Is.True);
            Assert.That(game.Connect(1, 2).Changed, Is.True);
            Assert.That(game.Finished, Is.True);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DemoHasThreeConstantTimeOperationsPerNode(int stage)
        {
            var frames = Demo(stage);
            var warning = frames.Single(frame => frame.Cue == DemoCue.EarlyHead);
            Assert.That(warning.State.Head, Is.EqualTo(8));
            Assert.That(warning.State.Destination(2), Is.Null);
            Assert.That(warning.Operations, Is.EqualTo(1));
            var preserved = frames.First(frame => frame.Motion == Gesture.DropLink);
            Assert.That(preserved.State.Head, Is.EqualTo(8));
            Assert.That(preserved.State.Destination(2), Is.EqualTo(8));
            Assert.That(frames.Count(frame => frame.Motion == Gesture.Explain), Is.EqualTo(4));
            Assert.That(frames.Count(frame => frame.Motion == Gesture.DragNode), Is.EqualTo(stage));
            Assert.That(frames.Count(frame => frame.Motion == Gesture.DragLink), Is.EqualTo(stage * 2));
            Assert.That(frames[^1].Operations, Is.EqualTo(3 * stage));
            Assert.That(frames[^1].State.Slots, Is.EqualTo(new[] { 2, 5, 9 }.Take(stage).Reverse().Concat(new[] { 8, 1, 3, 6 })));
            Assert.That(frames[^1].State.Finished, Is.True);
            Assert.That(frames[0].State.Slots, Is.EqualTo(new[] { 8, 1, 3, 6 }));
        }

        [Test]
        public void InsertionRestoresItsOwnStagesAndRequiresPriorStages()
        {
            var progress = new ProgressService(new Store());
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedStage(LessonId, 2));
            progress.ApplyServerCompletions(new[] { LinkedTraversal.SearchLessonId }, linkedInsertionStages: new[] { 1, 2 });
            Assert.That(progress.NextLinkedStage(LessonId), Is.EqualTo(3));
            Assert.That(progress.IsCompleted(LessonId), Is.False);
            Assert.That(progress.IsCompleted(LinkedTraversal.SearchLessonId), Is.True);
            progress.CompleteGuestLinkedStage(LessonId, 3);
            Assert.That(progress.IsCompleted(LessonId), Is.True);
            progress.ApplyServerCompletions(Array.Empty<string>(), linkedInsertionStages: Array.Empty<int>());
            Assert.That(progress.NextLinkedStage(LessonId), Is.EqualTo(1));
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

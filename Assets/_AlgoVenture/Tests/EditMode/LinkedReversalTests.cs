using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;
using static AlgoVenture.Core.LinkedReversal;

namespace AlgoVenture.Tests
{
    public sealed class LinkedReversalTests
    {
        [TestCase(1, 6)]
        [TestCase(2, 1)]
        [TestCase(3, 5)]
        public void DemoExercisesThePlayableRulesAndMovesHeadToTheOldTail(int stage, int newHead)
        {
            var frames = Demo(stage);
            var state = frames[0].State;
            Assert.That(state.Values.Count, Is.EqualTo(stage + 2));
            Assert.That(frames.Take(6).Select(frame => frame.Focus), Is.EqualTo(new[]
                { DemoFocus.Pointers, DemoFocus.Prev, DemoFocus.Curr, DemoFocus.Next, DemoFocus.LostSuffix, DemoFocus.Next }));
            Assert.That(frames.Take(5).All(frame => frame.State.Link(8) == 3 && frame.Steps == 0), Is.True);
            Assert.That(frames[5].State.Link(8), Is.Null);
            Assert.That(frames[5].State.At(Pointer.Next), Is.EqualTo(3));
            Assert.That(state.Head, Is.EqualTo(8));
            Assert.That(state.Tail, Is.EqualTo(newHead));
            Assert.That(state.Current, Is.EqualTo(8));
            Assert.That(state.At(Pointer.Prev), Is.Null);
            Assert.That(state.At(Pointer.Next), Is.EqualTo(3));
            foreach (var frame in frames)
            {
                if (!frame.Operation.HasValue)
                {
                    Assert.That(frame.State, Is.SameAs(state));
                    continue;
                }
                var result = state.Try(frame.Operation.Value);
                Assert.That(result.Error, Is.Null);
                Assert.That(frame.State.Values.Select(frame.State.Link), Is.EqualTo(result.State.Values.Select(result.State.Link)));
                state = frame.State;
            }
            Assert.That(state.Finished, Is.True);
            Assert.That(state.Head, Is.EqualTo(newHead));
            Assert.That(state.Tail, Is.EqualTo(8));
            Assert.That(state.Current, Is.EqualTo(newHead));
            Assert.That(state.At(Pointer.Next), Is.Null);
            Assert.That(state.Link(8), Is.Null);
            Assert.That(state.Link(3), Is.EqualTo(8));
            Assert.That(frames[^1].Steps, Is.EqualTo(state.Values.Count * 2));
            Assert.That(frames[0].State.Link(8), Is.EqualTo(3));
        }

        [Test]
        public void FailedConnectionsExposeTheConsequenceWithoutMutatingTheRound()
        {
            var state = new LinkedReversal(1);
            var lost = state.Try(new Move(3, null));
            Assert.That(lost.Lost, Is.EqualTo(new[] { 6 }));
            Assert.That(lost.Error, Does.Contain("Mất đường"));
            Assert.That(lost.State.Link(3), Is.Null);
            var loop = state.Try(new Move(3, 8));
            Assert.That(loop.Cycle, Is.EqualTo(new[] { 8, 3 }));
            Assert.That(loop.State.Tail, Is.Null);
            Assert.That(loop.Error, Does.Contain("vòng lặp"));
            Assert.That(state.Link(8), Is.EqualTo(3));
            Assert.That(state.Link(3), Is.EqualTo(6));
            Assert.That(state.Try(new Move(3, 42)).State, Is.SameAs(state));
        }

        [Test]
        public void PreviewKeepsErrorsSeparateFromPlayedMoves()
        {
            var state = new LinkedReversal(1);
            var badLink = new Move(3, 8);
            Assert.That(state.Try(badLink).Error, Is.Not.Null);
            Assert.That(state.Mistakes, Is.Zero);
            Assert.That(state.Play(badLink).Error, Is.Not.Null);
            Assert.That(state.Play(new Move(Pointer.Next, 3)).State.Mistakes, Is.EqualTo(1));
            Assert.That(state.Link(3), Is.EqualTo(6));
        }

        [TestCase(Pointer.Prev, 3, 6, null)]
        [TestCase(Pointer.Curr, 8, 3, 6)]
        [TestCase(Pointer.Next, null, 8, 3)]
        public void TheGrabbedCardLandsOnTheRequestedNode(Pointer card, int? prev, int curr, int? next)
        {
            var start = new LinkedReversal(1);
            var move = start.Try(new Move(card, 3));
            Assert.That(move.Error, Is.Null);
            Assert.That(move.State.At(card), Is.EqualTo(3));
            Assert.That(move.State.At(Pointer.Prev), Is.EqualTo(prev));
            Assert.That(move.State.Current, Is.EqualTo(curr));
            Assert.That(move.State.At(Pointer.Next), Is.EqualTo(next));
            Assert.That(start.Current, Is.EqualTo(8));
            Assert.That(move.State.Link(8), Is.EqualTo(3));
        }

        [TestCase(Pointer.Prev, 6)]
        [TestCase(Pointer.Next, 8)]
        public void CardsOutsideTheListStackBehindTheGrabbedCardAtTheBoundary(Pointer card, int target)
        {
            var state = new LinkedReversal(1).Try(new Move(card, target)).State;
            Assert.That(state.At(card), Is.EqualTo(target));
            Assert.That(state.Current, Is.Null);
            foreach (Pointer pointer in Enum.GetValues(typeof(Pointer)))
                Assert.That(state.PointerAnchor(pointer), Is.EqualTo(target));
            Assert.That(state.Try(new Move(8, null)).State, Is.SameAs(state));
            Assert.That(state.Try(new Move(Pointer.Curr, 3)).State.Current, Is.EqualTo(3));
        }

        [Test]
        public void ReversingCurrentKeepsItsNeighborCardsInPlaceUntilTheGroupMoves()
        {
            var state = new LinkedReversal(3).Try(new Move(8, null)).State;
            Assert.That(state.Link(8), Is.Null);
            Assert.That(state.At(Pointer.Next), Is.EqualTo(3));
            var jump = state.Try(new Move(Pointer.Next, 5));
            Assert.That(jump.Error, Is.Null);
            Assert.That(jump.State.Current, Is.EqualTo(1));
            Assert.That(jump.State.At(Pointer.Next), Is.EqualTo(5));
            Assert.That(jump.State.Link(3), Is.EqualTo(6));
            var back = jump.State.Try(new Move(Pointer.Prev, 8));
            Assert.That(back.Error, Is.Null);
            var reverse = back.State.Try(new Move(3, 8));
            Assert.That(reverse.Error, Is.Null);
            Assert.That(reverse.State.At(Pointer.Next), Is.EqualTo(6));
            Assert.That(reverse.State.Link(3), Is.EqualTo(8));
        }

        [Test]
        public void ReversalProgressRemainsSeparateFromDeletion()
        {
            var progress = new ProgressService(new Store());
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedStage(LessonId, 2));
            progress.ApplyServerCompletions(new[] { LinkedInsertion.DeletionLessonId }, linkedReversalStages: new[] { 1, 2 });
            Assert.That(progress.NextLinkedStage(LessonId), Is.EqualTo(3));
            Assert.That(progress.IsCompleted(LessonId), Is.False);
            progress.CompleteGuestLinkedStage(LessonId, 3);
            Assert.That(progress.IsCompleted(LessonId), Is.True);
            Assert.That(progress.IsCompleted(LinkedInsertion.DeletionLessonId), Is.True);
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

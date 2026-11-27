using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LinkedListSearchTests
    {
        private const string Id = LinkedTraversal.SearchLessonId;

        [TestCase(1, 2, new[] { 8, 3, 6, 1, 2 })]
        [TestCase(2, 3, new[] { 8, 3, 5, 6, 1, 2 })]
        [TestCase(3, 4, new[] { 8, 3, 5, 9, 6, 1, 2 })]
        public void FindsTheWebTargetByVisitingAndConfirming(int stage, int target, int[] values)
        {
            var round = new LinkedTraversal(stage, search: true);
            Assert.That(round.Values, Is.EqualTo(values));
            Assert.That(round.Endpoint, Is.EqualTo(target));
            Assert.That(round.Visit(target), Is.EqualTo(TraversalVisit.StartAtHead));
            Assert.That(round.Visited, Is.Zero);
            Assert.That(round.Visit(0), Is.EqualTo(TraversalVisit.Revealed));
            Assert.That(round.Visit(0), Is.EqualTo(TraversalVisit.WrongAnswer));
            Assert.That(round.Visit(target), Is.EqualTo(TraversalVisit.Skipped));
            for (int i = 1; i <= target; i++)
                Assert.That(round.Visit(i), Is.EqualTo(TraversalVisit.Revealed));

            Assert.That(round.AwaitingConfirmation, Is.True);
            Assert.That(round.Finished, Is.False);
            Assert.That(round.Visit(target + 1), Is.EqualTo(TraversalVisit.PastTarget));
            Assert.That(round.Visited, Is.EqualTo(target + 1));
            Assert.That(round.Mistakes, Is.EqualTo(4));
            Assert.That(round.Visit(target, out var action), Is.EqualTo(TraversalVisit.Confirmed));
            Assert.That(action, Is.EqualTo("claim"));
            Assert.That(round.AwaitingConfirmation, Is.False);
            Assert.That(round.Finished, Is.True);
            Assert.That(round.Visit(target), Is.EqualTo(TraversalVisit.Ignored));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DemoComparesOnlyThroughTheTarget(int stage)
        {
            var round = new LinkedTraversal(stage, search: true);
            var frames = round.Demo();
            int compared = round.Endpoint + 1;
            Assert.That(frames.Count, Is.EqualTo(1 + compared * 4));
            Assert.That(frames.Count(f => f.Phase == TraversalPhase.Compare), Is.EqualTo(compared));
            Assert.That(frames.Count(f => f.Phase == TraversalPhase.Next), Is.EqualTo(compared - 1));
            Assert.That(frames.TakeWhile(f => f.Phase != TraversalPhase.Found).Max(f => f.Revealed), Is.EqualTo(compared));
            var last = frames[frames.Count - 1];
            Assert.That(last.Phase, Is.EqualTo(TraversalPhase.Found));
            Assert.That(last.Cursor, Is.EqualTo(round.Endpoint));
            Assert.That(last.Operations, Is.EqualTo(compared * 2));
        }

        [Test]
        public void SearchProgressHasItsOwnMaskAndHonorsServerState()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.ApplyServerCompletions(new[] { "linked-list", LinkedTraversal.LessonId });
            Assert.That(progress.NextLinkedStage(Id), Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedStage(Id, 2));
            progress.CompleteGuestLinkedStage(Id, 1);
            progress = new ProgressService(store);
            Assert.That(progress.NextLinkedStage(Id), Is.EqualTo(2));
            progress.CompleteGuestLinkedStage(Id, 2);
            Assert.That(progress.IsCompleted(Id), Is.False);
            progress.CompleteGuestLinkedStage(Id, 3);
            Assert.That(progress.IsCompleted(Id), Is.True);

            progress.ApplyServerCompletions(new[] { "linked-list", LinkedTraversal.LessonId }, linkedSearchStages: new[] { 1 });
            Assert.That(progress.NextLinkedStage(Id), Is.EqualTo(2));
            Assert.That(progress.IsCompleted(Id), Is.False);
            Assert.That(progress.IsCompleted(LinkedTraversal.LessonId), Is.True);
            progress.ApplyServerCompletions(new[] { Id });
            Assert.That(progress.IsLinkedStageCompleted(Id, 3), Is.True);
            progress.ApplyServerCompletions(Array.Empty<string>(), linkedSearchStages: Array.Empty<int>());
            Assert.That(progress.IsLinkedStageCompleted(Id, 1), Is.False);
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

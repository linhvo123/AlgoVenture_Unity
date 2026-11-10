using System;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LinkedConstructionTests
    {
        [Test]
        public void ExploreRequiresSixDistinctConcepts()
        {
            var round = new LinkedConstruction(1);
            Assert.That(round.Discover(LinkedConcept.Data), Is.True);
            Assert.That(round.Discover(LinkedConcept.Data), Is.False);
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Data, 0), Is.False);
            foreach (LinkedConcept concept in Enum.GetValues(typeof(LinkedConcept))) round.Discover(concept);
            Assert.That(round.Finished, Is.True);
        }

        [TestCase(2, 5)]
        [TestCase(3, 6)]
        public void RecognitionChecksTheConceptAndAllowsAnyMatchingNode(int stage, int count)
        {
            var round = new LinkedConstruction(stage);
            Assert.That(round.Values.Count, Is.EqualTo(count));
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Next, 1), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(1));
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Data, count - 1), Is.True);
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Data, 0), Is.False);
            Assert.That(round.Placement(LinkedConcept.Data), Is.EqualTo(count - 1));
            Assert.That(round.Place(LinkedConcept.Next, LinkedConcept.Next, 2), Is.True);
            Assert.That(round.Place(LinkedConcept.Head, LinkedConcept.Head, 0), Is.True);
            Assert.That(round.Place(LinkedConcept.Tail, LinkedConcept.Tail, 0), Is.True);
            Assert.That(round.Finished, Is.False);
            Assert.That(round.Place(LinkedConcept.Null, LinkedConcept.Null, 0), Is.True);
            Assert.That(round.Finished, Is.True);
        }

        [Test]
        public void ProgressPersistsStagesAndUsesAuthoritativeAccountState()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedConstructionStage(2));
            progress.CompleteGuestLinkedConstructionStage(1);
            progress = new ProgressService(store);
            Assert.That(progress.NextLinkedConstructionStage, Is.EqualTo(2));
            progress.CompleteGuestLinkedConstructionStage(2);
            Assert.That(progress.IsCompleted("linked-list"), Is.False);
            progress.CompleteGuestLinkedConstructionStage(3);
            Assert.That(progress.IsCompleted("linked-list"), Is.True);
            progress.ApplyServerCompletions(Array.Empty<string>(), new[] { 1 });
            Assert.That(progress.IsCompleted("linked-list"), Is.False);
            Assert.That(progress.NextLinkedConstructionStage, Is.EqualTo(2));
            progress.ApplyServerCompletions(new[] { "linked-list" }, new[] { 1, 2, 3 });
            Assert.That(progress.IsCompleted("linked-list"), Is.True);
            Assert.That(progress.NextLinkedConstructionStage, Is.EqualTo(1));
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

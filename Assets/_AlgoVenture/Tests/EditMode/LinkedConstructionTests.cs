using System;
using System.Linq;
using System.IO;
using System.Reflection;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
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

        [Test]
        public void ExplorationProofContainsOnlyDistinctSuccessfulDiscoveries()
        {
            var round = new LinkedConstruction(1);
            Assert.That(round.Discover((LinkedConcept)(-1)), Is.False);
            Assert.That(round.Discover(LinkedConcept.Data), Is.True);
            Assert.That(round.Discover(LinkedConcept.Data), Is.False);
            foreach (LinkedConcept concept in Enum.GetValues(typeof(LinkedConcept))) round.Discover(concept);
            var actions = round.CopyActions();
            Assert.That(actions.Length, Is.EqualTo(6));
            Assert.That(actions.Select(action => action.Action), Is.All.EqualTo("discover"));
            Assert.That(actions.Select(action => action.Index), Is.EquivalentTo(Enumerable.Range(0, 6)));
            Assert.That(actions.Select(action => action.Target), Is.All.Null);
            actions[0].Index = 99;
            Assert.That(round.CopyActions()[0].Index, Is.EqualTo((int)LinkedConcept.Data));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void RecognitionProofRetainsActualNodeTargetsAndOmitsWrongMoves(int stage)
        {
            var round = new LinkedConstruction(stage);
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Next, 1), Is.False);
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Data, round.Values.Count - 1), Is.True);
            Assert.That(round.Place(LinkedConcept.Data, LinkedConcept.Data, 0), Is.False);
            Assert.That(round.Place(LinkedConcept.Next, LinkedConcept.Next, 2), Is.True);
            foreach (var concept in new[] { LinkedConcept.Head, LinkedConcept.Tail, LinkedConcept.Null })
                Assert.That(round.Place(concept, concept, 0), Is.True);
            var actions = round.CopyActions();
            Assert.That(round.Finished, Is.True);
            Assert.That(round.Mistakes, Is.EqualTo(1));
            Assert.That(actions.Select(action => action.Action), Is.All.EqualTo("label"));
            Assert.That(actions.Select(action => action.Index), Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(actions.Select(action => action.Target), Is.EqualTo(new int?[] { stage + 2, 2, 0, 0, 0 }));
        }

        [Test]
        public void PendingCompletionPersistsIssuedAttemptAndConstructionProof()
        {
            string directory = Path.Combine(Path.GetTempPath(), "algoventure-construction-test-" + Guid.NewGuid().ToString("N"));
            var attempt = Guid.NewGuid();
            string pending = Path.Combine(directory, attempt + ".completion.pending.json");
            try
            {
                var account = new GameAccountService("http://127.0.0.1:1", directory);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(GameAccountService).GetField("_session", flags).SetValue(account,
                    new AuthSession(Guid.NewGuid().ToString(), "Test learner", "test-session"));
                typeof(GameAccountService).GetField("_directory", flags).SetValue(account, directory);
                var round = new LinkedConstruction(2);
                foreach (var concept in new[] { LinkedConcept.Data, LinkedConcept.Next, LinkedConcept.Head, LinkedConcept.Tail, LinkedConcept.Null })
                    round.Place(concept, concept, concept == LinkedConcept.Data ? 4 : 0);
                account.QueueCompletion(attempt, "linked-list", "assigned-lesson", 2, round.CopyActions());
                var payload = UnityEngine.JsonUtility.FromJson<PendingProof>(File.ReadAllText(pending));
                Assert.That(payload.clientAttemptId, Is.EqualTo(attempt.ToString()));
                Assert.That(payload.lessonId, Is.EqualTo("linked-list"));
                Assert.That(payload.assignmentId, Is.EqualTo("assigned-lesson"));
                Assert.That(payload.stage, Is.EqualTo(2));
                Assert.That(payload.actions.Length, Is.EqualTo(5));
                Assert.That(payload.actions[0].action, Is.EqualTo("label"));
                Assert.That(payload.actions[0].index, Is.EqualTo(1));
                Assert.That(payload.actions[0].target, Is.EqualTo(4));
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
                if (Directory.Exists(directory)) Directory.Delete(directory);
            }
        }

        [Serializable]
        private sealed class PendingProof
        {
            public string clientAttemptId = "", lessonId = "", assignmentId = "";
            public int stage = 0;
            public ProofAction[] actions = Array.Empty<ProofAction>();
        }

        [Serializable]
        private sealed class ProofAction
        {
            public string action = "";
            public int index = 0, target = 0;
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

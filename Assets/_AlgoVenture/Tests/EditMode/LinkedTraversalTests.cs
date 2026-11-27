using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LinkedTraversalTests
    {
        [Test]
        public void LinkedStageProgressPersistsGuestMapWinsAndKeepsAssignmentsSeparate()
        {
            var progress = new ProgressService(new Store());
            var map = new LinkedLessonProgress(progress, null, LinkedTraversal.LessonId, null, 0);
            var assignment = new LinkedLessonProgress(progress, null, LinkedTraversal.LessonId, "assigned", 3);
            Assert.That(map.LaunchStage, Is.EqualTo(1));
            Assert.That(assignment.LaunchStage, Is.EqualTo(3));
            Assert.That(assignment.Save(3, Guid.NewGuid(), Array.Empty<GameplayAction>()), Is.EqualTo(LinkedStageSave.NeedsSignIn));
            Assert.That(map.Save(1, Guid.NewGuid(), Array.Empty<GameplayAction>()), Is.EqualTo(LinkedStageSave.Local));
            Assert.That(map.Accepted(1, false, Guid.Empty), Is.True);
            Assert.That(map.LaunchStage, Is.EqualTo(2));
            Assert.That(LinkedLessonProgress.HasNext(3), Is.False);
        }

        [Test]
        public void CompletionPersistsExactlyOnceAsSoonAsTheBoardIsWon()
        {
            var progress = new ProgressService(new Store());
            var stages = new LinkedLessonProgress(progress, null, LinkedTraversal.LessonId, null, 0);
            var model = new LinkedTraversal(1);
            var session = LessonRoundSession.ForBoard(60, () => model);
            var log = new GameplayAttemptSession(null, () => 0, error => Assert.Fail(error.ToString()));
            var attempt = Guid.NewGuid();
            int proofRequests = 0;
            GameplayAction[] Proof() { proofRequests++; return model.CopyActions(); }

            for (int i = 0; i < model.Values.Count; i++)
            {
                model.Visit(i);
                stages.CompleteIfWon(session, 1, attempt, Proof, log);
                Assert.That(stages.ResultFor(session), Is.EqualTo(model.Finished ? LinkedStageSave.Local : (LinkedStageSave?)null));
            }
            Assert.That(progress.NextLinkedStage(LinkedTraversal.LessonId), Is.EqualTo(2));
            stages.CompleteIfWon(session, 1, attempt, Proof, log);
            Assert.That(proofRequests, Is.EqualTo(1));
        }

        [TestCase(1, 5, 2)]
        [TestCase(2, 6, 5)]
        [TestCase(3, 7, 9)]
        public void DemosAndChallengesShareTheWebSequence(int stage, int count, int tail)
        {
            var round = new LinkedTraversal(stage);
            Assert.That(round.Values, Is.EqualTo(new ArraySegment<int>(new[] { 8, 3, 6, 1, 2, 5, 9 }, 0, count)));
            Assert.That(round.Values[count - 1], Is.EqualTo(tail));
            var frames = round.Demo();
            var warning = frames.Single(frame => frame.Phase == TraversalPhase.SkipPreview);
            Assert.That(warning.Cursor, Is.Zero);
            Assert.That(warning.Revealed, Is.EqualTo(1));
            var demo = frames.Where(frame => frame.Phase != TraversalPhase.SkipPreview).ToList();
            Assert.That(warning.Operations, Is.EqualTo(demo[2].Operations));
            Assert.That(demo.Count, Is.EqualTo(count * 3 + 2));
            for (int i = 0; i < count; i++)
            {
                Assert.That(demo[1 + i * 3].Revealed, Is.EqualTo(i));
                Assert.That(demo[2 + i * 3].Revealed, Is.EqualTo(i + 1));
                Assert.That(demo[3 + i * 3].Phase, Is.EqualTo(TraversalPhase.Next));
                Assert.That(round.Visit(i), Is.EqualTo(TraversalVisit.Revealed));
                Assert.That(round.Finished, Is.EqualTo(i == count - 1));
            }
            Assert.That(demo[demo.Count - 1].Phase, Is.EqualTo(TraversalPhase.Null));
            Assert.That(demo[demo.Count - 1].Operations, Is.EqualTo(1 + count * 2));
        }

        [Test]
        public void InvalidTapsLeaveTheVisitedPrefixIntact()
        {
            var round = new LinkedTraversal(1);
            Assert.That(round.Visit(2), Is.EqualTo(TraversalVisit.StartAtHead));
            Assert.That(round.Visited, Is.Zero);
            Assert.That(round.Visit(0), Is.EqualTo(TraversalVisit.Revealed));
            Assert.That(round.Visit(0), Is.EqualTo(TraversalVisit.Ignored));
            Assert.That(round.Visit(2), Is.EqualTo(TraversalVisit.Skipped));
            Assert.That(round.Visit(1), Is.EqualTo(TraversalVisit.Revealed));
            Assert.That(round.Visit(0), Is.EqualTo(TraversalVisit.Backward));
            Assert.That(round.Visit(5), Is.EqualTo(TraversalVisit.Ignored));
            Assert.That(round.Visited, Is.EqualTo(2));
            Assert.That(round.Mistakes, Is.EqualTo(3));
        }

        [Test]
        public void TraversalStagesStayIndependentOfConstructionAndRestoreFromServer()
        {
            const string id = LinkedTraversal.LessonId;
            var store = new Store();
            var progress = new ProgressService(store);
            progress.CompleteGuestLinkedConstructionStage(1);
            Assert.Throws<InvalidOperationException>(() => progress.CompleteGuestLinkedStage(id, 2));
            progress.CompleteGuestLinkedStage(id, 1);
            progress = new ProgressService(store);
            Assert.That(progress.NextLinkedStage(id), Is.EqualTo(2));
            progress.CompleteGuestLinkedStage(id, 2);
            Assert.That(progress.IsCompleted(id), Is.False);
            progress.CompleteGuestLinkedStage(id, 3);
            Assert.That(progress.IsCompleted(id), Is.True);
            Assert.That(progress.NextLinkedConstructionStage, Is.EqualTo(2));

            progress.ApplyServerCompletions(new[] { "linked-list" }, new[] { 1, 2, 3 }, new[] { 1, 2 });
            Assert.That(progress.IsCompleted(id), Is.False);
            Assert.That(progress.NextLinkedStage(id), Is.EqualTo(3));
            progress.ApplyServerCompletions(new[] { "linked-list", id }, new[] { 1, 2, 3 }, new[] { 1, 2, 3 });
            Assert.That(progress.IsCompleted(id), Is.True);
            Assert.That(progress.NextLinkedStage(id), Is.EqualTo(1));
        }

        [Test]
        public void ServerCanUnpublishTraversalOrRequireAnotherPrerequisite()
        {
            const string id = LinkedTraversal.LessonId;
            var progress = new ProgressService(new Store());
            progress.ApplyServerCompletions(new[] { "linked-list" });
            progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = id, Published = false } });
            Assert.That(progress.CanPlayLesson(id, new[] { "linked-list" }), Is.False);
            progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = id, Published = true, Prerequisites = new[] { "linear" } } });
            Assert.That(progress.CanPlayLesson(id, new[] { "linked-list" }), Is.False);
            progress.ApplyServerCompletions(new[] { "linked-list", "linear" });
            Assert.That(progress.CanPlayLesson(id, new[] { "linked-list" }), Is.True);
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

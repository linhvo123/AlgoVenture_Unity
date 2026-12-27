using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LessonRoundSessionTests
    {
        [TestCase(95, 0, 95, 95)]
        [TestCase(95, 1, 100, 100)]
        [TestCase(95, 2, 110, 100)]
        [TestCase(10, 5, 165, 100)]
        [TestCase(10, 6, 165, 100)]
        public void PenaltyCanExceedTheLimitButDisplayedTimeCannot(int elapsed, int mistakes, int charged, int used)
        {
            const float limit = 100;
            var session = new LessonRoundSession(limit, () => false, () => mistakes) { Elapsed = elapsed };
            Assert.That(LessonTiming.GetElapsedWithPenalty(elapsed, limit, mistakes), Is.EqualTo(charged));
            Assert.That(LessonTiming.GetCappedElapsedWithPenalty(elapsed, limit, mistakes), Is.EqualTo(used));
            Assert.That(LessonTiming.Charged(elapsed, limit, mistakes), Is.EqualTo(charged));
            Assert.That(LessonTiming.Used(elapsed, limit, mistakes), Is.EqualTo(used));
            Assert.That(LessonTiming.Expired(elapsed, limit, mistakes), Is.EqualTo(charged >= limit));
            Assert.That(session.Used, Is.EqualTo(used));
            Assert.That(session.Remaining, Is.EqualTo(limit - used));
            Assert.That(session.Elapsed, Is.EqualTo(elapsed));
        }

        [Test]
        public void TimedOutRoundRetainsItsOutcomeAndEachNewStageHasItsOwnClock()
        {
            var board = new CollectionExercise(CollectionOperation.Peek, 2);
            var session = new LessonRoundSession(100, () => board.Finished, () => board.Mistakes);
            session.Advance(95);
            Assert.That(board.TryApply(CollectionOperation.Pop), Is.False);
            Assert.That(session.CheckDeadline(), Is.True);
            Assert.That(session.Stars, Is.Zero);
            while (!board.Finished) board.Apply(board.NextDemoOperation);
            Assert.That(session.Won, Is.False);
            Assert.That(session.Advance(100), Is.True);
            Assert.That(session.Elapsed, Is.EqualTo(95));

            board = new CollectionExercise(CollectionOperation.Push, 1);
            session.StartStage(20);
            Assert.That(session.TotalElapsed, Is.EqualTo(95));
            session.Advance(3);
            board.TryApply(CollectionOperation.Push);
            Assert.That(session.Advance(1000), Is.False);
            Assert.That(session.Won, Is.True);
            Assert.That(session.TotalElapsed, Is.EqualTo(98));
            Assert.That(session.TimeScore, Is.EqualTo(850));
        }

        [Test]
        public void GraphBuildAndUndoProducePortableEventsUsingTheSameEdgeAsTheProof()
        {
            var graph = new GraphChallengeRound(GraphLessonKind.Basics, 0, null, 60);
            var moves = new System.Collections.Generic.List<LessonMoveEvent>();
            graph.Moved += moves.Add;
            Assert.That(graph.Connect('C', 'A'), Is.True);
            var proof = graph.Roads.CopyActions().Single();
            Assert.That(graph.Connect('A', 'C'), Is.False);
            Assert.That(graph.Remove("AC"), Is.True);
            Assert.That(moves.Select(move => move.Index), Is.All.EqualTo(proof.Index));
            Assert.That(moves.Select(move => move.Outcome), Is.EqualTo(new[] { "accepted", "rejected", "undone" }));
            Assert.That(graph.Roads.CopyActions(), Is.Empty);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void DijkstraOnlyCommitsConfirmedEdgesAndUsesTheExistingSettleProof(int level)
        {
            var round = new GraphChallengeRound(GraphLessonKind.Dijkstra, level, null, 60);
            var moves = new System.Collections.Generic.List<LessonMoveEvent>();
            round.Moved += moves.Add;
            Assert.That(round.Settle('G'), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(1));
            Assert.That(round.Settle('A'), Is.True);
            var model = round.Dijkstra;
            Assert.That(model.Board.Edges.Select(edge => edge.Weight), Is.All.InRange(1, 9));
            var target = model.PendingEdges.Last().Other('A');
            var change = model.PendingTo(target).Value;
            Assert.That(model.Distance.Count, Is.EqualTo(1));
            Assert.That(round.Settle(target), Is.False);
            Assert.That(round.PlaceDijkstraDistance(target, change.Candidate - 1), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(2));
            Assert.That(moves.Last().Action, Is.EqualTo("drop-distance"));
            Assert.That(moves.Last().Target, Is.EqualTo(change.Candidate - 1));
            Assert.That(round.ReviewDijkstraEdge(target, true), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(2));
            Assert.That(round.PlaceDijkstraDistance(target, change.Candidate), Is.True);
            Assert.That(round.ReviewDijkstraEdge(target, false), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(3));
            Assert.That(model.Distance.ContainsKey(target), Is.False);
            Assert.That(round.ReviewDijkstraEdge(target, true), Is.True);
            Assert.That(model.Distance[target], Is.EqualTo(change.Candidate));
            Assert.That(round.ReviewDijkstraEdge(target, true), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(3));

            while (!model.Finished)
            {
                while (model.Pending is GraphRelaxation pending)
                {
                    Assert.That(round.PlaceDijkstraDistance(pending.To, pending.Candidate), Is.True);
                    Assert.That(round.ReviewDijkstraEdge(pending.To, pending.Improves), Is.True);
                }
                char next = model.Distance.Where(pair => !model.Settled.Contains(pair.Key))
                    .OrderBy(pair => pair.Value).First().Key;
                Assert.That(round.Settle(next), Is.True);
            }
            Assert.That(round.Session.Won, Is.True);
            Assert.That(moves.Last().Action, Is.EqualTo("settle"));
            Assert.That(moves.Last().Index, Is.EqualTo('G' - 'A'));
            Assert.That(round.Settle('A'), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(3));
            if (level == 2) Assert.That(model.FinalPath(), Is.EqualTo(new[] { 'A', 'C', 'F', 'G' }));
            Assert.That(moves.Where(move => move.Action == "settle" && move.Outcome == "accepted").Select(move => move.Index),
                Is.EqualTo(model.CopyActions().Select(action => action.Index)));
            Assert.That(moves.Count(move => move.Outcome == "rejected"), Is.EqualTo(round.Mistakes));
        }

        [TestCase(TreeLessonKind.Dfs)]
        [TestCase(TreeLessonKind.Insert)]
        public void TreeCommitsMovesAndCompletesTheRoundWithoutVisualFeedback(TreeLessonKind kind)
        {
            var course = new TreeLessonCourse(kind, false, null, 60);
            course.Begin(0, true);
            var before = course.BeforeMove();
            var first = course.State.Expected;
            Assert.That(course.Play(first), Is.True);
            Assert.That(before.Expected.Matches(first), Is.True);
            while (!course.State.Finished) Assert.That(course.Play(course.State.Expected), Is.True);
            Assert.That(course.Session.Advance(100), Is.False);
            Assert.That(course.Session.Won, Is.True);
            Assert.That(course.Proof[0], Is.Not.Empty);
            course.Begin(1, false);
            Assert.That(course.Session.Ended, Is.False);
            Assert.That(course.Proof[0], Is.Not.Empty);
        }

        [Test]
        public void MapCoursesUseIssuedStageLimitsAndWaitForServerConfirmation()
        {
            var issued = new LessonChallenge { MapStage = 2, TimeLimitSeconds = 100, StageTimeLimits = new[] { 50, 45, 40 } };
            var stages = new LessonCourseStages(false, issued, 60);
            Assert.That(stages.FirstIndex, Is.EqualTo(1));
            Assert.That(stages.TimeLimit(stages.FirstIndex), Is.EqualTo(45));
            Assert.That(stages.Next(true, false, AttemptSyncState.LocalPending), Is.EqualTo(LessonStageChange.None));
            Assert.That(stages.Next(true, false, AttemptSyncState.Confirmed), Is.EqualTo(LessonStageChange.RequestNextStage));
            Assert.That(stages.Next(true, true, AttemptSyncState.Confirmed), Is.EqualTo(LessonStageChange.None));
        }

        [Test]
        public void MatrixCourseOnlyAdvancesAfterCompletionAndEmitsTheSubmittedMove()
        {
            var course = new MatrixLessonCourse(MatrixAlgorithm.RowTraversal, null, false, 60);
            LessonMoveEvent last = default;
            course.Moved += move => last = move;
            Assert.That(course.Advance(), Is.False);
            course.Session.Advance(8);
            while (!course.Board.PhaseComplete)
            {
                int cell = course.Board.ExpectedCell;
                Assert.That(course.Select(cell), Is.True);
                Assert.That(last.Action, Is.EqualTo("select"));
                Assert.That(last.Index, Is.EqualTo(cell));
                Assert.That(last.Outcome, Is.EqualTo("accepted"));
            }
            Assert.That(course.Next(null), Is.EqualTo(LessonStageChange.AdvanceLocally));
            Assert.That(course.Advance(), Is.True);
            Assert.That(course.Session.Elapsed, Is.Zero);
            Assert.That(course.Session.TotalElapsed, Is.EqualTo(8));
        }

        [Test]
        public void MixedCollectionPenaltiesCloseTheRoundAtInput()
        {
            var round = CollectionLessonRound.ForMixed(false, false, 0, null, null, _ => 100);
            round.Session.Advance(95);
            Assert.That(round.Play(CollectionOperation.Push, null, out var move), Is.False);
            Assert.That(move.Outcome, Is.EqualTo("rejected"));
            Assert.That(round.Session.TimedOut, Is.True);
            Assert.That(round.Play(CollectionOperation.Pop, null, out _), Is.False);
            Assert.That(round.Mixed.Cards.Count, Is.EqualTo(round.Mixed.Capacity));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MixedCollectionDemoCanBeReplayedWithoutTheView(bool queue)
        {
            var moves = CollectionMixedDemo.Moves(queue);
            var initial = CollectionMixedDemo.At(queue, 0);
            var finished = CollectionMixedDemo.At(queue, moves.Count);
            Assert.That(initial.Steps, Is.Zero);
            Assert.That(initial.Finished, Is.False);
            Assert.That(finished.Finished, Is.True);
            Assert.That(finished.Mistakes, Is.Zero);
        }
    }
}

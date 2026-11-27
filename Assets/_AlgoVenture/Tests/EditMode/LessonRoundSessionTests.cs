using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LessonRoundSessionTests
    {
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

        [Test]
        public void DijkstraSettlesAndRelaxesBeforeItsFramesAreRead()
        {
            var round = new GraphChallengeRound(GraphLessonKind.Dijkstra, 0, null, 60);
            Assert.That(round.Settle('G', out _), Is.False);
            Assert.That(round.Mistakes, Is.EqualTo(1));
            Assert.That(round.Settle('A', out var frames), Is.True);
            Assert.That(frames.Count, Is.Positive);
            Assert.That(round.Dijkstra.Pending, Is.Null);
            var frame = frames.Peek();
            Assert.That(frame.Distance.ContainsKey(frame.To), Is.False);
            Assert.That(round.Dijkstra.Distance.ContainsKey(frame.To), Is.True);
            while (!round.Finished)
            {
                char next = round.Dijkstra.Distance.Where(pair => !round.Dijkstra.Settled.Contains(pair.Key))
                    .OrderBy(pair => pair.Value).First().Key;
                Assert.That(round.Settle(next, out _), Is.True);
            }
            Assert.That(round.Session.Won, Is.True);
            Assert.That(round.Dijkstra.CopyActions().Last().Index, Is.EqualTo('G' - 'A'));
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

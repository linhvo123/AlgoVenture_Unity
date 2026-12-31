using System;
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
        public void RestoredBoardFreezesRawTimeAtTheWinningMoveIncludingMaintenanceAndTransit()
        {
            double tick = 10;
            bool won = false;
            var server = DateTimeOffset.UtcNow;
            var session = new LessonRoundSession(300, () => won, () => 0) { Elapsed = 20 };
            session.TrackElapsedTime(() => tick);
            session.BindAssignmentDeadline(new LessonLaunch("linear", "Search", LearningMode.Challenge, "set"),
                () => server, Guid.NewGuid());
            session.AcceptBoardTime(20000, server.AddMilliseconds(-500), 50000);
            tick += 10;
            Assert.IsFalse(session.CanAcceptInput());
            // Eight seconds of the gap were maintenance. The unadjusted clock still advanced by ten.
            session.AcceptBoardTime(22500, null, 60500);
            tick += 1;
            Assert.IsTrue(session.CanAcceptInput());
            Assert.AreEqual(23500, session.TotalElapsed * 1000);
            Assert.AreEqual(61500, session.RawElapsedSinceIssueMs);
            won = true;
            tick += 35;
            session.AcceptBoardTime(58500, null, 96500);
            session.Advance(35);
            Assert.AreEqual(61500, session.RawElapsedSinceIssueMs);
            Assert.AreEqual(23500, session.TotalElapsed * 1000);
        }

        [Test]
        public void LegacySampleDoesNotInventMaintenanceAndDelayedPollCannotRewindRawTime()
        {
            double tick = 0;
            var launch = new LessonLaunch("linear", "Search", LearningMode.Challenge, "set");
            var session = new LessonRoundSession(300, () => false, () => 0);
            session.TrackElapsedTime(() => tick);
            session.BindAssignmentDeadline(launch, () => DateTimeOffset.UtcNow, Guid.NewGuid());
            session.AcceptBoardTime(10000, null);
            Assert.IsNull(session.RawElapsedSinceIssueMs);
            session.AcceptBoardTime(10000, null, 20000);
            tick = 1;
            session.AcceptBoardTime(10500, null, 20500);
            Assert.AreEqual(21000, session.RawElapsedSinceIssueMs);
            session.BindAssignmentDeadline(launch, () => DateTimeOffset.UtcNow, Guid.NewGuid());
            session.AcceptBoardTime(100, null);
            Assert.IsNull(session.RawElapsedSinceIssueMs);
        }

        [Test]
        public void AssignmentDeadlineClampsTheGameClockWithoutPenalizingTheScore()
        {
            var now = DateTimeOffset.UtcNow;
            var launch = new LessonLaunch("bubble", "Bubble", LearningMode.Challenge, "set", assignmentDeadline: now.AddSeconds(120));
            var session = new LessonRoundSession(300, () => false, () => 0);
            session.BindAssignmentDeadline(launch, () => now);
            Assert.AreEqual(120, session.Remaining);
            Assert.AreEqual(1000, session.TimeScore);
            now = now.AddSeconds(60);
            Assert.IsFalse(session.Advance(60));
            Assert.AreEqual(60, session.Remaining);
            Assert.AreEqual(800, session.TimeScore);
            now = now.AddSeconds(60);
            Assert.IsTrue(session.Advance(60));
            Assert.AreEqual(0, session.Remaining);
            Assert.IsTrue(session.TimedOut);
        }

        [Test]
        public void ExtensionAllowsTheRemainingStageTimeButDoesNotResetTheStage()
        {
            var now = DateTimeOffset.UtcNow;
            var launch = new LessonLaunch("selection", "Selection", LearningMode.Challenge, "set", assignmentDeadline: now.AddSeconds(120));
            var session = new LessonRoundSession(300, () => false, () => 0);
            session.BindAssignmentDeadline(launch, () => now);
            now = now.AddSeconds(100);
            Assert.IsFalse(session.Advance(100));
            Assert.AreEqual(20, session.Remaining);
            launch.ExtendAssignmentDeadline(now.AddHours(1));
            Assert.AreEqual(200, session.Remaining);
            now = now.AddSeconds(200);
            Assert.IsTrue(session.Advance(200));
            session.StartStage(300);
            Assert.AreEqual(300, session.Remaining);
            Assert.IsFalse(session.TimedOut);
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
        public void AssignedMatrixUsesOnlyTheRequestedRoundAndItsClock()
        {
            var board = new MatrixChallengeBoard {
                Stage = 3, Phase = "traverse", Rows = 3, Columns = 3, Values = Enumerable.Range(1, 9).ToArray(),
                Targets = new[] { 0, 3, 6 }, Holes = Array.Empty<int>(), Walls = new bool[9]
            };
            var challenge = new LessonChallenge { ClassroomStage = 3, TimeLimitSeconds = 120, Boards = new[] { board } };
            var course = new MatrixLessonCourse(MatrixAlgorithm.RowTraversal, challenge, false, 300);
            Assert.AreEqual(3, course.Stages.AttemptStage);
            Assert.AreEqual(2, course.Board.Stage);
            Assert.AreEqual(120, course.Session.Remaining);
            ClassroomReplay.Replay(course, new GameplayAttemptEvent {
                Kind = "action", Action = "select", Index = 0, ClientOutcome = "accepted"
            });
            Assert.AreEqual(1, course.Board.ExpectedCell);
            while (!course.Board.PhaseComplete) Assert.IsTrue(course.Select(course.Board.ExpectedCell));
            Assert.IsTrue(course.Board.Finished);
            Assert.IsFalse(course.Advance());
            Assert.AreEqual(2, course.Board.CopyActions()[0].Index);
            Assert.Throws<GameServiceException>(() => MatrixExercise.ValidateBoards(MatrixAlgorithm.RowTraversal, challenge.Boards, 1));
            Assert.Throws<GameServiceException>(() => MatrixExercise.ValidateBoards(MatrixAlgorithm.RowTraversal, challenge.Boards));
            var preview = new MatrixLessonCourse(MatrixAlgorithm.RowTraversal, null, false, 75, previewStage: 1);
            while (!preview.Board.PhaseComplete) Assert.IsTrue(preview.Select(preview.Board.ExpectedCell));
            Assert.IsTrue(preview.Board.Finished);
            Assert.IsFalse(preview.Advance());
        }

        [TestCase(TreeLessonKind.Bfs, "left-first")]
        [TestCase(TreeLessonKind.Dfs, "postorder")]
        public void AssignedTraversalValidatesActualLevelAndPreservesTheRoundInProof(TreeLessonKind kind, string order)
        {
            var plan = new TreeChallengeRound { Nodes = Enumerable.Range(0, 8).ToDictionary(i => i, i => i + 1), Order = order };
            var issued = new LessonChallenge { Rounds = new[] { plan }, ClassroomStage = 2, TimeLimitSeconds = 95 };
            bool breadth = kind == TreeLessonKind.Bfs;
            Assert.IsFalse(TreeLessonRound.ValidTraversalChallenge(breadth, issued.Rounds));
            Assert.IsFalse(TreeLessonRound.ValidTraversalChallenge(breadth, issued.Rounds, 1));
            Assert.IsTrue(TreeLessonRound.ValidTraversalChallenge(breadth, issued.Rounds, 2));
            var course = new TreeLessonCourse(kind, false, issued, 300);
            course.Begin(course.Stages.FirstIndex, true);
            Assert.AreEqual(1, course.Index);
            Assert.AreEqual(95, course.Session.Remaining);
            while (!course.State.Finished)
            {
                var move = course.DescribeMove(course.State.Expected, true, course.State.Cursor);
                ClassroomReplay.Replay(course, new GameplayAttemptEvent {
                    Kind = "action", Action = move.Action, Index = move.Index, Target = move.Target, ClientOutcome = "accepted",
                    Details = Newtonsoft.Json.Linq.JObject.FromObject(move.Details)
                });
            }
            Assert.IsTrue(course.Final);
            Assert.AreEqual(LessonStageChange.None, course.Next(null));
            var proof = course.CopyActions();
            Assert.AreEqual(8, proof.Length);
            Assert.IsTrue(proof.All(action => action.Target == 1));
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

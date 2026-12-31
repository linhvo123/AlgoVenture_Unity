using System;
using System.Linq;
using AlgoVenture.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ClassroomReplayTests
    {
        private static GameplayAttemptEvent Event(string action, int index, int? target = null, object details = null,
            string outcome = "accepted") => new()
        {
            Kind = "action", Action = action, Index = index, Target = target,
            ClientOutcome = outcome, Details = details == null ? null : JObject.FromObject(details)
        };

        private static GameplayAttemptEvent Stage(int activeMs) => new()
        {
            Kind = "stage", Details = JObject.FromObject(new { activePlayMs = activeMs })
        };

        [Test]
        public void RestoredClockIncludesHiddenTimeWithoutCountingTheOldStageTwice()
        {
            double now = 10;
            var session = new LessonRoundSession(30, () => false, () => 0) { Elapsed = 7 };
            session.TrackElapsedTime(() => now);
            now += 12;
            Assert.That(session.Advance(0.01f), Is.False);
            Assert.That(session.Elapsed, Is.EqualTo(19f));
            session.StartStage(10);
            Assert.That(session.Elapsed, Is.Zero);
            now += 15;
            Assert.That(session.Advance(0.01f), Is.True);
            Assert.That(session.TotalElapsed, Is.EqualTo(29f));
        }

        [Test]
        public void BubbleRestoresMistakesMovesAndIdsWithoutRecordingTheReplay()
        {
            var input = new[] { 3, 1, 2 };
            string id = Guid.NewGuid().ToString();
            BubbleAttempt NewAttempt()
            {
                var attempt = BubbleAttempt.Start(id, 0, input);
                attempt.OwnerUserId = "42";
                attempt.Log.Source = "classroom";
                attempt.Log.AssignmentId = "work";
                return attempt;
            }
            var old = NewAttempt();
            var board = BubbleSort.Challenge(input);
            old.Move(board, 0, 2, "tap", 1500);
            old.Move(board, 0, 1, "tap", 1800);
            old.RecordLifecycle("pause", 2000, "hidden");
            var restored = BubbleSort.Challenge(input);
            ClassroomReplay.Replay(restored, NewAttempt(), old);
            Assert.That(restored.Items.Select(item => item.Id), Is.EqualTo(board.Items.Select(item => item.Id)));
            Assert.That(restored.Mistakes, Is.EqualTo(1));
            Assert.That(restored.Pair, Is.EqualTo(board.Pair));
            Assert.That(old.Log.Events.Count, Is.EqualTo(3));
            old.Log.AssignmentId = "different";
            Assert.Throws<GameServiceException>(() => ClassroomReplay.Replay(restored, NewAttempt(), old));
        }

        [Test]
        public void SortingReplayReconstructsGestureTargetsAndCompletionProof()
        {
            int[] input = { 3, 1, 2 };
            var quick = new QuickSort(input);
            ClassroomReplay.Replay(quick, Event("pivot", 2, details: new { destination = (int)QuickLane.Equal }));
            Assert.That(quick.Pivot, Is.EqualTo(2));
            var insertion = new InsertionSort(input);
            ClassroomReplay.Replay(insertion, Event("lift", insertion.NextItem.Id, insertion.NextTarget));
            Assert.That(insertion.Key.HasValue, Is.True);
            var merge = new MergeSort(input);
            var original = new MergeSort(input);
            var group = original.Groups.First(original.CanSplit);
            Assert.That(original.Split(group), Is.True);
            foreach (var action in original.Actions)
                ClassroomReplay.Replay(merge, Event(action.Action, action.Index, action.Target,
                    new { gesture = "split-group", group = group.Id }));
            Assert.That(merge.Actions.Select(action => action.Target), Is.EqualTo(original.Actions.Select(action => action.Target)));
        }

        [Test]
        public void SearchReplayPreservesRevealAndBoundaryMoves()
        {
            var linear = new SearchRound(SearchKind.Linear, new[] { 1, 3, 5 }, 3);
            ClassroomReplay.Replay(linear, Event("scan", 0));
            ClassroomReplay.Replay(linear, Event("reveal", 0));
            Assert.That(linear.Finished, Is.False);
            Assert.That(linear.Cursor, Is.Zero);
            var binary = new SearchRound(SearchKind.Binary, new[] { 1, 3, 5 }, 5);
            ClassroomReplay.Replay(binary, Event("reveal", 1));
            ClassroomReplay.Replay(binary, Event("choose-middle", 1));
            ClassroomReplay.Replay(binary, Event("move-left", 2));
            Assert.That(binary.Low, Is.EqualTo(2));
            Assert.That(binary.CopyActions().Length, Is.EqualTo(2));
        }

        [Test]
        public void CollectionsLinkedAndGraphsRebuildActionsWithoutSendingTelemetry()
        {
            var queue = CollectionLessonRound.ForOperation(CollectionOperation.Dequeue, null, null, () => 100);
            ClassroomReplay.Replay(queue, Event("dequeue", 0));
            Assert.That(queue.Single.ReadIndex, Is.EqualTo(1));
            var linked = LinkedTraversal.FromChallenge(1, false, null);
            ClassroomReplay.Replay(linked, Event("visit", 0));
            Assert.That(linked.Visited, Is.EqualTo(1));
            var graph = new GraphChallengeRound(GraphLessonKind.Bfs, 0, null, 300);
            ClassroomReplay.Replay(graph, Event("visit", 0));
            Assert.That(graph.Traversal.CopyActions().Length, Is.GreaterThan(0));
        }

        [TestCase(TreeLessonKind.Basics)]
        [TestCase(TreeLessonKind.Bfs)]
        [TestCase(TreeLessonKind.Dfs)]
        [TestCase(TreeLessonKind.Insert)]
        [TestCase(TreeLessonKind.Delete)]
        [TestCase(TreeLessonKind.Search)]
        public void TreeReplaysFirstRoundProofBeforeAdvancing(TreeLessonKind lesson)
        {
            var course = new TreeLessonCourse(lesson, false, null, 300);
            course.Begin(0, true);
            for (int i = 0; i < 200 && !course.Session.Won; i++)
            {
                var move = course.DescribeMove(course.State.Expected, true, course.State.Cursor);
                ClassroomReplay.Replay(course, Event(move.Action, move.Index, move.Target, move.Details));
            }
            Assert.That(course.Session.Won, Is.True);
            ClassroomReplay.Replay(course, Stage(5120));
            Assert.That(course.Index, Is.EqualTo(1));
            Assert.That(course.Proof[0], Is.Not.Empty);
            Assert.That(course.Session.ElapsedBeforeStage, Is.EqualTo(5.12f).Within(0.001f));
        }

        [Test]
        public void MatrixReplaysStageTimesAndRejectsSkippingAnUnfinishedBoard()
        {
            var course = new MatrixLessonCourse(MatrixAlgorithm.RowTraversal, null, false, 100);
            Assert.Throws<GameServiceException>(() => ClassroomReplay.Replay(course, Stage(6500)));
            while (!course.Session.Won)
                ClassroomReplay.Replay(course, Event("select", course.Board.ExpectedCell));
            ClassroomReplay.Replay(course, Stage(6500));
            Assert.That(course.Board.Stage, Is.EqualTo(1));
            Assert.That(course.Session.ElapsedBeforeStage, Is.EqualTo(6.5f));
        }
    }
}

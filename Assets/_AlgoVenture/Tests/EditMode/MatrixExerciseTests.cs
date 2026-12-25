using AlgoVenture.Core;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Tests
{
    public class MatrixExerciseTests
    {
        [Test]
        public void TransposeExchangesCoordinatesAndPreservesEveryValueOnRectangularBoards()
        {
            var round = new MatrixExercise(39, MatrixAlgorithm.Transpose);
            for (int stage = 0; stage < 3; stage++)
            {
                Assert.That(round.Rows, Is.EqualTo(round.SourceColumns));
                Assert.That(round.Columns, Is.EqualTo(round.SourceRows));
                // Đặt theo thứ tự ngược để chứng minh thao tác không áp đặt một thứ tự tùy ý duy nhất.
                for (int card = round.CardCount - 1; card >= 0; card--)
                {
                    int row = card / round.SourceColumns, column = card % round.SourceColumns;
                    int destination = column * round.Columns + row;
                    int before = round.CompletedActions;
                    Assert.That(round.Place(card, (destination + 1) % round.CellCount), Is.False);
                    Assert.That(round.CompletedActions, Is.EqualTo(before));
                    Assert.That(round.Place(card, destination), Is.True);
                    Assert.That(round.ValueAt(destination), Is.EqualTo(round.CardValue(card)));
                    Assert.That(round.Place(card, destination), Is.False);
                }
                Assert.That(round.PhaseComplete, Is.True);
                if (stage < 2) Assert.That(round.Advance(), Is.True);
            }
            Assert.That(round.Finished, Is.True);
            Assert.That(round.CopyActions(), Is.Empty);
        }

        [Test]
        public void SpiralVisitsRectangularAndOddCenterBoardsExactlyOnce()
        {
            var expected = new[] {
                new[] {0,1,2,5,4,3},
                new[] {0,1,2,5,8,7,6,3,4},
                new[] {0,1,2,3,7,11,10,9,8,4,5,6}
            };
            var round = new MatrixExercise(41, MatrixAlgorithm.Spiral);
            for (int stage = 0; stage < 3; stage++)
            {
                foreach (int cell in expected[stage])
                {
                    Assert.That(round.ExpectedCell, Is.EqualTo(cell));
                    Assert.That(round.Select(cell), Is.True);
                }
                Assert.That(round.RequiredActions, Is.EqualTo(round.CellCount));
                Assert.That(round.Advance(), Is.EqualTo(stage < 2));
            }
            Assert.That(round.Finished, Is.True);
        }

        [Test]
        public void BfsProcessesTheQueueAndReturnsAnIndependentShortestPath()
        {
            var round = new MatrixExercise(10, MatrixAlgorithm.BreadthFirst);
            for (int stage = 0; stage < 3; stage++)
            {
                int[] distance = Enumerable.Repeat(-1, round.CellCount).ToArray();
                var pending = new Queue<int>(); pending.Enqueue(0); distance[0] = 0;
                while (pending.Count > 0)
                {
                    int cell = pending.Dequeue();
                    foreach (int neighbor in round.Neighbors(cell))
                        if (distance[neighbor] < 0) { distance[neighbor] = distance[cell] + 1; pending.Enqueue(neighbor); }
                }
                var visited = new HashSet<int>(); int previousDistance = -1;
                while (!round.PhaseComplete)
                {
                    int cell = round.ExpectedCell;
                    Assert.That(round.Frontier[0], Is.EqualTo(cell));
                    Assert.That(round.DistanceFromStart(cell), Is.EqualTo(distance[cell]));
                    int parent = round.ParentOf(cell);
                    if (cell == round.Start) Assert.That(parent, Is.EqualTo(-1));
                    else
                    {
                        Assert.That(round.Neighbors(cell), Does.Contain(parent));
                        Assert.That(round.DistanceFromStart(parent), Is.EqualTo(distance[cell] - 1));
                    }
                    Assert.That(visited.Add(cell), Is.True);
                    Assert.That(distance[cell], Is.GreaterThanOrEqualTo(previousDistance));
                    previousDistance = distance[cell];
                    round.Select(cell);
                    Assert.That(round.Frontier.Distinct().Count(), Is.EqualTo(round.Frontier.Count));
                }
                Assert.That(round.Path.Count - 1, Is.EqualTo(distance[round.Goal]));
                AssertValidPath(round);
                if (stage < 2) round.Advance();
            }
        }

        [Test]
        public void DfsBacktracksOnlyAtDeadEndsAndRetainsVisitedCells()
        {
            var round = new MatrixExercise(42, MatrixAlgorithm.DepthFirst, demo: true);
            foreach (int cell in new[] { 0, 1, 2 }) Assert.That(round.Select(cell), Is.True);
            Assert.That(round.Backtrack(), Is.False, "There are still unvisited neighbors.");
            Assert.That(round.Select(3), Is.True);
            Assert.That(round.Frontier, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(round.RequiresBacktrack, Is.True);
            Assert.That(round.Select(4), Is.False, "The learner has not yet returned to C.");
            Assert.That(round.Backtrack(), Is.True);
            Assert.That(round.Frontier, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(round.DepthCurrent, Is.EqualTo(2));
            Assert.That(round.IsDone(3), Is.True);
            Assert.That(round.Select(3), Is.False, "Backtracking keeps the visited mark.");
            foreach (int cell in new[] { 4, 8 }) Assert.That(round.Select(cell), Is.True);
            Assert.That(round.Finished, Is.True);
            Assert.That(round.Path, Is.EqualTo(new[] { 0, 1, 2, 4, 8 }));
            Assert.That(round.IsDone(6), Is.False, "Reaching the goal ends the search.");
        }

        [TestCase(1)]
        [TestCase(5)]
        public void DfsAcceptsEitherUnvisitedNeighborOfStart(int next)
        {
            var round = new MatrixExercise(42, MatrixAlgorithm.DepthFirst, demo: true);
            Assert.That(round.Select(round.Start), Is.True);
            Assert.That(round.Select(next), Is.True);
            Assert.That(round.Frontier, Is.EqualTo(new[] { round.Start, next }));
            Assert.That(round.VisitedCells(), Is.EqualTo(new[] { round.Start, next }));
            Assert.That(round.ParentOf(next), Is.EqualTo(round.Start));
            Assert.That(round.RequiredActions, Is.Null);
            Assert.That(round.Mistakes, Is.Zero);

            Assert.That(round.Select(next == 1 ? 5 : 1), Is.False);
            Assert.That(round.Select(round.Start), Is.False);
            while (!round.PhaseComplete) round.StepCorrect();
            AssertValidPath(round);
            Assert.That(round.Path[1], Is.EqualTo(next));
            Assert.That(round.RequiredActions, Is.EqualTo(round.CompletedActions));
        }

        [Test]
        public void RandomizedStagesChangeLinksAndRemainSolvable()
        {
            var layouts = new HashSet<string>();
            var topologies = new HashSet<string>();
            for (int seed = 0; seed < 40; seed++)
            {
                var round = new MatrixExercise(seed, MatrixAlgorithm.DepthFirst);
                layouts.Add(string.Join(",", round.Graph.Slots));
                topologies.Add(string.Join(",", round.Graph.Links.Select(edge => $"{edge[0]}-{edge[1]}").OrderBy(edge => edge)));
                for (int stage = 0; stage < 3; stage++)
                {
                    Assert.That(round.Neighbors(round.Start).Contains(round.Goal), Is.False);
                    Assert.That(round.Rows, Is.EqualTo(round.Columns));
                    foreach (var edge in round.Graph.Links)
                    {
                        int from = round.Graph.Slots[edge[0]], to = round.Graph.Slots[edge[1]];
                        Assert.That(Math.Abs(from / round.Columns - to / round.Columns) +
                            Math.Abs(from % round.Columns - to % round.Columns), Is.EqualTo(1));
                    }
                    Assert.That(Enumerable.Range(1, round.Goal - 1).Any(cell => round.Neighbors(cell).Count() == 1));
                    for (int step = 0; step < 2 * round.CellCount && !round.PhaseComplete; step++) round.StepCorrect();
                    Assert.That(round.PhaseComplete, Is.True);
                    AssertValidPath(round);
                    if (stage < 2) Assert.That(round.Advance(), Is.True);
                }
            }
            Assert.That(layouts.Count, Is.GreaterThan(1));
            Assert.That(topologies.Count, Is.GreaterThan(1));
        }

        [Test]
        public void AllFiveLessonsHaveDeterministicSeekableDemosAndCannotSkipStages()
        {
            foreach (MatrixAlgorithm algorithm in Enum.GetValues(typeof(MatrixAlgorithm)))
            {
                int length = MatrixExercise.DemoSteps(algorithm);
                var original = new MatrixExercise(42, algorithm, demo: true);
                for (int cursor = 0; cursor <= length; cursor++)
                {
                    var replay = new MatrixExercise(42, algorithm, demo: true);
                    for (int step = 0; step < cursor; step++) replay.StepCorrect();
                    Assert.That(replay.Stage, Is.EqualTo(original.Stage));
                    Assert.That(replay.ExpectedCell, Is.EqualTo(original.ExpectedCell));
                    Assert.That(replay.CompletedActions, Is.EqualTo(original.CompletedActions));
                    Assert.That(replay.Frontier, Is.EqualTo(original.Frontier));
                    Assert.That(replay.Stage, Is.Zero);
                    if (!replay.PhaseComplete) Assert.That(replay.Advance(), Is.False);
                    Assert.That(replay.Select(-1), Is.False);
                    Assert.That(replay.Select(replay.CellCount), Is.False);
                    original.StepCorrect();
                }
                Assert.That(original.Finished, Is.True);
            }
        }

        private static void AssertValidPath(MatrixExercise round)
        {
            Assert.That(round.Path[0], Is.EqualTo(round.Start));
            Assert.That(round.Path[round.Path.Count - 1], Is.EqualTo(round.Goal));
            Assert.That(round.Path.Distinct().Count(), Is.EqualTo(round.Path.Count));
            for (int i = 1; i < round.Path.Count; i++)
                Assert.That(round.Neighbors(round.Path[i - 1]), Does.Contain(round.Path[i]));
        }

        [Test]
        public void WalkDemoUsesTheSameGraphToShowBacktrackingAndDifferentPathLengths()
        {
            var bfs = new MatrixExercise(42, MatrixAlgorithm.BreadthFirst, demo: true);
            var dfs = new MatrixExercise(42, MatrixAlgorithm.DepthFirst, demo: true);
            Assert.That(bfs.Graph.Links, Is.EqualTo(dfs.Graph.Links));
            bool backtracked = false;
            while (!dfs.Finished)
            {
                backtracked |= dfs.NextReturnsToAncestor;
                dfs.StepCorrect();
            }
            while (!bfs.Finished) bfs.StepCorrect();
            Assert.That(backtracked, Is.True);
            Assert.That(dfs.Path.Count, Is.GreaterThan(bfs.Path.Count));
        }

        [Test]
        public void WrongCoordinateDoesNotAdvanceOrAllowSkipping()
        {
            var round = new MatrixExercise(17);
            int target = round.ExpectedCell;
            Assert.That(round.Select((target + 1) % round.CellCount), Is.False);
            Assert.That(round.CompletedActions, Is.Zero);
            Assert.That(round.Mistakes, Is.EqualTo(1));
            Assert.That(round.Advance(), Is.False);
            Assert.That(round.Address(5), Is.EqualTo("A[1][2]"));
            Assert.That(round.Select(target), Is.True);
        }

        [Test]
        public void CardsCanBePlacedInAnyOrderButOnlyAtTheirOwnAddress()
        {
            var round = new MatrixExercise(27);
            while (!round.PhaseComplete) round.Select(round.ExpectedCell);
            round.Advance();
            int destination = round.CardCell(2);
            Assert.That(round.Place(2, (destination + 1) % round.CellCount), Is.False);
            Assert.That(round.IsEmpty(destination), Is.True);
            Assert.That(round.Place(2, destination), Is.True);
            Assert.That(round.IsEmpty(destination), Is.False);
            Assert.That(round.Place(2, destination), Is.False, "A repeated drop cannot count twice.");
            Assert.That(round.CompletedActions, Is.EqualTo(1));
            for (int card = 0; card < 2; card++) round.Place(card, round.CardCell(card));
            Assert.That(round.PhaseComplete, Is.True);
            Assert.That(round.Finished, Is.False);
        }

        [Test]
        public void TraversalCrossesRowBoundaryAndOnlyFinishesAfterEveryCell()
        {
            var round = new MatrixExercise(37);
            while (!round.PhaseComplete) round.Select(round.ExpectedCell);
            round.Advance();
            for (int card = 0; card < 3; card++) round.Place(card, round.CardCell(card));
            round.Advance();
            Assert.That(round.Rows, Is.EqualTo(3));
            round.Select(0); round.Select(1); round.Select(2);
            Assert.That(round.Address(round.ExpectedCell), Is.EqualTo("A[1][0]"));
            Assert.That(round.Select(6), Is.False, "Column-major traversal is not accepted.");
            Assert.That(round.Select(2), Is.False, "Revisiting a cell cannot advance the route.");
            for (int cell = 3; cell < 9; cell++) Assert.That(round.Select(cell), Is.True);
            Assert.That(round.Finished, Is.True);
            Assert.That(round.ExpectedCell, Is.EqualTo(-1));
            Assert.That(round.Advance(), Is.False);
            Assert.That(round.Select(8), Is.False);
        }
    }
}

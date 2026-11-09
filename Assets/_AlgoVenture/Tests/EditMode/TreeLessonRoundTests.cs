using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class TreeLessonRoundTests
    {
        [TestCase(TreeLessonKind.Basics)]
        [TestCase(TreeLessonKind.Dfs)]
        [TestCase(TreeLessonKind.Bfs)]
        [TestCase(TreeLessonKind.Search)]
        [TestCase(TreeLessonKind.Insert)]
        [TestCase(TreeLessonKind.Delete)]
        public void EveryDemoAndChallengeRoundCanFinishWithoutLosingNodes(TreeLessonKind lesson)
        {
            foreach (bool demo in new[] { true, false })
            for (int round = 0; round < TreeLessonRound.RoundCount(lesson, demo); round++)
            for (int seed = 0; seed < (demo ? 1 : 12); seed++)
            {
                var state = TreeLessonRound.Create(lesson, round, demo, new Random(seed));
                var values = new HashSet<int>(state.Nodes.Values);
                int steps = 0;
                while (!state.Finished)
                {
                    Assert.That(++steps, Is.LessThan(40));
                    var move = state.Expected;
                    var before = state.Nodes.OrderBy(node => node.Key).ToArray();
                    Assert.That(state.TryApply(new TreeMove(move.Kind, -42, move.Item)), Is.False);
                    Assert.That(state.Nodes.OrderBy(node => node.Key), Is.EqualTo(before));
                    if (move.Kind == TreeMoveKind.Remove) values.Remove(state.Nodes[move.Slot]);
                    if (move.Kind == TreeMoveKind.Place) values.Add(move.Item);
                    Assert.That(state.TryApply(move), Is.True);
                    Assert.That(state.Nodes.Values, Is.EquivalentTo(values));
                    Assert.That(state.Nodes.Values.Distinct().Count(), Is.EqualTo(state.Nodes.Count));
                }
                AssertBst(state.Nodes, 0, int.MinValue, int.MaxValue);
            }
        }

        [TestCase(0, new[] { 0, 1, 3, 4, 2, 5, 6 })]
        [TestCase(1, new[] { 3, 1, 4, 0, 5, 2, 6 })]
        [TestCase(2, new[] { 3, 4, 1, 5, 6, 2, 0 })]
        public void DfsRecordsTheCorrectOrderAndNeverDuplicatesOutput(int round, int[] order)
        {
            var state = TreeLessonRound.Create(TreeLessonKind.Dfs, round, false, new Random(5));
            Assert.That(state.Pending, Is.Empty);
            foreach (int slot in order)
            {
                Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, slot)), Is.True);
                Assert.That(state.Output.Last(), Is.EqualTo(state.Nodes[slot]));
                Assert.That(state.Pending.Distinct().Count(), Is.EqualTo(state.Pending.Count));
                if (!state.Finished) Assert.That(state.Pending.Last(), Is.EqualTo(state.Expected.Slot));
            }
            Assert.That(state.Output, Is.EqualTo(order.Select(slot => state.Nodes[slot])));
        }

        [TestCase(0, 3)]
        [TestCase(1, 5)]
        [TestCase(2, 7)]
        public void BfsVisitsFrontBeforeLaterNodes(int round, int size)
        {
            var state = TreeLessonRound.Create(TreeLessonKind.Bfs, round, false, new Random(8));
            for (int i = 0; i < size; i++)
            {
                if (i + 1 < size) Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, i + 1)), Is.False);
                Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, i)), Is.True);
                if (!state.Finished) Assert.That(state.Pending[0], Is.EqualTo(i + 1));
            }
            Assert.That(state.Output, Is.EqualTo(Enumerable.Range(0, size).Select(slot => state.Nodes[slot])));
        }

        [Test]
        public void BasicsAcceptsFreeConstructionAndEquivalentConceptLabels()
        {
            var build = TreeLessonRound.Create(TreeLessonKind.Basics, 2, false, new Random(4));
            int root = build.Supply.Max();
            Assert.That(build.TryApply(new TreeMove(TreeMoveKind.Place, 0, root)), Is.True);
            int next = build.Supply.Max();
            Assert.That(build.TryApply(new TreeMove(TreeMoveKind.Place, 2, next)), Is.False);
            Assert.That(build.TryApply(new TreeMove(TreeMoveKind.Place, 1, next)), Is.True);
            Assert.That(build.TryApply(new TreeMove(TreeMoveKind.Remove, 0)), Is.True);
            Assert.That(build.Nodes, Is.Empty);
            Assert.That(build.Supply.Count, Is.EqualTo(7));

            var labels = TreeLessonRound.Create(TreeLessonKind.Basics, 1, false, new Random(4));
            Assert.That(labels.TryApply(new TreeMove(TreeMoveKind.Label, 0, 1)), Is.False);
            Assert.That(labels.TryApply(new TreeMove(TreeMoveKind.Label, 6, 1)), Is.True);
            Assert.That(labels.TryApply(new TreeMove(TreeMoveKind.Label, 6, 3)), Is.True);
            Assert.That(labels.LabelAt(6), Does.Contain("Lá").And.Contain("Độ sâu 2"));
        }

        [Test]
        public void DeletionMovesTheSuccessorAndThenReattachesItsChild()
        {
            var state = TreeLessonRound.Create(TreeLessonKind.Delete, 2, false, new Random(2));
            int removed = state.Nodes[1], successor = state.Nodes[9], child = state.Nodes[20];
            while (state.Expected.Kind != TreeMoveKind.Replace) Assert.That(state.TryApply(state.Expected), Is.True);
            Assert.That(state.Nodes.Values.Contains(removed), Is.False);
            Assert.That(state.Expected.Matches(new TreeMove(TreeMoveKind.Replace, 1, 9)), Is.True);
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Replace, 1, 10)), Is.False);
            state.TryApply(state.Expected);
            Assert.That(state.Nodes[1], Is.EqualTo(successor));
            Assert.That(state.Expected.Matches(new TreeMove(TreeMoveKind.Replace, 9, 20)), Is.True);
            state.TryApply(state.Expected);
            Assert.That(state.Finished, Is.True);
            Assert.That(state.Nodes[9], Is.EqualTo(child));
            Assert.That(state.Nodes.ContainsKey(20), Is.False);
        }

        private static void AssertBst(IReadOnlyDictionary<int, int> nodes, int slot, int low, int high)
        {
            if (!nodes.TryGetValue(slot, out int value)) return;
            Assert.That(value, Is.GreaterThan(low).And.LessThan(high));
            AssertBst(nodes, BinaryTreeSlots.Left(slot), low, value);
            AssertBst(nodes, BinaryTreeSlots.Right(slot), value, high);
        }
    }
}

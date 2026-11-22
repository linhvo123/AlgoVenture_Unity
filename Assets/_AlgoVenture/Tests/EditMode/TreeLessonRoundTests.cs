using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class TreeLessonRoundTests
    {
        [Test]
        public void IssuedBstRoundUsesItsBoardAndTasksWithoutMutatingThePlan()
        {
            var plan = new TreeWorkRound
            {
                Nodes = new Dictionary<int, int> { [0] = 40, [1] = 20, [2] = 60, [4] = 30 },
                Tasks = new[] { 35 },
                LayoutSlots = new[] { 0, 1, 2, 4, 9, 10 }
            };
            var round = TreeLessonRound.CreateIssued(TreeLessonKind.Insert, 0, plan);
            Assert.That(round.Nodes, Is.EquivalentTo(plan.Nodes));
            Assert.That(round.OpenSlots, Is.Empty);
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Visit, 0)), Is.True);
            Assert.That(round.OpenSlots, Is.Empty);
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Visit, 2)), Is.False);
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Visit, 1)), Is.True);
            Assert.That(round.OpenSlots, Is.EqualTo(new[] { 3 }));
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Place, 3, 35)), Is.False);
            Assert.That(round.Nodes, Is.EquivalentTo(plan.Nodes));
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Visit, 4)), Is.True);
            Assert.That(round.OpenSlots, Is.EqualTo(new[] { 9, 10 }));
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Place, 9, 35)), Is.False);
            Assert.That(round.TryApply(new TreeMove(TreeMoveKind.Place, 10, 35)), Is.True);
            Assert.That(round.Finished, Is.True);
            Assert.That(round.OpenSlots, Is.Empty);
            Assert.That(round.Nodes[10], Is.EqualTo(35));
            Assert.That(plan.Nodes.ContainsKey(10), Is.False);
        }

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
                    Assert.That(++steps, Is.LessThanOrEqualTo(state.ManualTraversal ? state.Nodes.Count * 3 - 1 : 39));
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

        [TestCase("preorder", new[] { 0, 1, 3, 2, 6, 13 })]
        [TestCase("inorder", new[] { 3, 1, 0, 2, 13, 6 })]
        [TestCase("postorder", new[] { 3, 1, 13, 6, 2, 0 })]
        public void EveryDfsRuleCanBeUsedAtAnyStage(string rule, int[] order)
        {
            for (int round = 0; round < 3; round++)
                AssertDfsRound(TreeLessonRound.FromChallenge(TreeLessonKind.Dfs, round, TraversalPlan(rule)), order);
        }

        private static void AssertDfsRound(TreeLessonRound state, int[] order)
        {
            Assert.That(state.Instruction, Does.Contain(state.Title.Split('·')[0].Trim()));
            if (state.ManualTraversal) Assert.That(state.Pending, Is.EqualTo(new[] { 0 }));
            else Assert.That(state.Pending, Is.Empty);
            foreach (int slot in order)
            {
                while (state.Expected.Kind != TreeMoveKind.Visit)
                {
                    var step = state.Expected;
                    Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, step.Slot)), Is.False);
                    Assert.That(state.TryApply(step), Is.True);
                }
                int count = state.Output.Count;
                foreach (int other in state.Nodes.Keys.Where(node => node != slot))
                    Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, other)), Is.False, $"Slot {other} before {slot}");
                Assert.That(state.Output.Count, Is.EqualTo(count));
                int entry = state.VisitFrontier.Last();
                Assert.That(entry < 0 ? ~entry : entry, Is.EqualTo(slot));
                var move = new TreeMove(TreeMoveKind.Visit, slot);
                var next = state.PendingAfterVisit(move);
                Assert.That(state.TryApply(move), Is.True);
                Assert.That(state.Pending, Is.EqualTo(next));
                Assert.That(state.Output.Last(), Is.EqualTo(state.Nodes[slot]));
                Assert.That(state.Pending.Distinct().Count(), Is.EqualTo(state.Pending.Count));
                if (!state.Finished && !state.ManualTraversal) Assert.That(state.Pending.Last(), Is.EqualTo(state.Expected.Slot));
            }
            Assert.That(state.Output, Is.EqualTo(order.Select(slot => state.Nodes[slot])));
        }

        [TestCase(TreeLessonKind.Search)]
        [TestCase(TreeLessonKind.Insert)]
        [TestCase(TreeLessonKind.Delete)]
        public void BstChallengeVariesTheBoardAndRevealsOnlyPlayedValuesAtEveryDifficulty(TreeLessonKind lesson)
        {
            for (int round = 0; round < 3; round++)
            {
                var shapes = new HashSet<string>();
                var values = new HashSet<string>();
                for (int seed = 0; seed < 30; seed++)
                {
                    var state = TreeLessonRound.Create(lesson, round, false, new Random(seed));
                    Assert.That(state.Nodes.Count, Is.InRange(5 + 3 * round, 7 + 3 * round));
                    Assert.That(state.Nodes.Keys.All(slot => slot <= 30 &&
                        (slot == 0 || state.Nodes.ContainsKey(BinaryTreeSlots.Parent(slot)))), Is.True);
                    AssertBst(state.Nodes, 0, 0, 100);
                    shapes.Add(string.Join(",", state.Nodes.Keys.OrderBy(slot => slot)));
                    values.Add(string.Join(",", state.Nodes.Values.OrderBy(value => value)));
                    var layout = state.LayoutSlots.ToHashSet();
                    var revealed = new HashSet<int>();
                    Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, 1)), Is.False);
                    Assert.That(state.Nodes.Keys.Any(state.IsValueRevealed), Is.False);
                    if (lesson == TreeLessonKind.Insert) Assert.That(state.Supply.Count, Is.EqualTo(round + 1));
                    while (!state.Finished)
                    {
                        Assert.That(state.ComparisonValue, Is.Null);
                        Assert.That(state.Instruction, Is.EqualTo(state.Objective));
                        var move = state.Expected;
                        if (move.Kind == TreeMoveKind.Visit) revealed.Add(state.Nodes[move.Slot]);
                        if (move.Kind == TreeMoveKind.Replace) revealed.Add(state.Nodes[move.Item]);
                        if (move.Kind == TreeMoveKind.Place)
                        {
                            Assert.That(layout, Does.Contain(move.Slot));
                            revealed.Add(move.Item);
                        }
                        if (move.Kind == TreeMoveKind.Remove)
                        {
                            int[] children = { BinaryTreeSlots.Left(move.Slot), BinaryTreeSlots.Right(move.Slot) };
                            Assert.That(children.Count(state.Nodes.ContainsKey), Is.EqualTo(round));
                        }
                        Assert.That(state.TryApply(move), Is.True);
                        Assert.That(state.Nodes.Where(node => state.IsValueRevealed(node.Key)).Select(node => node.Value),
                            Is.EquivalentTo(state.Nodes.Values.Where(revealed.Contains)));
                    }
                    AssertBst(state.Nodes, 0, 0, 100);
                }
                Assert.That(shapes.Count, Is.GreaterThan(1));
                Assert.That(values.Count, Is.GreaterThan(1));
            }

            var demo = TreeLessonRound.Create(lesson, 0, true, new Random(8));
            Assert.That(demo.ComparisonValue, Is.Not.Null);
            Assert.That(demo.Nodes.Keys.All(demo.IsValueRevealed), Is.True);
        }

        [TestCase("left-first", new[] { 0, 1, 2, 3, 6, 13 })]
        [TestCase("right-first", new[] { 0, 2, 1, 6, 3, 13 })]
        public void BfsAcceptsOnlyTheNodeAtTheHeadOfTheQueue(string rule, int[] order)
        {
            bool rightFirst = rule == "right-first";
            for (int round = 0; round < 3; round++)
            {
                var state = TreeLessonRound.FromChallenge(TreeLessonKind.Bfs, round, TraversalPlan(rule));
                Assert.That(state.Instruction, Does.Contain(rightFirst ? "con phải" : "con trái"));
                var queue = new Queue<int>();
                queue.Enqueue(0);
                foreach (int slot in order)
                {
                    Assert.That(state.Pending, Is.EqualTo(queue));
                    Assert.That(state.Expected.Slot, Is.EqualTo(queue.Peek()));
                    foreach (int other in state.Nodes.Keys.Where(node => node != slot))
                        Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, other)), Is.False);
                    Assert.That(state.Pending, Is.EqualTo(queue));
                    var move = new TreeMove(TreeMoveKind.Visit, slot);
                    var pendingAfter = state.PendingAfterVisit(move);
                    Assert.That(queue.Dequeue(), Is.EqualTo(slot));
                    int first = rightFirst ? BinaryTreeSlots.Right(slot) : BinaryTreeSlots.Left(slot);
                    int second = rightFirst ? BinaryTreeSlots.Left(slot) : BinaryTreeSlots.Right(slot);
                    var children = new[] { first, second }.Where(state.Nodes.ContainsKey).ToArray();
                    if (!state.ManualTraversal)
                        foreach (int child in children) queue.Enqueue(child);
                    Assert.That(pendingAfter, Is.EqualTo(queue));
                    Assert.That(state.TryApply(move), Is.True);
                    Assert.That(state.TryApply(move), Is.False);
                    Assert.That(state.Pending, Is.EqualTo(queue));
                    if (!state.ManualTraversal) continue;
                    Assert.That(state.ChildrenToAdd, Is.EqualTo(children));
                    foreach (int child in children)
                    {
                        var add = new TreeMove(TreeMoveKind.AddChild, child);
                        Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, child)), Is.False);
                        Assert.That(state.TryApply(new TreeMove(TreeMoveKind.AddChild, child == first ? second : first)), Is.False);
                        Assert.That(state.Pending, Is.EqualTo(queue));
                        Assert.That(state.TryApply(add), Is.True);
                        Assert.That(state.TryApply(add), Is.False);
                        queue.Enqueue(child);
                        Assert.That(state.Pending, Is.EqualTo(queue));
                    }
                }
                Assert.That(state.Finished, Is.True);
                Assert.That(state.Output, Is.EqualTo(order.Select(slot => state.Nodes[slot])));
            }
        }

        [TestCase("preorder", new[] { 2 }, new[] { 2, 1 })]
        [TestCase("inorder", new[] { 2, ~0 }, new[] { 2, ~0, 1 })]
        [TestCase("postorder", new[] { ~0, 2 }, new[] { ~0, 2, 1 })]
        public void ManualDfsPushesOneChildAtATimeInStackOrder(string rule, int[] afterRight, int[] afterLeft)
        {
            var state = TreeLessonRound.FromChallenge(TreeLessonKind.Dfs, 2, TraversalPlan(rule));
            Assert.That(state.TryApply(state.Expected), Is.True);
            Assert.That(state.ChildrenToAdd, Is.EqualTo(new[] { 2, 1 }));
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.AddChild, 1)), Is.False);
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.AddChild, 2)), Is.True);
            Assert.That(state.Pending, Is.EqualTo(afterRight));
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.AddChild, 2)), Is.False);
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.AddChild, 1)), Is.True);
            Assert.That(state.Pending, Is.EqualTo(afterLeft));
            Assert.That(state.Expected.Slot, Is.EqualTo(1));
            while (!state.Finished) Assert.That(state.TryApply(state.Expected), Is.True);
            var proof = state.CopyActions(2);
            Assert.That(proof.Select(action => action.Action), Is.All.EqualTo("visit"));
            Assert.That(proof.Select(action => action.Target), Is.All.EqualTo(2));
            Assert.That(proof.Select(action => action.Index), Is.EqualTo(state.Lit));
        }

        private static TreeChallengeRound TraversalPlan(string rule) => new()
        {
            Nodes = new Dictionary<int, int> { [0] = 40, [1] = 20, [2] = 60, [3] = 10, [6] = 80, [13] = 70 },
            Order = rule
        };

        [Test]
        public void TraversalCourseValidationAllowsRepeatedRulesAndRejectsOrphanSlots()
        {
            var plan = Enumerable.Range(0, 3).Select(round => new TreeChallengeRound
            {
                Nodes = Enumerable.Range(0, 5 + round * 3).ToDictionary(slot => slot, slot => slot + 10),
                Order = "postorder"
            }).ToArray();
            Assert.That(TreeLessonRound.ValidTraversalChallenge(false, plan), Is.True);
            plan[1].Nodes.Remove(3);
            plan[1].Nodes[14] = 50;
            Assert.That(TreeLessonRound.ValidTraversalChallenge(false, plan), Is.False);
        }

        [Test]
        public void BfsDemoKeepsItsLeftToRightExample()
        {
            var state = TreeLessonRound.Create(TreeLessonKind.Bfs, 0, true, new Random(8));
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, 0)), Is.True);
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, 2)), Is.False);
            Assert.That(state.TryApply(new TreeMove(TreeMoveKind.Visit, 1)), Is.True);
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
            var nodes = new Dictionary<int, int>
            {
                [0] = 50, [1] = 25, [2] = 75, [3] = 10, [4] = 40, [9] = 30, [10] = 45, [20] = 35
            };
            var state = TreeLessonRound.FromChallenge(TreeLessonKind.Delete, 2, new TreeChallengeRound
            {
                Nodes = nodes, Tasks = new[] { 25 }, LayoutSlots = nodes.Keys.ToArray()
            });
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

        [TestCase(TreeLessonKind.Basics)]
        [TestCase(TreeLessonKind.Dfs)]
        [TestCase(TreeLessonKind.Bfs)]
        [TestCase(TreeLessonKind.Search)]
        [TestCase(TreeLessonKind.Insert)]
        [TestCase(TreeLessonKind.Delete)]
        public void DemoCuesReplayOneExampleWithoutApplyingThePreviewSteps(TreeLessonKind kind)
        {
            Assert.That(TreeLessonRound.RoundCount(kind, true), Is.EqualTo(1));
            Assert.That(TreeLessonRound.RoundCount(kind, false), Is.EqualTo(3));
            var sample = TreeLessonRound.Create(kind, 0, true, new Random(1));
            var replay = TreeLessonRound.Create(kind, 0, true, new Random(2));
            var steps = TreeDemoStep.Build(kind, sample);

            Assert.That(steps.Any(step => !step.Commits), Is.True);
            Assert.That(steps.Any(step => step.Teaching), Is.True);
            foreach (var step in steps)
            {
                Assert.That(replay.Finished, Is.False);
                Assert.That(replay.Expected.Matches(step.Move), Is.True);
                if (step.Commits)
                {
                    int expected = kind == TreeLessonKind.Basics && step.Move.Kind == TreeMoveKind.Place
                        ? BinaryTreeSlots.Depth(step.Move.Slot) + 1 : 1;
                    Assert.That(step.Operations, Is.EqualTo(expected));
                    Assert.That(replay.TryApply(step.Move), Is.True);
                }
                else Assert.That(step.Operations, Is.Zero);
            }
            Assert.That(replay.Finished, Is.True);
            Assert.That(replay.Nodes, Is.EquivalentTo(sample.Nodes));
            Assert.That(replay.Output, Is.EqualTo(sample.Output));
        }

        [Test]
        public void DeleteDemoReconnectsTheSuccessorsRightChild()
        {
            var sample = TreeLessonRound.Create(TreeLessonKind.Delete, 0, true, new Random(1));
            var steps = TreeDemoStep.Build(TreeLessonKind.Delete, sample);
            Assert.That(steps.Count(step => step.Commits && step.Move.Kind == TreeMoveKind.Replace), Is.EqualTo(2));
            Assert.That(sample.Nodes[0], Is.EqualTo(60));
            Assert.That(sample.Nodes[BinaryTreeSlots.Left(BinaryTreeSlots.Right(0))], Is.EqualTo(65));
            AssertBst(sample.Nodes, 0, int.MinValue, int.MaxValue);
        }

        [Test]
        public void DfsDemoShowsTheReturnThroughParentsWithoutRecordingThemAgain()
        {
            var sample = TreeLessonRound.Create(TreeLessonKind.Dfs, 0, true, new Random(1));
            var steps = TreeDemoStep.Build(TreeLessonKind.Dfs, sample);
            Assert.That(steps.Any(step => step.Cue == TreeDemoCue.Follow && step.From == 1 && step.To == 0), Is.True);
            Assert.That(sample.Output, Is.EqualTo(new[] { 40, 20, 10, 30, 60 }));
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

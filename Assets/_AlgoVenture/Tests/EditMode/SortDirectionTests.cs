using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SortDirectionTests
    {
        [TestCase(SortDirection.Ascending)]
        [TestCase(SortDirection.Descending)]
        public void AllSortGamesCompleteInTheRequestedOrder(string order)
        {
            foreach (var input in new[] { new[] { 3, -2, 3, 1, -9 }, new[] { 1, 2, 3 }, new[] { 3, 2, 1 }, new[] { 2, 2 } })
            {
                var expected = (SortDirection.IsDescending(order) ? input.OrderByDescending(v => v) : input.OrderBy(v => v)).ToArray();
                var bubble = BubbleSort.Challenge(input, order);
                int limit = 0;
                while (!bubble.Finished && limit++ < 100)
                    Assert.That(bubble.Move(bubble.Items[bubble.Pair].Id, bubble.Pair + 1), Is.EqualTo(BubbleMoveResult.Correct));
                Assert.That(bubble.Finished, Is.True);
                Assert.That(bubble.Items.Select(i => i.Value), Is.EqualTo(expected));

                var selection = new SelectionSort(input, order);
                limit = 0;
                while (!selection.Finished && limit++ < 100)
                {
                    var suffix = selection.Items.Skip(selection.SettledCount);
                    var next = SortDirection.IsDescending(order) ? suffix.OrderByDescending(i => i.Value).First() : suffix.OrderBy(i => i.Value).First();
                    Assert.That(selection.Place(next.Id, selection.SettledCount), Is.EqualTo(SelectionPlacement.Correct));
                }
                Assert.That(selection.Finished, Is.True);
                Assert.That(selection.Items.Select(i => i.Value), Is.EqualTo(expected));

                var insertion = new InsertionSort(input, order);
                limit = 0;
                while (!insertion.Finished && limit++ < 100)
                    Assert.That(insertion.Move(insertion.NextItem.Id), Is.EqualTo(InsertionMoveResult.Applied));
                Assert.That(insertion.Finished, Is.True);
                Assert.That(insertion.Items.Select(i => i.Value.Value), Is.EqualTo(expected));

                var merge = new MergeSort(input, order);
                limit = 0;
                while (merge.Phase == MergePhase.Split && limit++ < 100)
                    foreach (var group in merge.Groups.Where(merge.CanSplit).ToArray()) Assert.That(merge.Split(group), Is.True);
                while (!merge.Finished && limit++ < 200)
                {
                    var group = merge.Groups.First(g => merge.Ready(g) && g.Items.Count < g.Count);
                    Assert.That(merge.Place(merge.Expected(group).Value.Id, group.Id, group.Items.Count), Is.EqualTo(MergeMove.Placed));
                }
                Assert.That(merge.Finished, Is.True);
                Assert.That(merge.Root.Items.Select(i => i.Value), Is.EqualTo(expected));

                var quick = new QuickSort(input, order);
                limit = 0;
                while (!quick.Finished && limit++ < 100)
                {
                    int pivot = quick.Order.First(quick.CanSelect);
                    Assert.That(quick.Move(pivot, QuickLane.Equal), Is.True);
                    foreach (int id in quick.Order.Where(quick.IsActive).Where(id => id != pivot).ToArray())
                        Assert.That(quick.Move(id, quick.Compare(id)), Is.True);
                    Assert.That(quick.CommitPartition(), Is.True);
                }
                Assert.That(quick.Finished, Is.True);
                Assert.That(quick.Order.Select(id => quick.Items[id].Value), Is.EqualTo(expected));
            }
        }

        [Test]
        public void RandomPolicyUsesOneCoinAndFixedPoliciesIgnoreIt()
        {
            Assert.That(SortDirection.Resolve("random", true), Is.EqualTo("ascending"));
            Assert.That(SortDirection.Resolve("random", false), Is.EqualTo("descending"));
            Assert.That(SortDirection.Resolve("ascending", false), Is.EqualTo("ascending"));
            Assert.That(SortDirection.Resolve("descending", true), Is.EqualTo("descending"));
        }
    }
}

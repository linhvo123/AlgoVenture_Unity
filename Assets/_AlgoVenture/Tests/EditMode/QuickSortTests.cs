using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class QuickSortTests
    {
        [Test]
        public void PartitionReturnsCardsByGroupAndDefaultsToLeftBranch()
        {
            var board = new QuickSort(new[] { 9, 1, 5, 3, 5, 7 });
            Assert.That(board.Move(2, QuickLane.Equal), Is.True);
            foreach (int id in new[] { 5, 4, 3, 0, 1 })
                Assert.That(board.Move(id, board.Compare(id)), Is.True);

            Assert.That(board.WillFinish, Is.False);
            Assert.That(board.CommitPartition(), Is.True);
            Assert.That(board.Order, Is.EqualTo(new[] { 3, 1, 2, 4, 5, 0 }));
            Assert.That(board.Order.Where(board.IsFixed), Is.EqualTo(new[] { 2, 4 }));
            Assert.That(board.Order.Where(board.IsActive), Is.EqualTo(new[] { 3, 1 }));

            Assert.That(board.Move(3, QuickLane.Equal), Is.True);
            Assert.That(board.Move(1, QuickLane.Small), Is.True);
            Assert.That(board.CommitPartition(), Is.True);
            Assert.That(board.Order.Where(board.IsActive), Is.EqualTo(new[] { 5, 0 }));
            Assert.That(board.Move(5, QuickLane.Equal), Is.True);
            Assert.That(board.Move(0, QuickLane.Large), Is.True);
            Assert.That(board.WillFinish, Is.True);
            Assert.That(board.CommitPartition(), Is.True);
            Assert.That(board.Order.Select(id => board.Items[id].Value), Is.EqualTo(new[] { 1, 3, 5, 5, 7, 9 }));
        }

        [Test]
        public void ChoosingRightPivotRestrictsPartitionToThatBranch()
        {
            var board = new QuickSort(new[] { 3, 6, 9, 14, 10, 13, 17 });
            Assert.That(board.Move(2, QuickLane.Equal), Is.True);
            foreach (int id in new[] { 0, 1, 3, 4, 5, 6 })
                Assert.That(board.Move(id, board.Compare(id)), Is.True);
            Assert.That(board.CommitPartition(), Is.True);

            Assert.That(board.Order.Where(board.CanSelect), Is.EqualTo(new[] { 0, 1, 3, 4, 5, 6 }));
            Assert.That(board.Move(2, QuickLane.Equal), Is.False);
            Assert.That(board.Move(3, QuickLane.Equal), Is.True);
            Assert.That(board.Move(3, QuickLane.Source), Is.True);
            Assert.That(board.CanSelect(0), Is.True);
            Assert.That(board.Move(3, QuickLane.Equal), Is.True);
            Assert.That(board.Order.Where(board.CanSelect), Is.EqualTo(new[] { 3, 4, 5, 6 }));
            Assert.That(board.Move(0, QuickLane.Small), Is.False);
            foreach (int id in new[] { 4, 5, 6 })
                Assert.That(board.Move(id, board.Compare(id)), Is.True);
            Assert.That(board.CommitPartition(), Is.True);

            Assert.That(board.Move(1, QuickLane.Equal), Is.True);
            Assert.That(board.Move(0, QuickLane.Small), Is.True);
            Assert.That(board.WillFinish, Is.False);
            Assert.That(board.CommitPartition(), Is.True);
            Assert.That(board.Move(5, QuickLane.Equal), Is.True);
            Assert.That(board.Move(4, QuickLane.Small), Is.True);
            Assert.That(board.WillFinish, Is.True);
            Assert.That(board.CommitPartition(), Is.True);
            Assert.That(board.Finished, Is.True);
            Assert.That(board.Order.Select(id => board.Items[id].Value), Is.EqualTo(new[] { 3, 6, 9, 10, 13, 14, 17 }));
            Assert.That(board.CopyActions().Where(action => action.Action == "pivot").Select(action => action.Index),
                Is.EqualTo(new[] { 2, 3, 1, 5 }));
        }

        [Test]
        public void RejectsWrongLaneAndKeepsPivotUntilPlacedCardsReturn()
        {
            var board = new QuickSort(new[] { 5, -99, 5, 99 });
            Assert.That(board.Move(1, QuickLane.Small), Is.False);
            Assert.That(board.Move(0, QuickLane.Equal), Is.True);
            Assert.That(board.Move(1, QuickLane.Large), Is.False);
            Assert.That(board.Move(1, QuickLane.Small), Is.True);
            Assert.That(board.Move(0, QuickLane.Source), Is.False);
            Assert.That(board.CommitPartition(), Is.False);
            Assert.That(board.Move(1, QuickLane.Source), Is.True);
            Assert.That(board.Move(0, QuickLane.Source), Is.True);
            Assert.That(board.Pivot, Is.EqualTo(-1));
        }

        [Test]
        public void DemoPreservesEarlierFramesAndSortsEqualValues()
        {
            var frames = QuickSort.Demonstrate(new[] { 5, -99, 5, 99, 5 });
            Assert.That(frames[0].Board.Order, Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(frames[0].Board.Pivot, Is.EqualTo(-1));
            Assert.That(frames.Last().Board.Order.Select(id => frames.Last().Board.Items[id].Value),
                Is.EqualTo(new[] { -99, 5, 5, 5, 99 }));
        }
    }
}

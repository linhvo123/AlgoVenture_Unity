using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class InsertionSortTests
    {
        [Test]
        public void DemoUsesTheWebSequenceAndEndsWithAStableSort()
        {
            var frames = InsertionSort.Demonstrate(new[] { 8, 3, 6, 2, 5 });
            Assert.That(frames.Count, Is.EqualTo(50));
            Assert.That(frames[1].Guide, Is.EqualTo(InsertionGuide.Compare));
            Assert.That(frames[3].Guide, Is.EqualTo(InsertionGuide.Lift));
            Assert.That(frames[5].Guide, Is.EqualTo(InsertionGuide.Shift));
            Assert.That(frames[7].Guide, Is.EqualTo(InsertionGuide.Insert));
            Assert.That(frames.Take(9).Select(frame => frame.Operations), Is.EqualTo(new[] { 0, 1, 1, 1, 2, 2, 3, 3, 4 }));
            Assert.That(frames.Last().Operations, Is.EqualTo(24));
            Assert.That(frames[0].State.Items.Select(item => item.Value.Value), Is.EqualTo(new[] { 8, 3, 6, 2, 5 }));
            Assert.That(frames.Last().State.Items.Select(item => item.Value.Value), Is.EqualTo(new[] { 2, 3, 5, 6, 8 }));
            var duplicates = InsertionSort.Demonstrate(new[] { 3, 3, -2, 0, -2, 1 }).Last().State;
            Assert.That(duplicates.Items.Select(item => item.Value.Id), Is.EqualTo(new[] { 2, 4, 3, 5, 0, 1 }));
        }

        [Test]
        public void DemoCountsOnlyComparisonsForAlreadySortedInput()
        {
            var frames = InsertionSort.Demonstrate(new[] { 1, 2, 2, 3 });
            Assert.That(frames.Last().Operations, Is.EqualTo(3));
            Assert.That(frames.Last().State.Moves, Is.Zero);
        }

        [Test]
        public void ChallengeSkipsOrderedKeysAndOnlyUndoesExactReverseMoves()
        {
            var sort = new InsertionSort(new[] { 5, 17, 15, 18 });
            Assert.That(sort.NextItem.Value, Is.EqualTo(15));
            Assert.That(sort.Move(2, InsertionSort.Temp), Is.EqualTo(InsertionMoveResult.Applied));
            Assert.That(sort.Move(0, 2), Is.EqualTo(InsertionMoveResult.Rejected));
            Assert.That(sort.Move(1, 2), Is.EqualTo(InsertionMoveResult.Applied));
            Assert.That(sort.Move(1, 1), Is.EqualTo(InsertionMoveResult.Undone));
            Assert.That(sort.Hole, Is.EqualTo(2));
            Assert.That(sort.Shifts, Is.Zero);
            Assert.That(sort.Move(1), Is.EqualTo(InsertionMoveResult.Applied));
            Assert.That(sort.Move(2), Is.EqualTo(InsertionMoveResult.Applied));
            Assert.That(sort.Finished, Is.True);
            Assert.That(sort.Moves, Is.EqualTo(3));
            Assert.That(sort.Items.Select(item => item.Value.Value), Is.EqualTo(new[] { 5, 15, 17, 18 }));
        }
    }
}

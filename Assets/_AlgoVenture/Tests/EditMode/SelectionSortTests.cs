using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SelectionSortTests
    {
        [Test]
        public void DemoTracksTheMinimumThroughEachScanWithoutChangingOperationCounts()
        {
            var frames = SelectionSort.Demonstrate(new[] { 8, 3, 6, 2, 5 });
            Assert.That(frames.Take(2).Select(frame => frame.Kind),
                Is.EqualTo(new[] { SelectionStepKind.Introduction, SelectionStepKind.RoundStart }));
            var scans = frames.Where(frame => frame.Kind == SelectionStepKind.Scan).Take(4).ToArray();
            Assert.That(scans.Select(frame => frame.ScanSlot), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(scans.Select(frame => frame.MinimumBefore), Is.EqualTo(new[] { 0, 1, 1, 3 }));
            Assert.That(scans.Select(frame => frame.MinimumAfter), Is.EqualTo(new[] { 1, 1, 3, 3 }));
            Assert.That(frames.Last().Comparisons, Is.EqualTo(10));
            Assert.That(frames.Last().Swaps, Is.EqualTo(3));
            Assert.That(frames.Last().Items.Select(item => item.Value), Is.EqualTo(new[] { 2, 3, 5, 6, 8 }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EitherDragDirectionSwapsTheMinimumAndRecordsTheSameSelection(bool reverse)
        {
            var sort = new SelectionSort(new[] { 1, 4, 3, 2 });
            Assert.That(sort.Place(1, 2), Is.EqualTo(SelectionPlacement.WrongMinimum));
            Assert.That(sort.Swaps, Is.Zero);
            Assert.That(sort.Place(reverse ? 1 : 3, reverse ? 3 : 1), Is.EqualTo(SelectionPlacement.Correct));
            Assert.That(sort.Items.Select(item => item.Value), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            var action = sort.CopyActions().Single();
            Assert.That(action.Action, Is.EqualTo("select"));
            Assert.That(action.Index, Is.EqualTo(3));
        }

        [Test]
        public void EqualValuesKeepTheCurrentCandidateAndTheRoundCanFinishWithoutASwap()
        {
            var frames = SelectionSort.Demonstrate(new[] { 2, 2, 5 });
            var equal = frames.First(frame => frame.Kind == SelectionStepKind.Scan);
            var choose = frames.First(frame => frame.Kind == SelectionStepKind.Choose);
            var place = frames.First(frame => frame.Kind == SelectionStepKind.Place);
            Assert.That(equal.MinimumAfter, Is.EqualTo(equal.MinimumBefore));
            Assert.That(choose.Left, Is.EqualTo(choose.Right));
            Assert.That(place.SettledCount, Is.EqualTo(1));
            Assert.That(frames.Last().Swaps, Is.Zero);
        }
    }
}

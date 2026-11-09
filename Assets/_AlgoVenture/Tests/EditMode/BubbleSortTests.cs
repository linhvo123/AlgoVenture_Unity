using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class BubbleSortTests
    {
        [Test]
        public void DemoMatchesWebSequenceAndKeepsEqualItemsStable()
        {
            var frames = BubbleSort.Demonstrate(new[] { 8, 3, 6, 2, 5 });
            Assert.That(frames.Count, Is.EqualTo(35));
            Assert.That(frames[1].Kind, Is.EqualTo(BubbleStepKind.Compare));
            Assert.That(frames[2].Kind, Is.EqualTo(BubbleStepKind.Explain));
            Assert.That(frames[3].Kind, Is.EqualTo(BubbleStepKind.Swap));
            Assert.That(frames.Last().Items.Select(item => item.Value), Is.EqualTo(new[] { 2, 3, 5, 6, 8 }));

            var duplicate = BubbleSort.Demonstrate(new[] { 2, -1, 2, -1 }).Last();
            Assert.That(duplicate.Items.Select(item => item.Id), Is.EqualTo(new[] { 1, 3, 0, 2 }));
        }

        [Test]
        public void ChallengeSkipsOrderedPairsAndLeavesStateUnchangedAfterAWrongMove()
        {
            var model = BubbleSort.Challenge(new[] { 3, 1, 2 });
            Assert.That(model.Move(0, 2), Is.EqualTo(BubbleMoveResult.Incorrect));
            Assert.That(model.Items.Select(item => item.Value), Is.EqualTo(new[] { 3, 1, 2 }));
            Assert.That(model.Move(0, 1), Is.EqualTo(BubbleMoveResult.Correct));
            Assert.That(model.Move(0, 2), Is.EqualTo(BubbleMoveResult.Correct));
            Assert.That(model.Finished, Is.True);
            Assert.That(model.Comparisons, Is.EqualTo(3));
            Assert.That(model.Steps, Is.EqualTo(3));
            Assert.That(model.PassesCompared, Is.EqualTo(2));
            Assert.That(model.Accuracy, Is.EqualTo(2d / 3d));
        }

        [Test]
        public void AlreadySortedInputCompletesWithoutAUserMove()
        {
            var model = BubbleSort.Challenge(new[] { -1, -1, 2 });
            Assert.That(model.Finished, Is.True);
            Assert.That(model.Comparisons, Is.EqualTo(2));
            Assert.That(model.Steps, Is.Zero);
            Assert.That(model.Accuracy, Is.EqualTo(1));
        }
    }
}

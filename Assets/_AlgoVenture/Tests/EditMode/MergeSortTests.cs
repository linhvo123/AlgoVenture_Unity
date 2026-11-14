using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class MergeSortTests
    {
        [Test]
        public void DemoShowsTheWebSequenceAndKeepsEqualValuesStable()
        {
            var frames = MergeSort.Demonstrate(new[] { 7, 4, 2, 1, 3, 6, 5 });
            Assert.That(frames.Count, Is.EqualTo(64));
            Assert.That(frames[1].Groups.Select(group => group.Count), Is.EqualTo(new[] { 3, 4 }));
            Assert.That(frames[4].Kind, Is.EqualTo(MergeFrameKind.Compare));
            Assert.That(frames[5].Kind, Is.EqualTo(MergeFrameKind.Direct));
            Assert.That(frames[6].Kind, Is.EqualTo(MergeFrameKind.Place));
            Assert.That(frames.Last().Output.Select(item => item.Value), Is.EqualTo(Enumerable.Range(1, 7)));
            var ties = MergeSort.Demonstrate(new[] { 2, -1, 2, -1 }).Last().Output;
            Assert.That(ties.Select(item => item.Id), Is.EqualTo(new[] { 1, 3, 0, 2 }));
        }

        [Test]
        public void SplitRequiresTheWholeLayerAndAllowsReturningATile()
        {
            var model = new MergeSort(new[] { 3, 1, 4, 2 });
            var root = model.Root;
            Assert.That(model.Place(0, root.Right.Id, 0), Is.EqualTo(MergeMove.Rejected));
            Assert.That(model.Place(0, root.Left.Id, 0), Is.EqualTo(MergeMove.Placed));
            Assert.That(model.Place(1, root.Left.Id, 0), Is.EqualTo(MergeMove.Ignored));
            Assert.That(model.Place(0, root.Left.Left.Id, 0), Is.EqualTo(MergeMove.Rejected));
            Assert.That(model.Place(0, root.Id, 0), Is.EqualTo(MergeMove.Undone));
            Assert.That(model.Moves, Is.Zero);
            Assert.That(model.Actions, Is.Empty);
            Assert.That(model.Split(root), Is.True);
            Assert.That(model.Split(root.Right), Is.True);
            Assert.That(model.Split(root.Left), Is.True);
            Assert.That(model.Phase, Is.EqualTo(MergePhase.Merge));
            Assert.That(root.Items, Is.Empty);
        }

        [Test]
        public void MergeRejectsLargerHeadsAndOnlyUndoesTheLastPlacement()
        {
            var model = new MergeSort(new[] { 3, 1, 4, 2 });
            while (model.Phase == MergePhase.Split) model.Split(model.Groups.First(model.CanSplit));
            var group = model.Root.Left;
            Assert.That(model.Place(0, group.Id, 0), Is.EqualTo(MergeMove.Rejected));
            Assert.That(model.Place(1, group.Id, 1), Is.EqualTo(MergeMove.Rejected));
            Assert.That(model.Place(1, group.Id, 0), Is.EqualTo(MergeMove.Placed));
            Assert.That(model.Place(0, group.Id, 1), Is.EqualTo(MergeMove.Placed));
            Assert.That(model.Place(1, group.Right.Id, 0), Is.EqualTo(MergeMove.Rejected));
            Assert.That(model.Place(0, group.Left.Id, 0), Is.EqualTo(MergeMove.Undone));
            Assert.That(model.Merged, Is.Zero);
            Assert.That(model.Actions.Where(action => action.Action == "merge").Select(action => action.Index),
                Is.EqualTo(new[] { 1 }));
            while (!model.Finished)
            {
                var target = model.Groups.Last(candidate => model.Expected(candidate).HasValue);
                var next = model.Expected(target).Value;
                Assert.That(model.Place(next.Id, target.Id, target.Items.Count), Is.EqualTo(MergeMove.Placed));
            }
            Assert.That(model.Root.Items.Select(item => item.Value), Is.EqualTo(new[] { 1, 2, 3, 4 }));
            Assert.That(model.Merged, Is.EqualTo(3));
            Assert.That(model.Actions.Count(action => action.Action == "split"), Is.EqualTo(8));
            Assert.That(model.Actions.Count(action => action.Action == "merge"), Is.EqualTo(8));
        }
    }
}

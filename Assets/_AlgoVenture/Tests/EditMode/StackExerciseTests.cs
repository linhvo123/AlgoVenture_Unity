using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class StackExerciseTests
    {
        [TestCase(4)]
        [TestCase(6)]
        [TestCase(8)]
        public void PushAndPopTraverseTheStackInOppositeOrders(int size)
        {
            var push = new CollectionExercise(CollectionOperation.Push, size);
            var pop = new CollectionExercise(CollectionOperation.Pop, size);
            for (int i = 0; i < size; i++)
            {
                Assert.That(pop.ReadIndex, Is.EqualTo(size - i - 1));
                pop.Apply(CollectionOperation.Pop);
                push.Apply(CollectionOperation.Push);
                Assert.That(push.ReadIndex, Is.EqualTo(i));
            }
            push.Apply(CollectionOperation.Push);
            pop.Apply(CollectionOperation.Pop);
            Assert.That(push.Count, Is.EqualTo(size));
            Assert.That(pop.Count, Is.Zero);
            Assert.That(push.Score, Is.EqualTo(size * 100));
            Assert.That(pop.Score, Is.EqualTo(size * 100));
        }

        [Test]
        public void PeekKeepsTheTopAndRejectsPopUntilRead()
        {
            var exercise = new CollectionExercise(CollectionOperation.Peek, 4);
            exercise.Apply(CollectionOperation.Pop);
            Assert.That(exercise.ReadIndex, Is.EqualTo(3));
            Assert.That(exercise.Mistakes, Is.EqualTo(1));
            Assert.That(exercise.Score, Is.Zero);
            exercise.Apply(CollectionOperation.Peek);
            exercise.Apply(CollectionOperation.Peek);
            Assert.That(exercise.ReadIndex, Is.EqualTo(3));
            Assert.That(exercise.Reads, Is.EqualTo(1));
            while (!exercise.Finished) exercise.Apply(exercise.NextDemoOperation);
            Assert.That(exercise.Count, Is.EqualTo(1));
            Assert.That(exercise.Reads, Is.EqualTo(4));
            Assert.That(exercise.Removed, Is.EqualTo(3));
            Assert.That(exercise.Score, Is.EqualTo(675));
        }
    }
}

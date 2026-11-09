using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class QueueExerciseTests
    {
        [TestCase(4)]
        [TestCase(6)]
        [TestCase(8)]
        public void EnqueueAddsAtRearAndDequeueRemovesFromFront(int size)
        {
            var enqueue = new CollectionExercise(CollectionOperation.Enqueue, size);
            var dequeue = new CollectionExercise(CollectionOperation.Dequeue, size);
            for (int i = 0; i < size; i++)
            {
                Assert.That(enqueue.CardIndex(CollectionOperation.Enqueue), Is.EqualTo(i));
                enqueue.Apply(CollectionOperation.Enqueue);
                Assert.That(enqueue.FirstIndex, Is.Zero);
                Assert.That(enqueue.LastIndex, Is.EqualTo(i));

                Assert.That(dequeue.CardIndex(CollectionOperation.Dequeue), Is.EqualTo(i));
                Assert.That(dequeue.LastIndex, Is.EqualTo(size - 1));
                dequeue.Apply(CollectionOperation.Dequeue);
                Assert.That(dequeue.ContainsCard(i), Is.False);
            }
            Assert.That(dequeue.FirstIndex, Is.EqualTo(-1));
            Assert.That(dequeue.LastIndex, Is.EqualTo(-1));
            enqueue.Apply(CollectionOperation.Enqueue);
            dequeue.Apply(CollectionOperation.Dequeue);
            Assert.That(enqueue.Score, Is.EqualTo(size * 100));
            Assert.That(dequeue.Score, Is.EqualTo(size * 100));
        }

        [TestCase(4)]
        [TestCase(6)]
        [TestCase(8)]
        public void PeekPreservesFrontAndKeepsTheLastCard(int size)
        {
            var peek = new CollectionExercise(CollectionOperation.PeekFront, size);
            peek.Apply(CollectionOperation.Dequeue);
            Assert.That(peek.Score, Is.Zero);
            Assert.That(peek.FirstIndex, Is.Zero);
            Assert.That(peek.Mistakes, Is.EqualTo(1));
            for (int i = 0; i < size; i++)
            {
                Assert.That(peek.NextDemoOperation, Is.EqualTo(CollectionOperation.PeekFront));
                peek.Apply(CollectionOperation.PeekFront);
                peek.Apply(CollectionOperation.PeekFront);
                Assert.That(peek.FirstIndex, Is.EqualTo(i));
                Assert.That(peek.Reads, Is.EqualTo(i + 1));
                if (!peek.Finished)
                {
                    Assert.That(peek.NextDemoOperation, Is.EqualTo(CollectionOperation.Dequeue));
                    peek.Apply(CollectionOperation.Dequeue);
                }
            }
            peek.Apply(CollectionOperation.Dequeue);
            Assert.That(peek.Count, Is.EqualTo(1));
            Assert.That(peek.FirstIndex, Is.EqualTo(size - 1));
            Assert.That(peek.Score, Is.EqualTo((2 * size - 1) * 100 - 25));
        }
    }
}

using System;
using System.IO;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ProgressServiceTests
    {
        private sealed class Store : IProgressStore
        {
            public ProgressSnapshot Data = new ProgressSnapshot();
            public bool FailSave;
            public ProgressSnapshot Load() => Data.Copy();
            public void Save(ProgressSnapshot snapshot)
            {
                if (FailSave) throw new IOException("disk unavailable");
                Data = snapshot.Copy();
            }
        }

        [Test]
        public void AWinIsPersistedOnceAndUnlocksItsDependants()
        {
            var store = new Store(); var progress = new ProgressService(store);
            Assert.That(progress.CanPlay(new[] { "linear" }), Is.False);
            Assert.That(progress.CompleteLesson("linear"), Is.True);
            Assert.That(progress.CompleteLesson("linear"), Is.False);
            Assert.That(progress.CompletedCount, Is.EqualTo(1));
            Assert.That(new ProgressService(store).CanPlay(new[] { "linear" }), Is.True);
        }

        [Test]
        public void FailedPersistenceDoesNotCommitOrPublishAWin()
        {
            var store = new Store { FailSave = true }; var progress = new ProgressService(store); int changes = 0;
            progress.Changed += () => changes++;
            Assert.Throws<IOException>(() => progress.CompleteLesson("linear"));
            Assert.That(progress.IsCompleted("linear"), Is.False);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void EveryPrerequisiteMustBeCompleted()
        {
            var progress = new ProgressService(new Store());
            progress.CompleteLesson("bubble");
            Assert.That(progress.CanPlay(new[] { "bubble", "selection" }), Is.False);
            progress.CompleteLesson("selection");
            Assert.That(progress.CanPlay(new[] { "bubble", "selection" }), Is.True);
        }

        [Test]
        public void GuestNameIsValidatedAndTrimmed()
        {
            var progress = new ProgressService(new Store());
            Assert.Throws<ArgumentException>(() => progress.SetGuestName(" "));
            progress.SetGuestName("  Nhà thám hiểm  ");
            Assert.That(progress.GuestName, Is.EqualTo("Nhà thám hiểm"));
        }

        [Test]
        public void BubbleProgressPersistsEachLevelButMarksTheLessonOnlyAfterHard()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            Assert.That(progress.NextBubbleLevel, Is.Zero);
            progress.CompleteBubbleLevel(0);
            Assert.That(new ProgressService(store).NextBubbleLevel, Is.EqualTo(1));
            progress.CompleteBubbleLevel(1);
            Assert.That(progress.IsCompleted("bubble"), Is.False);
            progress.CompleteBubbleLevel(2);
            progress.CompleteBubbleLevel(2);
            Assert.That(new ProgressService(store).CompletedCount, Is.EqualTo(1));
        }
    }
}

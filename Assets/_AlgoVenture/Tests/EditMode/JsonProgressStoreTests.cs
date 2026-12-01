using System;
using System.IO;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Persistence;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class JsonProgressStoreTests
    {
        private string _directory;
        private string _path;
        [SetUp] public void SetUp() { _directory = Path.Combine(Path.GetTempPath(), "AlgoVenture-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_directory); _path = Path.Combine(_directory, "progress.json"); }
        [TearDown] public void TearDown() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

        [Test]
        public void WrittenProfileAndProgressSurviveReload()
        {
            var service = new ProgressService(new JsonProgressStore(_path)); service.SetGuestName("Nguyễn An"); service.CompleteLesson("linear");
            var reloaded = new ProgressService(new JsonProgressStore(_path));
            Assert.That(reloaded.GuestName, Is.EqualTo("Nguyễn An")); Assert.That(reloaded.IsCompleted("linear"), Is.True);
        }

        [Test]
        public void CorruptedPrimaryUsesLastValidBackupAndPreservesEvidence()
        {
            var store = new JsonProgressStore(_path); store.Save(new ProgressSnapshot { guestName = "An" }); store.Save(new ProgressSnapshot { guestName = "Bình" });
            File.WriteAllText(_path, "broken JSON");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            Assert.That(store.Load().guestName, Is.EqualTo("An")); Assert.That(Directory.GetFiles(_directory, "*.corrupt-*").Length, Is.EqualTo(1));
        }

        [Test]
        public void FirstSaveAfterRecoveryPreservesBackupUntilTheNextValidSave()
        {
            var store = new JsonProgressStore(_path);
            store.Save(new ProgressSnapshot { guestName = "An" });
            store.Save(new ProgressSnapshot { guestName = "Binh" });
            File.WriteAllText(_path, "broken JSON");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");

            var progress = new ProgressService(store);
            progress.SetGuestName("Chi");
            Assert.That(File.ReadAllText(_path + ".bak"), Does.Contain("An"));

            progress.SetGuestName("Dung");
            File.WriteAllText(_path, "broken again");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            Assert.That(new JsonProgressStore(_path).Load().guestName, Is.EqualTo("Chi"));
        }

        [Test]
        public void FutureSchemaIsNotSilentlyResetOrOverwritten()
        {
            File.WriteAllText(_path, "{\"schemaVersion\":999,\"guestName\":\"An\",\"completedLessonIds\":[]}");
            Assert.Throws<NotSupportedException>(() => new JsonProgressStore(_path).Load());
            Assert.That(File.ReadAllText(_path), Does.Contain("999"));
        }

        [Test]
        public void ExistingSaveWithoutStackFieldsRetainsPreviousWins()
        {
            File.WriteAllText(_path, "{\"schemaVersion\":1,\"guestName\":\"An\",\"soundEnabled\":true,\"completedLessonIds\":[\"bubble\"]}");
            var store = new JsonProgressStore(_path);
            var progress = new ProgressService(store);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Pop), Is.Zero);
            progress.CompleteCollectionLevel(CollectionOperation.Pop, 0, true);
            var reloaded = new ProgressService(store);
            Assert.That(reloaded.IsCompleted("bubble"), Is.True);
            Assert.That(reloaded.NextCollectionLevel(CollectionOperation.Pop), Is.EqualTo(1));
        }

        [Test]
        public void ExistingStackSaveLoadsBeforeAnyQueueProgress()
        {
            File.WriteAllText(_path, "{\"schemaVersion\":1,\"guestName\":\"An\",\"stackLevels\":3,\"completedLessonIds\":[\"stack-push\"]}");
            var store = new JsonProgressStore(_path);
            var progress = new ProgressService(store);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Enqueue), Is.Zero);
            progress.CompleteCollectionLevel(CollectionOperation.Enqueue, 0, true);
            var reloaded = new ProgressService(store);
            Assert.That(reloaded.IsCollectionLevelCompleted(CollectionOperation.Push, 0), Is.True);
            Assert.That(reloaded.IsCollectionLevelCompleted(CollectionOperation.Push, 1), Is.True);
            Assert.That(reloaded.IsCollectionLevelCompleted(CollectionOperation.Push, 2), Is.True);
            Assert.That(reloaded.NextCollectionLevel(CollectionOperation.Enqueue), Is.EqualTo(1));
        }
    }
}

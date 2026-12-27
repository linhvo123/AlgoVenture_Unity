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
        public void BrokenFirstGuestSaveIsPreservedOnceAndDoesNotBlockStartup()
        {
            File.WriteAllText(_path, "broken");
            var store = new JsonProgressStore(_path, recoverGuest: true);
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var progress = new ProgressService(store);
            Assert.That(store.GuestSaveReset, Is.True);
            Assert.That(progress.GuestName, Is.Empty);
            Assert.That(File.Exists(_path), Is.False);
            Assert.That(store.Load().guestName, Is.Empty);
            Assert.That(store.GuestSaveReset, Is.False);
            var quarantined = Directory.GetFiles(_directory, "*.corrupt-*");
            Assert.That(quarantined, Has.Length.EqualTo(1));
            Assert.That(File.ReadAllText(quarantined[0]), Is.EqualTo("broken"));
            progress.SetGuestName("Bình");
            Assert.That(store.Load().guestName, Is.EqualTo("Bình"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BrokenGuestBackupWithoutValidPrimaryIsQuarantined(bool hasPrimary)
        {
            if (hasPrimary)
            {
                File.WriteAllText(_path, "broken");
                LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            }
            File.WriteAllText(_path + ".bak", "broken backup");
            var store = new JsonProgressStore(_path, recoverGuest: true);
            Assert.That(store.Load().guestName, Is.Empty);
            Assert.That(store.GuestSaveReset, Is.True);
            Assert.That(File.Exists(_path + ".bak"), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.corrupt-*"), Has.Length.EqualTo(hasPrimary ? 2 : 1));
        }

        [Test]
        public void ValidGuestBackupTakesPriorityOverStartingOver()
        {
            var store = new JsonProgressStore(_path, recoverGuest: true);
            store.Save(new ProgressSnapshot { guestName = "An" });
            store.Save(new ProgressSnapshot { guestName = "Chi" });
            File.WriteAllText(_path, "broken");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var progress = new ProgressService(store);
            Assert.That(progress.GuestName, Is.EqualTo("An"));
            Assert.That(store.GuestSaveReset, Is.False);
            progress.SetGuestName("Bình");
            Assert.That(File.ReadAllText(_path + ".bak"), Does.Contain("An"));
        }

        [Test]
        public void AccountRecoveryKeepsPendingFilesAndCanReapplyServerWins()
        {
            var pending = _path + ".gameplay.pending.json";
            File.WriteAllText(pending, "pending");
            File.WriteAllText(_path, "broken");
            File.WriteAllText(_path + ".bak", "broken backup");
            var store = new JsonProgressStore(_path, recoverAccount: true);
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var account = new ProgressService(store);
            Assert.That(account.LocalSaveReset, Is.True);
            account.ApplyServerCompletions(new[] { "selection" });
            Assert.That(new ProgressService(store).IsCompleted("selection"), Is.True);
            Assert.That(File.ReadAllText(pending), Is.EqualTo("pending"));
            Assert.That(Directory.GetFiles(_directory, "*.corrupt-*"), Has.Length.EqualTo(2));
        }

        [Test]
        public void BackupRecoveryCannotReopenATransferredGuestTrial()
        {
            var guest = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            guest.SetGuestName("An");
            var transferred = guest.StartGuestBubbleTrial();
            guest.CompleteBubbleLevel(0, stars: 3);
            guest.RetireGuestBubbleTrial(transferred);
            Assert.That(File.ReadAllText(_path + ".bak"), Does.Contain(transferred.ToString("D")));
            File.WriteAllText(_path, "broken");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var reopened = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            Assert.That(reopened.GuestName, Is.EqualTo("An"));
            Assert.That(reopened.GuestBubbleTrialForRegistration(), Is.Null);
            Assert.That(reopened.IsCompleted("bubble"), Is.False);
            var fresh = reopened.StartGuestBubbleTrial();
            Assert.That(fresh, Is.Not.EqualTo(transferred));
            reopened.CompleteBubbleLevel(0);
            Assert.That(new ProgressService(new JsonProgressStore(_path)).GuestBubbleTrialForRegistration().Id, Is.EqualTo(fresh));
        }

        [Test]
        public void FailedRetirementReceiptRetriesAfterStorageRecoversAndProtectsTheBackup()
        {
            var guest = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            var transferred = guest.StartGuestBubbleTrial();
            guest.CompleteBubbleLevel(0, stars: 3);
            string receipt = _path + ".retired-" + transferred.ToString("N");
            Directory.CreateDirectory(receipt);
            Directory.CreateDirectory(_path + ".tmp");

            var failure = Assert.Catch(() => guest.RetireGuestBubbleTrial(transferred));
            Assert.That(failure, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(guest.GuestBubbleTrialForRegistration(), Is.Null);
            Assert.That(File.ReadAllText(_path), Does.Contain(transferred.ToString("D")));

            Directory.Delete(receipt);
            Directory.Delete(_path + ".tmp");
            guest.RetireGuestBubbleTrial(transferred);
            Assert.That(File.Exists(receipt), Is.True);
            Assert.That(File.ReadAllText(_path + ".bak"), Does.Contain(transferred.ToString("D")));
            File.WriteAllText(_path, "broken");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var reopened = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            Assert.That(reopened.GuestBubbleTrialForRegistration(), Is.Null);
            Assert.That(reopened.IsCompleted("bubble"), Is.False);
        }

        [Test]
        public void ReceiptFailureAloneStillClearsThePrimaryAndRetriesBeforeTheNextGuestTrial()
        {
            var guest = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            var transferred = guest.StartGuestBubbleTrial();
            string receipt = _path + ".retired-" + transferred.ToString("N");
            Directory.CreateDirectory(receipt);
            guest.RetireGuestBubbleTrial(transferred);
            Assert.That(File.ReadAllText(_path + ".bak"), Does.Not.Contain(transferred.ToString("D")));
            var reopened = new ProgressService(new JsonProgressStore(_path, recoverGuest: true));
            Assert.That(reopened.GuestBubbleTrialForRegistration(), Is.Null);
            guest.SetGuestName("An");
            Assert.That(new ProgressService(new JsonProgressStore(_path)).GuestName, Is.EqualTo("An"));

            Directory.Delete(receipt);
            var fresh = guest.StartGuestBubbleTrial();
            Assert.That(File.Exists(receipt), Is.True);
            Assert.That(fresh, Is.Not.EqualTo(transferred));
            guest.CompleteBubbleLevel(0);
            guest.RetireGuestBubbleTrial(transferred);
            Assert.That(new ProgressService(new JsonProgressStore(_path)).GuestBubbleTrialForRegistration().Id, Is.EqualTo(fresh));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void NonpositiveAccountSchemaFallsBackToTheValidBackup(int version)
        {
            var store = new JsonProgressStore(_path, recoverAccount: true);
            store.Save(new ProgressSnapshot { guestName = "An" });
            store.Save(new ProgressSnapshot { guestName = "Bình" });
            File.WriteAllText(_path, "{\"schemaVersion\":" + version + ",\"guestName\":\"Bình\",\"completedLessonIds\":[]}");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var progress = new ProgressService(store);
            Assert.That(progress.GuestName, Is.EqualTo("An"));
            Assert.That(progress.LocalSaveReset, Is.False);
            Assert.That(File.Exists(_path), Is.False);
            Assert.That(Directory.GetFiles(_directory, "*.corrupt-*"), Has.Length.EqualTo(1));
        }

        [Test]
        public void NonpositivePrimaryAndBackupSchemasAllowServerRestoreWithoutTouchingUploads()
        {
            File.WriteAllText(_path, "{\"schemaVersion\":0}");
            File.WriteAllText(_path + ".bak", "{\"schemaVersion\":-1}");
            var pending = _path + ".gameplay.pending.json";
            File.WriteAllText(pending, "pending");
            LogAssert.Expect(LogType.Warning, "Local progress was invalid. Attempting backup recovery.");
            var store = new JsonProgressStore(_path, recoverAccount: true);
            var progress = new ProgressService(store);
            Assert.That(progress.LocalSaveReset, Is.True);
            progress.ApplyServerCompletions(new[] { "selection" });
            Assert.That(new ProgressService(store).IsCompleted("selection"), Is.True);
            Assert.That(Directory.GetFiles(_directory, "*.corrupt-*"), Has.Length.EqualTo(2));
            Assert.That(File.ReadAllText(pending), Is.EqualTo("pending"));
        }

        [Test]
        public void FutureSchemaIsNotSilentlyResetOrOverwritten()
        {
            File.WriteAllText(_path, "{\"schemaVersion\":999,\"guestName\":\"An\",\"completedLessonIds\":[]}");
            Assert.Throws<NotSupportedException>(() => new JsonProgressStore(_path).Load());
            Assert.Throws<NotSupportedException>(() => new JsonProgressStore(_path, recoverGuest: true).Load());
            Assert.Throws<NotSupportedException>(() => new JsonProgressStore(_path, recoverAccount: true).Load());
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

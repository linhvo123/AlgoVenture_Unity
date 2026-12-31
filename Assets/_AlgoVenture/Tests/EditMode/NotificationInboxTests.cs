using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class NotificationInboxTests
    {
        [Test]
        public void OpeningMarksVisibleItemsAndReloadRestoresTheirSeenState()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("learner");
            Assert.That(inbox.Update(new[] { "one", "two" }, false, true), Is.EqualTo((2, false, false)));
            Assert.That(inbox.Update(new[] { "one", "two" }, true, true), Is.EqualTo((0, false, true)));
            var reopened = new NotificationInbox();
            reopened.SetOwner("learner", inbox.Seen.ToArray());
            Assert.That(reopened.Update(new[] { "one", "two" }, false, true), Is.EqualTo((0, false, false)));
        }

        [Test]
        public void AnnouncesOnlyNewItemsAfterAReadySnapshot()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("learner");
            Assert.That(inbox.Update(new[] { "old" }, false, false), Is.EqualTo((1, false, false)));
            Assert.That(inbox.Update(new[] { "old" }, false, true), Is.EqualTo((1, false, false)));
            Assert.That(inbox.Update(new[] { "old", "new", "another", "new" }, false, true), Is.EqualTo((3, true, false)));
            Assert.That(inbox.Update(new[] { "old" }, false, true), Is.EqualTo((1, false, false)));
            Assert.That(inbox.Update(new[] { "old", "another" }, false, true), Is.EqualTo((2, false, false)));
            Assert.That(inbox.Update(new[] { "old", "another", "while-open" }, true, true), Is.EqualTo((0, true, true)));
            Assert.That(inbox.Update(new[] { "old", "another", "while-open" }, false, true), Is.EqualTo((0, false, false)));
        }

        [Test]
        public void OpeningBellDoesNotMarkClassroomEventsUntilOneIsConfirmed()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("first");
            var one = new GameNotification { Id = "1", Kind = "QUIZ_COMPLETED", AssignmentId = "q", ClassroomId = "c" };
            var two = new GameNotification { Id = "2", Kind = "WORK_CLOSED", AssignmentId = "q", ClassroomId = "c" };
            var keys = new[] { NotificationInbox.Key(one), NotificationInbox.Key(two) };
            Assert.AreEqual(2, inbox.Update(keys, true, true).Unread);
            inbox.ConfirmRead(one);
            Assert.AreEqual(1, inbox.Update(keys, true, true).Unread);
            Assert.IsFalse(two.Read);
            inbox.SetOwner("second");
            Assert.AreEqual(2, inbox.Update(keys, false, true).Unread);
        }

        [Test]
        public void PendingReadsAreAccountScopedAndLateSnapshotsCannotUndoAConfirmation()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("first");
            var item = new GameNotification { Id = "42", Kind = "MAINTENANCE" };
            inbox.QueueRead(item.Id);
            inbox.ApplyServerRead(item);
            Assert.That(item.Read, Is.False);
            Assert.That(inbox.IsPending(item.Id), Is.True);
            inbox.ConfirmRead(item);
            var stale = new GameNotification { Id = "42", Kind = "MAINTENANCE" };
            inbox.ApplyServerRead(stale);
            Assert.That(stale.Read, Is.True);
            Assert.That(inbox.HasPendingReads, Is.False);
            inbox.QueueRead("99");
            inbox.SetOwner("second");
            Assert.That(inbox.HasPendingReads, Is.False);
            stale.Read = false;
            inbox.ApplyServerRead(stale);
            Assert.That(stale.Read, Is.False);
        }

        [Test]
        public void PersistentMapCompletionNeedsAnExplicitReadAndNeverOpensAClass()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("learner");
            var item = new GameNotification { Id = "42", Kind = "MAP_COMPLETED", LessonId = "bubble" };
            Assert.That(item.IsSupported && item.IsClassroomEvent && item.IsCompleted && item.IsMap, Is.True);
            Assert.That(item.MarkReadOnly, Is.True);
            var keys = new[] { NotificationInbox.Key(item) };
            Assert.That(keys[0], Is.EqualTo("notice:42"));
            Assert.That(inbox.Update(keys, true, true).Unread, Is.EqualTo(1));
            inbox.ConfirmRead(item);
            Assert.That(item.Read, Is.True);
            Assert.That(inbox.Update(keys, false, true).Unread, Is.Zero);
            Assert.That(new GameNotification { Kind = "QUIZ_COMPLETED" }.MarkReadOnly, Is.False);
        }

        [TestCase(null, "bubble", null, null)]
        [TestCase("42", null, null, null)]
        [TestCase("42", "bubble", "class", null)]
        [TestCase("42", "bubble", null, "work")]
        [TestCase("42", "bubble", "class", "work")]
        public void MapCompletionRequiresAnIdAndLessonAndNoClassOrAssignment(string id, string lesson, string room, string work)
        {
            Assert.That(new GameNotification { Id = id, Kind = "MAP_COMPLETED", LessonId = lesson,
                ClassroomId = room, AssignmentId = work }.IsSupported, Is.False);
        }

        [Test]
        public void SwitchingAccountsResetsUnreadAndSoundBaseline()
        {
            var inbox = new NotificationInbox();
            inbox.SetOwner("first", new[] { "existing" });
            Assert.That(inbox.Update(new[] { "existing" }, false, true), Is.EqualTo((0, false, false)));
            inbox.SetOwner("second");
            Assert.That(inbox.Update(new[] { "existing", "second-account" }, false, true), Is.EqualTo((2, false, false)));
        }

        [Test]
        public void AnnouncesEachAiRecommendationOncePerAccount()
        {
            var inbox = new NotificationInbox();
            Assert.That(inbox.ObserveAi("learner", "ai-recommendation"), Is.True);
            inbox.SetOwner("learner");
            Assert.That(inbox.ObserveAi("learner", "ai-recommendation"), Is.False);
            Assert.That(inbox.ObserveAi("another-learner", "ai-recommendation"), Is.True);
            Assert.That(inbox.ObserveAi("learner", null), Is.False);
        }

        [Test]
        public void KeepsClassroomRetriesDistinctAndSharesMapAttemptWithAdvice()
        {
            var timeout = new GameNotification { AssignmentId = "assignment", LessonId = "bubble", Kind = "lesson_timed_out" };
            timeout.AttemptId = "first";
            string first = NotificationInbox.Key(timeout);
            timeout.AttemptId = "second";
            Assert.That(NotificationInbox.Key(timeout), Is.Not.EqualTo(first));
            Assert.That(NotificationInbox.Key(new GameNotification { Kind = "map_completed", AttemptId = "ABC" }),
                Is.EqualTo(NotificationInbox.AttemptKey("abc")));
        }
    }
}

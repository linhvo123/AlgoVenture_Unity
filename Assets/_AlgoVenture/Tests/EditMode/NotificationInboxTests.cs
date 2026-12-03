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

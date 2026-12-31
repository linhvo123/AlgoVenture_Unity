using System;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AccountRefreshPolicyTests
    {
        [Test]
        public void VerificationUsesCalibratedServerTimeOnFastAndSlowDevices()
        {
            var service = new GameAccountService("http://127.0.0.1:1", System.IO.Path.GetTempPath());
            var challenge = new EmailChallenge { RegistrationId = Guid.NewGuid(), MaskedEmail = "a***@example.test" };
            service.Clock.Calibrate(DateTimeOffset.UtcNow.AddMinutes(-6), true);
            challenge.ExpiresAt = service.ServerNow.AddMinutes(5);
            Assert.That(challenge.ExpiresAt, Is.GreaterThan(AccountRefreshPolicy.NowFor(service)));
            Assert.That(service.Verification.ValidateChallenge(challenge), Is.SameAs(challenge));
            service.Clock.Calibrate(DateTimeOffset.UtcNow.AddMinutes(6), true);
            challenge.ExpiresAt = service.ServerNow.AddMinutes(-1);
            Assert.That(challenge.ExpiresAt, Is.LessThan(AccountRefreshPolicy.NowFor(service)));
            Assert.Throws<GameServiceException>(() => service.Verification.ValidateChallenge(challenge));
        }

        [Test]
        public void ExpirationFollowsElapsedTimeAndPreciseSamplesOverrideHttpDates()
        {
            var elapsed = TimeSpan.Zero;
            var clock = new ServerClock(() => elapsed);
            var sample = DateTimeOffset.UtcNow.AddDays(-2);
            clock.Calibrate(sample.AddHours(-1), false);
            Assert.That(clock.Now, Is.InRange(sample.AddHours(-1), sample.AddMinutes(-59)));
            clock.Calibrate(sample, true);
            clock.Calibrate(sample.AddDays(4), false);
            Assert.That(clock.Now, Is.InRange(sample, sample.AddSeconds(10)));
            // Simulate five elapsed minutes without changing the system clock or waiting.
            elapsed += TimeSpan.FromMinutes(5);
            Assert.That(clock.Now, Is.InRange(sample.AddMinutes(5), sample.AddMinutes(6)));
        }

        [Test]
        public void DelayedQuizResponsesCannotReopenAnExpiredTimer()
        {
            var elapsed = TimeSpan.Zero;
            var clock = new ServerClock(() => elapsed);
            var deadline = new DateTimeOffset(2027, 1, 15, 22, 0, 0, TimeSpan.FromHours(7));
            clock.Calibrate(deadline.AddSeconds(-5), true);
            elapsed += TimeSpan.FromSeconds(7);
            clock.Calibrate(deadline.AddSeconds(-5), true);
            Assert.AreEqual(deadline.AddSeconds(2), clock.Now);
            elapsed += TimeSpan.FromSeconds(1);
            Assert.AreEqual(deadline.AddSeconds(3), clock.Now);
            clock.Calibrate(deadline.AddSeconds(4), true);
            Assert.AreEqual(deadline.AddSeconds(4), clock.Now);
        }

        [TestCase(0f, 50f, 15f)]
        [TestCase(.5f, 60f, 22.5f)]
        [TestCase(1f, 70f, 30f)]
        public void SeparateSchedules(float sample, float status, float assignment)
        {
            var now = DateTimeOffset.UtcNow;
            Assert.AreEqual(1.5f * sample, AccountRefreshPolicy.StartupDelay(sample));
            Assert.AreEqual(status, AccountRefreshPolicy.StatusInterval(sample));
            Assert.AreEqual(status * 2, AccountRefreshPolicy.StatusInterval(sample, 1));
            Assert.AreEqual(status * 4, AccountRefreshPolicy.StatusInterval(sample, 100));
            Assert.AreEqual(assignment, AccountRefreshPolicy.AssignmentInterval(null, now, sample));
            Assert.AreEqual(assignment, AccountRefreshPolicy.AssignmentInterval(now.AddSeconds(-1), now, sample));
            Assert.AreEqual(.5f, AccountRefreshPolicy.AssignmentInterval(now.AddMilliseconds(500), now, sample));
        }

        [Test]
        public void OnlyReuseARecentAuthenticatedOpeningWithCurrentConfiguration()
        {
            var now = DateTimeOffset.UtcNow;
            var config = new AccountVersions { FeaturesVersion = 42 };
            var opened = new AccountVersions { ServerTime = now, FeaturesVersion = 42, ProgressVersion = 8 };
            Assert.IsTrue(AccountRefreshPolicy.CanReuseOpeningCheck(config, opened, now));
            Assert.IsTrue(AccountRefreshPolicy.CanReuseOpeningCheck(config, opened, now.AddSeconds(2)));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(config, opened, now.AddMilliseconds(2001)));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(config, opened, now.AddSeconds(-1)));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(null, opened, now));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(config, null, now));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(config, config, now));
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(new AccountVersions(), opened, now));
            var current = new AccountVersions { FeaturesVersion = 42, ProgressVersion = 9 };
            Assert.AreEqual(AccountChanges.Progress, AccountRefreshPolicy.Compare(opened, current, true));
            config.Maintenance = opened.Maintenance = true;
            Assert.IsFalse(AccountRefreshPolicy.CanReuseOpeningCheck(config, opened, now));
        }

        [Test]
        public void RetryConnectionFailureOnceWithoutTightLoopOnRejection()
        {
            Assert.AreEqual(2f, AccountRefreshPolicy.RetryInterval(0f, 1, 0));
            Assert.AreEqual(5f, AccountRefreshPolicy.RetryInterval(1f, 1, 504));
            Assert.GreaterOrEqual(AccountRefreshPolicy.RetryInterval(0f, 2, 0), 100f);
            Assert.GreaterOrEqual(AccountRefreshPolicy.RetryInterval(0f, 1, 429), 100f);
            Assert.GreaterOrEqual(AccountRefreshPolicy.RetryInterval(0f, 1, 403), 100f);
        }

        [Test]
        public void StableSnapshotDoesNotCauseAnyOtherDownload()
        {
            var versions = new AccountVersions { ProgressVersion = 3, NotificationsVersion = 1L << 33 };
            Assert.AreEqual(AccountChanges.None, AccountRefreshPolicy.Compare(versions, versions, true));
            Assert.AreEqual(AccountChanges.None, AccountRefreshPolicy.Compare(versions, versions, false));
        }

        [Test]
        public void ImprovedOfficialGradeRefreshesTheClassWithoutASecondCompletionNotice()
        {
            var old = new AccountVersions { ProgressVersion = 15, NotificationsVersion = 7, ClassroomsVersion = 34359738370L };
            var next = new AccountVersions { ProgressVersion = 16, NotificationsVersion = 7, ClassroomsVersion = 38654705666L };
            Assert.AreEqual(AccountChanges.Progress | AccountChanges.Classrooms, AccountRefreshPolicy.Compare(old, next, true));
        }

        [Test]
        public void ChangingMembershipCanLowerTokensWithoutAffectingGameState()
        {
            var old = new AccountVersions { NotificationsVersion = 1L << 34, ClassroomsVersion = 2000 };
            var current = new AccountVersions { NotificationsVersion = 1L << 33, ClassroomsVersion = 15 };
            Assert.AreEqual(AccountChanges.Notifications | AccountChanges.Classrooms,
                AccountRefreshPolicy.Compare(old, current, true));
            Assert.AreEqual(AccountChanges.None, AccountRefreshPolicy.Compare(old, current, false));
        }

        [Test]
        public void ConfigurationAndStateInvalidationAreScoped()
        {
            var old = new AccountVersions();
            Assert.AreEqual(AccountChanges.Settings,
                AccountRefreshPolicy.Compare(old, new AccountVersions { Maintenance = true }, true));
            Assert.AreEqual(AccountChanges.Settings | AccountChanges.Progress,
                AccountRefreshPolicy.Compare(old, new AccountVersions { AchievementsVersion = 1 }, true));
            Assert.AreEqual(AccountChanges.Features | AccountChanges.Progress,
                AccountRefreshPolicy.Compare(old, new AccountVersions { FeaturesVersion = 1 }, true));
            Assert.AreEqual(AccountChanges.Progress | AccountChanges.Rules | AccountChanges.Notifications | AccountChanges.Classrooms,
                AccountRefreshPolicy.Compare(old, new AccountVersions { LessonRulesVersion = 1 }, true));
            Assert.AreEqual(AccountChanges.Progress,
                AccountRefreshPolicy.Compare(old, new AccountVersions { ProgressVersion = 2 }, true));
        }

        [Test]
        public void MissingBaselineRefreshesPublicDataAndOnlySignedInPlayersNeedPersonalData()
        {
            const AccountChanges shared = AccountChanges.Settings | AccountChanges.Features | AccountChanges.Rules;
            Assert.AreEqual(shared, AccountRefreshPolicy.Compare(null, null, false));
            Assert.AreEqual(shared | AccountChanges.Progress | AccountChanges.Notifications | AccountChanges.Classrooms,
                AccountRefreshPolicy.Compare(new AccountVersions(), null, true));
        }
    }
}

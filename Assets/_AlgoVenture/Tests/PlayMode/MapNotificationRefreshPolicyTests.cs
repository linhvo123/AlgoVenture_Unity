using System;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class MapNotificationRefreshPolicyTests
    {
        [Test]
        public void MapOnlyFeedWaitsForAnyRevisionChange()
        {
            var policy = new MapNotificationRefreshPolicy();
            Assert.That(policy.RefreshDue(0, 0), Is.True);
            policy.Schedule(5, 10f, false, new[] { new GameNotification { Kind = "map_completed" } });
            Assert.That(policy.RefreshDue(5, 10000f), Is.False);
            Assert.That(policy.RefreshDue(4, 10f), Is.True);
            Assert.That(policy.RefreshDue(6, 10f), Is.True);
        }

        [TestCase(true, true, 60f)]
        [TestCase(true, false, 60f)]
        [TestCase(false, true, 300f)]
        public void CheckAtDeadlineOrSoonerWhenRevisionChanges(bool failed, bool assignment, float delay)
        {
            var policy = new MapNotificationRefreshPolicy();
            var feed = assignment ? new[] { new GameNotification { AssignmentId = "one" } } : Array.Empty<GameNotification>();
            policy.Schedule(3, 50, failed, feed);
            Assert.That(policy.RefreshDue(3, 50f + delay - .01f), Is.False);
            Assert.That(policy.RefreshDue(3, 50f + delay), Is.True);
            Assert.That(policy.RefreshDue(2, 51f), Is.True);
        }

        [Test]
        public void SuggestionExpiresAtTwoMinutesOrWhenTheInputChanges()
        {
            var policy = new MapNotificationRefreshPolicy();
            Assert.That(policy.CanReuseSuggestion(true, 0, 0), Is.False);
            policy.CacheSuggestion(8, 10);
            Assert.That(policy.CanReuseSuggestion(true, 8, 129.99f), Is.True);
            Assert.That(policy.CanReuseSuggestion(true, 8, 130f), Is.False);
            Assert.That(policy.CanReuseSuggestion(true, 7, 11f), Is.False);
            Assert.That(policy.CanReuseSuggestion(false, 8, 11f), Is.False);
            policy.InvalidateSuggestion();
            Assert.That(policy.CanReuseSuggestion(true, 8, 11f), Is.False);
        }
    }
}

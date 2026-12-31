using System;

namespace AlgoVenture.Core
{
    public interface IAccountRevisions
    {
        int NotificationRevision { get; }
        int ClassroomRevision { get; }
        DateTimeOffset ServerNow { get; }
        bool InForeground { get; }
    }

    public sealed class AccountVersions
    {
        public DateTimeOffset ServerTime { get; set; }
        public bool Maintenance { get; set; }
        public long SettingsVersion { get; set; }
        public long FeaturesVersion { get; set; }
        public long LessonRulesVersion { get; set; }
        public long AchievementsVersion { get; set; }
        public long ProgressVersion { get; set; }
        public long NotificationsVersion { get; set; }
        public long ClassroomsVersion { get; set; }
    }

    [Flags]
    public enum AccountChanges
    {
        None = 0, Settings = 1, Features = 2, Rules = 4, Progress = 8, Notifications = 16, Classrooms = 32
    }

    public static class AccountRefreshPolicy
    {
        public static DateTimeOffset NowFor(object account) =>
            (account as IAccountRevisions)?.ServerNow ?? DateTimeOffset.UtcNow;

        // The caller supplies a uniform sample in [0,1]. Do not change the game's random seed.
        public static float StartupDelay(float sample) => 1.5f * sample;

        // A sign-in samples versions before reading the snapshot. Keep that baseline
        // so the next poll still detects edits made concurrently with the read.
        public static bool CanReuseOpeningCheck(AccountVersions configuration, AccountVersions opened, DateTimeOffset now)
        {
            if (opened == null || opened.Maintenance || opened.ProgressVersion == 0) return false;
            var age = now - opened.ServerTime;
            return age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(2) &&
                Compare(configuration, opened, false) == AccountChanges.None;
        }

        public static float StatusInterval(float sample, int failures = 0) =>
            (50f + 20f * sample) * (failures <= 0 ? 1 : failures == 1 ? 2 : 4);

        public static float RetryInterval(float sample, int failures, long statusCode) =>
            failures == 1 && statusCode is 0 or 408 or 502 or 504
                ? 2f + 3f * sample
                : StatusInterval(sample, failures);

        public static float AssignmentInterval(DateTimeOffset? cutoff, DateTimeOffset now, float sample)
        {
            float seconds = 15f + 15f * sample;
            if (!cutoff.HasValue || cutoff.Value <= now) return seconds;
            // Recheck shortly before the cutoff in case INS has extended the assignment.
            double remaining = (cutoff.Value - now).TotalSeconds;
            return (float)Math.Min(seconds, remaining > 3 ? remaining - 2 : remaining);
        }

        // Versions are opaque. Check for inequality even if the new value is smaller.
        public static AccountChanges Compare(AccountVersions before, AccountVersions after, bool signedIn)
        {
            if (before == null || after == null)
            {
                const AccountChanges shared = AccountChanges.Settings | AccountChanges.Features | AccountChanges.Rules;
                return signedIn ? shared | AccountChanges.Progress | AccountChanges.Notifications | AccountChanges.Classrooms : shared;
            }
            bool awards = before.AchievementsVersion != after.AchievementsVersion;
            bool rules = before.LessonRulesVersion != after.LessonRulesVersion;
            bool features = before.FeaturesVersion != after.FeaturesVersion;
            var changes = AccountChanges.None;
            if (awards || before.SettingsVersion != after.SettingsVersion || before.Maintenance != after.Maintenance)
                changes |= AccountChanges.Settings;
            if (features) changes |= AccountChanges.Features;
            if (rules) changes |= AccountChanges.Rules;
            if (!signedIn) return changes;
            if (rules || awards || features || before.ProgressVersion != after.ProgressVersion)
                changes |= AccountChanges.Progress;
            if (rules || before.NotificationsVersion != after.NotificationsVersion)
                changes |= AccountChanges.Notifications;
            if (rules || before.ClassroomsVersion != after.ClassroomsVersion)
                changes |= AccountChanges.Classrooms;
            return changes;
        }
    }
}

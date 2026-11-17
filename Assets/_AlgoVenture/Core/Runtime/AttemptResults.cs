using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum AttemptSyncState { Unknown, LocalPending, Syncing, Confirmed, Rejected, RetryRequired }

    public sealed class OfficialAttemptScore
    {
        public string ClientAttemptId { get; set; }
        public long ConfigurationVersion { get; set; }
        public int ValidMoves { get; set; }
        public int VerifiedErrors { get; set; }
        public int? Score { get; set; }
        public int Stars { get; set; }
    }

    public sealed class EarnedAchievement
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Icon { get; set; }
    }

    public sealed class ServerAttemptResult
    {
        public string ClientAttemptId { get; set; }
        public string LessonId { get; set; }
        public string Status { get; set; }
        public OfficialAttemptScore AttemptScore { get; set; }
        public EarnedAchievement[] NewAchievements { get; set; }
    }

    public interface IAttemptResults
    {
        IReadOnlyList<EarnedAchievement> Achievements { get; }
        ServerAttemptResult RecentResult { get; }
        ServerAttemptResult ResultFor(Guid attemptId);
        AttemptSyncState SyncStateFor(Guid attemptId);
        string TakeAchievementNotice();
    }
}

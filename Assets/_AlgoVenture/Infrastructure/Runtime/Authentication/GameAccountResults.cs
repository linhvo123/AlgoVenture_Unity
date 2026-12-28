using System;
using System.Collections.Generic;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAttemptResults
    {
        public event Action<string> AchievementEarned;
        public IReadOnlyList<EarnedAchievement> Achievements => _results.Achievements;
        public ServerAttemptResult RecentResult => _results.RecentResult;
        public ServerAttemptResult ResultFor(Guid attemptId) => _results.ResultFor(attemptId);
        public AttemptSyncState SyncStateFor(Guid attemptId) => _results.SyncStateFor(_directory, attemptId);
        public bool IsAssignmentAttemptAccepted(Guid attemptId) => _results.IsAssignmentAttemptAccepted(attemptId);
    }
}

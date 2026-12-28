using System;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal static class ChallengeTimeLimits
    {
        internal static bool ValidStages(int[] limits) => limits == null ||
            limits.Length == 3 && Array.TrueForAll(limits, limit => limit is >= 10 and <= 86400);
    }
}

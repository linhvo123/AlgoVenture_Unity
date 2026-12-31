using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class TreeWorkChallenge
    {
        public int ElapsedSinceIssueMs { get; set; }
        public string ClientAttemptId { get; set; }
        public TreeWorkRound[] Rounds { get; set; }
        public int TimeLimitSeconds { get; set; }
        public int[] StageTimeLimits { get; set; }
        public int ClassroomStage { get; set; }
    }

    public sealed class TreeWorkRound
    {
        public Dictionary<int, int> Nodes { get; set; }
        public int[] Tasks { get; set; }
        public int[] LayoutSlots { get; set; }
    }
}

using System;

namespace AlgoVenture.Core
{
    public sealed class LessonChallenge
    {
        public const int ManualTreeActionVersion = 1;

        public bool? FlexibleWithinLevel { get; set; }
        public int TreeActionVersion { get; set; }
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public int[] Supply { get; set; }
        public IssuedGraphBoard Graph { get; set; }
        public int Target { get; set; }
        public string Difficulty { get; set; }
        public int TimeLimitSeconds { get; set; }
        public int ElapsedSinceIssueMs { get; set; }
        public int[] StageTimeLimits { get; set; }
        public TreeChallengeRound[] Rounds { get; set; }
        public MatrixChallengeBoard[] Boards { get; set; }
        public int MapStage { get; set; }
        public int ClassroomStage { get; set; }
        public int PreviousValidMoves { get; set; }
        public int PreviousErrors { get; set; }
        public Guid AttemptId => Guid.Parse(ClientAttemptId);

        public static int LevelOr(LessonChallenge challenge, int fallback) => challenge == null ? fallback :
            challenge.Difficulty switch { "easy" => 0, "medium" => 1, _ => 2 };

        public static int TimeLimitOr(LessonChallenge challenge, Func<int> fallback) =>
            challenge?.TimeLimitSeconds > 0 ? challenge.TimeLimitSeconds : fallback();

        public int TimeLimitForStage(int stage) => StageTimeLimits == null ? TimeLimitSeconds : StageTimeLimits[stage];
    }

    public sealed class TreeChallengeRound
    {
        public System.Collections.Generic.Dictionary<int, int> Nodes { get; set; }
        public int[] Tasks { get; set; }
        public int[] LayoutSlots { get; set; }
        public string Order { get; set; }
    }
}

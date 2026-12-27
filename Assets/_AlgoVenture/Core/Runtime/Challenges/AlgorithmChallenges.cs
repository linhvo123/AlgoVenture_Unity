namespace AlgoVenture.Core
{
    public sealed class BubbleChallenge
    {
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int? TimeLimitSeconds { get; set; }
        public int ElapsedSinceIssueMs { get; set; }
    }

    public sealed class SearchChallenge
    {
        public int ElapsedSinceIssueMs { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public int Target { get; set; }
        public int TimeLimitSeconds { get; set; }
        public string Difficulty { get; set; }
    }

    public sealed class CollectionChallenge
    {
        public int ElapsedSinceIssueMs { get; set; }
        public int CollectionRulesVersion { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string SortOrder { get; set; }
        public string Difficulty { get; set; } = "hard";
        public int TimeLimitSeconds { get; set; } = 300;
    }

    public sealed class SortChallenge
    {
        public int ElapsedSinceIssueMs { get; set; }
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int TimeLimitSeconds { get; set; }
    }
}

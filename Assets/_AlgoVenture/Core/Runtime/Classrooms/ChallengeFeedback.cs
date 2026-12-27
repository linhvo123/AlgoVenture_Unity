namespace AlgoVenture.Core
{
    public sealed class ChallengeSetFeedback
    {
        public int CompletedLessons { get; set; }
        public int TotalLessons { get; set; }
        public string[] CompletedLessonIds { get; set; }
        public ChallengeLessonFeedback[] Lessons { get; set; }
    }

    public sealed class ChallengeLessonFeedback
    {
        public string LessonId { get; set; }
        public string Difficulty { get; set; }
        public int CorrectFirstResponses { get; set; }
        public int IncorrectFirstResponses { get; set; }
        public int TimedOutStages { get; set; }
        public bool NeedsReview => IncorrectFirstResponses > 0 || TimedOutStages > 0;
    }
}

namespace AlgoVenture.Core
{
    public sealed class NextPlaySuggestion
    {
        public string LessonId { get; set; }
        public int Level { get; set; }
        public string ReasonCode { get; set; }
        public string ExerciseId { get; set; }
        public string ModelVersion { get; set; }
        public double? PredictedCorrectness { get; set; }
        public CandidateScore[] CandidateScores { get; set; }
        public BubbleReplay BubbleReplay { get; set; }

        public sealed class CandidateScore
        {
            public string ExerciseId { get; set; }
            public double PredictedCorrectness { get; set; }
        }
    }
}

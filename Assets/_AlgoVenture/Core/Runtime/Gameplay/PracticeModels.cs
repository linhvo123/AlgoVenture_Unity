namespace AlgoVenture.Core
{
    public sealed class PracticeExercise
    {
        public string CandidateKind { get; set; }
        public int Stage { get; set; }
        public Newtonsoft.Json.Linq.JToken InputSnapshot { get; set; }
        public GameplayAction[] AcceptedActions { get; set; }
        public string InputProvenance { get; set; }
        public bool InputVerified { get; set; }
        public string Id { get; set; }
        public int Version { get; set; }
        public string LessonId { get; set; }
        public string KcId { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Difficulty { get; set; }
        public int[] Input { get; set; }
        public string QuestionId { get; set; }
    }

    public sealed class PracticeRecommendation
    {
        public string LessonId { get; set; }
        public string CandidateKind { get; set; }
        public string EncodingVersion { get; set; }
        public bool TestOnly { get; set; }
        public string Id { get; set; }
        public string Status { get; set; }
        public string ExerciseId { get; set; }
        public double? PredictedCorrectness { get; set; }
        public string ModelVersion { get; set; }
        public string ModelArchitecture { get; set; }
        public bool Experimental { get; set; }
        public bool QualityValidated { get; set; }
        public string DeploymentPurpose { get; set; }
        public string PolicyVersion { get; set; }
        public string ReasonCode { get; set; }
        public string PredictionTarget { get; set; }
        public int? HistoryUsed { get; set; }
        public int? HistorySkipped { get; set; }
    }
}

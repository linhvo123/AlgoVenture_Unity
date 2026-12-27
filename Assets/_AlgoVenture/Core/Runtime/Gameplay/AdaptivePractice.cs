using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IKnowledgeState
    {
        Task<KnowledgeState> LoadKnowledgeStateAsync(CancellationToken cancellation, string lessonId = "bubble");
    }

    public sealed class KnowledgeState
    {
        public int SchemaVersion { get; set; }
        public string LessonId { get; set; }
        public string AsOf { get; set; }
        public int ObservationCount { get; set; }
        public int ModelObservationCount { get; set; }
        public string HistoryScope { get; set; }
        public string ModelStatus { get; set; }
        public string ReasonCode { get; set; }
        public string ModelVersion { get; set; }
        public string ModelArchitecture { get; set; }
        public string PredictionTarget { get; set; }
        public bool Experimental { get; set; }
        public bool QualityValidated { get; set; }
        public int? HistoryUsed { get; set; }
        public int? HistorySkipped { get; set; }
        public KnowledgeComponentState[] KnowledgeComponents { get; set; }
        public string[] Limitations { get; set; }
    }

    public sealed class KnowledgeComponentState
    {
        public string KcId { get; set; }
        public int ObservationCount { get; set; }
        public int CorrectCount { get; set; }
        public double? ObservedCorrectnessRate { get; set; }
        public double? PredictedCorrectnessMean { get; set; }
        public double? PredictedCorrectnessMin { get; set; }
        public double? PredictedCorrectnessMax { get; set; }
        public int ReferenceExerciseCount { get; set; }
    }

    /// <summary>Chỉ mở bài tập trong danh mục theo đúng giao ước mà hệ thống gợi ý đã dùng.</summary>
    public static class AdaptivePractice
    {
        public const string Policy = "target-correctness-v1:0.70";
        public const string Target = "first_swap_opportunity";
        public static bool IsEnabled(IAccountGame account) =>
            account?.IsSignedIn == true && account.FeatureEnabled("practice");

        public static bool IsPlayable(PracticeExercise exercise) => exercise != null &&
            !string.IsNullOrWhiteSpace(exercise.Id) && exercise.LessonId == "bubble" &&
            exercise.CandidateKind == "playable_exercise" && exercise.Version > 0 &&
            exercise.Input != null && exercise.Input.Length >= 2 && exercise.Input.Length <= 8;

        public static PracticeExercise Resolve(PracticeRecommendation recommendation, PracticeExercise[] catalog)
        {
            if (recommendation == null || recommendation.Status != "ready" || recommendation.TestOnly || recommendation.ModelArchitecture != "simplekt" ||
                recommendation.PolicyVersion != Policy || recommendation.PredictionTarget != Target ||
                recommendation.LessonId != "bubble" || recommendation.EncodingVersion != "bubble-board-v1" ||
                !Guid.TryParse(recommendation.Id, out var id) || id == Guid.Empty ||
                !recommendation.PredictedCorrectness.HasValue || !Probability(recommendation.PredictedCorrectness.Value))
                return null;
            var matches = (catalog ?? Array.Empty<PracticeExercise>()).Where(row => row?.Id == recommendation.ExerciseId).ToArray();
            return matches.Length == 1 && IsPlayable(matches[0]) ? matches[0] : null;
        }

        public static bool Probability(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 1;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AlgoVenture.Core
{
    public interface IClassroomHistory
    {
        System.Threading.Tasks.Task<DepartedClass[]> LoadClassHistoryAsync(System.Threading.CancellationToken cancellation);
    }

    // History grants no access to assignments or questions. Never use these rows as joinable classes.
    public sealed class DepartedClass
    {
        public string ClassId { get; set; }
        public string Title { get; set; }
        public string LeftAt { get; set; }
        public bool Removed { get; set; }
        public string Reason { get; set; }
        public HistoricalResult[] Results { get; set; }
    }

    public sealed class HistoricalResult
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string ParentId { get; set; }
        public string ParentTitle { get; set; }
        public bool IsMakeup => !string.IsNullOrWhiteSpace(ParentId);
        public string Status { get; set; }
        public bool IsCanceled => string.Equals(Status, "Canceled", StringComparison.OrdinalIgnoreCase);
        public double? Score { get; set; }
        public bool Completed { get; set; }
        public string Reason { get; set; }
        public string QuizOutcome { get; set; }
        public string SubmittedAt { get; set; }
        public int? PassedStages { get; set; }
        public int? TotalStages { get; set; }
    }

    public sealed class LearnerClassroom
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string InstructorName { get; set; }
        public string JoinedAt { get; set; }
        public string LockedAt { get; set; }
        public bool IsLocked => !string.IsNullOrEmpty(LockedAt);
        public bool CanLeave => !IsLocked && ArchivedAt == null;
        public string ArchivedAt { get; set; }
    }

    public sealed class ClassroomAssignment
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string ClassroomId { get; set; }
        public string ParentId { get; set; }
        public string ParentTitle { get; set; }
        public bool IsMakeup => !string.IsNullOrWhiteSpace(ParentId);
        public string Description { get; set; }
        public string DueAt { get; set; }
        public string Status { get; set; }
        public string Reason { get; set; }
        public string QuizOutcome { get; set; }
        public string IncidentStatus { get; set; }
        public bool MissingScore { get; set; }
        public double? Score { get; set; }
        public bool? Completed { get; set; }
        public bool? CanPlay { get; set; }
        public int QuestionCount { get; set; }
        public int? DurationMinutes { get; set; }
        public bool AnswersPublished { get; set; }
        public bool QuizStarted { get; set; }
        public Guid? QuizAttemptId { get; set; }
        public string QuizExpiresAt { get; set; }
        public bool IsClosed => string.Equals(Status, "Closed", StringComparison.OrdinalIgnoreCase);
        public bool IsCanceled => string.Equals(Status, "Canceled", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Status, "Cancelled", StringComparison.OrdinalIgnoreCase);
        public bool PreciseDeadline { get; set; }
        public string[] LessonIds { get; set; }
        public string[] CompletedLessonIds { get; set; }
        public Dictionary<string, PreviewLessonConfiguration> LessonConfigs { get; set; }
        public ClassroomQuizQuestion[] Questions { get; set; }
        public string ArchivedAt { get; set; }
        public bool IsUnarchivedQuiz => Kind == "quiz" && ArchivedAt == null;

        public Dictionary<string, int[]> LinkedLevels { get; set; }
        // The original assessment can include more stages than a replacement lets the student play.
        public Dictionary<string, int[]> AssignedStages { get; set; }
        public Dictionary<string, int[]> LockedStages { get; set; }
        public Dictionary<string, Dictionary<int, double>> StageScores { get; set; }

        public double? BestScore(string lesson, int stage) =>
            StageScores?.TryGetValue(lesson, out var scores) == true && scores?.TryGetValue(stage, out var best) == true
                ? best : (double?)null;

        // A new quiz attempt or a replay can coexist with a previous score.
        public bool? SubmitOnLeave { get; set; }
        public bool InProgress => SubmitOnLeave ?? (CanPlay != false && !IsCanceled && !IsClosed &&
            (QuizStarted || Completed != true && StartedLessonStages?.Values.Any(stages => stages?.Length > 0) == true));
        public Dictionary<string, int[]> StartedLessonStages { get; set; }

        /// <summary>Giữ tương thích với mã gọi cũ. Chỉ xét chặng hiện tại của bài giao.</summary>
        public bool HasStartedLesson(string lessonId) => HasStartedCurrentLessonStage(lessonId);

        /// <summary>Xét chặng kế tiếp theo NextLinkedStage, mặc định là chặng 1.</summary>
        public bool HasStartedCurrentLessonStage(string lessonId) =>
            StartedLessonStages?.TryGetValue(lessonId, out var stages) == true &&
            stages != null && Array.IndexOf(stages, NextLinkedStage(lessonId)) >= 0;

        public bool Passed(string lessonId, int stage) =>
            LinkedLevels?.TryGetValue(lessonId, out var passed) == true && passed?.Contains(stage) == true;

        public static string FormatScore(double score) => Math.Round((decimal)score, 2, MidpointRounding.AwayFromZero)
            .ToString("0.##", CultureInfo.CurrentCulture) + "/100";

        public (int passed, int total) LessonProgress(string lessonId)
        {
            var stages = AssignedStages?.TryGetValue(lessonId, out var mandatory) == true && mandatory?.Length > 0
                ? mandatory.Where(stage => stage is >= 1 and <= 3).Distinct().ToArray()
                : StagesFor(lessonId).Select(stage => stage.Stage).ToArray();
            if (stages.Length == 1 && CompletedLessonIds?.Contains(lessonId) == true)
                return (1, 1);
            return (stages.Count(stage => Passed(lessonId, stage)), stages.Length);
        }

        public (int completed, int lessons, int passed, int stages) ContentProgress()
        {
            IEnumerable<string> ids = AssignedStages?.Count > 0
                ? AssignedStages.Keys
                : (LessonIds ?? Array.Empty<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct();
            int completed = 0, lessons = 0, passed = 0, stages = 0;
            foreach (string id in ids)
            {
                var progress = LessonProgress(id);
                if (progress.total == 0) continue;
                lessons++;
                if (progress.passed == progress.total) completed++;
                passed += progress.passed;
                stages += progress.total;
            }
            return (completed, lessons, passed, stages);
        }

        public AssignedStage[] StagesFor(string lessonId)
        {
            var config = LessonConfigs?.GetValueOrDefault(lessonId);
            var assigned = config?.Stages;
            if (assigned?.Length > 0)
                return assigned.Where(s => s != null && s.Stage is >= 1 and <= 3)
                    .OrderBy(s => s.Stage).GroupBy(s => s.Stage).Select(group => group.First()).ToArray();
            if (lessonId.StartsWith("linked-", StringComparison.Ordinal))
                return Enumerable.Range(1, 3).Select(n => new AssignedStage { Stage = n, TimeLimitSeconds = config?.TimeLimitSeconds ?? 300 }).ToArray();
            return new[] { new AssignedStage {
                Stage = 1, // Legacy single-stage assignments store difficulty separately.
                TimeLimitSeconds = config?.TimeLimitSeconds ?? 300
            } };
        }

        public bool StageUnlocked(string lessonId, int stage)
        {
            // A replacement or makeup may omit prerequisites that still apply to the original assignment.
            if (LockedStages?.TryGetValue(lessonId, out var blocked) == true && blocked?.Contains(stage) == true)
                return false;
            foreach (var assigned in StagesFor(lessonId))
            {
                if (assigned.Stage == stage) return true;
                if (!Passed(lessonId, assigned.Stage)) return false;
            }
            return false;
        }

        public int NextLinkedStage(string lessonId)
        {
            if (LinkedLevels?.TryGetValue(lessonId, out var levels) != true || levels == null) return 1;
            for (int stage = 1; stage <= 3; stage++)
                if (Array.IndexOf(levels, stage) == -1) return stage;
            return 1;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IInstructorPreview
    {
        bool CanPreviewAssignments { get; }
        Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation);
        Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string classId, CancellationToken cancellation);
        Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation);
        Task<AssignmentPreview> LoadStagePreviewAsync(string assignmentId, string lessonId, int stage, CancellationToken cancellation);
    }

    public sealed class AssignedStage
    {
        public int Stage { get; set; }
        public int TimeLimitSeconds { get; set; } = 300;
    }

    public sealed class PreviewLessonConfiguration
    {
        public AssignedStage[] Stages { get; set; }
        public string SortOrder { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int? TimeLimitSeconds { get; set; }
        // Manual decks have no difficulty. Use the same internal slot as the gameplay logger.
        public int Level => Difficulty == "easy" || Difficulty == null && Input?.Length > 0
            ? 0 : Difficulty == "medium" ? 1 : 2;
    }

    public sealed class AssignmentPreview
    {
        public ClassroomAssignment Assignment { get; set; }
        public LessonRule[] LessonRules { get; set; }

        public PreviewLessonConfiguration Configuration(string lessonId) =>
            Assignment?.LessonConfigs?.GetValueOrDefault(lessonId);

        // Chế độ chơi không nhận tài khoản đang đăng nhập hay nơi lưu tiến độ lâu dài.
        public ApplicationServices CreateLessonServices(ApplicationServices original, string lessonId, string title, int stage = 1)
        {
            if (Assignment?.Kind != "challenge" || Assignment.LessonIds?.Contains(lessonId) != true)
                throw new GameServiceException("Bài học không thuộc bài giao xem thử.");
            var rule = LessonRules?.FirstOrDefault(item => item.Id == lessonId);
            if (rule == null) throw new GameServiceException("Bài học hiện chưa được mở.");
            if (!rule.Published) throw new GameServiceException(LessonRule.MaintenanceNotice);
            var config = Configuration(lessonId);
            if (config?.Stages?.Length > 0)
            {
                var selected = config.Stages.FirstOrDefault(s => s.Stage == stage);
                if (selected == null) throw new GameServiceException("Bài học không thuộc bài giao xem thử.");
                config.TimeLimitSeconds = selected.TimeLimitSeconds;
                if (ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties &&
                    !(config.Input?.Length > 0))
                    config.Difficulty = BubbleNextAction.DifficultyKey(stage - 1);
            }
            var difficulty = config?.Difficulty ?? (lessonId == "graph-basics" || config?.Input?.Length > 0 ? "easy" : "hard");
            var progress = new ProgressService(new TemporaryProgress());
            progress.ApplyLessonRules(new[] { new LessonRule {
                Id = lessonId, Published = true, Name = rule.Name, Prerequisites = Array.Empty<string>(),
                Difficulty = difficulty == "easy" ? "Easy" : difficulty == "medium" ? "Medium" : "Hard",
                TimeLimit = config?.TimeLimitSeconds ?? rule.TimeLimit,
                HintsAllowed = rule.HintsAllowed, StarThresholds = rule.StarThresholds,
                TimeLimitsByDifficulty = config?.TimeLimitSeconds != null ? null : rule.TimeLimitsByDifficulty, SortOrder = rule.SortOrder
            } });
            progress.SetSoundEnabled(original.Progress.SoundEnabled);
            var isolated = new ApplicationServices(progress, original.Navigation, new PreviewAuthentication(), original.Audio);
            isolated.SelectPreviewLesson(this, lessonId, title, stage);
            return isolated;
        }

        public ClassroomQuizResult GradeQuiz(ClassroomQuizSubmission submission)
        {
            var questions = Assignment?.Questions;
            if (Assignment?.Kind != "quiz" || questions == null || questions.Length == 0 ||
                questions.Any(q => q?.Options == null || q.Points < 1 || q.CorrectIds.Length == 0 ||
                    q.CorrectIds.Any(id => !Enumerable.Range(0, q.Options.Length).Any(i => q.OptionId(i) == id))))
                throw new GameServiceException("Đề trắc nghiệm chưa đủ đáp án và điểm để chấm thử.");
            var selected = submission.Answers.ToDictionary(a => a.QuestionId, a => a.SelectedOptionIds);
            int correct = 0, earned = 0, total = 0;
            foreach (var question in questions)
            {
                total += question.Points;
                if (selected.TryGetValue(question.Id, out var options) && new HashSet<string>(question.CorrectIds).SetEquals(options))
                { correct++; earned += question.Points; }
            }
            return new ClassroomQuizResult { Id = "preview-" + submission.ClientAttemptId, AssignmentId = Assignment.Id,
                CorrectCount = correct, Total = questions.Length,
                Score = earned * 100d / total,
                ScorePercent = (int)Math.Round(earned * 100d / total, MidpointRounding.AwayFromZero) };
        }

        private sealed class TemporaryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class PreviewAuthentication : IAuthenticationService
        {
            public Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation) =>
                Task.FromException<AuthSession>(new AuthenticationUnavailableException());
            public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) =>
                Task.FromException<AuthSession>(new AuthenticationUnavailableException());
        }
    }
}

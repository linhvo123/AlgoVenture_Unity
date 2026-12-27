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
    }

    public sealed class PreviewLessonConfiguration
    {
        public string SortOrder { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int? TimeLimitSeconds { get; set; }
        public int Level => Difficulty == "easy" ? 0 : Difficulty == "medium" ? 1 : 2;
    }

    public sealed class AssignmentPreview
    {
        public ClassroomAssignment Assignment { get; set; }
        public LessonRule[] LessonRules { get; set; }

        public PreviewLessonConfiguration Configuration(string lessonId) =>
            Assignment?.LessonConfigs?.GetValueOrDefault(lessonId);

        // Chế độ chơi không nhận tài khoản đang đăng nhập hay nơi lưu tiến độ lâu dài.
        public ApplicationServices CreateLessonServices(ApplicationServices original, string lessonId, string title)
        {
            if (Assignment?.Kind != "challenge" || Assignment.LessonIds?.Contains(lessonId) != true)
                throw new GameServiceException("Bài học không thuộc bài giao xem thử.");
            var rule = LessonRules?.FirstOrDefault(item => item.Id == lessonId);
            if (rule?.Published != true) throw new GameServiceException("Bài học hiện chưa được mở.");
            var config = Configuration(lessonId);
            var difficulty = config?.Difficulty ?? (lessonId == "graph-basics" ? "easy" : "hard");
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
            isolated.SelectPreviewLesson(this, lessonId, title);
            return isolated;
        }

        public ClassroomQuizResult GradeQuiz(ClassroomQuizSubmission submission)
        {
            var questions = Assignment?.Questions;
            if (Assignment?.Kind != "quiz" || questions == null || questions.Length == 0 ||
                questions.Any(q => q.Points < 1 || q.CorrectIndex == null || q.CorrectIndex < 0 ||
                    q.Options == null || q.CorrectIndex >= q.Options.Length))
                throw new GameServiceException("Đề trắc nghiệm chưa đủ đáp án và điểm để chấm thử.");
            var selected = submission.Answers.ToDictionary(a => a.QuestionId, a => a.SelectedIndex);
            int correct = 0, earned = 0, total = 0;
            foreach (var question in questions)
            {
                total += question.Points;
                if (selected.TryGetValue(question.Id, out int option) && option == question.CorrectIndex)
                { correct++; earned += question.Points; }
            }
            return new ClassroomQuizResult { Id = "preview-" + submission.ClientAttemptId, AssignmentId = Assignment.Id,
                CorrectCount = correct, Total = questions.Length,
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

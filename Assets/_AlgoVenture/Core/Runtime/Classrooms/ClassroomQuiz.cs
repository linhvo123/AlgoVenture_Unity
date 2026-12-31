using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    // Starting a session is an explicit learner action. Loading the history or review must never start a timer.
    public interface IClassroomQuizSessions
    {
        Task<ClassroomQuizSession> StartClassroomQuizAsync(string quizId, CancellationToken cancellation);
        Task<ClassroomQuizSession> SaveClassroomQuizDraftAsync(string quizId, ClassroomQuizSubmission draft,
            CancellationToken cancellation);
    }

    public interface IClassroomQuizDrafts
    {
        bool KeepQuizDraft(ClassroomQuizAttempt attempt, long acknowledgedRevision);
        ClassroomQuizAttempt RestoreQuizDraft(ClassroomAssignment quiz, ClassroomQuizSession session, out bool needsReview);
        void AcknowledgeQuizDraft(Guid id, long revision);
    }

    public sealed class ClassroomQuizQuestion
    {
        public string Id { get; set; }
        public string Prompt { get; set; }
        public string[] Options { get; set; }
        public string[] OptionIds { get; set; }
        public bool MultipleChoice { get; set; }
        public int Points { get; set; }
        public int? CorrectIndex { get; set; }
        public string[] CorrectOptionIds { get; set; }
        public string Explanation { get; set; }

        public bool CanSelectMany => MultipleChoice || CorrectOptionIds?.Length > 1;
        // Only legacy, unshuffled instructor previews can lack option identifiers.
        public string OptionId(int index) => OptionIds == null ? index.ToString(CultureInfo.InvariantCulture) : OptionIds[index];
        public string[] CorrectIds => CorrectOptionIds ?? (CorrectIndex is int index && index >= 0 && index < Options.Length
            ? new[] { OptionId(index) } : Array.Empty<string>());
    }

    public sealed class ClassroomQuizResponse
    {
        public string QuestionId { get; set; }
        public string[] SelectedOptionIds { get; set; }
    }

    public sealed class ClassroomQuizSession
    {
        public Guid ClientAttemptId { get; set; }
        public string StartedAt { get; set; }
        public string ExpiresAt { get; set; }
        public string ServerTime { get; set; }
        public string SavedAt { get; set; }
        public long Revision { get; set; }
        public ClassroomQuizQuestion[] Questions { get; set; }
        public ClassroomQuizResponse[] Answers { get; set; }
        public ClassroomQuizResult Submission { get; set; }
    }

    public sealed class ClassroomQuizAnswer
    {
        public string QuestionId { get; }
        public int SelectedIndex { get; }
        public IReadOnlyList<string> SelectedOptionIds { get; }

        internal ClassroomQuizAnswer(ClassroomQuizQuestion question, IEnumerable<int> selected)
        {
            QuestionId = question.Id;
            var indices = selected.OrderBy(index => index).ToArray();
            SelectedIndex = indices.Length > 0 ? indices[0] : -1;
            SelectedOptionIds = Array.AsReadOnly(indices.Select(question.OptionId).ToArray());
        }
    }

    public sealed class ClassroomQuizSubmission
    {
        public Guid ClientAttemptId { get; }
        public long Revision { get; }
        public bool Abandon { get; }
        public IReadOnlyList<ClassroomQuizAnswer> Answers { get; }

        internal ClassroomQuizSubmission(Guid id, long revision, bool abandon, ClassroomQuizAnswer[] answers)
        {
            ClientAttemptId = id;
            Revision = revision;
            Abandon = abandon;
            Answers = Array.AsReadOnly(answers);
        }
    }

    public sealed class ClassroomQuizResult
    {
        public string Id { get; set; }
        public string AssignmentId { get; set; }
        public string SubmittedAt { get; set; }
        public int CorrectCount { get; set; }
        public int Total { get; set; }
        public int ScorePercent { get; set; }
        public double? Score { get; set; }
        public string Reason { get; set; }
        public ClassroomQuizResponse[] Answers { get; set; }
        public double Points => Score ?? ScorePercent;
        public string DisplayScore => ClassroomAssignment.FormatScore(Points);
    }

    public sealed class ClassroomQuizAttempt
    {
        private readonly HashSet<int>[] _selections;
        public ClassroomAssignment Assignment { get; }
        public Guid ClientAttemptId { get; }
        public long Revision { get; private set; }
        public int AnsweredCount => _selections.Count(selection => selection.Count != 0);
        public ClassroomQuizSubmission Submission { get; private set; }

        public ClassroomQuizAttempt(ClassroomAssignment assignment, ClassroomQuizSession session = null)
        {
            if (assignment == null || !assignment.IsUnarchivedQuiz || string.IsNullOrEmpty(assignment.Id) ||
                assignment.Questions == null || assignment.Questions.Length is < 1 or > 50 ||
                assignment.Questions.Any(question => question == null || string.IsNullOrWhiteSpace(question.Id) ||
                    string.IsNullOrWhiteSpace(question.Prompt) || question.Options == null ||
                    question.Options.Length < 2 || question.Options.Any(string.IsNullOrWhiteSpace) ||
                    (session != null && question.OptionIds == null) ||
                    (question.OptionIds != null && (question.OptionIds.Length != question.Options.Length ||
                        question.OptionIds.Any(string.IsNullOrWhiteSpace) ||
                        question.OptionIds.Distinct(StringComparer.Ordinal).Count() != question.Options.Length))) ||
                assignment.Questions.Select(question => question.Id).Distinct(StringComparer.Ordinal).Count() != assignment.Questions.Length ||
                session != null && (session.ClientAttemptId == Guid.Empty || session.Revision < 0 || session.Submission != null))
                throw new GameServiceException("Dữ liệu bài trắc nghiệm không hợp lệ.");

            Assignment = assignment;
            ClientAttemptId = session?.ClientAttemptId ?? Guid.NewGuid();
            Revision = session?.Revision ?? 0;
            _selections = assignment.Questions.Select(_ => new HashSet<int>()).ToArray();
            var restored = new HashSet<string>(StringComparer.Ordinal);
            foreach (var answer in session?.Answers ?? Array.Empty<ClassroomQuizResponse>())
            {
                int i = Array.FindIndex(assignment.Questions, question => question.Id == answer?.QuestionId);
                if (i < 0 || !restored.Add(answer.QuestionId) || answer.SelectedOptionIds == null)
                    throw new GameServiceException("Dữ liệu bài trắc nghiệm không hợp lệ.");
                foreach (string id in answer.SelectedOptionIds)
                {
                    int index = Array.IndexOf(assignment.Questions[i].OptionIds, id);
                    if (index < 0 || !_selections[i].Add(index) ||
                        !assignment.Questions[i].CanSelectMany && _selections[i].Count > 1)
                        throw new GameServiceException("Dữ liệu bài trắc nghiệm không hợp lệ.");
                }
            }
        }

        public int? SelectedIndex(int questionIndex) => _selections[questionIndex].Count > 0
            ? _selections[questionIndex].Min() : (int?)null;
        public bool IsSelected(int question, int option) => _selections[question].Contains(option);

        public void Select(int questionIndex, int optionIndex)
        {
            if (Submission != null) throw new InvalidOperationException("A submitted answer set cannot be changed.");
            if (questionIndex < 0 || questionIndex >= _selections.Length)
                throw new ArgumentOutOfRangeException(nameof(questionIndex));
            if (optionIndex < 0 || optionIndex >= Assignment.Questions[questionIndex].Options.Length)
                throw new ArgumentOutOfRangeException(nameof(optionIndex));

            var selected = _selections[questionIndex];
            if (!selected.Remove(optionIndex))
            {
                if (!Assignment.Questions[questionIndex].CanSelectMany) selected.Clear();
                selected.Add(optionIndex);
            }
            Revision++;
        }

        public ClassroomQuizSubmission Snapshot(bool abandon = false)
        {
            // Full snapshots include cleared answers so a previous draft cannot silently restore them.
            var answers = Assignment.Questions.Select((question, index) =>
                new ClassroomQuizAnswer(question, _selections[index])).ToArray();
            return new ClassroomQuizSubmission(ClientAttemptId, Revision, abandon, answers);
        }

        public ClassroomQuizSubmission PrepareSubmission(bool abandon = false) =>
            Submission ??= Snapshot(abandon);
    }
}

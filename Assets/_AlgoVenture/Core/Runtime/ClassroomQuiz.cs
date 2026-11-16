using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class ClassroomQuizQuestion
    {
        public string Id { get; set; }
        public string Prompt { get; set; }
        public string[] Options { get; set; }
        public int Points { get; set; }
        public int? CorrectIndex { get; set; }
    }

    public sealed class ClassroomQuizAnswer
    {
        public string QuestionId { get; }
        public int SelectedIndex { get; }

        internal ClassroomQuizAnswer(string questionId, int selectedIndex)
        {
            QuestionId = questionId;
            SelectedIndex = selectedIndex;
        }
    }

    public sealed class ClassroomQuizSubmission
    {
        public Guid ClientAttemptId { get; } = Guid.NewGuid();
        public IReadOnlyList<ClassroomQuizAnswer> Answers { get; }

        internal ClassroomQuizSubmission(ClassroomQuizAnswer[] answers)
        {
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
    }

    public sealed class ClassroomQuizAttempt
    {
        private readonly int?[] _selections;

        public ClassroomAssignment Assignment { get; }
        public int AnsweredCount => _selections.Count(selection => selection.HasValue);
        public ClassroomQuizSubmission Submission { get; private set; }

        public ClassroomQuizAttempt(ClassroomAssignment assignment)
        {
            if (assignment == null || !assignment.IsUnarchivedQuiz || string.IsNullOrEmpty(assignment.Id) ||
                assignment.Questions == null || assignment.Questions.Length is < 1 or > 50 ||
                assignment.Questions.Any(question => question == null || string.IsNullOrWhiteSpace(question.Id) ||
                    string.IsNullOrWhiteSpace(question.Prompt) || question.Options == null ||
                    question.Options.Length < 2 || question.Options.Any(string.IsNullOrWhiteSpace)) ||
                assignment.Questions.Select(question => question.Id).Distinct(StringComparer.Ordinal).Count() != assignment.Questions.Length)
                throw new GameServiceException("Dữ liệu bài trắc nghiệm không hợp lệ.");

            Assignment = assignment;
            _selections = new int?[assignment.Questions.Length];
        }

        public int? SelectedIndex(int questionIndex) => _selections[questionIndex];

        public void Select(int questionIndex, int optionIndex)
        {
            if (Submission != null) throw new InvalidOperationException("A submitted answer set cannot be changed.");
            if (questionIndex < 0 || questionIndex >= _selections.Length)
                throw new ArgumentOutOfRangeException(nameof(questionIndex));
            if (optionIndex < 0 || optionIndex >= Assignment.Questions[questionIndex].Options.Length)
                throw new ArgumentOutOfRangeException(nameof(optionIndex));

            _selections[questionIndex] = optionIndex;
        }

        public ClassroomQuizSubmission PrepareSubmission()
        {
            if (Submission != null) return Submission;

            var answers = new List<ClassroomQuizAnswer>(AnsweredCount);
            for (int i = 0; i < _selections.Length; i++)
                if (_selections[i] is int selected)
                    answers.Add(new ClassroomQuizAnswer(Assignment.Questions[i].Id, selected));

            Submission = new ClassroomQuizSubmission(answers.ToArray());
            return Submission;
        }
    }
}

using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ClassroomQuizTests
    {
        [Test]
        public void AvailabilityNotificationsRequireAnIdentifiableLessonOrClassroom()
        {
            Assert.That(new GameNotification { Kind = "classroom_archived", ClassroomId = "room", Title = "History" }.IsSupported, Is.True);
            Assert.That(new GameNotification { Kind = "classroom_archived", ClassroomId = null }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "lesson_unpublished", LessonId = "bubble" }.IsSupported, Is.True);
            Assert.That(new GameNotification { Kind = "lesson_unpublished", LessonId = "bubble", ClassroomId = "wrong" }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "assignment_completed", ClassroomId = "room", AssignmentId = "a", AssignmentTitle = "A" }.IsSupported, Is.True);
        }

        [Test]
        public void KeepsLastChoiceAndLeavesSkippedQuestionsOutOfTheRequest()
        {
            var attempt = new ClassroomQuizAttempt(Quiz());
            attempt.Select(0, 1);
            attempt.Select(0, 0);
            attempt.Select(2, 1);

            Assert.AreEqual(2, attempt.AnsweredCount);
            Assert.IsNull(attempt.SelectedIndex(1));
            var submission = attempt.PrepareSubmission();
            Assert.AreEqual(2, submission.Answers.Count);
            Assert.AreEqual("first", submission.Answers[0].QuestionId);
            Assert.AreEqual(0, submission.Answers[0].SelectedIndex);
            Assert.AreEqual("third", submission.Answers[1].QuestionId);
            Assert.AreEqual(1, submission.Answers[1].SelectedIndex);
        }

        [Test]
        public void RetryKeepsTheOriginalAttemptIdAndAnswers()
        {
            var attempt = new ClassroomQuizAttempt(Quiz());
            attempt.Select(1, 0);

            var first = attempt.PrepareSubmission();
            Assert.AreNotEqual(Guid.Empty, first.ClientAttemptId);
            Assert.AreSame(first, attempt.PrepareSubmission());
            Assert.Throws<InvalidOperationException>(() => attempt.Select(1, 1));
            Assert.AreNotEqual(first.ClientAttemptId, new ClassroomQuizAttempt(Quiz()).PrepareSubmission().ClientAttemptId);
        }

        [Test]
        public void SupportsAnExplicitlyConfirmedBlankSubmission()
        {
            var submission = new ClassroomQuizAttempt(Quiz()).PrepareSubmission();
            Assert.IsEmpty(submission.Answers);
        }

        [Test]
        public void RejectsArchivedQuizzesAndInvalidServerQuestions()
        {
            var archived = Quiz();
            archived.ArchivedAt = "2026-11-15T10:00:00Z";
            Assert.IsFalse(archived.IsUnarchivedQuiz);
            Assert.Throws<GameServiceException>(() => new ClassroomQuizAttempt(archived));

            var invalid = Quiz();
            invalid.Questions[2].Id = invalid.Questions[0].Id;
            Assert.Throws<GameServiceException>(() => new ClassroomQuizAttempt(invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ClassroomQuizAttempt(Quiz()).Select(0, 2));
        }

        [Test]
        public void CompletedLinkedAssignmentChecksTheFirstStageAgain()
        {
            const string lesson = "linked-traversal";
            var assignment = new ClassroomAssignment
            {
                LinkedLevels = new() { [lesson] = new[] { 1, 2, 3 } },
                StartedLessonStages = new() { [lesson] = new[] { 2, 3 } }
            };
            Assert.That(assignment.NextLinkedStage(lesson), Is.EqualTo(1));
            AssertStageStarted(assignment, lesson, false);
            assignment.StartedLessonStages[lesson] = new[] { 1 };
            AssertStageStarted(assignment, lesson, true);
        }

        [Test]
        public void ConsumesOnlyTheIssuedLessonOrNextLinkedStage()
        {
            var assignment = new ClassroomAssignment();
            AssertStageStarted(assignment, "linear", false);

            assignment.StartedLessonStages = new Dictionary<string, int[]>
            {
                ["linear"] = new[] { 1 },
                ["linked-traversal"] = new[] { 1 }
            };
            AssertStageStarted(assignment, "linear", true);
            AssertStageStarted(assignment, "binary", false);
            AssertStageStarted(assignment, "linked-traversal", true);

            assignment.LinkedLevels = new Dictionary<string, int[]> { ["linked-traversal"] = new[] { 1 } };
            Assert.AreEqual(2, assignment.NextLinkedStage("linked-traversal"));
            AssertStageStarted(assignment, "linked-traversal", false);

            assignment.StartedLessonStages["linked-traversal"] = new[] { 1, 2 };
            AssertStageStarted(assignment, "linked-traversal", true);
        }

        private static void AssertStageStarted(ClassroomAssignment assignment, string lessonId, bool expected)
        {
            Assert.That(assignment.HasStartedCurrentLessonStage(lessonId), Is.EqualTo(expected));
            Assert.That(assignment.HasStartedLesson(lessonId), Is.EqualTo(expected));
        }

        private static ClassroomAssignment Quiz() => new()
        {
            Id = "quiz",
            Kind = "quiz",
            Questions = new[] { Question("first"), Question("second"), Question("third") }
        };

        private static ClassroomQuizQuestion Question(string id) => new()
        {
            Id = id,
            Prompt = "Choose an answer",
            Options = new[] { "A", "B" }
        };
    }
}

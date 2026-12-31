using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ClassroomQuizTests
    {
        [Test]
        public void OnlyClassroomEventsAndCompletedRoundsAppearInTheFeed()
        {
            Assert.That(new GameNotification { Kind = "classroom_archived", ClassroomId = "room", Title = "History" }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "classroom_archived", ClassroomId = null }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "lesson_unpublished", LessonId = "bubble" }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "lesson_unpublished", LessonId = "bubble", ClassroomId = "wrong" }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "MAINTENANCE", Id = "schedule" }.IsSupported, Is.True);
            Assert.That(new GameNotification { Kind = "map_timed_out", LessonId = "bubble" }.IsSupported, Is.False);
            Assert.That(new GameNotification { Kind = "assignment_completed", ClassroomId = "room", AssignmentId = "a", AssignmentTitle = "A" }.IsSupported, Is.True);
        }

        [Test]
        public void KeepsLastSingleChoiceAndSendsExplicitEmptySelections()
        {
            var attempt = new ClassroomQuizAttempt(Quiz());
            attempt.Select(0, 1);
            attempt.Select(0, 0);
            attempt.Select(2, 1);

            Assert.AreEqual(2, attempt.AnsweredCount);
            Assert.IsNull(attempt.SelectedIndex(1));
            var submission = attempt.PrepareSubmission();
            Assert.AreEqual(3, submission.Answers.Count);
            Assert.That(submission.Answers[1].SelectedOptionIds, Is.Empty);
            Assert.AreEqual("first", submission.Answers[0].QuestionId);
            Assert.AreEqual(0, submission.Answers[0].SelectedIndex);
            Assert.AreEqual("third", submission.Answers[2].QuestionId);
            Assert.AreEqual(1, submission.Answers[2].SelectedIndex);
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
            Assert.That(submission.Answers.All(item => item.SelectedOptionIds.Count == 0), Is.True);
        }

        [Test]
        public void RestoresByStableOptionIdsAndPreservesClearedDraftOnAbandon()
        {
            var quiz = Quiz();
            foreach (var q in quiz.Questions) q.OptionIds = new[] { q.Id + "-b", q.Id + "-a" };
            quiz.Questions[0].MultipleChoice = true;
            var session = new ClassroomQuizSession
            {
                ClientAttemptId = Guid.NewGuid(), Revision = 7,
                Answers = new[] { new ClassroomQuizResponse { QuestionId = "first", SelectedOptionIds = new[] { "first-a" } } }
            };
            var attempt = new ClassroomQuizAttempt(quiz, session);
            Assert.That(attempt.IsSelected(0, 1), Is.True);
            attempt.Select(0, 0);
            var draft = attempt.Snapshot();
            attempt.Select(0, 1);
            attempt.Select(0, 0);
            var submission = attempt.PrepareSubmission(abandon: true);
            Assert.That(draft.Answers[0].SelectedOptionIds, Is.EquivalentTo(new[] { "first-a", "first-b" }));
            Assert.That(draft.Revision, Is.EqualTo(8));
            Assert.That(submission.Revision, Is.EqualTo(10));
            Assert.That(submission.Abandon, Is.True);
            Assert.That(submission.ClientAttemptId, Is.EqualTo(session.ClientAttemptId));
            Assert.That(submission.Answers[0].SelectedOptionIds, Is.Empty);
            Assert.That(attempt.AnsweredCount, Is.Zero);
            Assert.That(attempt.PrepareSubmission(), Is.SameAs(submission));
            session.Answers[0].SelectedOptionIds = new[] { "unrecognized" };
            Assert.Throws<GameServiceException>(() => new ClassroomQuizAttempt(quiz, session));
        }

        [Test]
        public void MultiAnswerPreviewAwardsOnlyTheExactSetAndRetainsPrecision()
        {
            var question = new ClassroomQuizQuestion { Id = "q", Prompt = "?", Points = 2,
                Options = new[] { "B", "A", "C" }, OptionIds = new[] { "b", "a", "c" },
                CorrectOptionIds = new[] { "a", "b" } };
            var quiz = new ClassroomAssignment { Id = "preview", Kind = "quiz", Questions = new[] { question,
                new ClassroomQuizQuestion { Id = "q2", Prompt = "?", Options = new[] { "A", "B" }, Points = 1, CorrectIndex = 0 }
            } };
            var preview = new AssignmentPreview { Assignment = quiz };
            var attempt = new ClassroomQuizAttempt(quiz);
            attempt.Select(0, 0);
            Assert.AreEqual(0, preview.GradeQuiz(attempt.Snapshot()).Points);
            attempt.Select(0, 1);
            Assert.AreEqual(200d / 3, preview.GradeQuiz(attempt.Snapshot()).Points, .0001);
            attempt.Select(0, 2);
            Assert.AreEqual(0, preview.GradeQuiz(attempt.Snapshot()).Points);
        }

        [Test]
        public void ChosenStagesAreIndependentAndOmittedStagesNeverUnlock()
        {
            var item = new ClassroomAssignment
            {
                LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration {
                    Stages = new[] { new AssignedStage { Stage = 3 }, new AssignedStage { Stage = 1 } } } },
                LinkedLevels = new()
            };
            Assert.That(item.StageUnlocked("bubble", 1), Is.True);
            Assert.That(item.StageUnlocked("bubble", 2), Is.False);
            Assert.That(item.StageUnlocked("bubble", 3), Is.False);
            Assert.That(item.StageUnlocked("selection", 1), Is.True);
            item.LinkedLevels["bubble"] = new[] { 1 };
            Assert.That(item.StageUnlocked("bubble", 3), Is.True);
            Assert.That(item.StageUnlocked("bubble", 1), Is.True);
            Assert.AreEqual(300, item.StagesFor("bubble")[1].TimeLimitSeconds);
        }

        [Test]
        public void AScopedMakeupRetainsPrerequisitesFromTheOriginalWhileHardOnlyIsStillLegal()
        {
            var item = new ClassroomAssignment
            {
                LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration {
                    Stages = new[] { new AssignedStage { Stage = 3 } } } }
            };
            Assert.That(item.StageUnlocked("bubble", 3), Is.True);
            item.LockedStages = new() { ["bubble"] = new[] { 3 } };
            Assert.That(item.StageUnlocked("bubble", 3), Is.False, "Scoped replacement");
            item.ParentId = "original";
            Assert.That(item.StageUnlocked("bubble", 3), Is.False, "Linked makeup");
            Assert.That(item.StageUnlocked("selection", 1), Is.True);
            item.LockedStages["bubble"] = Array.Empty<int>();
            Assert.That(item.StageUnlocked("bubble", 3), Is.True);
            Assert.That(item.StageUnlocked("bubble", 1), Is.False, "Do not add a stage outside the selected scope");
        }

        [Test]
        public void ReplacementScopeOnlyChangesPlayableStagesAndLeavesOriginalProgressIntact()
        {
            var item = new ClassroomAssignment
            {
                LessonIds = new[] { "bubble" },
                LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration {
                    Stages = new[] { new AssignedStage { Stage = 1 } } } },
                AssignedStages = new() { ["bubble"] = new[] { 1, 3 }, ["selection"] = new[] { 2 } },
                LinkedLevels = new() { ["bubble"] = new[] { 1, 1, 2 }, ["selection"] = new[] { 2 } }
            };
            Assert.That(item.ContentProgress(), Is.EqualTo((1, 2, 2, 3)));
            Assert.That(item.LessonProgress("bubble"), Is.EqualTo((1, 2)));
            Assert.That(item.StageUnlocked("bubble", 3), Is.False);
            item.LinkedLevels["bubble"] = new[] { 1, 3 };
            Assert.That(item.ContentProgress(), Is.EqualTo((2, 2, 3, 3)));
            item.ParentId = "original";
            item.AssignedStages = new() { ["bubble"] = new[] { 1 } };
            Assert.That(item.ContentProgress(), Is.EqualTo((1, 1, 1, 1)));
        }

        [Test]
        public void LegacyAssignmentUsesAllLinkedStagesAndScoresRoundOnlyForDisplay()
        {
            var item = new ClassroomAssignment
            {
                LessonIds = new[] { "bubble", "linked-list" },
                CompletedLessonIds = new[] { "bubble" },
                LinkedLevels = new() { ["linked-list"] = new[] { 1 } }
            };
            Assert.That(item.ContentProgress(), Is.EqualTo((1, 2, 2, 4)));
            Assert.That(ClassroomAssignment.FormatScore(200d / 3).Replace(',', '.'), Is.EqualTo("66.67/100"));
            Assert.That(ClassroomAssignment.FormatScore(3.125).Replace(',', '.'), Is.EqualTo("3.13/100"));
        }

        [Test]
        public void StageScoreSeparatesZeroFromMissingAndLeaveWarningOnlyListsActiveWork()
        {
            var assignment = new ClassroomAssignment { StageScores = new() { ["bubble"] = new() { [3] = 0 } } };
            Assert.That(assignment.BestScore("bubble", 3), Is.Zero);
            Assert.That(assignment.BestScore("bubble", 1), Is.Null);
            Assert.That(assignment.InProgress, Is.False);
            assignment.StartedLessonStages = new() { ["bubble"] = new[] { 3 } };
            Assert.That(assignment.InProgress, Is.True);
            assignment.Completed = true;
            Assert.That(assignment.InProgress, Is.False);
            var quiz = new ClassroomAssignment { QuizStarted = true };
            Assert.That(quiz.InProgress, Is.True);
            quiz.Status = "Canceled";
            Assert.That(quiz.InProgress, Is.False);
        }

        [Test]
        public void LeaveConfirmationHandlesReplacementQuizReplayAndTimeBetweenStages()
        {
            var quiz = new ClassroomAssignment { QuizStarted = true, CanPlay = true, Completed = true };
            Assert.That(quiz.InProgress, Is.True);
            quiz.SubmitOnLeave = false;
            Assert.That(quiz.InProgress, Is.False);
            var room = new LearnerClassroom { Id = "room" };
            var confirmation = new ClassroomLeaveConfirmation(room, new[]
            {
                new ClassroomAssignment { Id = "quiz", ClassroomId = "room", Title = "Replacement",
                    SubmitOnLeave = true, QuizStarted = true, Completed = true },
                new ClassroomAssignment { Id = "again", ClassroomId = "room", Title = "Replay",
                    SubmitOnLeave = true, Completed = true },
                new ClassroomAssignment { Id = "set", ClassroomId = "room", Title = "In between",
                    SubmitOnLeave = true, LinkedLevels = new() { ["bubble"] = new[] { 1 } } },
                new ClassroomAssignment { Id = "next", ClassroomId = "room", Title = "Next",
                    SubmitOnLeave = false }
            });
            Assert.That(confirmation.WorkHeader, Is.EqualTo("again,quiz,set"));
            CollectionAssert.AreEqual(new[] { "Replacement", "Replay", "In between" },
                confirmation.Work.Select(row => row.Title));
        }

        [Test]
        public void LeaveConfirmationRequiresCompleteDataFromTheRightClass()
        {
            var room = new LearnerClassroom { Id = "room" };
            void Reject(params ClassroomAssignment[] work) =>
                Assert.Throws<GameServiceException>(() => new ClassroomLeaveConfirmation(room, work));
            Reject(null);
            Reject(new ClassroomAssignment[] { null });
            Reject(new ClassroomAssignment { Id = "a", ClassroomId = "room" });
            Reject(new ClassroomAssignment { Id = "a", ClassroomId = "other", SubmitOnLeave = false });
            Reject(new ClassroomAssignment { Id = "a,b", ClassroomId = "room", SubmitOnLeave = true, Title = "Invalid" });
            Reject(new ClassroomAssignment { Id = "a", ClassroomId = "room", SubmitOnLeave = true });
            room.LockedAt = "2026-01-01";
            Assert.That(room.IsLocked, Is.True);
            Assert.That(room.ArchivedAt, Is.Null);
            Reject();
            room.LockedAt = null;
            room.ArchivedAt = "2026-01-02";
            Assert.That(room.IsLocked, Is.False);
            Reject();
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

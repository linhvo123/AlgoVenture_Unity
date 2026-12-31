using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private static void PollClassroom(ClassroomScreen screen) =>
            ((Task)typeof(ClassroomScreen).GetMethod("PollAvailabilityAsync", Hidden)
                .Invoke(screen, null)).GetAwaiter().GetResult();

        private static string ClassText(ClassroomScreen screen) =>
            string.Join(" | ", screen.GetComponentsInChildren<TMP_Text>().Select(label => label.text));

        private static ClassroomQuizResult SavedReceipt(int score, int total = 2) =>
            new() { Id = "saved", AssignmentId = "quiz", Total = total, Score = score };

        [TestCase(true)]
        [TestCase(false)]
        public void FormerClassHistoryRetriesAfterAnErrorOrDeadlineWithoutARevision(bool offline)
        {
            WithClassroom((account, screen) =>
            {
                if (offline) account.Change = "departedDown";
                ((Task)typeof(ClassroomScreen).GetMethod("LoadClassesAsync", Hidden)
                    .Invoke(screen, new object[] { default((string, string)) })).GetAwaiter().GetResult();
                var requests = account.HistoryRequests;
                float due = (float)LessonMember.Get(screen, "_nextAvailabilityRefresh");
                // Compare the scheduled instant directly. Subtracting two float
                // timestamps can turn an exact 10s schedule into 10.000004s.
                float now = UnityEngine.Time.unscaledTime;
                Assert.That(due, Is.InRange(now, now + (offline ? 10f : 30f)));
                Assert.That(LessonMember.Get(screen, "_historyUnavailable"), Is.EqualTo(offline));
                account.Change = null;
                account.Former = new[] { new DepartedClass
                {
                    ClassId = "former", Title = "Former class SE1",
                    Results = new[] { new HistoricalResult { Score = 0, Reason = "NOT_STARTED", Title = "Quiz" } }
                } };
                LessonMember.Set(screen, "_nextAvailabilityRefresh", 0f);
                typeof(ClassroomScreen).GetMethod("Update", Hidden).Invoke(screen, null);
                Assert.That(account.HistoryRequests, Is.EqualTo(requests + 1));
                Assert.That(LessonMember.Get(screen, "_historyUnavailable"), Is.False);
                Assert.That(ClassText(screen), Does.Contain("Former class SE1"));
                Assert.That((float)LessonMember.Get(screen, "_nextAvailabilityRefresh"),
                    Is.LessThan(float.PositiveInfinity));
            });
        }

        [Test]
        public void PreviousClassDistinguishesSameTitleMakeupAndCancellationFromOfficialScore()
        {
            WithClassroom((account, screen) =>
            {
                var original = new HistoricalResult
                {
                    Id = "original", Title = "Bubble", Kind = "practice", Status = "Closed", Completed = true,
                    Score = 45, PassedStages = 1, TotalStages = 2
                };
                var makeup = new HistoricalResult
                {
                    Id = "child", ParentId = original.Id, ParentTitle = original.Title, Title = "Bubble",
                    Kind = "practice", Status = "Closed", Completed = true, Score = 90, PassedStages = 1, TotalStages = 1
                };
                var former = new DepartedClass { ClassId = "former", Title = "SE1", Results = new[] { makeup, original } };
                account.Former = new[] { former };
                ((Task)typeof(ClassroomScreen).GetMethod("LoadClassesAsync", Hidden)
                    .Invoke(screen, new object[] { default((string, string)) })).GetAwaiter().GetResult();
                QuizClick(screen, "Class history");
                string text = ClassText(screen);
                Assert.That(text, Does.Contain("Bài gốc").Or.Contain("Original assignment"));
                Assert.That(text, Does.Contain("Điểm chính thức 45/100").Or.Contain("Official score 45/100"));
                Assert.That(text, Does.Contain("Đợt bù cho Bubble").Or.Contain("Makeup for Bubble"));
                Assert.That(text, Does.Contain("Điểm đợt bù 90/100").Or.Contain("Makeup score 90/100"));
                Assert.That(text, Does.Contain("1/2").And.Contain("1/1"));

                // The original may be filtered from history while its outcome is under investigation.
                makeup.Status = "Canceled";
                makeup.Reason = "Wrong assignment";
                makeup.Score = 0;
                former.Results = new[] { makeup };
                PollClassroom(screen);
                text = ClassText(screen);
                Assert.That(text, Does.Contain("Đợt bù cho Bubble").Or.Contain("Makeup for Bubble"));
                Assert.That(text, Does.Contain("Đã hủy").Or.Contain("Canceled"));
                Assert.That(text, Does.Contain("Wrong assignment").And.Contain("0/100").And.Not.Contain("90/100"));
                Assert.That(QuizButtons(screen, "Assignment card"), Is.Empty);
            });
        }

        [Test]
        public void PreviousQuizShowsBothDeviceChangeAndBlankOutcomeEvenWithoutOriginalRowOrTitle()
        {
            WithClassroom((account, screen) =>
            {
                account.Former = new[] { new DepartedClass
                {
                    ClassId = "former", Title = "Former class",
                    Results = new[] { new HistoricalResult
                    {
                        Id = "child", Title = "Quiz", Kind = "quiz", ParentId = "hidden-id", Reason = "DEVICE_CHANGED",
                        QuizOutcome = "BLANK_PAPER", Completed = true, Score = 0
                    } }
                } };
                ((Task)typeof(ClassroomScreen).GetMethod("LoadClassesAsync", Hidden)
                    .Invoke(screen, new object[] { default((string, string)) })).GetAwaiter().GetResult();
                QuizClick(screen, "Class history");
                string text = ClassText(screen);
                Assert.That(text, Does.Contain("Đợt bù").Or.Contain("Makeup"));
                Assert.That(text, Does.Not.Contain("hidden-id"));
                Assert.That(text, Does.Contain("Tự nộp do đổi thiết bị").Or.Contain("Submitted on device change"));
                Assert.That(text, Does.Contain("Nộp trắng").Or.Contain("Submitted blank"));
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
            });
        }

        [TestCase("Closed")]
        [TestCase("Canceled")]
        public void InstructorQuizPreviewSurvivesRefreshAndGradesLocallyAfterDeliveryEnds(string status)
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.Status = status;
                account.Quiz.CanPlay = false;
                account.Quiz.DueAt = "2020-01-01T00:00:00Z";
                account.Quiz.Questions = new[] { new ClassroomQuizQuestion
                {
                    Id = "one", Prompt = "1 + 1", Options = new[] { "2", "3" }, Points = 1, CorrectIndex = 0
                } };
                QuizClick(screen, "Assignment card");
                QuizClick(screen, "Start quiz");
                QuizClick(screen, "Quiz option");
                PollClassroom(screen);
                QuizClick(screen, "Submit quiz");
                QuizClick(screen, "Confirm quiz action");
                Assert.That(((ClassroomQuizResult)LessonMember.Get(screen, "_submitted")).Points, Is.EqualTo(100));
                Assert.That(account.First, Is.Null);
                QuizClick(screen, "Return to quiz");
                account.Quiz.ArchivedAt = "2026-01-01";
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
            }, instructor: true);
        }

        [Test]
        public void InstructorPreviewDistinguishesCanceledMakeupFromOriginalWithoutShowingLearnerResults()
        {
            WithClassroom((account, screen) =>
            {
                var game = account.Quiz;
                game.Kind = "challenge";
                game.ParentId = "original";
                game.ParentTitle = "Original set";
                game.LessonIds = new[] { "bubble" };
                game.Status = "Canceled";
                game.ArchivedAt = "2026-01-01";
                game.Score = 90;
                QuizClick(screen, "Challenge tab");
                string text = ClassText(screen);
                Assert.That(text, Does.Contain("Original set").And.Not.Contain("90/100"));
                Assert.That(text, Does.Contain("Đã hủy").Or.Contain("Canceled"));
                QuizClick(screen, "Assignment card");
                text = ClassText(screen);
                Assert.That(text, Does.Contain("Original set").And.Not.Contain("90/100"));
                Assert.That(text, Does.Contain("Đã hủy").Or.Contain("Canceled"));
            }, instructor: true);
        }

        [Test]
        public void ChangedClassroomRevisionRefreshesTheDisplayedGameScoreBeforeTheNextPoll()
        {
            WithClassroom((account, screen) =>
            {
                var game = account.Quiz;
                game.Kind = "challenge";
                game.Completed = true;
                game.Score = 80;
                game.LessonIds = game.CompletedLessonIds = new[] { "bubble" };
                game.LinkedLevels = new() { ["bubble"] = new[] { 1 } };
                QuizClick(screen, "Challenge tab");
                Assert.That(ClassText(screen), Does.Contain("80/100"));
                game.Score = 90;
                account.ClassroomRevision++;
                LessonMember.Set(screen, "_nextAvailabilityRefresh", float.PositiveInfinity);
                typeof(ClassroomScreen).GetMethod("Update", Hidden).Invoke(screen, null);
                Assert.That(ClassText(screen), Does.Contain("90/100").And.Not.Contain("80/100"));
            });
        }

        [Test]
        public void ReplacementOnlyOpensOneStageButShowsFullOriginalDenominator()
        {
            WithClassroom((account, screen) =>
            {
                var game = account.Quiz;
                game.Kind = "challenge";
                game.DueAt = "2099-03-01T17:00:00Z";
                game.Completed = true;
                game.CanPlay = true;
                game.Score = 40;
                game.Reason = "DEADLINE";
                game.LessonIds = new[] { "bubble" };
                game.LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration {
                    Stages = new[] { new AssignedStage { Stage = 1 } } } };
                game.AssignedStages = new() { ["bubble"] = new[] { 1, 3 } };
                game.LinkedLevels = new() { ["bubble"] = new[] { 1 } };
                game.StageScores = new() { ["bubble"] = new() { [1] = 80 } };
                var lessons = (Dictionary<string, LessonDefinition>)LessonMember.Get(screen, "_lessons");
                lessons["bubble"] = new LessonDefinition { id = "bubble", title = "Bubble", hasPlayableContent = true };
                QuizClick(screen, "Challenge tab");
                Assert.That(ClassText(screen), Does.Contain("0/1").And.Contain("1/2").And.Contain("40/100"));
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("0/1").And.Contain("1/2").And.Contain("80/100"));
                Assert.That(QuizButtons(screen, "Assigned lesson"), Has.Length.EqualTo(1));
                Assert.That(QuizButtons(screen, "Open assigned stage"), Is.Empty);
            });
        }

        [Test]
        public void WithdrawingOnlySuccessfulMakeupDropsStaleCongratulationsOnOriginal()
        {
            WithClassroom((account, screen) =>
            {
                var game = account.Quiz;
                game.Kind = "challenge";
                game.Status = "Closed";
                game.Completed = true;
                game.Score = 90;
                game.LessonIds = game.CompletedLessonIds = new[] { "bubble" };
                game.LinkedLevels = new() { ["bubble"] = new[] { 1 } };
                QuizClick(screen, "Challenge tab");
                QuizClick(screen, "Assignment card");
                LessonMember.Set(screen, "_challengeFeedback", new ChallengeSetFeedback { CompletedLessons = 1, TotalLessons = 1 });
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("Chúc mừng").Or.Contain("Congratulations"));
                game.Reason = "NOT_STARTED";
                game.Completed = false;
                game.Score = 0;
                game.LinkedLevels.Clear();
                game.CompletedLessonIds = Array.Empty<string>();
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("0/100").And.Contain("0/1")
                    .And.Not.Contain("Chúc mừng").And.Not.Contain("Congratulations"));
            });
        }

        [Test]
        public void AReplacementReceiptLabelsThisAttemptAndPreservesTheOfficialScore()
        {
            WithOpenQuiz((account, screen) =>
            {
                account.Quiz.Score = 85;
                account.Quiz.Completed = true;
                account.Quiz.Reason = "SUBMITTED";
                var latest = SavedReceipt(70);
                latest.Reason = "DEVICE_CHANGED";
                typeof(ClassroomScreen).GetMethod("ShowReceipt", Hidden).Invoke(screen, new object[] { latest });
                var text = ClassText(screen);
                Assert.That(text, Does.Contain("Điểm lượt này").Or.Contain("This attempt"));
                Assert.That(text, Does.Contain("70/100"));
                Assert.That(text, Does.Contain("Điểm chính thức 85/100").Or.Contain("Official score 85/100"));
                Assert.That(account.Quiz.Score, Is.EqualTo(85));
                Assert.That(account.Quiz.Reason, Is.EqualTo("SUBMITTED"));
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MakeupReceiptDoesNotSettleAConflictingQuiz(bool conflictOnMakeup)
        {
            WithOpenQuiz((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.ParentId = "original";
                quiz.ParentTitle = "Original";
                var original = new ClassroomAssignment
                {
                    Id = quiz.ParentId, ClassroomId = quiz.ClassroomId, Kind = "quiz", Title = quiz.ParentTitle,
                    Completed = true, Status = "Closed", Reason = "VERIFYING", Score = null,
                    IncidentStatus = conflictOnMakeup ? "RESOLVED" : "VERIFYING", MissingScore = !conflictOnMakeup
                };
                if (conflictOnMakeup)
                {
                    quiz.Reason = quiz.IncidentStatus = "VERIFYING";
                    quiz.MissingScore = true;
                }
                var rows = new[] { original, quiz };
                LessonMember.Set(screen, "_assignments", rows);
                account.PendingAssignments = Task.FromResult(rows);
                var receipt = SavedReceipt(70);
                receipt.Reason = "SUBMITTED";
                typeof(ClassroomScreen).GetMethod("ShowReceipt", Hidden).Invoke(screen, new object[] { receipt });
                void CheckAttemptOnly()
                {
                    string text = ClassText(screen);
                    Assert.That(text, Does.Contain("Điểm lượt này").Or.Contain("This attempt"));
                    Assert.That(text, Does.Contain("70/100").And.Not.Contain("Official score").And.Not.Contain("Điểm chính thức"));
                    if (conflictOnMakeup) Assert.That(quiz.Score, Is.Null);
                }
                CheckAttemptOnly();
                PollClassroom(screen);
                CheckAttemptOnly();
                QuizClick(screen, "Return to quiz");
                Assert.That(ClassText(screen), Does.Not.Contain("Official score").And.Not.Contain("Điểm chính thức"));
            });
        }

        [TestCase(0, 0)]
        [TestCase(70, 85)]
        public void MakeupReceiptDisplaysOnlyTheRefreshedOfficialScore(int attempt, int accepted)
        {
            WithOpenQuiz((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.ParentId = "original";
                var original = new ClassroomAssignment
                {
                    Id = quiz.ParentId, ClassroomId = quiz.ClassroomId, Kind = "quiz", Title = "Original",
                    Completed = true, Status = "Closed", Score = 12
                };
                var rows = new[] { original, quiz };
                LessonMember.Set(screen, "_assignments", rows);
                account.PendingAssignments = Task.FromResult(rows);
                typeof(ClassroomScreen).GetMethod("ShowReceipt", Hidden).Invoke(screen, new object[] { SavedReceipt(attempt) });
                Assert.That(ClassText(screen), Does.Not.Contain("Official score").And.Not.Contain("Điểm chính thức"));
                original.Score = accepted;
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain($"Official score {accepted}/100").Or.Contain($"Điểm chính thức {accepted}/100"));
            });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OpeningQuizWaitsForCurrentStatusAndNeverCombinesOldCardWithNewReceipt(bool canceled)
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.Score = canceled ? 85 : (double?)null;
                account.Quiz.Completed = canceled;
                account.Quiz.CanPlay = !canceled;
                var receipt = SavedReceipt(canceled ? 0 : 75);
                receipt.Reason = canceled ? "CANCELED" : "SUBMITTED";
                account.History = new[] { receipt };
                var response = new TaskCompletionSource<ClassroomAssignment[]>();
                account.PendingAssignments = response.Task;
                QuizClick(screen, "Assignment card");
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(ClassText(screen), Does.Not.Contain("85/100").And.Not.Contain("75/100"));
                var latest = new ClassroomAssignment
                {
                    Id = account.Quiz.Id, ClassroomId = account.Quiz.ClassroomId, Kind = "quiz", Title = "Quiz",
                    Status = canceled ? "Canceled" : "Active", Reason = canceled ? "Incorrect paper" : "SUBMITTED",
                    Score = receipt.Score, Completed = true, CanPlay = false
                };
                response.SetResult(new[] { latest });
                Assert.That(LessonMember.Get(screen, "_assignment"), Is.SameAs(latest));
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(ClassText(screen), Does.Not.Contain("85/100").And.Contain(receipt.DisplayScore));
                if (canceled) Assert.That(ClassText(screen), Does.Contain("Incorrect paper"));
            });
        }

        [Test]
        public void FailedQuizOverviewRefreshDoesNotRestoreAStaleStartButton()
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.CanPlay = true;
                account.Change = "offline";
                QuizClick(screen, "Assignment card");
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                account.Change = null;
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Start quiz"), Has.Length.EqualTo(1));
            });
        }

        [Test]
        public void NeverStartedQuizDoesNotPromiseSubmissionAfterExpiryOrDuplicateManualOutcome()
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.DueAt = "2020-01-01T00:00:00Z";
                quiz.Completed = quiz.CanPlay = false;
                quiz.Reason = "NOT_STARTED";
                quiz.Score = 0;
                QuizClick(screen, "Assignment card");
                string text = ClassText(screen);
                Assert.That(text, Does.Contain("0/100").And.Not.Contain("Điểm của bạn sẽ xuất hiện")
                    .And.Not.Contain("Your score will appear"));
                quiz.Completed = true;
                quiz.Reason = "DEVICE_CHANGED";
                quiz.QuizOutcome = "BLANK_PAPER";
                PollClassroom(screen);
                text = ClassText(screen);
                Assert.That(text, Does.Contain("đổi thiết bị").Or.Contain("device change"));
                Assert.That(text, Does.Contain("Nộp trắng").Or.Contain("Submitted blank"));
                quiz.Reason = quiz.QuizOutcome = "NO_CORRECT_ANSWER";
                PollClassroom(screen);
                var rows = screen.GetComponentsInChildren<TMP_Text>();
                Assert.That(rows.Count(row => row.text is "Không có câu nào đúng đủ" or "No fully correct answers"), Is.EqualTo(1));
            });
        }

        [TestCase("Closed")]
        [TestCase("Canceled")]
        public void StoppingQuizDismissesPendingConfirmationWithoutSubmitting(string status)
        {
            WithOpenQuiz((account, screen) =>
            {
                QuizClick(screen, "Submit quiz");
                account.Quiz.Status = status;
                account.Quiz.CanPlay = false;
                account.Quiz.Reason = "Instructor decision";
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Empty);
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(LessonMember.Get(screen, "_attempt"), Is.Null);
                Assert.That(account.First, Is.Null);
                Assert.That(ClassText(screen), Does.Contain("Instructor decision"));
            });
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void RevocationRemovesVisibleAnswerKeyEvenIfReceiptLoadingFails(bool cancel, bool historyDown)
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Status = "Closed";
                quiz.CanPlay = false;
                quiz.Completed = true;
                quiz.Score = 85;
                quiz.AnswersPublished = true;
                quiz.Questions[0].OptionIds = new[] { "a", "b" };
                quiz.Questions[0].CorrectOptionIds = new[] { "a" };
                quiz.Questions[0].Explanation = "Published solution";
                account.History = new[] { SavedReceipt(85) };
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("Published solution").And.Contain("85/100"));
                if (cancel)
                {
                    quiz.Status = "Canceled";
                    quiz.Reason = "Withdrawn quiz";
                    quiz.Score = 0;
                }
                quiz.AnswersPublished = false;
                if (historyDown) account.Change = "historyDown";
                PollClassroom(screen);
                Assert.That(LessonMember.Get(screen, "_review"), Is.Null);
                Assert.That(ClassText(screen), Does.Not.Contain("Published solution"));
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                if (cancel)
                    Assert.That(ClassText(screen), Does.Not.Contain("85/100").And.Contain("0/100").And.Contain("Withdrawn quiz"));
                else Assert.That(ClassText(screen), Does.Contain("85/100"));
            });
        }

        [Test]
        public void PublishedReviewUsesReceiptIdsAndDistinguishesBlankFromMissingAnswers()
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Status = "Closed";
                quiz.CanPlay = false;
                quiz.Completed = true;
                quiz.Score = 50;
                quiz.AnswersPublished = true;
                foreach (var q in quiz.Questions)
                {
                    q.OptionIds = new[] { "b", "a" };
                    q.CorrectOptionIds = new[] { "a", "b" };
                }
                var older = SavedReceipt(50);
                older.Id = "best";
                older.Answers = new[]
                {
                    new ClassroomQuizResponse { QuestionId = "two", SelectedOptionIds = Array.Empty<string>() },
                    new ClassroomQuizResponse { QuestionId = "one", SelectedOptionIds = new[] { "b", "a" } }
                };
                var latest = SavedReceipt(0);
                latest.Answers = new[]
                {
                    new ClassroomQuizResponse { QuestionId = "two", SelectedOptionIds = new[] { "a" } }
                };
                account.History = new[] { latest, older };
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("Fully correct").Or.Contain("Đúng đủ"));
                Assert.That(ClassText(screen), Does.Contain("Unanswered").Or.Contain("Bỏ trống"));
                QuizClick(screen, "Newer quiz receipt");
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("Incorrect or incomplete").Or.Contain("Sai hoặc chưa đủ"));
                Assert.That(ClassText(screen), Does.Contain("Answer details unavailable").Or.Contain("Không có dữ liệu trả lời"));
                Assert.That(ClassText(screen), Does.Not.Contain("Unanswered").And.Not.Contain("Bỏ trống"));
                QuizClick(screen, "Older quiz receipt");
                Assert.That(ClassText(screen), Does.Contain("Fully correct").Or.Contain("Đúng đủ"));
                quiz.AnswersPublished = false;
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Newer quiz receipt"), Is.Empty);
                Assert.That(ClassText(screen), Does.Not.Contain("1 + 1").And.Not.Contain("2 + 2"));
            });
        }

        [Test]
        public void CanceledQuizReplacesVisibleScoreWithoutAnAnswerKeyOrAvailableHistory()
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.Status = "Closed";
                account.Quiz.Score = 85;
                account.History = new[] { SavedReceipt(85) };
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("85/100"));
                account.Quiz.Status = "Canceled";
                account.Quiz.Score = 0;
                account.Quiz.Reason = "Incorrect paper";
                account.Change = "historyDown";
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Not.Contain("85/100").And.Contain("0/100").And.Contain("Incorrect paper"));
            });
        }

        [Test]
        public void CancellationDropsChallengeCongratulationsButKeepsCompletionEvidence()
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Kind = "challenge";
                quiz.LessonIds = quiz.CompletedLessonIds = new[] { "bubble" };
                quiz.Completed = true;
                quiz.Score = 70;
                QuizClick(screen, "Challenge tab");
                QuizClick(screen, "Assignment card");
                LessonMember.Set(screen, "_challengeFeedback", new ChallengeSetFeedback { CompletedLessons = 1, TotalLessons = 1 });
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("70/100"));
                quiz.Status = "Canceled";
                quiz.CanPlay = false;
                quiz.Score = 0;
                quiz.Reason = "Withdrawn challenge";
                PollClassroom(screen);
                Assert.That(LessonMember.Get(screen, "_challengeFeedback"), Is.Null);
                Assert.That(ClassText(screen), Does.Contain("0/100").And.Contain("Withdrawn challenge").And.Contain("1/1"));
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReplacementRetiresTheOldDraftButReconnectionToTheSameQuizDoesNot(bool alreadyStarted)
        {
            WithOpenQuiz((account, screen) =>
            {
                var draft = (ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt");
                var quiz = account.Quiz;
                quiz.QuizStarted = true;
                quiz.CanPlay = true;
                quiz.QuizAttemptId = draft.ClientAttemptId;
                account.Change = "offline";
                PollClassroom(screen);
                account.Change = null;
                PollClassroom(screen);
                Assert.That(LessonMember.Get(screen, "_attempt"), Is.SameAs(draft));
                Assert.That(draft.AnsweredCount, Is.EqualTo(1));
                QuizClick(screen, "Submit quiz");
                quiz.QuizStarted = alreadyStarted;
                quiz.QuizAttemptId = alreadyStarted ? Guid.NewGuid() : null;
                PollClassroom(screen);
                Assert.That(LessonMember.Get(screen, "_attempt"), Is.Null);
                Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Empty);
                Assert.That(QuizButtons(screen, "Submit quiz"), Is.Empty);
                Assert.That(account.First, Is.Null);
                QuizClick(screen, "Start quiz");
                var next = (ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt");
                Assert.That(next.ClientAttemptId, Is.Not.EqualTo(draft.ClientAttemptId));
                Assert.That(next.AnsweredCount, Is.Zero);
            });
        }

        [Test]
        public void RecoveredOriginalReceiptDoesNotEndTheReplacementInProgress()
        {
            WithOpenQuiz((account, screen) =>
            {
                var draft = (ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt");
                var session = new ClassroomQuizSession { StartedAt = account.ServerNow.ToString("O") };
                typeof(ClassroomScreen).GetMethod("StartSessionClock", Hidden).Invoke(screen, new object[] { session });
                var old = SavedReceipt(85);
                old.SubmittedAt = account.ServerNow.AddMinutes(-1).ToString("O");
                account.History = new[] { old };
                void Recover() => ((Task)typeof(ClassroomScreen).GetMethod("RecoverReceiptAsync", Hidden)
                    .Invoke(screen, new object[] { draft })).GetAwaiter().GetResult();
                Recover();
                Assert.That(LessonMember.Get(screen, "_submitted"), Is.Null);
                Assert.That(QuizButtons(screen, "Submit quiz"), Has.Length.EqualTo(1));
                var latest = SavedReceipt(75);
                latest.Id = "replacement";
                latest.SubmittedAt = account.ServerNow.AddMinutes(1).ToString("O");
                account.History = new[] { old, latest };
                Recover();
                Assert.That(LessonMember.Get(screen, "_submitted"), Is.SameAs(latest));
            });
        }

        [TestCase(2, false)]
        [TestCase(0, false)]
        [TestCase(0, true)]
        public void ConfirmedReplacementRightIsIndependentOfHistoryDetail(int total, bool unavailable)
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.Score = 85;
                account.Quiz.Completed = true;
                account.Quiz.CanPlay = true;
                account.History = new[] { SavedReceipt(85, total) };
                if (unavailable) account.Change = "historyDown";
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("85/100"));
                if (total == 0 && !unavailable)
                    Assert.That(ClassText(screen), Does.Contain("Question details unavailable").Or.Contain("Không có chi tiết từng câu"));
                Assert.That(QuizButtons(screen, "Start quiz"), Has.Length.EqualTo(1));
                account.Quiz.CanPlay = false;
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
            });
        }

        [Test]
        public void CustomInputHidesLegacyDifficultyAndMaintenanceDisablesPlayAndDemo()
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Kind = "challenge";
                quiz.CanPlay = true;
                quiz.LessonIds = new[] { "bubble" };
                quiz.LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration
                    { Input = new[] { 3, 2, 1 }, Difficulty = "easy" } };
                var lessons = (Dictionary<string, LessonDefinition>)LessonMember.Get(screen, "_lessons");
                lessons["bubble"] = new LessonDefinition { id = "bubble", title = "Bubble Sort", hasPlayableContent = true };
                QuizClick(screen, "Challenge tab");
                QuizClick(screen, "Assignment card");
                LessonMember.Set(screen, "_challengeFeedback", new ChallengeSetFeedback
                {
                    Lessons = new[] { new ChallengeLessonFeedback { LessonId = "bubble", Difficulty = "easy", IncorrectFirstResponses = 1 } }
                });
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("Custom input").Or.Contain("Dãy giảng viên nhập"));
                Assert.That(ClassText(screen), Does.Not.Contain("Độ khó được giao").And.Not.Contain("Assigned difficulty"));
                Assert.That(QuizButtons(screen, "Review challenge demo"), Has.Length.EqualTo(1));
                Assert.That(QuizButtons(screen, "Assigned lesson"), Has.Length.EqualTo(1));
                var services = (ApplicationServices)LessonMember.Get(screen, "_services");
                services.Progress.ApplyLessonRules(new[] { new LessonRule { Id = "bubble", Published = false } });
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("đang bảo trì").Or.Contain("under maintenance"));
                Assert.That(QuizButtons(screen, "Assigned lesson"), Is.Empty);
                Assert.That(QuizButtons(screen, "Review challenge demo"), Is.Empty);
            });
        }

        [TestCase("challenge")]
        [TestCase("quiz")]
        public void MakeupDisplaysItsOriginalAndLockedSingleStageCannotLaunch(string kind)
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Kind = kind;
                quiz.Title = "New paper";
                quiz.ParentTitle = "Original assessment";
                quiz.ParentId = "original";
                quiz.CanPlay = true;
                quiz.DueAt = "2099-01-01T17:00:00Z";
                if (kind == "challenge")
                {
                    var lessons = (Dictionary<string, LessonDefinition>)LessonMember.Get(screen, "_lessons");
                    lessons["bubble"] = new LessonDefinition { id = "bubble", title = "Bubble Sort", hasPlayableContent = true };
                    quiz.LessonIds = new[] { "bubble" };
                    quiz.LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration
                        { Stages = new[] { new AssignedStage { Stage = 3 } } } };
                    quiz.LockedStages = new() { ["bubble"] = new[] { 3 } };
                    QuizClick(screen, "Challenge tab");
                }
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("Original assessment"));
                QuizClick(screen, "Assignment card");
                Assert.That(ClassText(screen), Does.Contain("Original assessment").And.Contain("2099"));
                Assert.That(ClassText(screen), Does.Contain("Lỗi hệ thống, cần làm bù").Or.Contain("Makeup required"));
                if (kind == "challenge")
                    Assert.That(ClassText(screen), Does.Contain("thiếu kết quả chặng trước").Or.Contain("earlier stage is missing"));
                quiz.Score = 70;
                quiz.Completed = true;
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("Điểm đợt bù 70/100").Or.Contain("Makeup score 70/100"));
                if (kind != "challenge") return;
                Assert.That(QuizButtons(screen, "Assigned lesson"), Is.Empty);
                quiz.LockedStages.Clear();
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Assigned lesson"), Has.Length.EqualTo(1));
                Assert.That(ClassText(screen), Does.Not.Contain("thiếu kết quả chặng trước").And.Not.Contain("earlier stage is missing"));
            });
        }

        [Test]
        public void VerificationAndConfirmedLossAreSeparateFromCompletionAndScore()
        {
            WithClassroom((account, screen) =>
            {
                var quiz = account.Quiz;
                quiz.Status = "Closed";
                quiz.Completed = false;
                quiz.MissingScore = true;
                quiz.Reason = "VERIFYING";
                QuizClick(screen, "Assignment card");
                string text = ClassText(screen);
                Assert.That(text, Does.Contain("xác minh").Or.Contain("verifying"));
                Assert.That(text, Does.Contain("Chưa hoàn thành").Or.Contain("Incomplete"));
                Assert.That(text, Does.Not.Contain("0/100").And.Not.Contain("Chưa có lượt nộp"));
                quiz.IncidentStatus = "CONFIRMED";
                PollClassroom(screen);
                text = ClassText(screen);
                Assert.That(text, Does.Contain("Đã xác nhận lỗi hệ thống").Or.Contain("system error was confirmed"));
                Assert.That(text, Does.Not.Contain("xác minh").And.Not.Contain("verifying").And.Not.Contain("0/100"));
                quiz.Completed = true;
                quiz.IncidentStatus = "RESOLVED";
                quiz.Reason = "MAKEUP_PENDING";
                PollClassroom(screen);
                text = ClassText(screen);
                Assert.That(text, Does.Contain("Đã hoàn thành").Or.Contain("Completed"));
                Assert.That(text, Does.Contain("Đang chờ kết quả đợt bù").Or.Contain("Waiting for the makeup result"));
                Assert.That(text, Does.Not.Contain("0/100").And.Not.Contain("MAKEUP_PENDING"));
                quiz.Completed = false;
                quiz.IncidentStatus = "FINAL_LOSS";
                quiz.Reason = "LOST_RESULT";
                quiz.Score = 0;
                PollClassroom(screen);
                Assert.That(ClassText(screen), Does.Contain("0/100"));
                Assert.That(ClassText(screen), Does.Contain("không khôi phục được").Or.Contain("could not be recovered"));
            });
        }

        [TestCase("Canceled", 0)]
        [TestCase("Closed", 85)]
        public void RestoringClassDoesNotReopenStoppedQuiz(string status, int score)
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.Status = status;
                account.Quiz.Score = score;
                account.Quiz.Completed = true;
                account.Quiz.CanPlay = false;
                account.History = new[] { SavedReceipt(score) };
                QuizClick(screen, "Assignment card");
                account.Change = "classArchived";
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                account.Change = null;
                PollClassroom(screen);
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(ClassText(screen), Does.Contain(score + "/100"));
            });
        }
    }
}

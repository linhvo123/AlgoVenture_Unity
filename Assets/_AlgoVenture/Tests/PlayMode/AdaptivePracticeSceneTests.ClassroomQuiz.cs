using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        private sealed class QuizAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame, IAccountRevisions,
            IPendingLessonChallenge, IClassroomHistory, IInstructorPreview
        {
            internal readonly ClassroomAssignment Quiz = new()
            {
                Id = "quiz", ClassroomId = "room", Title = "Quiz", Kind = "quiz", SubmitOnLeave = false,
                Questions = new[]
                {
                    new ClassroomQuizQuestion { Id = "one", Prompt = "1 + 1", Options = new[] { "2", "3" } },
                    new ClassroomQuizQuestion { Id = "two", Prompt = "2 + 2", Options = new[] { "3", "4" } }
                }
            };

            internal ClassroomQuizSubmission First, Retry;
            internal Task<ClassroomAssignment[]> PendingAssignments;
            internal string Change;
            public bool CanPreviewAssignments { get; set; }
            public Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation) =>
                ((IAccountGame)this).LoadClassroomsAsync(cancellation);
            public Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string id, CancellationToken cancellation) =>
                ((IAccountGame)this).LoadClassroomAssignmentsAsync(id, cancellation);
            public Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation) =>
                Task.FromResult(new AssignmentPreview { Assignment = Quiz });
            public Task<AssignmentPreview> LoadStagePreviewAsync(string assignmentId, string lessonId, int stage,
                CancellationToken cancellation) => LoadAssignmentPreviewAsync(assignmentId, cancellation);
            internal int LeaveRequests;
            internal string ConfirmedWork;
            internal ClassroomQuizResult[] History = Array.Empty<ClassroomQuizResult>();
            Task IAccountGame.CloseAsync()
            {
                IsSignedIn = false;
                return Task.CompletedTask;
            }
            public int NotificationRevision => 0;
            public int ClassroomRevision { get; set; }
            internal int HistoryRequests;
            internal DepartedClass[] Former = Array.Empty<DepartedClass>();
            public Task<DepartedClass[]> LoadClassHistoryAsync(CancellationToken cancellation)
            {
                HistoryRequests++;
                if (Change == "departedDown") throw new GameServiceException("History unavailable", 503);
                return Task.FromResult(Former);
            }
            public bool InForeground => true;
            public DateTimeOffset ServerNow { get; set; } = DateTimeOffset.UtcNow;
            public bool HasPendingLessonChallenge(string assignmentId, string lessonId, int stage = 1) =>
                assignmentId == "pending" && lessonId == "linear";

            Task<LearnerClassroom[]> IAccountGame.LoadClassroomsAsync(CancellationToken cancellation) =>
                Task.FromResult(Change == "left" ? Array.Empty<LearnerClassroom>() : new[] { new LearnerClassroom
                {
                    Id = Quiz.ClassroomId, Title = "Class", ArchivedAt = Change == "classArchived" ? "2026-01-01" : null,
                    LockedAt = Change == "locked" ? "2026-01-02" : null
                } });

            Task<ClassroomAssignment[]> IAccountGame.LoadClassroomAssignmentsAsync(string id, CancellationToken cancellation) =>
                PendingAssignments ?? Task.FromResult(Change switch
                {
                    "offline" => throw new GameServiceException("Offline", 503),
                    "removed" => Array.Empty<ClassroomAssignment>(),
                    "quizArchived" => new[] { new ClassroomAssignment
                    {
                        Id = Quiz.Id, ClassroomId = id, Title = Quiz.Title, Kind = Quiz.Kind, ArchivedAt = "2026-01-01"
                    } },
                    _ => new[] { Quiz }
                });

            Task IAccountGame.LeaveClassroomAsync(ClassroomLeaveConfirmation confirmation, CancellationToken cancellation)
            {
                LeaveRequests++;
                ConfirmedWork = confirmation.WorkHeader;
                if (Change == "race")
                {
                    Quiz.SubmitOnLeave = true;
                    Change = null;
                    throw new GameServiceException("Changed work", 409);
                }
                Change = "left";
                return Task.CompletedTask;
            }

            Task<ClassroomAssignment> IAccountGame.LoadClassroomQuizAsync(string room, string quiz, CancellationToken cancellation) =>
                Task.FromResult(Quiz);

            Task<ClassroomQuizResult[]> IAccountGame.LoadClassroomQuizAttemptsAsync(string id, CancellationToken cancellation) =>
                Change == "historyDown" ? throw new GameServiceException("History unavailable", 503) : Task.FromResult(History);

            Task<ClassroomQuizResult> IAccountGame.SubmitClassroomQuizAsync(string id, ClassroomQuizSubmission submission,
                CancellationToken cancellation)
            {
                if (First == null)
                {
                    First = submission;
                    throw new GameServiceException("timeout", 408);
                }
                Retry = submission;
                return Task.FromResult(new ClassroomQuizResult
                    { Id = "receipt", AssignmentId = id, ScorePercent = 100, CorrectCount = 2, Total = 2 });
            }
        }

        private static void WithOpenQuiz(Action<QuizAccount, ClassroomScreen> exercise) =>
            WithClassroom((account, screen) =>
            {
                QuizClick(screen, "Assignment card");
                QuizClick(screen, "Start quiz");
                QuizClick(screen, "Quiz option");
                exercise(account, screen);
            });

        private static void WithClassroom(Action<QuizAccount, ClassroomScreen> exercise, bool instructor = false)
        {
            var account = new QuizAccount { CanPreviewAssignments = instructor };
            var services = Services(account);
            services.SetClassroomReturn(account.Quiz.ClassroomId, null);
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            var canvas = new GameObject("Quiz QA", typeof(RectTransform), typeof(Canvas));
            try
            {
                var font = TMP_Settings.defaultFontAsset;
                var screen = ClassroomScreen.Create(canvas.transform, services, catalog, font, font, () => { }, true);
                exercise(account, screen);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
                Object.DestroyImmediate(catalog);
            }
        }

        private static Button[] QuizButtons(ClassroomScreen screen, string name) =>
            screen.GetComponentsInChildren<Button>().Where(button => button.name == name && button.interactable).ToArray();

        private static void QuizClick(ClassroomScreen screen, string name, int index = 0)
        {
            var buttons = QuizButtons(screen, name);
            Assert.That(buttons.Length, Is.GreaterThan(index), name);
            buttons[index].onClick.Invoke();
        }

        [Test]
        public void MidnightExtensionIsDistinctFromAnInclusiveDateInVietnamTime()
        {
            var method = typeof(ClassroomScreen).GetMethod("Deadline",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var assignment = new ClassroomAssignment { DueAt = "2099-01-15T17:00:00Z" };
            var inclusive = (string)method.Invoke(null, new object[] { assignment });
            Assert.That(inclusive, Does.Contain("15/01/2099").Or.Contain("1/15/2099"));
            Assert.That(inclusive, Does.Not.Contain("23:59"));
            assignment.PreciseDeadline = true;
            var midnight = (string)method.Invoke(null, new object[] { assignment });
            Assert.That(midnight, Does.Contain("16/01/2099").Or.Contain("1/16/2099"));
            Assert.That(midnight, Does.Contain("00:00").Or.Contain("12:00"));
            Assert.That(midnight, Does.Contain("UTC+7"));
        }

        [Test]
        public void QuizOverviewShowsAttemptLimitScaleAndDeviceRuleBeforeStarting()
        {
            WithClassroom((account, screen) =>
            {
                account.Quiz.DueAt = account.ServerNow.AddDays(1).ToString("O");
                QuizClick(screen, "Assignment card");
                var text = string.Join(" ", screen.GetComponentsInChildren<TMP_Text>().Select(label => label.text));
                Assert.That(text, Does.Contain("1 lượt làm").Or.Contain("1 attempt"));
                Assert.That(text, Does.Contain("100"));
                Assert.That(text, Does.Contain("cả hai thiết bị").Or.Contain("both devices"));
                Assert.That(QuizButtons(screen, "Start quiz"), Has.Length.EqualTo(1));
            });
        }

        [Test]
        public void ReopeningQuizKeepsServerSaveTimeAndDelayedAcknowledgementsCannotRevertExtensions()
        {
            WithOpenQuiz((account, screen) =>
            {
                var first = account.ServerNow.AddMinutes(1);
                var later = first.AddMinutes(10);
                account.Quiz.DueAt = first.ToString("O");
                var session = new ClassroomQuizSession
                {
                    Revision = 1, SavedAt = account.ServerNow.ToString("O"), ExpiresAt = first.ToString("O")
                };
                typeof(ClassroomScreen).GetMethod("StartSessionClock", Hidden).Invoke(screen, new object[] { session });
                Assert.That(LessonMember.Get(screen, "_lastConfirmed"), Is.EqualTo(account.ServerNow));
                var observe = typeof(ClassroomScreen).GetMethod("ObserveExpiry", Hidden);
                observe.Invoke(screen, new object[] { later });
                observe.Invoke(screen, new object[] { first });
                Assert.That(typeof(ClassroomScreen).GetProperty("Cutoff", Hidden).GetValue(screen), Is.EqualTo(later));
            });
        }

        [Test]
        public void AFailedWorkListNeverEnablesLeaveAndATemporaryLockHidesTheAction()
        {
            WithClassroom((account, screen) =>
            {
                account.Change = "offline";
                QuizClick(screen, "Leave classroom");
                Assert.That(QuizButtons(screen, "Confirm leave"), Is.Empty);
                Assert.That(QuizButtons(screen, "Leave classroom"), Is.Empty);
                account.Change = "locked";
                QuizClick(screen, "Refresh classroom");
                Assert.That(QuizButtons(screen, "Leave classroom"), Is.Empty);
                Assert.That(account.LeaveRequests, Is.Zero);
                account.Change = null;
                QuizClick(screen, "Refresh classroom");
                Assert.That(QuizButtons(screen, "Leave classroom"), Has.Length.EqualTo(1));
            });
        }

        [Test]
        public void StayingInClassRechecksAvailabilityEvenWithoutARevisionChange()
        {
            WithClassroom((account, screen) =>
            {
                QuizClick(screen, "Leave classroom");
                var poll = typeof(ClassroomScreen).GetMethod("PollAvailabilityAsync", Hidden);
                ((Task)poll.Invoke(screen, null)).GetAwaiter().GetResult();
                QuizClick(screen, "Cancel leaving");
                Assert.That(account.LeaveRequests, Is.Zero);
                Assert.That(QuizButtons(screen, "Assignment card"), Has.Length.EqualTo(1));
                Assert.That((float)LessonMember.Get(screen, "_nextAvailabilityRefresh"), Is.LessThanOrEqualTo(Time.unscaledTime));
            });
        }

        [Test]
        public void LeaveRechecksTheListAndWaitsForNewConsentAfterAConflict()
        {
            WithClassroom((account, screen) =>
            {
                QuizClick(screen, "Leave classroom");
                QuizClick(screen, "Cancel leaving");
                Assert.That(account.LeaveRequests, Is.Zero);
                QuizClick(screen, "Leave classroom");
                account.Change = "race";
                QuizClick(screen, "Confirm leave");
                Assert.That(account.LeaveRequests, Is.EqualTo(1));
                Assert.That(account.ConfirmedWork, Is.EqualTo("none"));
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "• Quiz"), Is.True);
                QuizClick(screen, "Confirm leave");
                Assert.That(account.LeaveRequests, Is.EqualTo(2));
                Assert.That(account.ConfirmedWork, Is.EqualTo("quiz"));
                Assert.That(QuizButtons(screen, "Confirm leave"), Is.Empty);
            });
        }

        [TestCase("left")]
        [TestCase("removed")]
        [TestCase("classArchived")]
        [TestCase("quizArchived")]
        [TestCase("locked")]
        public void ClassroomPreservesTheQuizOnlyForTemporaryLockAndWithdrawsSubmissionWhenAccessEnds(string change)
        {
            WithOpenQuiz((account, screen) =>
            {
                void Poll() => ((Task)typeof(ClassroomScreen).GetMethod("PollAvailabilityAsync", Hidden)
                    .Invoke(screen, null)).GetAwaiter().GetResult();
                QuizClick(screen, "Submit quiz");
                Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Not.Empty);
                account.Change = change;
                Poll();
                Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Empty, change);
                Assert.That(QuizButtons(screen, "Submit quiz"), Is.Empty);
                Assert.That(QuizButtons(screen, "Quiz option"), Is.Empty);
                Assert.That(account.First, Is.Null);
                var draft = (ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt");
                if (change != "locked")
                {
                    Assert.That(draft, Is.Null);
                    Assert.That(screen.CanLeaveBottomTab(), Is.True);
                    Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                    return;
                }
                Assert.That(draft.SelectedIndex(0), Is.Zero);
                Assert.That(draft.Submission, Is.Null);
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                QuizClick(screen, "Continue quiz");
                account.Change = null;
                Poll();
                Assert.That(QuizButtons(screen, "Submit quiz"), Is.Not.Empty);
                Assert.That(QuizButtons(screen, "Quiz option"), Has.Length.EqualTo(2));
                Assert.That(LessonMember.Get(screen, "_attempt"), Is.SameAs(draft));
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SigningOutProtectsTheQuizDraftAndPendingReceipt(bool pending)
        {
            WithOpenQuiz((account, screen) =>
            {
                if (pending)
                {
                    QuizClick(screen, "Submit quiz");
                    QuizClick(screen, "Confirm quiz action");
                }
                var owner = new GameObject("Quiz logout");
                owner.SetActive(false);
                var map = owner.AddComponent<WorldMapFlow>();
                try
                {
                    LessonMember.Set(map, "_services", LessonMember.Get(screen, "_services"));
                    LessonMember.Set(map, "_classroom", screen);
                    void SignOut() => ((Task)typeof(WorldMapFlow).GetMethod("OpenProfileAccount", Hidden)
                        .Invoke(map, null)).GetAwaiter().GetResult();

                    LessonMember.Set(screen, "_busy", true);
                    SignOut();
                    Assert.That(account.IsSignedIn, Is.True);
                    Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Empty);
                    LessonMember.Set(screen, "_busy", false);
                    SignOut();
                    Assert.That(account.IsSignedIn, Is.True);
                    Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Not.Empty);
                    QuizClick(screen, "Continue quiz");
                    var attempt = (ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt");
                    Assert.That(attempt.SelectedIndex(0), Is.Zero);
                    if (pending)
                    {
                        QuizClick(screen, "Retry quiz submission");
                        Assert.That(account.Retry, Is.SameAs(account.First));
                    }
                    else Assert.That(attempt.Submission, Is.Null);
                }
                finally
                {
                    LessonMember.Set(map, "_services", null);
                    Object.DestroyImmediate(owner);
                }
            });
        }

        [Test]
        public void ConfirmingAbandonSubmitsTheCurrentSelectionRatherThanDiscardingIt()
        {
            WithOpenQuiz((account, screen) =>
            {
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                QuizClick(screen, "Confirm quiz action");
                Assert.That(account.First.Abandon, Is.True);
                Assert.That(account.First.Answers[0].SelectedOptionIds, Is.EqualTo(new[] { "0" }));
                QuizClick(screen, "Retry quiz submission");
                Assert.That(account.Retry, Is.SameAs(account.First));
                Assert.That(screen.CanLeaveBottomTab(), Is.True);
            });
        }

        [Test]
        public void QuizDeadlineClosesAConfirmationWithoutSealingTheDraft()
        {
            WithOpenQuiz((account, screen) =>
            {
                account.Quiz.DueAt = account.ServerNow.AddMinutes(1).ToString("O");
                QuizClick(screen, "Submit quiz");
                account.ServerNow = account.ServerNow.AddMinutes(1);
                account.Change = "historyDown";
                QuizClick(screen, "Confirm quiz action");
                Assert.That(account.First, Is.Null);
                Assert.That(QuizButtons(screen, "Submit quiz"), Is.Empty);
                Assert.That(QuizButtons(screen, "Quiz option"), Is.Empty);
                Assert.That(ClassText(screen), Does.Not.Contain("1 + 1").And.Not.Contain("2 + 2"));
                Assert.That(screen.GetComponentsInChildren<Button>().Any(b => b.name == "Quiz option"), Is.False);
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
            });
        }

        [Test]
        public void ATimeoutCanStillRecoverItsReceiptAfterTheDeadline()
        {
            WithOpenQuiz((account, screen) =>
            {
                account.Quiz.DueAt = account.ServerNow.AddMinutes(1).ToString("O");
                QuizClick(screen, "Submit quiz");
                QuizClick(screen, "Confirm quiz action");
                account.ServerNow = account.ServerNow.AddMinutes(2);
                QuizClick(screen, "Retry quiz submission");
                Assert.That(account.Retry, Is.SameAs(account.First));
                Assert.That(screen.CanLeaveBottomTab(), Is.True);
            });
        }

        [TestCase(true)]
        [TestCase(false)]
        public void QuizReceiptWinsOverAnEarlierAssignmentPoll(bool delayed)
        {
            WithOpenQuiz((account, screen) =>
            {
                var expiry = account.ServerNow.AddHours(1).ToString("O");
                var stale = new ClassroomAssignment
                {
                    Id = account.Quiz.Id, ClassroomId = account.Quiz.ClassroomId, Title = "Quiz", Kind = "quiz",
                    QuizStarted = true, CanPlay = true, Completed = false, SubmitOnLeave = true,
                    DueAt = expiry, QuizExpiresAt = expiry,
                    QuizAttemptId = ((ClassroomQuizAttempt)LessonMember.Get(screen, "_attempt")).ClientAttemptId
                };
                var response = new TaskCompletionSource<ClassroomAssignment[]>();
                account.PendingAssignments = response.Task;
                var poll = (Task)typeof(ClassroomScreen).GetMethod("PollAvailabilityAsync", Hidden).Invoke(screen, null);
                Assert.That(poll.IsCompleted, Is.False);
                if (!delayed) response.SetResult(new[] { stale });
                QuizClick(screen, "Submit quiz");
                QuizClick(screen, "Confirm quiz action");
                QuizClick(screen, "Retry quiz submission");
                if (delayed) response.SetResult(new[] { stale });
                Assert.That(poll.IsCompletedSuccessfully, Is.True);
                QuizClick(screen, "Return to quiz");
                var card = ((ClassroomAssignment[])LessonMember.Get(screen, "_assignments")).Single();
                Assert.That(card, Is.SameAs(LessonMember.Get(screen, "_assignment")));
                Assert.That(card.CanPlay, Is.False);
                Assert.That(card.Completed, Is.True);
                Assert.That(card.InProgress, Is.False);
                Assert.That(card.QuizStarted, Is.False);
                Assert.That(card.QuizAttemptId, Is.Null);
                Assert.That(card.QuizExpiresAt, Is.Null);
                Assert.That((ClassroomQuizResult[])LessonMember.Get(screen, "_history"), Has.Length.EqualTo(1));
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
            });
        }

        [TestCase(-5, -10, true)]
        [TestCase(5, 10, false)]
        [TestCase(5, 5, false)]
        public void QuizAvailabilityFollowsServerTime(int dueMinutes, int serverMinutes, bool canStart)
        {
            WithOpenQuiz((account, screen) =>
            {
                var deviceTime = DateTimeOffset.UtcNow;
                account.Quiz.DueAt = deviceTime.AddMinutes(dueMinutes).ToString("O");
                account.ServerNow = deviceTime.AddMinutes(serverMinutes);
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                QuizClick(screen, "Confirm quiz action");
                Assert.That(account.First != null, Is.EqualTo(canStart));
                if (canStart) Assert.That(account.First.Abandon, Is.True);
                else Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
            });
        }

        [Test]
        public void LeavingAfterTimeoutRequiresConfirmationAndChecksHistoryBeforeRestart()
        {
            WithOpenQuiz((account, screen) =>
            {
                QuizClick(screen, "Submit quiz");
                QuizClick(screen, "Confirm quiz action");
                typeof(ClassroomScreen).GetMethod("Back", Hidden).Invoke(screen, null);
                Assert.That(QuizButtons(screen, "Confirm quiz action"), Is.Not.Empty);
                QuizClick(screen, "Continue quiz");
                Assert.That(QuizButtons(screen, "Retry quiz submission"), Is.Not.Empty);
                account.History = new[] { new ClassroomQuizResult { Id = "saved", AssignmentId = account.Quiz.Id,
                    CorrectCount = 1, Total = 2, ScorePercent = 50 } };
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                QuizClick(screen, "Confirm quiz action");
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "50/100"), Is.True);
            });
        }

        [Test]
        public void ClassroomKeepsDraftOnTabSwitchAndRetriesTheSameSubmission()
        {
            WithOpenQuiz((account, screen) =>
            {
                void Click(string name, int index = 0) => QuizClick(screen, name, index);
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                Click("Continue quiz");
                Click("Next");
                Click("Quiz option", 1);
                Click("Submit quiz");
                Click("Confirm quiz action");
                Assert.That(QuizButtons(screen, "Quiz option"), Is.Empty);
                Assert.That(account.First.Answers.Select(answer => answer.SelectedIndex), Is.EqualTo(new[] { 0, 1 }));
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                Click("Continue quiz");
                Click("Retry quiz submission");
                Assert.That(account.Retry.ClientAttemptId, Is.EqualTo(account.First.ClientAttemptId));
                Assert.That(account.Retry.Answers, Is.EqualTo(account.First.Answers));
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "100/100"), Is.True);
                Click("Return to quiz");
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(screen.CanLeaveBottomTab(), Is.True);
            });
        }
    }
}

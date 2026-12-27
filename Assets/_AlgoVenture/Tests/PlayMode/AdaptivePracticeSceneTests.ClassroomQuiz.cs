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
        private sealed class QuizAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame, IAccountRevisions, IPendingLessonChallenge
        {
            internal readonly ClassroomAssignment Quiz = new()
            {
                Id = "quiz", ClassroomId = "room", Title = "Quiz", Kind = "quiz",
                Questions = new[]
                {
                    new ClassroomQuizQuestion { Id = "one", Prompt = "1 + 1", Options = new[] { "2", "3" } },
                    new ClassroomQuizQuestion { Id = "two", Prompt = "2 + 2", Options = new[] { "3", "4" } }
                }
            };

            internal ClassroomQuizSubmission First, Retry;
            internal string Change;
            internal ClassroomQuizResult[] History = Array.Empty<ClassroomQuizResult>();
            Task IAccountGame.CloseAsync()
            {
                IsSignedIn = false;
                return Task.CompletedTask;
            }
            public int NotificationRevision => 0;
            public int ClassroomRevision => 0;
            public bool InForeground => true;
            public DateTimeOffset ServerNow { get; set; } = DateTimeOffset.UtcNow;
            public bool HasPendingLessonChallenge(string assignmentId, string lessonId, int stage = 1) =>
                assignmentId == "pending" && lessonId == "linear";

            Task<LearnerClassroom[]> IAccountGame.LoadClassroomsAsync(CancellationToken cancellation) =>
                Task.FromResult(Change == "left" ? Array.Empty<LearnerClassroom>() : new[] { new LearnerClassroom
                {
                    Id = Quiz.ClassroomId, Title = "Class", ArchivedAt = Change == "classArchived" ? "2026-01-01" : null
                } });

            Task<ClassroomAssignment[]> IAccountGame.LoadClassroomAssignmentsAsync(string id, CancellationToken cancellation) =>
                Task.FromResult(Change switch
                {
                    "removed" => Array.Empty<ClassroomAssignment>(),
                    "quizArchived" => new[] { new ClassroomAssignment
                    {
                        Id = Quiz.Id, ClassroomId = id, Title = Quiz.Title, Kind = Quiz.Kind, ArchivedAt = "2026-01-01"
                    } },
                    _ => new[] { Quiz }
                });

            Task<ClassroomAssignment> IAccountGame.LoadClassroomQuizAsync(string room, string quiz, CancellationToken cancellation) =>
                Task.FromResult(Quiz);

            Task<ClassroomQuizResult[]> IAccountGame.LoadClassroomQuizAttemptsAsync(string id, CancellationToken cancellation) =>
                Task.FromResult(History);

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

        private static void WithOpenQuiz(Action<QuizAccount, ClassroomScreen> exercise)
        {
            var account = new QuizAccount();
            var services = Services(account);
            services.SetClassroomReturn(account.Quiz.ClassroomId, null);
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            var canvas = new GameObject("Quiz QA", typeof(RectTransform), typeof(Canvas));
            try
            {
                var font = TMP_Settings.defaultFontAsset;
                var screen = ClassroomScreen.Create(canvas.transform, services, catalog, font, font, () => { }, true);
                QuizClick(screen, "Assignment card");
                QuizClick(screen, "Start quiz");
                QuizClick(screen, "Quiz option");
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

        [TestCase("left")]
        [TestCase("removed")]
        [TestCase("classArchived")]
        [TestCase("quizArchived")]
        public void ClassroomWithdrawsSubmitConfirmationAndPreservesDraftWhenAccessChanges(string change)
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
                Assert.That(draft.SelectedIndex(0), Is.Zero);
                Assert.That(draft.Submission, Is.Null);
                Assert.That(screen.CanLeaveBottomTab(), Is.False);
                QuizClick(screen, "Continue quiz");
                if (change is "classArchived" or "quizArchived")
                {
                    account.Change = null;
                    Poll();
                    Assert.That(QuizButtons(screen, "Submit quiz"), Is.Not.Empty);
                    Assert.That(QuizButtons(screen, "Quiz option"), Has.Length.EqualTo(2));
                    Assert.That(LessonMember.Get(screen, "_attempt"), Is.SameAs(draft));
                }
                else
                {
                    Assert.That(screen.CanLeaveBottomTab(), Is.False);
                    QuizClick(screen, "Confirm quiz action");
                    Assert.That(screen.CanLeaveBottomTab(), Is.True);
                    Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                }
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
        public void UsedSearchAttemptIsRecoverableOnlyForTheMatchingAssignmentAndLesson()
        {
            WithOpenQuiz((account, screen) =>
            {
                var assignment = new ClassroomAssignment
                {
                    Id = "pending",
                    StartedLessonStages = new() { ["linear"] = new[] { 1 }, ["binary"] = new[] { 1 } }
                };
                bool Used(string lesson) => (bool)typeof(ClassroomScreen).GetMethod("HasUsedAttempt", Hidden)
                    .Invoke(screen, new object[] { assignment, lesson });
                Assert.That(Used("linear"), Is.False);
                Assert.That(Used("binary"), Is.True);
                assignment.Id = "other";
                Assert.That(Used("linear"), Is.True);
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
                QuizClick(screen, "Confirm quiz action");
                Assert.That(account.First, Is.Null);
                Assert.That(QuizButtons(screen, "Submit quiz"), Is.Empty);
                Assert.That(QuizButtons(screen, "Quiz option"), Is.Empty);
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
                Assert.That(QuizButtons(screen, "Start quiz").Length, Is.EqualTo(canStart ? 1 : 0));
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
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "50%"), Is.True);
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
                Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "100%"), Is.True);
                Click("Return to quiz");
                Assert.That(QuizButtons(screen, "Start quiz"), Is.Empty);
                Assert.That(screen.CanLeaveBottomTab(), Is.True);
            });
        }
    }
}

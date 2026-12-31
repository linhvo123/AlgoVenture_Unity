using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Challenges;
using AlgoVenture.Infrastructure.Classrooms;
using AlgoVenture.Infrastructure.Http;
using AlgoVenture.Infrastructure.Practice;
using AlgoVenture.Infrastructure.ProgressSync;
using NUnit.Framework;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AlgoVenture.Tests
{
    public sealed class AccountServiceBoundaryTests
    {
        private sealed class RecordingApi : IGameApi
        {
            internal int Count;
            internal string Path;
            internal string LeaveWork;
            internal Exception Error;
            internal object Response;
            internal JObject Payload;

            public Task<T> SendAsync<T>(string method, string path, AuthSession session, object body,
                CancellationToken cancellation, string apiPrefix, string csrfToken, string leaveWork)
            {
                Count++;
                LeaveWork = leaveWork;
                Payload = body == null ? null : JObject.Parse(JsonConvert.SerializeObject(body, GameJson.Json));
                Path = method + " " + apiPrefix + path;
                return Error == null ? Task.FromResult((T)Response) : Task.FromException<T>(Error);
            }
        }

        private static AuthSession Learner() => new("15", "Learner", "local");
        private readonly RecordingApi _api = new();
        private AccountSession _sessions;
        private int _invalidations;

        [SetUp]
        public void SetUp()
        {
            _api.Count = 0;
            _api.Error = null;
            _api.Response = null;
            _invalidations = 0;
            _sessions = new AccountSession(new ServerClock(), _ => _invalidations++);
            _sessions.Replace(Learner());
        }

        [Test]
        public async Task QuizUsesStableInstallationAndOptionIdsAcrossSessionRestarts()
        {
            string root = Path.Combine(Path.GetTempPath(), "classroom-quiz-" + Guid.NewGuid().ToString("N"));
            try
            {
                var learner = new LearnerApi(_api, _sessions);
                var device = new ClassroomDevice(root, "local");
                int refreshes = 0;
                ClassroomQuizService Service(ClassroomDevice installation) =>
                    new(learner, () => refreshes++, installation, new ServerClock());

                var session = new ClassroomQuizSession
                {
                    ClientAttemptId = Guid.NewGuid(), ExpiresAt = "2030-07-04T14:00:00Z",
                    Questions = new[] { new ClassroomQuizQuestion { Id = "q", Prompt = "?", MultipleChoice = true,
                        OptionIds = new[] { "b", "a", "c" }, Options = new[] { "B", "A", "C" } } }
                };
                _api.Response = session;
                var quiz = Service(device);
                var active = await quiz.StartAsync("a/b", default);
                Assert.That(_api.Path, Is.EqualTo("POST /api/learner/assignments/a%2Fb/start"));
                Assert.That((string)_api.Payload["deviceId"], Is.EqualTo(device.Id));
                var attempt = new ClassroomQuizAttempt(new ClassroomAssignment { Kind = "quiz", Id = "a/b",
                    Questions = active.Questions }, active);
                attempt.Select(0, 2);
                attempt.Select(0, 0);
                await quiz.SaveDraftAsync("a/b", attempt.Snapshot(), default);
                Assert.That(_api.Path, Is.EqualTo("PUT /api/learner/assignments/a%2Fb/draft"));
                Assert.That((string)_api.Payload["clientAttemptId"], Is.EqualTo(session.ClientAttemptId.ToString()));
                Assert.That((long)_api.Payload["revision"], Is.EqualTo(2));
                Assert.That(_api.Payload["answers"][0]["selectedOptionIds"].ToObject<string[]>(), Is.EqualTo(new[] { "b", "c" }));
                Assert.That(_api.Payload["answers"][0]["selectedIndex"], Is.Null);
                _sessions.Replace(Learner());
                var restarted = Service(new ClassroomDevice(root, "local"));
                _api.Response = new ClassroomQuizResult { Id = "result", AssignmentId = "a/b", Total = 1, Score = 75.5 };
                var receipt = await restarted.SubmitClassroomQuizAsync("a/b", attempt.PrepareSubmission(true), default);
                Assert.That(_api.Path, Is.EqualTo("POST /api/learner/assignments/a%2Fb/attempts"));
                Assert.That((string)_api.Payload["deviceId"], Is.EqualTo(device.Id));
                Assert.That((bool)_api.Payload["abandon"], Is.True);
                Assert.That(receipt.Points, Is.EqualTo(75.5));
                Assert.That(refreshes, Is.EqualTo(1));
                _api.Response = new ClassroomQuizSession { Submission = receipt };
                Assert.That((await restarted.StartAsync("a/b", default)).Submission, Is.SameAs(receipt));
                Assert.That(refreshes, Is.EqualTo(2));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void DraftRecoveryKeepsOnlyUnacknowledgedAnswersForTheOriginalSession()
        {
            string root = Path.Combine(Path.GetTempPath(), "quiz-drafts-" + Guid.NewGuid().ToString("N"));
            try
            {
                ClassroomDraftStore Store(string server = "server") => new(() => root,
                    new ClassroomDevice(root, server), new PendingAttemptStore(root, _ => { }));
                var quiz = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                    new ClassroomQuizQuestion { Id = "q", Prompt = "?", Options = new[] { "A", "B" }, OptionIds = new[] { "a", "b" } }
                } };
                var session = new ClassroomQuizSession { ClientAttemptId = Guid.NewGuid(), Revision = 2 };
                var original = new ClassroomQuizAttempt(quiz, session);
                original.Select(0, 1);
                var local = Store();
                Assert.That(local.Save(original, 2), Is.True);
                Assert.That(Store("another-server").Restore(quiz, session), Is.Null);
                Assert.That(Store().Restore(quiz, session).IsSelected(0, 1), Is.True);
                original.Select(0, 1);
                Assert.That(local.Save(original, 2), Is.True);
                local.Acknowledge(session.ClientAttemptId, 3);
                session.Revision = 3;
                Assert.That(Store().Restore(quiz, session).AnsweredCount, Is.Zero);
                session.Revision = 4;
                local.Acknowledge(session.ClientAttemptId, 4);
                Assert.That(Store().Restore(quiz, session), Is.Null);
                original.PrepareSubmission(abandon: true);
                Assert.That(local.Save(original, 4), Is.True);
                Assert.That(Store().Restore(quiz, session).Submission.Abandon, Is.True);
                session.Submission = new ClassroomQuizResult();
                Assert.That(Store().Restore(quiz, session), Is.Null);
                local.Acknowledge(session.ClientAttemptId, long.MaxValue);
                Assert.That(Directory.GetFiles(root, "*.quiz-draft"), Is.Empty);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void ServerAheadOfAnOlderLocalDraftAlwaysWins()
        {
            string root = Path.Combine(Path.GetTempPath(), "quiz-drafts-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ClassroomDraftStore(() => root, new ClassroomDevice(root, "server"),
                    new PendingAttemptStore(root, _ => { }));
                var quiz = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                    new ClassroomQuizQuestion { Id = "q", Prompt = "?", Options = new[] { "A", "B" }, OptionIds = new[] { "a", "b" } }
                } };
                var session = new ClassroomQuizSession { ClientAttemptId = Guid.NewGuid() };
                var attempt = new ClassroomQuizAttempt(quiz, session);
                attempt.Select(0, 0);
                Assert.IsTrue(store.Save(attempt, 0));
                session.Revision = 2;
                Assert.IsNull(store.Restore(quiz, session));
                Assert.That(Directory.GetFiles(root, "*.quiz-draft"), Is.Empty);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TwoWindowsWithDifferentAnswersAtTheSameRevisionRequireANewConfirmation(bool abandon)
        {
            string root = Path.Combine(Path.GetTempPath(), "quiz-drafts-" + Guid.NewGuid().ToString("N"));
            try
            {
                ClassroomDraftStore Store() => new(() => root, new ClassroomDevice(root, "server"),
                    new PendingAttemptStore(root, _ => { }));
                var quiz = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                    new ClassroomQuizQuestion { Id = "q", Prompt = "?", Options = new[] { "A", "B" }, OptionIds = new[] { "a", "b" } }
                } };
                var session = new ClassroomQuizSession { ClientAttemptId = Guid.NewGuid() };
                var offline = new ClassroomQuizAttempt(quiz, session);
                offline.Select(0, 1);
                offline.PrepareSubmission(abandon);
                Assert.IsTrue(Store().Save(offline, 0));
                session.Revision = 1;
                session.Answers = new[] { new ClassroomQuizResponse { QuestionId = "q", SelectedOptionIds = new[] { "a" } } };

                var recovered = Store().Restore(quiz, session, out bool needsReview);
                Assert.IsTrue(needsReview);
                Assert.IsNull(recovered.Submission);
                Assert.IsTrue(recovered.IsSelected(0, 0));
                Assert.AreEqual(session.ClientAttemptId, recovered.ClientAttemptId);
                Assert.AreEqual(session.Revision, recovered.Revision);
                Assert.That(Directory.GetFiles(root, "*.quiz-draft"), Is.Empty);
                recovered.Select(0, 1);
                Assert.IsTrue(Store().Save(recovered, session.Revision));
                var reopened = Store().Restore(quiz, session);
                Assert.IsNull(reopened.Submission);
                Assert.IsTrue(reopened.IsSelected(0, 1));
                Assert.AreEqual(2, reopened.Revision);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void IdenticalAnswersInDifferentOrdersKeepTheConfirmedSubmission()
        {
            string root = Path.Combine(Path.GetTempPath(), "quiz-drafts-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ClassroomDraftStore(() => root, new ClassroomDevice(root, "server"),
                    new PendingAttemptStore(root, _ => { }));
                var quiz = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                    new ClassroomQuizQuestion { Id = "blank", Prompt = "?", Options = new[] { "A", "B" }, OptionIds = new[] { "a", "b" } },
                    new ClassroomQuizQuestion { Id = "multi", Prompt = "?", Options = new[] { "A", "B", "C" },
                        OptionIds = new[] { "a", "b", "c" }, MultipleChoice = true }
                } };
                var session = new ClassroomQuizSession { ClientAttemptId = Guid.NewGuid() };
                var offline = new ClassroomQuizAttempt(quiz, session);
                offline.Select(1, 0);
                offline.Select(1, 2);
                offline.PrepareSubmission();
                Assert.IsTrue(store.Save(offline, 0));
                session.Revision = 2;
                session.Answers = new[] {
                    new ClassroomQuizResponse { QuestionId = "multi", SelectedOptionIds = new[] { "c", "a" } },
                    new ClassroomQuizResponse { QuestionId = "blank", SelectedOptionIds = Array.Empty<string>() }
                };
                var recovered = store.Restore(quiz, session, out bool needsReview);
                Assert.IsFalse(needsReview);
                Assert.IsFalse(recovered.Submission.Abandon);
                Assert.That(recovered.Submission.Answers[0].SelectedOptionIds, Is.Empty);
                CollectionAssert.AreEqual(new[] { "a", "c" }, recovered.Submission.Answers[1].SelectedOptionIds);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NewerEditSurvivesAReplyLostAfterTheFirstDraftWasCommitted(bool abandon)
        {
            string root = Path.Combine(Path.GetTempPath(), "quiz-drafts-" + Guid.NewGuid().ToString("N"));
            try
            {
                ClassroomDraftStore Store() => new(() => root, new ClassroomDevice(root, "server"),
                    new PendingAttemptStore(root, _ => { }));
                var quiz = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                    new ClassroomQuizQuestion { Id = "q", Prompt = "?", Options = new[] { "A", "B" }, OptionIds = new[] { "a", "b" } }
                } };
                var session = new ClassroomQuizSession { ClientAttemptId = Guid.NewGuid() };
                var local = Store();
                var attempt = new ClassroomQuizAttempt(quiz, session);
                attempt.Select(0, 0);
                Assert.IsTrue(local.Save(attempt, 0));
                attempt.Select(0, 1);
                if (abandon) attempt.PrepareSubmission(true);
                Assert.IsTrue(local.Save(attempt, 0));
                session.Revision = 1;
                session.Answers = new[] { new ClassroomQuizResponse { QuestionId = "q", SelectedOptionIds = new[] { "a" } } };
                var recovered = Store().Restore(quiz, session);
                Assert.AreEqual(2, recovered.Revision);
                Assert.IsTrue(recovered.IsSelected(0, 1));
                Assert.IsFalse(recovered.IsSelected(0, 0));
                Assert.AreEqual(abandon, recovered.Submission?.Abandon == true);
                Assert.AreEqual(session.ClientAttemptId, recovered.ClientAttemptId);
                Assert.That(Directory.GetFiles(root, "*.quiz-draft"), Has.Length.EqualTo(1));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public async Task FormerClassesAreReadOnlyAndNeverSynthesizeASubmissionForRemoval()
        {
            _api.Response = new[] { new DepartedClass { ClassId = "room", Removed = true, Results = new[] {
                new HistoricalResult { Id = "quiz", Kind = "quiz", Score = 0, Completed = false, Reason = "REMOVED" }
            } } };
            var history = await new ClassroomService(new LearnerApi(_api, _sessions), () => Assert.Fail())
                .LoadClassHistoryAsync(default);
            Assert.That(_api.Path, Is.EqualTo("GET /api/learner/class-history"));
            Assert.That(history[0].Removed, Is.True);
            var result = history[0].Results[0];
            Assert.That(result.Score, Is.Zero);
            Assert.That(result.Completed, Is.False);
            Assert.That(result.SubmittedAt, Is.Null);
        }

        [Test]
        public async Task RecoveredQuizScoreWithoutAnswersDoesNotInvalidateOtherReceipts()
        {
            var quiz = new ClassroomQuizService(new LearnerApi(_api, _sessions), () => Assert.Fail(), null, new ServerClock());
            var recovered = new ClassroomQuizResult { Id = "old", AssignmentId = "q", Score = 85, Total = 0 };
            _api.Response = new[] { recovered, new ClassroomQuizResult { Id = "new", AssignmentId = "q", Total = 2, Score = 70 } };
            var history = await quiz.LoadClassroomQuizAttemptsAsync("q", default);
            Assert.That(history, Has.Length.EqualTo(2));
            Assert.That(history[0].Points, Is.EqualTo(85));
            Assert.That(history[0].Answers, Is.Null);
            recovered.Score = null;
            Assert.ThrowsAsync<GameServiceException>(() => quiz.LoadClassroomQuizAttemptsAsync("q", default));
            recovered.Score = 101;
            Assert.ThrowsAsync<GameServiceException>(() => quiz.LoadClassroomQuizAttemptsAsync("q", default));
            recovered.Score = 0;
            Assert.That((await quiz.LoadClassroomQuizAttemptsAsync("q", default))[0].Points, Is.Zero);
            recovered.Answers = new[] { new ClassroomQuizResponse { QuestionId = "bad" } };
            Assert.ThrowsAsync<GameServiceException>(() => quiz.LoadClassroomQuizAttemptsAsync("q", default));
        }

        [Test]
        public async Task InboxUsesTheCurrentRoleEvenWhenTheAccountIdIsUnchanged()
        {
            var inbox = new ClassroomService(new LearnerApi(_api, _sessions), () => Assert.Fail());
            var schedule = new GameNotification { Kind = "MAINTENANCE", Id = "101" };
            var result = new GameNotification { Kind = "QUIZ_COMPLETED", Id = "102", ClassroomId = "c", AssignmentId = "w" };
            _api.Response = new[] { schedule, result };
            Assert.That(await inbox.LoadGameNotificationsAsync(default), Is.EqualTo(new[] { schedule, result }));
            _sessions.Replace(new AuthSession("15", "Teacher", "token", role: "INSTRUCTOR"));
            Assert.That(await inbox.LoadGameNotificationsAsync(default), Is.EqualTo(new[] { schedule }));
            _api.Response = null;
            await inbox.MarkNoticeReadAsync(schedule.Id, default);
            Assert.That(_api.Path, Is.EqualTo("POST /api/learner/game-notifications/101/read"));
            _sessions.Replace(new AuthSession("15", "Admin", "token", role: "ADMIN"));
            Assert.That(await inbox.LoadGameNotificationsAsync(default), Is.Empty);
            var error = Assert.Throws<GameServiceException>(() => { _ = inbox.MarkNoticeReadAsync("101", default); });
            Assert.That(error.StatusCode, Is.EqualTo(403));
            Assert.That(_api.Count, Is.EqualTo(3), "No inbox calls for ADM.");
        }

        [Test]
        public async Task ReviewDoesNotStartAnAttemptAndDropsUnpublishedAnswers()
        {
            var learner = new LearnerApi(_api, _sessions);
            var quiz = new ClassroomQuizService(learner, () => Assert.Fail(), null, new ServerClock());
            _api.Response = new ClassroomAssignment { Id = "q", ClassroomId = "room", Kind = "quiz",
                Questions = new[] { new ClassroomQuizQuestion { CorrectOptionIds = new[] { "secret" } } } };
            Assert.That((await quiz.LoadClassroomQuizAsync("room", "q", default)).Questions, Is.Null);
            Assert.That(_api.Path, Is.EqualTo("GET /api/learner/assignments/q"));
            _api.Response = null;
            await new ClassroomService(learner, () => { }).MarkNoticeReadAsync("43", default);
            Assert.That(_api.Path, Is.EqualTo("POST /api/learner/game-notifications/43/read"));
            Assert.That(_api.Payload, Is.Null);
        }

        [Test]
        public void ExpiredSessionInvalidatesOnceAndOldFailureCannotInvalidateNewLogin()
        {
            var expired = new AuthSession("15", "Learner", "old", 0);
            _sessions.Replace(expired);
            Assert.That(_sessions.RequiresSignIn(), Is.True);
            Assert.That(_sessions.RequiresSignIn(), Is.True);
            _sessions.Replace(Learner());
            _sessions.Invalidate(expired, "Late rejection");
            Assert.That(_sessions.RequiresSignIn(), Is.False);
            Assert.That(_invalidations, Is.EqualTo(1));
        }

        [Test]
        public void PreviewChecksRoleBeforeSendingAndEscapesTheClassId()
        {
            var preview = new InstructorPreviewService(_api, _sessions);
            var denied = preview.LoadPreviewClassesAsync(default);
            Assert.That((denied.Exception?.GetBaseException() as GameServiceException)?.StatusCode, Is.EqualTo(403));
            Assert.That(_api.Count, Is.Zero);
            _sessions.Replace(new AuthSession("16", "Instructor", "local", role: "INSTRUCTOR"));
            _api.Response = Array.Empty<ClassroomAssignment>();
            Assert.That(preview.LoadPreviewAssignmentsAsync("a/b", default).GetAwaiter().GetResult(), Is.Empty);
            Assert.That(_api.Path, Is.EqualTo("GET /api/game/instructor-preview/classes/a%2Fb/assignments"));
        }

        [Test]
        public void PreviewRequestsTheSelectedLessonAndStageOnlyForGames()
        {
            _sessions.Replace(new AuthSession("16", "Instructor", "local", role: "INSTRUCTOR"));
            IInstructorPreview preview = new InstructorPreviewService(_api, _sessions);
            _api.Response = new AssignmentPreview();
            preview.LoadStagePreviewAsync("child/b", "bubble", 3, default).GetAwaiter().GetResult();
            Assert.That(_api.Path, Is.EqualTo("GET /api/game/instructor-preview/assignments/child%2Fb?lessonId=bubble&stage=3"));
            preview.LoadAssignmentPreviewAsync("quiz", default).GetAwaiter().GetResult();
            Assert.That(_api.Path, Is.EqualTo("GET /api/game/instructor-preview/assignments/quiz"));
        }

        [Test]
        public void JoinRefreshesOnceButFailedJoinAndLeaveDoNotRefresh()
        {
            int refreshes = 0;
            var classroom = new ClassroomService(new LearnerApi(_api, _sessions), () => refreshes++);
            _api.Error = new GameServiceException("Unknown code", 404);
            Assert.That(classroom.JoinClassroomAsync("12345678", default).IsFaulted, Is.True);
            Assert.That(refreshes, Is.Zero);
            _api.Error = null;
            _api.Response = new LearnerClassroom();
            classroom.JoinClassroomAsync("12345678", default).GetAwaiter().GetResult();
            Assert.That(_api.Path, Is.EqualTo("POST /api/learner/classes/join"));
            _api.Response = null;
            var confirmed = new ClassroomLeaveConfirmation(new LearnerClassroom { Id = "c" }, Array.Empty<ClassroomAssignment>());
            classroom.LeaveClassroomAsync(confirmed, default).GetAwaiter().GetResult();
            Assert.That(_api.Path, Is.EqualTo("DELETE /api/learner/classes/c"));
            Assert.That(_api.LeaveWork, Is.EqualTo("none"));
            Assert.That(refreshes, Is.EqualTo(1));
        }

        [Test]
        public async Task LeavingUsesOnlyTheDisplayedWorkAndDoesNotRepeatAConflict()
        {
            var service = new ClassroomService(new LearnerApi(_api, _sessions), () => Assert.Fail());
            var classroom = JsonConvert.DeserializeObject<LearnerClassroom>(
                @"{""id"":""room"",""joinedAt"":""2026-12-22T17:00:00Z""}", GameJson.Json);
            var work = JsonConvert.DeserializeObject<ClassroomAssignment[]>(@"[
                {""classroomId"":""room"",""id"":""z"",""title"":""Quiz"",""completed"":true,""quizStarted"":true,""submitOnLeave"":true},
                {""classroomId"":""room"",""id"":""a"",""title"":""Game"",""submitOnLeave"":true},
                {""classroomId"":""room"",""id"":""b"",""title"":""Closed"",""submitOnLeave"":false}
            ]", GameJson.Json);
            Assert.That(classroom.JoinedAt, Is.EqualTo("2026-12-22T17:00:00Z"));
            var confirmation = new ClassroomLeaveConfirmation(classroom, work);
            work[0].Id = "later";
            work[0].Title = "Changed";
            work[2].SubmitOnLeave = true;
            Assert.That(confirmation.Work.Count, Is.EqualTo(2));
            Assert.That(confirmation.Work[0].Title, Is.EqualTo("Quiz"));
            Assert.That(confirmation.Work[0].Completed, Is.True);
            _api.Error = new GameServiceException("Changed work", 409);
            var leave = service.LeaveClassroomAsync(confirmation, default);
            try { await leave; Assert.Fail("Expected a conflict"); }
            catch (GameServiceException error) { Assert.That(error.StatusCode, Is.EqualTo(409)); }
            Assert.That(_api.Count, Is.EqualTo(1));
            Assert.That(_api.LeaveWork, Is.EqualTo("a,z"));
            Assert.That(_api.Payload, Is.Null);
        }

        [Test]
        public void DepartedClassHistoryPreservesMakeupIdentityAndCancellationEvenWithIdenticalTitles()
        {
            var history = JsonConvert.DeserializeObject<DepartedClass>(@"{""results"":[
                {""id"":""w"",""title"":""Bubble"",""score"":45,""status"":""Closed""},
                {""parentId"":""w"",""parentTitle"":""Bubble"",""title"":""Bubble"",""status"":""Canceled"",""score"":0},
                {""reason"":""DEVICE_CHANGED"",""quizOutcome"":""BLANK_PAPER"",""score"":0}
            ]}", GameJson.Json);
            var original = history.Results[0];
            var child = history.Results[1];
            Assert.That(original.IsMakeup || original.IsCanceled, Is.False);
            Assert.That(child.ParentId, Is.EqualTo(original.Id));
            Assert.That(child.ParentTitle, Is.EqualTo(original.Title));
            Assert.That(child.IsMakeup && child.IsCanceled, Is.True);
            Assert.That(history.Results[2].Reason, Is.EqualTo("DEVICE_CHANGED"));
            Assert.That(history.Results[2].QuizOutcome, Is.EqualTo("BLANK_PAPER"));
        }

        [Test]
        public void RemovedAndVoluntaryHistoryKeepActualStageProgress()
        {
            var history = JsonConvert.DeserializeObject<DepartedClass>(@"{""results"":[
                {""kind"":""practice"",""score"":46.67,""passedStages"":3,""totalStages"":5,""completed"":true},
                {""kind"":""practice"",""score"":0,""passedStages"":1,""totalStages"":2,""completed"":false,""reason"":""REMOVED""},
                {""kind"":""quiz"",""reason"":""CLOSED_WHILE_AWAY""}
            ]}", GameJson.Json);
            Assert.That(history.Results[0].PassedStages, Is.EqualTo(3));
            Assert.That(history.Results[0].TotalStages, Is.EqualTo(5));
            Assert.That(history.Results[1].PassedStages, Is.EqualTo(1));
            Assert.That(history.Results[1].Completed, Is.False);
            Assert.That(history.Results[1].SubmittedAt, Is.Null);
            Assert.That(history.Results[2].TotalStages, Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RecommendationWaitsForEvidenceAndRechecksTheSession(bool pending)
        {
            int calls = 0;
            var practice = new PracticeApi(_api, _sessions, () =>
            {
                calls++;
                if (!pending) _sessions.Replace(Learner());
                return Task.CompletedTask;
            }, () => pending);
            var result = practice.RecommendPracticeAsync(Guid.NewGuid(), null, default);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(_api.Count, Is.Zero);
            if (pending) Assert.That(result.Exception?.GetBaseException(), Is.TypeOf<GameServiceException>());
            else Assert.That(result.IsCanceled, Is.True);
        }

        [Test]
        public void AssignmentKeySurvivesLocksAndRetriesUntilDefinitiveRejection()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-requests-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ChallengeRequestStore(() => directory);
                var challenges = new ChallengeApi(_api, _sessions, store);
                var id = Guid.NewGuid().ToString("D");
                string file = store.PathFor(id, "bubble");
                Assert.That(store.PathFor(null, "bubble"), Is.Null);
                Assert.That(store.PathFor(id, "linked-list", 2), Does.EndWith("-2.request"));
                Assert.That(Path.GetFileName(file), Is.EqualTo("bubble-" + id + ".request"));
                foreach (string code in new[] { "CLASSROOM_LOCKED", "CHALLENGE_UNAVAILABLE" })
                {
                    _api.Error = new GameServiceException("Conflict", 409, code);
                    var request = challenges.IssueBubbleChallengeAsync(default, id);
                    Assert.That((request.Exception?.GetBaseException() as GameServiceException)?.Code, Is.EqualTo(code));
                    if (code == "CLASSROOM_LOCKED")
                    {
                        string key = File.ReadAllText(file);
                        Assert.That(Guid.TryParseExact(key, "D", out _), Is.True);
                        Assert.That(_api.Path, Does.EndWith("&clientRequestId=" + key));
                        Assert.That(ChallengeRequestStore.GetOrCreate(file).ToString("D"), Is.EqualTo(key));
                    }
                }
                Assert.That(File.Exists(file), Is.False);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}

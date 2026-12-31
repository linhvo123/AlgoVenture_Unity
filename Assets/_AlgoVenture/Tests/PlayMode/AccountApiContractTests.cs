using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Persistence;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class AccountApiContractTests : AccountApiFixture
    {
        [UnityTest]
        public IEnumerator RefreshPublishesAndCachesSortOrderOnlyChanges() => Run(CheckSortPolicy());

        private async Task CheckSortPolicy()
        {
            var store = new JsonProgressStore(System.IO.Path.Combine(Root, "progress.json"));
            var progress = new ProgressService(store);
            int changes = 0;
            progress.Changed += () => changes++;
            foreach (string order in new[] { "ascending", "descending", "descending" })
            {
                var refresh = Account.RefreshLessonRulesAsync(progress, Token);
                await Reply("GET /api/game/lesson-rules",
                    "[{\"id\":\"bubble\",\"published\":true,\"sortOrder\":\"" + order + "\"}]");
                await refresh;
                Assert.That(progress.LessonSortOrder("bubble"), Is.EqualTo(order));
            }
            Assert.That(changes, Is.EqualTo(2));
            var restored = new ProgressService(store);
            Account.RestoreConfiguration(restored);
            Assert.That(restored.LessonSortOrder("bubble"), Is.EqualTo("descending"));
        }

        private static async Task<GameServiceException> Failure(Task task, int status)
        {
            try { await task; }
            catch (GameServiceException error)
            {
                Assert.That(error.StatusCode, Is.EqualTo(status));
                return error;
            }
            throw new AssertionException("Expected an API error.");
        }

        private const string List = "GET /api/learner/classes/c/assignments";
        private const string Quiz = "GET /api/learner/assignments/q";
        private const string Attempt = "POST /api/learner/assignments/q/attempts";
        private const string Available = @"[{""kind"":""quiz"",""id"":""q""}]";
        private const string Result = @"{""id"":""r"",""assignmentId"":""q"",""total"":1,""scorePercent"":100,""correctCount"":1}";

        [UnityTest]
        public IEnumerator AssignedMakeupAndCurrentQuizAttemptAreVisibleWithoutStartingEither() =>
            Run(CheckRecoveryContract());

        private async Task CheckRecoveryContract()
        {
            var request = Account.LoadClassroomAssignmentsAsync("c", Token);
            var session = Guid.NewGuid();
            await Reply(List, @"[
                {""id"":""game-child"",""kind"":""challenge"",""classroomId"":""c"",
                 ""parentId"":""first"",""parentTitle"":""Bubble original"",
                 ""lessonConfigs"":{""bubble"":{""stages"":[{""stage"":3}]}},
                 ""lockedStages"":{""bubble"":[3]}},
                {""id"":""q"",""kind"":""quiz"",""classroomId"":""c"",
                 ""canPlay"":true,""quizStarted"":true,""quizAttemptId"":""" + session + @"""}]");
            var assignments = await request;
            Assert.That(assignments[0].IsMakeup, Is.True);
            Assert.That(assignments[0].ParentTitle, Is.EqualTo("Bubble original"));
            Assert.That(assignments[0].StagesFor("bubble")[0].Stage, Is.EqualTo(3));
            Assert.That(assignments[0].StageUnlocked("bubble", 3), Is.False);
            Assert.That(assignments[1].QuizAttemptId, Is.EqualTo(session));
            var history = Account.LoadClassroomQuizAttemptsAsync("q", Token);
            await Reply(Quiz + "/attempts", @"[{""id"":""old"",""assignmentId"":""q"",""score"":85,""total"":0,""answers"":[]}]");
            var receipt = (await history)[0];
            Assert.That(receipt.Points, Is.EqualTo(85));
            Assert.That(receipt.Answers, Is.Empty);
        }

        [UnityTest]
        public IEnumerator QuizReviewRequiresMatchingClassAndPublishedAnswers() => Run(CheckQuiz());

        private async Task CheckQuiz()
        {
            var detail = Account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(Quiz, @"{""kind"":""quiz"",""id"":""q"",""classroomId"":""c"",""status"":""Closed"",""questions"":[{}]}");
            Assert.That((await detail).Questions, Is.Null);
            var wrong = Account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(Quiz, @"{""kind"":""quiz"",""id"":""q"",""classroomId"":""other""}");
            await Failure(wrong, 0);
            var history = Account.LoadClassroomQuizAttemptsAsync("q", Token);
            await Reply(Quiz + "/attempts", "[" + Result + ",null]");
            await Failure(history, 0);
        }

        [UnityTest]
        public IEnumerator EmptyQuizResponsesAreReportedAsApiErrors() => Run(CheckEmptyQuiz());

        private async Task CheckEmptyQuiz()
        {
            var emptyList = Account.StartClassroomQuizAsync("q", Token);
            await Reply("POST /api/learner/assignments/q/start", "", "204 No Content");
            await Failure(emptyList, 0);
            var emptyDetail = Account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(Quiz, "", "204 No Content");
            await Failure(emptyDetail, 0);
        }

        [UnityTest]
        public IEnumerator SigningInAgainCancelsBothStepsOfThePreviousQuiz() => Run(CheckReplaced());

        private async Task CheckReplaced()
        {
            foreach (bool start in new[] { true, false })
            {
                Task task = start ? Account.StartClassroomQuizAsync("q", Token)
                    : Account.LoadClassroomQuizAsync("c", "q", Token);
                await Reply(start ? "POST /api/learner/assignments/q/start" : Quiz, "{}", beforeReply: ReplaceSession);
                try { await task; Assert.Fail("A response crossed session boundaries."); }
                catch (OperationCanceledException) { Assert.That(Token.IsCancellationRequested, Is.False); }
            }
        }

        [UnityTest]
        public IEnumerator RetryPostsExactlyTheSameAnswersAndDiscardsAStaleReceipt() => Run(CheckSubmission());

        private async Task CheckSubmission()
        {
            var attempt = new ClassroomQuizAttempt(new ClassroomAssignment
            {
                Id = "q", Kind = "quiz", Questions = new[]
                {
                    new ClassroomQuizQuestion { Id = "a", Prompt = "Pick", Options = new[] { "X", "Y" }, OptionIds = new[] { "o-y", "o-x" } }
                }
            });
            attempt.Select(0, 1);
            var submission = attempt.PrepareSubmission();
            var first = Account.SubmitClassroomQuizAsync("q", submission, Token);
            string sent = await Reply(Attempt, "{}", "408 Request Timeout");
            await Failure(first, 408);
            var json = JObject.Parse(sent);
            Assert.That((string)json["clientAttemptId"], Is.EqualTo(submission.ClientAttemptId.ToString("D")));
            Assert.That((string)json["answers"][0]["questionId"], Is.EqualTo("a"));
            Assert.That(json["answers"][0]["selectedIndex"], Is.Null);
            Assert.That((string)json["answers"][0]["selectedOptionIds"][0], Is.EqualTo("o-x"));
            Assert.That((string)json["deviceId"], Is.Not.Empty);
            Assert.That((long)json["revision"], Is.EqualTo(1));
            var retry = Account.SubmitClassroomQuizAsync("q", attempt.PrepareSubmission(), Token);
            Assert.That(await Reply(Attempt, Result, beforeReply: ReplaceSession), Is.EqualTo(sent));
            try { await retry; Assert.Fail("Receipt belongs to the previous session."); }
            catch (OperationCanceledException) { Assert.That(Token.IsCancellationRequested, Is.False); }
        }

        [UnityTest]
        public IEnumerator AccessDeniedIsDistinctFromExpiredOrReplacedSessions() => Run(CheckUnauthorized());

        private async Task CheckUnauthorized()
        {
            int count = 0;
            Account.SessionInvalidated += _ => count++;
            const string path = "GET /api/learner/classes";
            var forbidden = Account.LoadClassroomsAsync(Token);
            await Reply(path, "{}", "403 Forbidden");
            await Failure(forbidden, 403);
            var stale = Account.LoadClassroomsAsync(Token);
            await Reply(path, "{}", "401 Unauthorized", ReplaceSession);
            await Failure(stale, 401);
            Assert.That(count, Is.Zero);
            var locked = Account.LoadClassroomsAsync(Token);
            await Reply(path, @"{""code"":""ACCOUNT_SUSPENDED""}", "403 Forbidden");
            Assert.That((await Failure(locked, 403)).Code, Is.EqualTo("ACCOUNT_SUSPENDED"));
            Assert.Throws<GameServiceException>(() => { Account.LoadClassroomsAsync(Token); });
            Assert.That(count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NoContentAndMaintenanceAreEndpointSpecific() => Run(CheckMaintenance());

        private async Task CheckMaintenance()
        {
            var next = Account.LoadNextPlayAsync(Token);
            await Reply("GET /api/game/me/next-play", "", "204 No Content");
            Assert.That(await next, Is.Null);
            var classroom = new LearnerClassroom { Id = "a b" };
            var changed = Account.LeaveClassroomAsync(new ClassroomLeaveConfirmation(classroom, new[]
            {
                new ClassroomAssignment { ClassroomId = classroom.Id, Id = "q", Title = "Quiz", SubmitOnLeave = true },
                new ClassroomAssignment { ClassroomId = classroom.Id, Id = "g", Title = "Game", SubmitOnLeave = true }
            }), Token);
            await Reply("DELETE /api/learner/classes/a%20b", "{}", "409 Conflict", expectedLeaveWork: "g,q");
            await Failure(changed, 409);
            var leave = Account.LeaveClassroomAsync(new ClassroomLeaveConfirmation(classroom, Array.Empty<ClassroomAssignment>()), Token);
            await Reply("DELETE /api/learner/classes/a%20b", "", "204 No Content", expectedLeaveWork: "none");
            await leave;
            var response = Account.LoadClassroomsAsync(Token);
            await Reply("GET /api/learner/classes", @"{""code"":""MAINTENANCE""}", "503 Service Unavailable");
            await Failure(response, 503);
            Assert.That(Account.Settings.Maintenance, Is.True);
            await Failure(Account.LoadClassroomsAsync(Token), 503);
            var inbox = Account.LoadGameNotificationsAsync(Token);
            await Reply("GET /api/learner/game-notifications", @"[
                {""kind"":""MAINTENANCE"",""id"":""planned"",""message"":""Bubble Sort 14:00 (UTC+7)""},
                {""kind"":""MAINTENANCE"",""id"":""unscheduled"",""message"":""Stack maintenance in progress""}]");
            var notices = await inbox;
            Assert.That(notices, Has.Length.EqualTo(2));
            Assert.That(notices[0].Message, Is.EqualTo("Bubble Sort 14:00 (UTC+7)"));
            Assert.That(notices[1].Message, Is.EqualTo("Stack maintenance in progress"));
            Assert.That(notices.All(item => item.MarkReadOnly), Is.True);
            var mark = Account.MarkNoticeReadAsync("42", Token);
            await Reply("POST /api/learner/game-notifications/42/read", "", "204 No Content");
            await mark;
            Assert.That(Account.Settings.Maintenance, Is.True);
            await Failure(Account.LoadClassroomsAsync(Token), 503);
        }

        [UnityTest]
        public IEnumerator LoginUsesTheRightIdentifierAndRejectsMalformedSessions() => Run(CheckLogin());

        private async Task CheckLogin()
        {
            foreach (bool email in new[] { false, true })
            {
                string value = email ? "a@example.test" : "username";
                var login = Account.LoginAsync(" " + value + " ", "test", Token);
                string data = await Reply("POST /api/game/auth/login", @"{""tokenType"":""Bearer"",""userId"":""42"",
                    ""fullName"":""Player"",""token"":""local"",""role"":""LEARNER"",""expiresIn"":60000}", authenticated: false);
                var body = JObject.Parse(data);
                Assert.That((string)body[email ? "email" : "username"], Is.EqualTo(value));
                Assert.That(body[email ? "username" : "email"], Is.Null);
                Assert.That((await login).UserId, Is.EqualTo("42"));
            }
            var invalid = Account.LoginAsync("name", "test", Token);
            await Reply("POST /api/game/auth/login", "{}", authenticated: false);
            await Failure(invalid, 0);
        }
    }
}

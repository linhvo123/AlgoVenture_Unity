using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class AccountApiContractTests
    {
        private TcpListener _listener;
        private GameAccountService _account;
        private CancellationTokenSource _timeout;
        private CancellationToken Token => _timeout.Token;
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            _root = Path.Combine(Path.GetTempPath(), "av-account-" + Guid.NewGuid().ToString("N"));
            _account = new GameAccountService("http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port, _root);
            ReplaceSession();
        }

        private void ReplaceSession() =>
            LessonMember.Set(_account, "_session", new AuthSession("42", "Player", "test-session"));

        [TearDown]
        public void TearDown()
        {
            _timeout.Cancel();
            _listener.Stop();
            _timeout.Dispose();
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        private IEnumerator Run(Task scenario)
        {
            while (!scenario.IsCompleted && !Token.IsCancellationRequested) yield return null;
            Assert.That(scenario.IsCompleted, Is.True, "Timed out waiting for an expected API request.");
            scenario.GetAwaiter().GetResult();
        }

        // Reply only after the request has arrived, so a test can change sessions while it is in flight.
        private async Task<string> Reply(string expected, string json, string status = "200 OK",
            Action beforeReply = null, bool authenticated = true)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            StringAssert.StartsWith(expected + " ", await reader.ReadLineAsync());
            int length = 0;
            bool bearer = false;
            while (await reader.ReadLineAsync() is { Length: > 0 } header)
            {
                if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    length = int.Parse(header.Substring("Content-Length:".Length));
                if (header.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.That(header, Is.EqualTo("Authorization: Bearer test-session").IgnoreCase);
                    bearer = true;
                }
            }
            Assert.That(bearer, Is.EqualTo(authenticated));
            // All request fixtures use ASCII only.
            var body = new char[length];
            if (length != 0) Assert.That(await reader.ReadBlockAsync(body, 0, length), Is.EqualTo(length));
            beforeReply?.Invoke();
            var bytes = Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\n" +
                $"Connection: close\r\nContent-Length: {Encoding.UTF8.GetByteCount(json)}\r\n\r\n{json}");
            await stream.WriteAsync(bytes, 0, bytes.Length);
            return new string(body);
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
        public IEnumerator QuizRequiresAnActiveListingAndMatchingClass() => Run(CheckQuiz());

        private async Task CheckQuiz()
        {
            var missing = _account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(List, "[]");
            await Failure(missing, 409);
            var wrong = _account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(List, Available);
            await Reply(Quiz, @"{""kind"":""quiz"",""id"":""q"",""classroomId"":""other""}");
            await Failure(wrong, 409);
            var history = _account.LoadClassroomQuizAttemptsAsync("q", Token);
            await Reply(Quiz + "/attempts", "[" + Result + ",null]");
            await Failure(history, 0);
        }

        [UnityTest]
        public IEnumerator EmptyQuizResponsesAreReportedAsApiErrors() => Run(CheckEmptyQuiz());

        private async Task CheckEmptyQuiz()
        {
            var emptyList = _account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(List, "", "204 No Content");
            await Failure(emptyList, 0);
            var emptyDetail = _account.LoadClassroomQuizAsync("c", "q", Token);
            await Reply(List, Available);
            await Reply(Quiz, "", "204 No Content");
            await Failure(emptyDetail, 0);
        }

        [UnityTest]
        public IEnumerator SigningInAgainCancelsBothStepsOfThePreviousQuiz() => Run(CheckReplaced());

        private async Task CheckReplaced()
        {
            foreach (bool changeDuringList in new[] { true, false })
            {
                var task = _account.LoadClassroomQuizAsync("c", "q", Token);
                await Reply(List, Available, beforeReply: changeDuringList ? ReplaceSession : null);
                if (!changeDuringList)
                    await Reply(Quiz, @"{""kind"":""quiz"",""id"":""q"",""classroomId"":""c""}", beforeReply: ReplaceSession);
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
                    new ClassroomQuizQuestion { Id = "a", Prompt = "Pick", Options = new[] { "X", "Y" } }
                }
            });
            attempt.Select(0, 1);
            var submission = attempt.PrepareSubmission();
            var first = _account.SubmitClassroomQuizAsync("q", submission, Token);
            string sent = await Reply(Attempt, "{}", "408 Request Timeout");
            await Failure(first, 408);
            var json = JObject.Parse(sent);
            Assert.That((string)json["clientAttemptId"], Is.EqualTo(submission.ClientAttemptId.ToString("D")));
            Assert.That((string)json["answers"][0]["questionId"], Is.EqualTo("a"));
            Assert.That((int)json["answers"][0]["selectedIndex"], Is.EqualTo(1));
            var retry = _account.SubmitClassroomQuizAsync("q", attempt.PrepareSubmission(), Token);
            Assert.That(await Reply(Attempt, Result, beforeReply: ReplaceSession), Is.EqualTo(sent));
            try { await retry; Assert.Fail("Receipt belongs to the previous session."); }
            catch (OperationCanceledException) { Assert.That(Token.IsCancellationRequested, Is.False); }
        }

        [UnityTest]
        public IEnumerator AccessDeniedIsDistinctFromExpiredOrReplacedSessions() => Run(CheckUnauthorized());

        private async Task CheckUnauthorized()
        {
            int count = 0;
            _account.SessionInvalidated += _ => count++;
            const string path = "GET /api/learner/classes";
            var forbidden = _account.LoadClassroomsAsync(Token);
            await Reply(path, "{}", "403 Forbidden");
            await Failure(forbidden, 403);
            var stale = _account.LoadClassroomsAsync(Token);
            await Reply(path, "{}", "401 Unauthorized", ReplaceSession);
            await Failure(stale, 401);
            Assert.That(count, Is.Zero);
            var locked = _account.LoadClassroomsAsync(Token);
            await Reply(path, @"{""code"":""ACCOUNT_SUSPENDED""}", "403 Forbidden");
            Assert.That((await Failure(locked, 403)).Code, Is.EqualTo("ACCOUNT_SUSPENDED"));
            Assert.Throws<GameServiceException>(() => { _account.LoadClassroomsAsync(Token); });
            Assert.That(count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NoContentAndMaintenanceAreEndpointSpecific() => Run(CheckMaintenance());

        private async Task CheckMaintenance()
        {
            var next = _account.LoadNextPlayAsync(Token);
            await Reply("GET /api/game/me/next-play", "", "204 No Content");
            Assert.That(await next, Is.Null);
            var leave = _account.LeaveClassroomAsync("a b", Token);
            await Reply("DELETE /api/learner/classes/a%20b", "", "204 No Content");
            await leave;
            var response = _account.LoadClassroomsAsync(Token);
            await Reply("GET /api/learner/classes", @"{""code"":""MAINTENANCE""}", "503 Service Unavailable");
            await Failure(response, 503);
            Assert.That(_account.Settings.Maintenance, Is.True);
            await Failure(_account.LoadClassroomsAsync(Token), 503);
            var inbox = _account.LoadGameNotificationsAsync(Token);
            await Reply("GET /api/learner/game-notifications", "[]");
            Assert.That(await inbox, Is.Empty);
        }

        [UnityTest]
        public IEnumerator LoginUsesTheRightIdentifierAndRejectsMalformedSessions() => Run(CheckLogin());

        private async Task CheckLogin()
        {
            foreach (bool email in new[] { false, true })
            {
                string value = email ? "a@example.test" : "username";
                var login = _account.LoginAsync(" " + value + " ", "test", Token);
                string data = await Reply("POST /api/game/auth/login", @"{""tokenType"":""Bearer"",""userId"":""42"",
                    ""fullName"":""Player"",""token"":""local"",""role"":""LEARNER"",""expiresIn"":60000}", authenticated: false);
                var body = JObject.Parse(data);
                Assert.That((string)body[email ? "email" : "username"], Is.EqualTo(value));
                Assert.That(body[email ? "username" : "email"], Is.Null);
                Assert.That((await login).UserId, Is.EqualTo("42"));
            }
            var invalid = _account.LoginAsync("name", "test", Token);
            await Reply("POST /api/game/auth/login", "{}", authenticated: false);
            await Failure(invalid, 0);
        }
    }
}

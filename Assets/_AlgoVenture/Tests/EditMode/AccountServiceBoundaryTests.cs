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
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AccountServiceBoundaryTests
    {
        private sealed class RecordingApi : IGameApi
        {
            internal int Count;
            internal string Path;
            internal Exception Error;
            internal object Response;

            public Task<T> SendAsync<T>(string method, string path, AuthSession session, object body,
                CancellationToken cancellation, string apiPrefix, string csrfToken)
            {
                Count++;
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
            classroom.LeaveClassroomAsync("c", default).GetAwaiter().GetResult();
            Assert.That(_api.Path, Is.EqualTo("DELETE /api/learner/classes/c"));
            Assert.That(refreshes, Is.EqualTo(1));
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

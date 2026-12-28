using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Challenges;
using AlgoVenture.Infrastructure.Http;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ChallengeIssuanceContractTests
    {
        private sealed class Api : IGameApi
        {
            public readonly List<string> Requests = new();
            public object Response;
            public Exception Error;
            public Action BeforeReply;

            public Task<T> SendAsync<T>(string method, string path, AuthSession session, object body = null,
                CancellationToken cancellation = default, string apiPrefix = "/api/game", string csrfToken = null)
            {
                Assert.That(body, Is.Null);
                Assert.That(session, Is.Not.Null);
                Requests.Add(method + " " + apiPrefix + path);
                BeforeReply?.Invoke();
                return Error == null ? Task.FromResult((T)Response) : Task.FromException<T>(Error);
            }
        }

        private const string Id = "b237640b-093c-4d26-b1be-206070d2b7aa";
        private string _directory;
        private Api _api;
        private AccountSession _sessions;
        private ChallengeRequestStore _requests;
        private ChallengeApi _challenges;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "av-challenge-" + Guid.NewGuid().ToString("N"));
            _api = new Api();
            _sessions = new AccountSession(new ServerClock(), _ => { });
            _sessions.Replace(new AuthSession("42", "Learner", "test-session"));
            _requests = new ChallengeRequestStore(() => _directory);
            _challenges = new ChallengeApi(_api, _sessions, _requests);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private LessonChallenge Issue(string lesson, int level = 0, string assignment = null, string exercise = null,
            CancellationToken cancellation = default) =>
            _challenges.IssueLessonChallengeAsync(lesson, level, assignment, cancellation, exercise).GetAwaiter().GetResult();

        private static SortChallenge Sort(int size = 5) => new SortChallenge
        {
            ClientAttemptId = Id, TimeLimitSeconds = 10, Difficulty = "easy", SortOrder = "descending",
            Input = Enumerable.Range(1, size).ToArray()
        };

        [TestCase("selection", 8)]
        [TestCase("insertion", 8)]
        [TestCase("merge", 10)]
        [TestCase("quick", 8)]
        public void RecommendedSortPreservesTheIssuedOrderAndEscapesTheExerciseOnce(string lesson, int max)
        {
            var issued = Sort(max);
            _api.Response = issued;
            var result = Issue(lesson, exercise: "a+b/c");
            Assert.That(_api.Requests.Single(), Is.EqualTo("POST /api/game/me/sort-challenges?lessonId=" + lesson +
                "&difficulty=easy&exerciseId=a%2Bb%2Fc"));
            Assert.That(result.Input, Is.EqualTo(issued.Input));
            Assert.That(result.SortOrder, Is.EqualTo("descending"));
            Assert.That(result.ClientAttemptId, Is.EqualTo(Id));
            Assert.That(result.TimeLimitSeconds, Is.EqualTo(10));
            issued.SortOrder = "random";
            Assert.Throws<GameServiceException>(() => Issue(lesson));
            issued.SortOrder = null;
            Assert.That(Issue(lesson).SortOrder, Is.Null);
            _api.Response = Sort(max + 1);
            Assert.Throws<GameServiceException>(() => Issue(lesson));
        }

        [TestCase(-1)]
        [TestCase(10000)]
        [TestCase(10001)]
        public void InvalidElapsedKeepsTheOriginalRequestUntilAValidReplay(int elapsed)
        {
            var issued = Sort();
            _api.Response = issued;
            issued.ElapsedSinceIssueMs = elapsed;
            Assert.Throws<GameServiceException>(() => Issue("quick", 2, "class/1"));
            string path = _requests.PathFor("class/1", "quick");
            Assert.That(Path.GetFileName(path), Is.EqualTo("quick-class%2F1.request"));
            string key = File.ReadAllText(path);
            Assert.That(_api.Requests.Single(), Does.EndWith("&assignmentId=class%2F1&clientRequestId=" + key));
            issued.ElapsedSinceIssueMs = 9999;
            var reopened = new ChallengeApi(_api, _sessions, new ChallengeRequestStore(() => _directory));
            var restored = reopened.IssueLessonChallengeAsync("quick", 2, "class/1", default, null).GetAwaiter().GetResult();
            Assert.That(restored.ElapsedSinceIssueMs, Is.EqualTo(9999));
            Assert.That(restored.Difficulty, Is.EqualTo("easy"));
            Assert.That(_api.Requests[1], Is.EqualTo(_api.Requests[0]));
            Assert.That(File.Exists(path), Is.False);
        }

        [TestCase(409, "CLASSROOM_LOCKED", true)]
        [TestCase(503, "CHALLENGE_UNAVAILABLE", true)]
        [TestCase(409, "CHALLENGE_UNAVAILABLE", false)]
        public void OnlyDefinitivePostRejectionRetiresAnAssignedRequest(int status, string code, bool pending)
        {
            _api.Error = new GameServiceException("test", status, code);
            var error = Assert.Throws<GameServiceException>(() => Issue("linked-list", 2, "a"));
            Assert.That(error.Code, Is.EqualTo(code));
            Assert.That(_requests.HasPendingLessonChallenge("a", "linked-list", 2), Is.EqualTo(pending));
            Assert.That(_requests.HasPendingLessonChallenge("a", "linked-list", 1), Is.False);
            Assert.That(_api.Requests.Single(), Does.Contain("&stage=2&assignmentId=a&randomInput=true&clientRequestId="));
        }

        [Test]
        public void AssignmentAccessNeverCreatesOrRetiresARequest()
        {
            var launch = new LessonLaunch("linked-list", "Linked", LearningMode.Challenge, "a", assignmentStage: 3);
            void Check(bool starting) =>
                _challenges.CheckAssignmentLessonAccessAsync(launch, default, starting).GetAwaiter().GetResult();
            Check(true);
            Check(false);
            const string url = "GET /api/game/me/assignment-lesson-access?assignmentId=a&lessonId=linked-list&stage=3";
            Assert.That(_api.Requests, Is.EqualTo(new[] { url + "&starting=true", url }));
            string path = _requests.PathFor("a", "linked-list", 3);
            Assert.That(File.Exists(path), Is.False);
            var id = ChallengeRequestStore.GetOrCreate(path);
            _api.Error = new GameServiceException("unavailable", 409, "CHALLENGE_UNAVAILABLE");
            Assert.Throws<GameServiceException>(() => Check(true));
            Assert.That(_api.Requests.Last(), Is.EqualTo(url));
            Assert.That(File.ReadAllText(path), Is.EqualTo(id.ToString("D")));
        }

        [Test]
        public void CancellationBeforeSendDoesNotAllocateAKeyAndReplacedSessionCannotAcceptTheReply()
        {
            _api.Response = Sort();
            Assert.Catch<OperationCanceledException>(() =>
                Issue("quick", assignment: "a", cancellation: new CancellationToken(true)));
            Assert.That(_api.Requests, Is.Empty);
            Assert.That(_requests.HasPendingLessonChallenge("a", "quick"), Is.False);
            _api.BeforeReply = () => _sessions.Replace(new AuthSession("42", "Learner", "new-session"));
            Assert.Catch<OperationCanceledException>(() => Issue("quick", assignment: "a"));
            Assert.That(_requests.HasPendingLessonChallenge("a", "quick"), Is.True);
        }

        [Test]
        public void MapBubbleKeepsLegacyNullableLimitButWarmupRequiresAscending()
        {
            var bubble = new BubbleChallenge { ClientAttemptId = Id, Difficulty = "easy",
                Input = new[] { 3, 2, 5, 1, 4 }, SortOrder = "descending" };
            _api.Response = bubble;
            BubbleChallenge Load(bool warmup) =>
                _challenges.IssueMapBubbleChallengeAsync(0, default, warmup).GetAwaiter().GetResult();
            Assert.That(Load(false).TimeLimitSeconds, Is.Null);
            Assert.Throws<GameServiceException>(() => Load(true));
            bubble.SortOrder = "ascending";
            Assert.That(Load(true).Input, Is.EqualTo(bubble.Input));
            Assert.That(_api.Requests.Last(), Is.EqualTo(
                "POST /api/game/me/bubble-challenges?difficulty=easy&adaptiveWarmup=true"));
            Assert.Throws<GameServiceException>(() =>
                _challenges.IssueBubbleChallengeAsync(default, "a").GetAwaiter().GetResult());
            Assert.That(_requests.HasPendingBubbleChallenge("a"), Is.True);
        }

        [Test]
        public void SearchPreservesTargetAndRejectsUnorderedBinaryInput()
        {
            var issued = new SearchChallenge
            {
                ClientAttemptId = Id, TimeLimitSeconds = 300, Difficulty = "medium",
                Input = Enumerable.Range(1, 9).ToArray(), Target = 4
            };
            _api.Response = issued;
            Assert.That(Issue("binary", 1).Target, Is.EqualTo(4));
            issued.Input[0] = 2;
            Assert.Throws<GameServiceException>(() => Issue("binary", 1));
            issued.Input[0] = 1;
            issued.ElapsedSinceIssueMs = 1;
            Assert.Throws<GameServiceException>(() => Issue("binary", 1));
            issued.ElapsedSinceIssueMs = 0;
            issued.Target = 10;
            Assert.Throws<GameServiceException>(() => Issue("binary", 1));
        }

        [Test]
        public void LinkedInsertionChecksSupplyAgainstInputAndUsesTheRequestedStage()
        {
            var challenge = new LessonChallenge
            {
                ClientAttemptId = Id, TimeLimitSeconds = 300, Input = new[] { 1, 2, 3, 4 }, Supply = new[] { 4, 5 }
            };
            _api.Response = challenge;
            Assert.Throws<GameServiceException>(() => Issue("linked-insertion", 2));
            challenge.Supply[0] = 6;
            Assert.That(Issue("linked-insertion", 2, exercise: "q").Supply, Is.EqualTo(new[] { 6, 5 }));
            Assert.That(_api.Requests.Last(), Does.EndWith(
                "linked-route-challenges?lessonId=linked-insertion&stage=2&randomInput=true&exerciseId=q"));
            Assert.Throws<ArgumentOutOfRangeException>(() => Issue("linked-insertion", 0));
            Assert.That(_api.Requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void PeekChecksRulesVersionAndMixedRequiresAnUnsolvedBoard()
        {
            var issued = new CollectionChallenge
            {
                ClientAttemptId = Id, Difficulty = "easy", Input = new[] { 2, 1, 3, 4 }
            };
            _api.Response = issued;
            Assert.Throws<GameServiceException>(() => Issue("queue-peek", exercise: "q"));
            issued.CollectionRulesVersion = CollectionExercise.DrainPeekRulesVersion;
            Assert.That(Issue("queue-peek", exercise: "q").Input, Is.EqualTo(issued.Input));
            Assert.That(_api.Requests.Last(), Does.EndWith("&difficulty=easy&collectionRulesVersion=" +
                CollectionExercise.DrainPeekRulesVersion + "&exerciseId=q"));
            issued.SortOrder = "random";
            Assert.Throws<GameServiceException>(() => Issue("queue-mixed"));
            Assert.That(_api.Requests.Last(), Does.EndWith("&difficulty=easy&ordering=true"));
            issued.SortOrder = "ascending";
            Assert.That(Issue("queue-mixed").SortOrder, Is.EqualTo("ascending"));
            issued.Input = issued.Input.OrderBy(i => i).ToArray();
            Assert.Throws<GameServiceException>(() => Issue("queue-mixed"));
        }

        [TestCase("dfs", "&dfsStack=true&dfsStackVersion=3")]
        [TestCase("bfs", "&manualDiscovery=true")]
        [TestCase("dijkstra", "&dijkstraNumberLine=true&dijkstraTraceBack=false")]
        public void GraphFlagsAndEdgesMatchEachAlgorithm(string lesson, string flags)
        {
            var graph = new IssuedGraphBoard
            {
                ManualDiscovery = true, DfsStackVersion = IssuedGraphBoard.CurrentDfsStackVersion,
                DijkstraTraceBack = false, Edges = new[] { new IssuedGraphEdge { From = 0, To = 1, Weight = 1 } }
            };
            _api.Response = new LessonChallenge { ClientAttemptId = Id, TimeLimitSeconds = 30, Graph = graph };
            Assert.That(Issue(lesson, 1).Graph, Is.SameAs(graph));
            Assert.That(_api.Requests.Single(), Does.EndWith("&client=unity&randomInput=true&level=1" + flags));
            graph.Edges[0].Weight = lesson == "dijkstra" ? 10 : 2;
            Assert.Throws<GameServiceException>(() => Issue(lesson, 1));
            graph.Edges[0].Weight = 1;
            graph.Edges = new[] { graph.Edges[0], graph.Edges[0] };
            Assert.Throws<GameServiceException>(() => Issue(lesson, 1));
        }

        [Test]
        public void CourseChecksTheRequestedStageAndCarriesForwardCountersWithoutARequestFile()
        {
            var issued = new LessonChallenge
            {
                ClientAttemptId = Id, TimeLimitSeconds = 30, StageTimeLimits = new[] { 10, 30, 60 }, MapStage = 2,
                Boards = Enumerable.Range(0, 3).Select(_ => new MatrixChallengeBoard()).ToArray(),
                PreviousValidMoves = 7, PreviousErrors = 1
            };
            _api.Response = issued;
            LessonChallenge Load(int stage) => _challenges.LoadMapCourseAsync(_sessions.Current, "matrix-spiral",
                stage, "q/a", default).GetAwaiter().GetResult();
            var response = Load(2);
            Assert.That(response.PreviousValidMoves, Is.EqualTo(7));
            Assert.That(response.PreviousErrors, Is.EqualTo(1));
            Assert.That(_api.Requests.Single(), Is.EqualTo(
                "POST /api/game/me/map-course-challenges?lessonId=matrix-spiral&stage=2&exerciseId=q%2Fa"));
            Assert.Throws<GameServiceException>(() => Load(1));
            issued.PreviousErrors = -1;
            Assert.Throws<GameServiceException>(() => Load(2));
            issued.PreviousErrors = 0;
            issued.StageTimeLimits[1] = 20;
            Assert.Throws<GameServiceException>(() => Load(2));
            issued.StageTimeLimits = null;
            Assert.Throws<GameServiceException>(() => Load(2));
            Assert.That(Directory.Exists(_directory), Is.False);
        }

        [Test]
        public void InvalidTreeStageTimersDoNotConsumeAnAssignedRequest()
        {
            var issued = new TreeWorkChallenge
            {
                ClientAttemptId = Id, TimeLimitSeconds = 300, StageTimeLimits = new[] { 9, 300, 300 },
                Rounds = Enumerable.Range(0, 3).Select(_ => new TreeWorkRound
                {
                    Nodes = new Dictionary<int, int> { [0] = 7 }, Tasks = Array.Empty<int>(), LayoutSlots = new[] { 0 }
                }).ToArray()
            };
            _api.Response = issued;
            Assert.Throws<GameServiceException>(() => Issue("tree-basics", assignment: "a"));
            Assert.That(_requests.HasPendingLessonChallenge("a", "tree-basics"), Is.True);
            issued.StageTimeLimits[0] = 10;
            var lesson = Issue("tree-basics", assignment: "a");
            Assert.That(lesson.Rounds[1].Nodes[0], Is.EqualTo(7));
            Assert.That(lesson.StageTimeLimits[0], Is.EqualTo(10));
            Assert.That(_requests.HasPendingLessonChallenge("a", "tree-basics"), Is.False);
        }

        [Test]
        public void LegacyRequestSurvivesCancellationAndIsUsedOnceOnReopen()
        {
            Directory.CreateDirectory(_directory);
            var key = Guid.NewGuid();
            string legacy = Path.Combine(_directory, "linked-list-a-2.request");
            File.WriteAllText(legacy, key.ToString("D"));
            _api.Response = new LessonChallenge
            {
                ClientAttemptId = Id, TimeLimitSeconds = 90, ElapsedSinceIssueMs = 7500,
                Input = new[] { 3, 7, 5, 1, 2 }
            };
            using var cancellation = new CancellationTokenSource();
            _api.BeforeReply = cancellation.Cancel;
            Assert.Catch<OperationCanceledException>(() =>
                Issue("linked-list", 2, "a", cancellation: cancellation.Token));
            Assert.That(File.ReadAllText(legacy), Is.EqualTo(key.ToString("D")));

            _api.BeforeReply = null;
            var reopened = new ChallengeApi(_api, _sessions, new ChallengeRequestStore(() => _directory));
            var attempt = reopened.IssueLinkedRouteChallengeAsync("linked-list", 2, "a", default).GetAwaiter().GetResult();
            Assert.That(attempt, Is.EqualTo(Guid.Parse(Id)));
            Assert.That(_api.Requests, Has.Count.EqualTo(2));
            Assert.That(_api.Requests[0], Does.EndWith("&clientRequestId=" + key));
            Assert.That(_api.Requests[1], Is.EqualTo(_api.Requests[0]));
            Assert.That(File.Exists(legacy), Is.False);
        }

        [TestCase("quick", null)]
        [TestCase("binary", null)]
        [TestCase("bubble", null)]
        [TestCase("linked-list", null)]
        [TestCase("quick", "CHALLENGE_UNAVAILABLE")]
        [TestCase("binary", "CHALLENGE_UNAVAILABLE")]
        [TestCase("bubble", "CHALLENGE_UNAVAILABLE")]
        [TestCase("linked-list", "CHALLENGE_UNAVAILABLE")]
        [TestCase("quick", "CLASSROOM_LOCKED")]
        public void LateReplyCannotRetireTheNextRequestAtTheSamePath(string lesson, string lateError)
        {
            const string assignment = "class/1";
            int stage = lesson == "linked-list" ? 2 : 1;
            string path = _requests.PathFor(assignment, lesson, stage);
            object board = lesson switch
            {
                "bubble" => new BubbleChallenge { ClientAttemptId = Id, Difficulty = "easy",
                    Input = new[] { 3, 1, 2 }, TimeLimitSeconds = 60 },
                "binary" => new SearchChallenge { ClientAttemptId = Id, Difficulty = "medium",
                    Input = Enumerable.Range(1, 9).ToArray(), Target = 4, TimeLimitSeconds = 60 },
                "linked-list" => new LessonChallenge { ClientAttemptId = Id,
                    Input = new[] { 3, 7, 5, 1, 2 }, TimeLimitSeconds = 60 },
                _ => Sort()
            };
            void Send(ChallengeApi client)
            {
                if (lesson == "bubble") client.IssueBubbleChallengeAsync(default, assignment).GetAwaiter().GetResult();
                else client.IssueLessonChallengeAsync(lesson, stage, assignment, default, null).GetAwaiter().GetResult();
            }

            var other = new Api { Response = board };
            var client = new ChallengeApi(other, _sessions, new ChallengeRequestStore(() => _directory));
            _api.Response = board;
            if (lateError != null) _api.Error = new GameServiceException("conflict", 409, lateError);
            string nextKey = null;
            _api.BeforeReply = () =>
            {
                // A second caller finishes the shared request while the first response is still in flight.
                string previousKey = File.ReadAllText(path);
                Send(client);
                Assert.That(other.Requests.Single(), Is.EqualTo(_api.Requests.Single()));
                Assert.That(File.Exists(path), Is.False);
                other.Error = new IOException("lost response");
                Assert.Throws<IOException>(() => Send(client));
                nextKey = File.ReadAllText(path);
                Assert.That(nextKey, Is.Not.EqualTo(previousKey));
                Assert.That(other.Requests[1], Does.EndWith("&clientRequestId=" + nextKey));
            };

            if (lateError == null) Send(_challenges);
            else Assert.That(Assert.Throws<GameServiceException>(() => Send(_challenges)).Code, Is.EqualTo(lateError));
            Assert.That(File.Exists(path), Is.True, "Late reply removed the newer key");
            Assert.That(File.ReadAllText(path), Is.EqualTo(nextKey));
            other.Error = null;
            Send(new ChallengeApi(other, _sessions, new ChallengeRequestStore(() => _directory)));
            Assert.That(other.Requests[2], Is.EqualTo(other.Requests[1]));
            Assert.That(File.Exists(path), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LateRejectionAfterSessionReplacementLeavesThePendingRequestIntact(bool changeUser)
        {
            string original = _requests.PathFor("a", "quick");
            string second = Path.Combine(_directory, "second");
            var replacement = new ChallengeRequestStore(() => changeUser ? second : _directory);
            string key = null;
            _api.Error = new GameServiceException("expired", 409, "CHALLENGE_UNAVAILABLE");
            _api.BeforeReply = () =>
            {
                _sessions.Replace(new AuthSession(changeUser ? "43" : "42", "Learner", "new-session"));
                key = ChallengeRequestStore.GetOrCreate(replacement.PathFor("a", "quick")).ToString("D");
            };
            Assert.That(Assert.Throws<GameServiceException>(() => Issue("quick", assignment: "a")).Code,
                Is.EqualTo("CHALLENGE_UNAVAILABLE"));
            Assert.That(File.Exists(original), Is.True);
            Assert.That(File.ReadAllText(replacement.PathFor("a", "quick")), Is.EqualTo(key));
            Assert.That(_api.Requests.Single(), Does.EndWith("&clientRequestId=" + File.ReadAllText(original)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LateRejectionDoesNotClearTheKeyAfterCancellationOrInvalidation(bool invalidate)
        {
            using var stop = new CancellationTokenSource();
            _api.Error = new GameServiceException("expired", 409, "CHALLENGE_UNAVAILABLE");
            _api.BeforeReply = () =>
            {
                if (invalidate) _sessions.Invalidate(_sessions.Current, "expired");
                else stop.Cancel();
            };
            var error = Assert.Throws<GameServiceException>(() => Issue("quick", assignment: "a", cancellation: stop.Token));
            Assert.That(error, Is.SameAs(_api.Error));
            Assert.That(_requests.HasPendingLessonChallenge("a", "quick"), Is.True);
        }

        [Test]
        public void LateSuccessLeavesAnUnreadableReplacementKeyForRecovery()
        {
            string path = _requests.PathFor("a", "quick");
            _api.Response = Sort();
            _api.BeforeReply = () => File.WriteAllText(path, "truncated");
            Issue("quick", assignment: "a");
            Assert.That(File.Exists(path), Is.True);
            Assert.That(File.ReadAllText(path), Is.EqualTo("truncated"));
        }

        [Test]
        public void CorruptRequestIsNotOverwrittenOrSubmittedWithAnotherKey()
        {
            Directory.CreateDirectory(_directory);
            string path = _requests.PathFor("a", "merge");
            File.WriteAllText(path, "truncated-key");
            Assert.Throws<FormatException>(() => Issue("merge", assignment: "a"));
            Assert.That(_api.Requests, Is.Empty);
            Assert.That(File.ReadAllText(path), Is.EqualTo("truncated-key"));
        }

        [Test]
        public void TraversalAndMatrixRequestsUseTheirStageFlagsBeforeRejectingEmptyBoards()
        {
            _api.Response = new LessonChallenge { ClientAttemptId = Id, TimeLimitSeconds = 300 };
            Assert.Throws<GameServiceException>(() => Issue("tree-bfs"));
            Assert.That(_api.Requests.Last(), Does.EndWith("tree-traversal-challenges?lessonId=tree-bfs" +
                "&client=unity&includeNodes=true&randomRules=true&treeActionVersion=" +
                LessonChallenge.ManualTreeActionVersion + "&stageTimers=true"));
            Assert.Throws<GameServiceException>(() => Issue("matrix-spiral"));
            Assert.That(_api.Requests.Last(), Does.EndWith("matrix-challenges?lessonId=matrix-spiral&stageTimers=true"));
            Assert.That(Directory.Exists(_directory), Is.False);
        }

        [Test]
        public void UnsupportedLessonNeverSendsARequest()
        {
            Assert.Throws<ArgumentException>(() => Issue("unknown"));
            Assert.That(_api.Requests, Is.Empty);
        }
    }
}

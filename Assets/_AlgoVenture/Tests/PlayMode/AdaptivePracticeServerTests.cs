using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    /// <summary>Kiểm thử đầu cuối chỉ chạy khi được bật. Dữ liệu người học thử nghiệm chỉ được tạo trên backend kiểm thử cục bộ chuyên dụng.</summary>
    public sealed class AdaptivePracticeServerTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private GameObject _canvas;
        private static string EvidencePath(string file)
        {
            var directory = Directory.CreateDirectory(Path.Combine(Application.dataPath, "..", ".runtime", "adaptive-unity"));
            return Path.Combine(directory.FullName, file);
        }
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();
        [UnityTearDown] public IEnumerator TearDown() { if (_canvas) Object.Destroy(_canvas); yield return null; }

        [UnityTest]
        public IEnumerator QueueNextPlayUsesGradedHistoryFromTwoLearnersAndUpdatesAfterPractice()
        {
            const string endpoint = "http://127.0.0.1:18081";
            string reviewEmail = Environment.GetEnvironmentVariable("ALGOVENTURE_QUEUE_REVIEW_EMAIL");
            string readyEmail = Environment.GetEnvironmentVariable("ALGOVENTURE_QUEUE_READY_EMAIL");
            string password = Environment.GetEnvironmentVariable("ALGOVENTURE_QUEUE_PASSWORD");
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_AI_TEST_BACKEND") != endpoint ||
                string.IsNullOrEmpty(reviewEmail) || string.IsNullOrEmpty(readyEmail) || string.IsNullOrEmpty(password))
                Assert.Ignore("Requires two local QA learners with identical progress through Graph Basics and real Queue simpleKT.");
            var accounts = new[] { reviewEmail, readyEmail }.Select(_ => new GameAccountService(endpoint,
                Path.Combine(Path.GetTempPath(), "av-queue-" + Guid.NewGuid().ToString("N").Substring(0, 8)))).ToArray();
            var services = accounts.Select(account => new ApplicationServices(new ProgressService(new Memory()),
                new Navigation(), account, new Audio())).ToArray();

            for (int i = 0; i < accounts.Length; i++)
            {
                var login = accounts[i].LoginAsync(i == 0 ? reviewEmail : readyEmail, password, CancellationToken.None);
                yield return Until(() => login.IsCompleted, "Queue test login");
                var signIn = services[i].SignInAsync(login.GetAwaiter().GetResult(), CancellationToken.None);
                yield return Until(() => signIn.IsCompleted, "Queue test progress");
                signIn.GetAwaiter().GetResult();
                Assert.That(services[i].Progress.HasMapLessonAccess("bfs"), Is.True);
                Assert.That(services[i].Progress.HasPassedMapEasy("bfs"), Is.False);
                services[i].Progress.SetSoundEnabled(false);
                services[i].SelectLesson("queue-dequeue", "Queue · Dequeue", LearningMode.Challenge, bubbleLevel: 0);
                if (i == 0) yield return PlayQueue(services[i], accounts[i], mistakes: true);
                yield return PlayQueue(services[i], accounts[i], mistakes: i == 0);
            }

            var review = accounts[0].LoadNextPlayAsync(CancellationToken.None);
            yield return Until(() => review.IsCompleted, "real Queue simpleKT prediction");
            var modelReply = review.GetAwaiter().GetResult();
            Assert.That(modelReply.ReasonCode, Is.EqualTo("review_dequeue"));
            Assert.That(modelReply.ModelVersion, Is.Not.Empty);
            Assert.That(modelReply.PredictedCorrectness, Is.InRange(0d, 1d));
            var decks = new Dictionary<string, int[]>
            {
                ["queue-dequeue-four-v1"] = new[] { 7, 12, 4, 16 },
                ["queue-dequeue-five-v1"] = new[] { 11, 3, 17, 6, 14 },
                ["queue-dequeue-six-v1"] = new[] { 9, 18, 2, 13, 5, 16 }
            };
            Assert.That(modelReply.CandidateScores.Select(score => score.ExerciseId), Is.EquivalentTo(decks.Keys));
            var nearest = modelReply.CandidateScores
                .OrderBy(score => Math.Round(Math.Abs(score.PredictedCorrectness - 0.70), 12))
                .ThenBy(score => score.ExerciseId, StringComparer.Ordinal).First();
            Assert.That(modelReply.ExerciseId, Is.EqualTo(nearest.ExerciseId));

            yield return OpenQueueNextCard(services[1], "bfs", "queue_ready");
            yield return OpenQueueNextCard(services[0], "queue-dequeue", "review_dequeue");
            Assert.That(services[0].PendingLesson.MapExerciseId, Is.EqualTo(modelReply.ExerciseId));
            yield return PlayQueue(services[0], accounts[0], mistakes: false, expectedDeck: decks[modelReply.ExerciseId]);
            yield return OpenQueueNextCard(services[0], "bfs", "queue_ready");

            var bfs = accounts[0].IssueLessonChallengeAsync("bfs", 0, null, CancellationToken.None);
            yield return Until(() => bfs.IsCompleted, "BFS challenge after Queue practice");
            Assert.That(bfs.GetAwaiter().GetResult().AttemptId, Is.Not.EqualTo(Guid.Empty));
            foreach (var deck in decks.Where(pair => pair.Key != modelReply.ExerciseId))
            {
                services[0].SelectMapLesson(new LessonLaunch("queue-dequeue", "Queue · Dequeue",
                    LearningMode.Challenge, bubbleLevel: 0, mapExerciseId: deck.Key));
                yield return PlayQueue(services[0], accounts[0], mistakes: false, expectedDeck: deck.Value);
            }
            File.WriteAllLines(EvidencePath("queue-next-play.txt"), new[] {
                "Both learners started with BFS unlocked.",
                "Two Queue rounds with wrong Dequeue selections: review_dequeue; model " + modelReply.ModelVersion,
                "Selected " + modelReply.ExerciseId + " at " + modelReply.PredictedCorrectness,
                "Learner with clean Queue history: queue_ready → BFS.",
                "The first learner played the selected deck, then got queue_ready → BFS.",
                "All three decks were issued and played." }.Concat(modelReply.CandidateScores.Select(score =>
                    score.ExerciseId + ": " + score.PredictedCorrectness + " (distance " +
                    Math.Abs(score.PredictedCorrectness - 0.70) + ")")));
        }

        private IEnumerator PlayQueue(ApplicationServices services, GameAccountService account, bool mistakes, int[] expectedDeck = null)
        {
            ReplaceCanvas();
            var lesson = AllLessonsServerTests.Open(Child("Queue challenge"), "queue-dequeue", services, services.PendingLesson);
            yield return Until(() => Field<CollectionExercise>(lesson, "_state") != null, "Queue challenge issued");
            var state = Field<CollectionExercise>(lesson, "_state");
            if (expectedDeck != null) Assert.That(Field<int[]>(lesson, "_deck"), Is.EqualTo(expectedDeck));
            Set(lesson, "_focused", true);
            for (int i = 0; i < state.Size; i++)
            {
                if (mistakes && i < 2)
                {
                    var wrong = Button("Queue card " + (i + 1));
                    yield return Until(() => wrong.IsInteractable(), "wrong Queue card becomes available");
                    wrong.onClick.Invoke();
                    Assert.That(state.FirstIndex, Is.EqualTo(i));
                }
                var correct = Button("Queue card " + i);
                yield return Until(() => correct.IsInteractable(), "front Queue card becomes available");
                correct.onClick.Invoke();
                Assert.That(state.Removed, Is.EqualTo(i + 1));
            }
            Assert.That(state.Mistakes, Is.EqualTo(mistakes ? 2 : 0));
            var sync = account.SyncAsync();
            yield return Until(() => sync.IsCompleted, "server grades Queue attempt");
            sync.GetAwaiter().GetResult();
        }

        private IEnumerator OpenQueueNextCard(ApplicationServices services, string target, string reason)
        {
            if (_canvas) Object.DestroyImmediate(_canvas);
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            flow.Initialize(services);
            yield return null;
            Call(flow, "OpenNotifications");
            yield return Until(() => Field<NextPlaySuggestion>(flow, "_nextPlaySuggestion")?.ReasonCode == reason, "next-play card " + reason);
            bool ai = !string.IsNullOrEmpty(Field<NextPlaySuggestion>(flow, "_nextPlaySuggestion").ModelVersion);
            Button play;
            if (ai)
            {
                Call(flow, "OpenAiRecommendation");
                play = Field<Button>(flow, "_aiPlay");
            }
            else
            {
                var bell = Field<MonoBehaviour>(flow, "_nextActions");
                var playText = GameLanguage.IsEnglish ? "Play this lesson" : "Chơi bài này";
                play = bell.GetComponentsInChildren<Button>().Single(button =>
                    button.GetComponentInChildren<TMP_Text>()?.text == playText);
            }
            play.onClick.Invoke();
            yield return Until(() => services.PendingLesson?.LessonId == target &&
                (reason != "review_dequeue" || services.PendingLesson.MapExerciseId != null), "launch " + target);
        }

        [UnityTest]
        public IEnumerator AssignedCompletionSurvivesClassroomLocksBeforeAndAfterTheLogAcknowledgement()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            string endpoint = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            string directory = Path.Combine(Path.GetTempPath(), "av-claim-" + Guid.NewGuid().ToString("N"));
            var id = Guid.NewGuid();
            string assignment = Guid.NewGuid().ToString();
            var log = Path.Combine(directory, id + ".gameplay.pending.json");
            var claim = Path.Combine(directory, id + ".completion.pending.json");
            var requests = new string[5];
            var server = Task.Run(async () =>
            {
                for (int i = 0; i < requests.Length; i++)
                {
                    using var socket = await listener.AcceptTcpClientAsync();
                    using var stream = socket.GetStream();
                    using var reader = new StreamReader(stream);
                    requests[i] = await reader.ReadLineAsync();
                    string header;
                    int length = 0;
                    while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync()))
                        if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            length = int.Parse(header.Substring("Content-Length:".Length));
                    if (length > 0) await reader.ReadBlockAsync(new char[length], 0, length);
                    string status = i is 1 or 3 ? "200 OK" : "409 Conflict";
                    string json = i switch
                    {
                        0 => "{\"code\":\"CLASSROOM_LOCKED\",\"message\":\"Locked\"}",
                        1 => "{\"acknowledgedSequence\":2}",
                        2 => "{\"message\":\"Lớp học đã lưu trữ.\"}", // Legacy server
                        3 => "{\"completed\":{},\"profile\":{\"name\":\"Test\",\"avatar\":\"fox\"}}",
                        _ => "{\"message\":\"Closed\"}"
                    };
                    var bytes = Encoding.UTF8.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json; charset=utf-8\r\n"
                        + "Content-Length: " + Encoding.UTF8.GetByteCount(json) + "\r\nConnection: close\r\n\r\n" + json);
                    await stream.WriteAsync(bytes, 0, bytes.Length);
                }
            });
            GameAccountService Client()
            {
                var client = new GameAccountService(endpoint, directory);
                client.Sessions.Replace(new AuthSession("learner", "Test", "test-token"));
                typeof(GameAccountService).GetField("_directory", Fields).SetValue(client, directory);
                typeof(GameAccountService).GetField("_progress", Fields).SetValue(client, new ProgressService(new Memory()));
                return client;
            }
            async Task Exercise()
            {
                var first = Client();
                var recorder = new GameplayAttemptRecorder("learner", "selection", 2, 1, assignment, id,
                    new { }, first.QueueGameplayAttempt, () => 0, attemptId: id);
                recorder.End("completed");
                first.QueueCompletion(id, "selection", assignment);
                var proof = File.ReadAllText(claim);
                await first.SyncAsync();
                Assert.That(File.Exists(log), Is.True);
                Assert.That(File.ReadAllText(claim), Is.EqualTo(proof));
                await Client().SyncAsync();
                Assert.That(File.Exists(log), Is.False);
                Assert.That(File.ReadAllText(claim), Is.EqualTo(proof));
                var reopened = Client();
                await reopened.SyncAsync();
                Assert.That(reopened.IsAssignmentAttemptAccepted(id), Is.True);
                Assert.That(Directory.GetFiles(directory, "*.pending.json"), Is.Empty);
                Assert.That(Directory.GetFiles(directory, "*.rejected"), Is.Empty);
                reopened.QueueCompletion(Guid.NewGuid(), "selection", assignment);
                await reopened.SyncAsync();
                Assert.That(Directory.GetFiles(directory, "*.rejected"), Has.Length.EqualTo(1));
            }
            try
            {
                var exercise = Exercise();
                yield return Until(() => exercise.IsCompleted, "defer locked classroom result");
                exercise.GetAwaiter().GetResult();
                yield return Until(() => server.IsCompleted, "all retries received");
                server.GetAwaiter().GetResult();
                Assert.That(requests[0], Does.StartWith("PUT ").And.Contain(id.ToString()));
                Assert.That(requests[1], Is.EqualTo(requests[0]));
                Assert.That(requests[2], Does.StartWith("POST ").And.Contain("/me/completions"));
                Assert.That(requests[3], Is.EqualTo(requests[2]));
            }
            finally
            {
                listener.Stop();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator AssignedBubbleRecoversTheSameRequestAfterTheClientIsReopened() => RecoverAssignedRequest("bubble");

        [UnityTest]
        public IEnumerator AssignedLinearRecoversTheSameRequestAfterTheClientIsReopened() => RecoverAssignedRequest("linear");

        [UnityTest]
        public IEnumerator AssignedBinaryRecoversTheSameRequestAfterTheClientIsReopened() => RecoverAssignedRequest("binary");

        [UnityTest] public IEnumerator AssignedSortRetries() => RecoverAssignedRequest("selection");
        [UnityTest] public IEnumerator AssignedCollectionRetries() => RecoverAssignedRequest("stack-push");
        [UnityTest] public IEnumerator AssignedGraphRetries() => RecoverAssignedRequest("graph-basics");
        [UnityTest] public IEnumerator AssignedLinkedStageRetries() => RecoverAssignedRequest("linked-list", 2);
        [UnityTest] public IEnumerator AssignedMatrixRetries() => RecoverAssignedRequest("matrix-spiral");
        [UnityTest] public IEnumerator AssignedTreeWorkRetries() => RecoverAssignedRequest("tree-basics");
        [UnityTest] public IEnumerator AssignedTreeTraversalRetries() => RecoverAssignedRequest("tree-dfs");

        [UnityTest] public IEnumerator AssignedMatrixKeepsRequestAfterInvalidBoard() =>
            RecoverAssignedRequest("matrix-spiral", malformed: true);
        [UnityTest] public IEnumerator AssignedTreeKeepsRequestAfterMissingLimit() =>
            RecoverAssignedRequest("tree-basics", malformed: true);

        private static IEnumerator RecoverAssignedRequest(string lesson, int stage = 1, bool malformed = false)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            string endpoint = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            string directory = Path.Combine(Path.GetTempPath(), "av-issue-" + Guid.NewGuid().ToString("N"));
            string assignment = Guid.NewGuid().ToString(), id = Guid.NewGuid().ToString();
            // Exercise the wire decoder, including an assigned level different from the request.
            object board = lesson switch
            {
                "linear" => new { input = new[] { 1, 2, 3, 4, 5 }, target = 4, difficulty = "easy" },
                "binary" => new { input = Enumerable.Range(1, 9), target = 4, difficulty = "medium" },
                "graph-basics" => new { graph = new { budget = 6, edges = new[] { new { from = 0, to = 1, weight = 2 } } }, difficulty = "easy" },
                "matrix-spiral" => new { boards = Enumerable.Repeat(new
                {
                    rows = 2, columns = 2, phase = "traverse", values = new[] { 1, 2, 3, 4 },
                    walls = new bool[4], targets = new[] { 0, 1, 2 }, holes = Array.Empty<int>()
                }, 3) },
                "tree-basics" or "tree-dfs" => new { rounds = Enumerable.Range(0, 3).Select(round => new
                {
                    nodes = Enumerable.Range(0, 5 + round * 3).ToDictionary(slot => slot, slot => slot + 10),
                    order = "postorder", tasks = Array.Empty<int>(), layoutSlots = Array.Empty<int>()
                }) },
                _ => new { input = new[] { 4, 1, 3, 2, 5 }, difficulty = "easy", sortOrder = "ascending" }
            };
            var responseBody = Newtonsoft.Json.Linq.JObject.FromObject(board);
            responseBody["clientAttemptId"] = id;
            responseBody["timeLimitSeconds"] = 60;
            responseBody["elapsedSinceIssueMs"] = 5000;
            var invalidBody = responseBody.DeepClone();
            invalidBody["elapsedSinceIssueMs"] = 0;
            if (lesson == "matrix-spiral") invalidBody["boards"][1] = null;
            else invalidBody["timeLimitSeconds"] = 0;
            var requests = new string[6];
            var server = Task.Run(async () =>
            {
                for (int i = 0; i < requests.Length; i++)
                {
                    using var connection = await listener.AcceptTcpClientAsync();
                    using var stream = connection.GetStream();
                    using var reader = new StreamReader(stream);
                    requests[i] = (await reader.ReadLineAsync()).Split(' ')[1];
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    string status = i == 0 && !malformed ? "503 Service Unavailable" : i is 1 or 2 or 5 ? "409 Conflict" : "200 OK";
                    var data = i == 4 ? responseBody : i == 0 && malformed ? invalidBody : null;
                    string json = i is 1 or 2 ? "{\"code\":\"CLASSROOM_LOCKED\"}" :
                        i == 5 ? "{\"code\":\"CHALLENGE_UNAVAILABLE\"}" : data?.ToString(Newtonsoft.Json.Formatting.None) ?? "{}";
                    byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\n"
                        + "Content-Length: " + json.Length + "\r\nConnection: close\r\n\r\n" + json);
                    await stream.WriteAsync(response, 0, response.Length);
                }
            });
            GameAccountService Client(string accountDirectory)
            {
                var service = new GameAccountService(endpoint, directory);
                service.Sessions.Replace(new AuthSession("learner", "Test", "test-token"));
                typeof(GameAccountService).GetField("_directory", Fields).SetValue(service, accountDirectory);
                return service;
            }
            bool Pending(GameAccountService client, string key) => lesson == "bubble"
                ? client.HasPendingBubbleChallenge(key) : client.HasPendingLessonChallenge(key, lesson, stage);
            async Task<(string ClientAttemptId, int ElapsedSinceIssueMs)> Issue(GameAccountService client)
            {
                if (lesson == "bubble")
                {
                    var bubble = await client.IssueBubbleChallengeAsync(CancellationToken.None, assignment);
                    return (bubble.ClientAttemptId, bubble.ElapsedSinceIssueMs);
                }
                var result = await client.IssueLessonChallengeAsync(lesson, 2, assignment, CancellationToken.None);
                if (lesson is "linear" or "graph-basics") Assert.AreEqual("easy", result.Difficulty);
                if (lesson == "binary") Assert.AreEqual("medium", result.Difficulty);
                return (result.ClientAttemptId, result.ElapsedSinceIssueMs);
            }
            async Task Exercise()
            {
                var first = Client(directory);
                try { await Issue(first); Assert.Fail("Expected failed delivery"); }
                catch (GameServiceException e) { Assert.AreEqual(malformed ? 0 : 503, e.StatusCode); }
                var reopened = Client(directory);
                Assert.IsTrue(Pending(reopened, assignment));
                Assert.IsFalse(Pending(Client(Path.Combine(directory, "other")), assignment));
                Assert.IsFalse(Pending(reopened, Guid.NewGuid().ToString()));
                Assert.IsFalse(reopened.HasPendingLessonChallenge(assignment, lesson == "linear" ? "binary" : "linear"));
                if (stage > 1) Assert.IsFalse(reopened.HasPendingLessonChallenge(assignment, lesson, stage - 1));
                var launch = new LessonLaunch(lesson, lesson, LearningMode.Challenge, assignment, assignmentStage: stage);
                try { await reopened.CheckAssignmentLessonAccessAsync(launch, CancellationToken.None); Assert.Fail("Expected locked classroom"); }
                catch (GameServiceException e) { Assert.AreEqual("CLASSROOM_LOCKED", e.Code); }
                Assert.IsTrue(Pending(reopened, assignment));
                try { await Issue(reopened); Assert.Fail("Expected locked classroom"); }
                catch (GameServiceException e) { Assert.AreEqual("CLASSROOM_LOCKED", e.Code); }
                reopened = Client(directory);
                Assert.IsTrue(Pending(reopened, assignment));
                await reopened.CheckAssignmentLessonAccessAsync(launch, CancellationToken.None);
                var result = await Issue(reopened);
                Assert.AreEqual(id, result.ClientAttemptId);
                Assert.AreEqual(5000, result.ElapsedSinceIssueMs);
                Assert.IsTrue(Pending(reopened, assignment), "Keep the request until the assigned round ends.");
                try { await Issue(reopened); Assert.Fail("Expected the original attempt to have expired"); }
                catch (GameServiceException e) { Assert.AreEqual(409, e.StatusCode); }
                Assert.IsFalse(Pending(reopened, assignment));
            }
            try
            {
                var exercise = Exercise();
                yield return Until(() => exercise.IsCompleted, "recover assigned " + lesson + " after delivery failed");
                exercise.GetAwaiter().GetResult();
                server.GetAwaiter().GetResult();
                Assert.That(requests[0], Does.Contain("&clientRequestId="));
                Assert.That(requests[2], Is.EqualTo(requests[0]));
                Assert.That(requests[1], Does.Not.Contain("starting=true"));
                Assert.That(requests[3], Is.EqualTo(requests[1]));
                Assert.That(requests[4], Is.EqualTo(requests[0]));
                Assert.That(requests[5], Is.EqualTo(requests[0]));
                if (lesson is "linear" or "binary" or "graph-basics")
                    Assert.That(requests[0], Does.Contain("acceptAssignedDifficulty=true"));
            }
            finally
            {
                listener.Stop();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator MinigameHistoryFlowsThroughRealSimpleKtToPlayableRecommendationAndTelemetry()
        {
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_AI_TEST_BACKEND") != "http://127.0.0.1:18081")
                Assert.Ignore("Set ALGOVENTURE_AI_TEST_BACKEND=http://127.0.0.1:18081 with an isolated database and real AI.");
            // Giữ hàng đợi gửi của tài khoản trong giới hạn độ dài đường dẫn Windows mà Editor sử dụng.
            string directory = Path.Combine(Path.GetTempPath(), "av-ai-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var account = new GameAccountService("http://127.0.0.1:18081", directory);
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), account, new Audio());
            var login = SignIn(services, account);
            yield return Until(() => login.IsCompleted, "test learner sign-in"); login.GetAwaiter().GetResult();
            services.Progress.SetSoundEnabled(false);
            var coldStart = account.RecommendPracticeAsync(Guid.NewGuid(), null, CancellationToken.None);
            yield return Until(() => coldStart.IsCompleted, "cold-start recommendation");
            Assert.That(coldStart.GetAwaiter().GetResult().Status, Is.EqualTo("insufficient_history"));
            services.SelectAdaptiveBubbleWarmup("Bubble Sort");
            Assert.That(services.PendingLesson.AdaptiveBubbleWarmup, Is.True);
            Assert.That(services.PendingLesson.PracticeExercise, Is.Null);
            Assert.That(services.PendingLesson.RecommendationId, Is.Null);

            ReplaceCanvas();
            var lesson = AllLessonsServerTests.Open(Child("Minigame"), "bubble", services, services.PendingLesson);
            yield return Until(() => Field<BubbleSort>(lesson, "_model") != null && !Field<bool>(lesson, "_waitingForChallenge"), "issued minigame");
            Set(lesson, "_focused", true); Set(lesson, "_applicationPaused", false);
            var model = Field<BubbleSort>(lesson, "_model");
            Call(lesson, "MoveAdjacent", model.Items[model.Pair].Id, 1);
            var minigame = Field<BubbleAttempt>(lesson, "_attempt");
            Assert.That(minigame.Log.SortOrder, Is.EqualTo(SortDirection.Ascending));
            Assert.That(minigame.Log.Events.Any(row => row.Kind == "move"), Is.True);
            Assert.That(minigame.Log.Activity, Is.Not.EqualTo("supplementary"));
            Call(lesson, "EndPreviousChallenge", "leave");
            var sync = account.SyncAsync(); yield return Until(() => sync.IsCompleted, "server grading"); sync.GetAwaiter().GetResult();
            Assert.That(string.IsNullOrEmpty(account.SyncStatus), Is.True, account.SyncStatus);

            var requestId = Guid.NewGuid();
            var request = account.RecommendPracticeAsync(requestId, null, CancellationToken.None);
            yield return Until(() => request.IsCompleted, "simpleKT recommendation");
            var recommendation = request.GetAwaiter().GetResult();
            Assert.That(recommendation.Status, Is.EqualTo("ready"));
            var retry = account.RecommendPracticeAsync(requestId, null, CancellationToken.None);
            yield return Until(() => retry.IsCompleted, "repeat the same recommendation request");
            var repeated = retry.GetAwaiter().GetResult();
            Assert.That(repeated.Id, Is.EqualTo(recommendation.Id));
            Assert.That(repeated.ExerciseId, Is.EqualTo(recommendation.ExerciseId));
            Assert.That(recommendation.ModelArchitecture, Is.EqualTo("simplekt"));
            Assert.That(recommendation.PolicyVersion, Is.EqualTo(AdaptivePractice.Policy));
            Assert.That(recommendation.PredictionTarget, Is.EqualTo(AdaptivePractice.Target));
            Assert.That(recommendation.TestOnly, Is.False);
            var knowledge = account.LoadKnowledgeStateAsync(CancellationToken.None);
            yield return Until(() => knowledge.IsCompleted, "knowledge state");
            var state = knowledge.GetAwaiter().GetResult();
            Assert.That(state.ModelObservationCount, Is.GreaterThan(0));
            Assert.That(state.HistoryScope, Is.EqualTo("minigame"));

            var catalog = account.LoadPracticeExercisesAsync(null, CancellationToken.None);
            yield return Until(() => catalog.IsCompleted, "practice catalog");
            var exercise = AdaptivePractice.Resolve(recommendation, catalog.GetAwaiter().GetResult());
            Assert.That(exercise, Is.Not.Null);
            services.SelectPracticeLesson(exercise, recommendation.Id);
            Assert.That(services.PendingLesson.RecommendationId, Is.EqualTo(recommendation.Id));
            var launch = services.PendingLesson;
            Assert.That(launch.PracticeExercise.Id, Is.EqualTo(recommendation.ExerciseId));
            ReplaceCanvas();
            var practice = AllLessonsServerTests.Open(Child("Recommended practice"), "bubble", services, launch);
            yield return null;
            Set(practice, "_focused", true); Set(practice, "_applicationPaused", false);
            var practiceModel = Field<BubbleSort>(practice, "_model");
            Assert.That(practiceModel.Items.Select(item => item.Value), Is.EqualTo(launch.PracticeExercise.Input));
            var attempt = Field<BubbleAttempt>(practice, "_attempt");
            Assert.That(attempt.Log.Activity, Is.EqualTo("supplementary"));
            Assert.That(attempt.Log.ExerciseId, Is.EqualTo(recommendation.ExerciseId));
            Assert.That(attempt.Log.RecommendationId, Is.EqualTo(recommendation.Id));
            var canMove = practice.GetType().GetProperty("CanMove", Fields);
            while (!practiceModel.Finished)
            {
                yield return Until(() => (bool)canMove.GetValue(practice), "next recommended practice move");
                Call(practice, "MoveAdjacent", practiceModel.Items[practiceModel.Pair].Id, 1);
            }
            yield return Until(() => attempt.Log.Events.Any(row => row.Kind == "completed"), "practice completion");
            sync = account.SyncAsync(); yield return Until(() => sync.IsCompleted, "practice telemetry acceptance"); sync.GetAwaiter().GetResult();
            Assert.That(string.IsNullOrEmpty(account.SyncStatus), Is.True, account.SyncStatus);
            var saved = account.LoadKnowledgeStateAsync(CancellationToken.None);
            yield return Until(() => saved.IsCompleted, "saved practice readback");
            var afterPractice = saved.GetAwaiter().GetResult();
            int moves = attempt.Log.Events.Count(row => row.Kind == "move");
            Assert.That(moves, Is.GreaterThan(0));
            Assert.That(afterPractice.ObservationCount, Is.EqualTo(state.ObservationCount + moves));
            Assert.That(afterPractice.ModelObservationCount, Is.EqualTo(state.ModelObservationCount));
            File.WriteAllLines(EvidencePath("server-e2e.txt"), new[] {
                "Bubble warmup, grading, repeated simpleKT request, recommended exercise and verified telemetry passed.",
                "A new account received insufficient_history. The warmup had no exercise or recommendation ID.",
                "Model: " + recommendation.ModelVersion + " (" + recommendation.ModelArchitecture + ")",
                "Policy: " + recommendation.PolicyVersion + "; target: " + recommendation.PredictionTarget,
                "Exercise: " + recommendation.ExerciseId + "; recommendation: " + recommendation.Id,
                "Completed practice attempt: " + attempt.ClientAttemptId + "; minigame attempt: " + minigame.ClientAttemptId,
                "First-response predicted correctness: " + recommendation.PredictedCorrectness,
                "History scope: " + state.HistoryScope + "; model observation count: " + state.ModelObservationCount,
                "Verified observations increased from " + state.ObservationCount + " to " + afterPractice.ObservationCount +
                    " (" + moves + " moves); minigame model history remained unchanged."
            });
        }

        [UnityTest]
        public IEnumerator ResultReplayMatchesSavedSimpleKtExerciseOnMapWhenNextPlayIsUnavailable()
        {
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_AI_TEST_BACKEND") != "http://127.0.0.1:18081")
                Assert.Ignore("Requires the isolated Backend on 18081 and real AI.");
            string directory = Path.Combine(Path.GetTempPath(), "av-ai-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var account = new GameAccountService("http://127.0.0.1:18081", directory);
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), account, new Audio());
            var login = SignIn(services, account);
            yield return Until(() => login.IsCompleted, "test learner sign-in");
            var session = login.GetAwaiter().GetResult();
            services.SetSoundEnabled(false);
            services.SelectAdaptiveBubbleWarmup("Bubble Sort");
            ReplaceCanvas();
            var lesson = AllLessonsServerTests.Open(Child("Bubble minigame"), "bubble", services, services.PendingLesson);
            yield return Until(() => Field<BubbleAttempt>(lesson, "_attempt") != null, "issued Bubble minigame");
            var minigame = Field<BubbleAttempt>(lesson, "_attempt");
            yield return Solve(lesson, minigame);
            var sync = account.SyncAsync();
            yield return Until(() => sync.IsCompleted, "minigame upload and automatic next action");
            sync.GetAwaiter().GetResult();
            Assert.That(account.SyncStatus, Is.Null.Or.Empty);
            var advice = services.Progress.BubbleNextAction;
            Assert.That(advice?.attemptId, Is.EqualTo(minigame.ClientAttemptId));
            Assert.That(advice.replay?.IsPlayable, Is.True);
            var replay = advice.replay;
            var result = Field<object>(lesson, "_result");
            var retry = Field<Button>(result, "_retry");
            yield return Until(() => retry.gameObject.activeInHierarchy, "Bubble result");
            Assert.That(Field<TMP_Text>(result, "_nextActionMessage").text,
                Does.Contain(GameLanguage.IsEnglish ? "experimental AI" : "AI thử nghiệm"));
            LessonConfirmationSceneTests.Confirm(retry);
            var practice = Field<BubbleAttempt>(lesson, "_attempt");
            Assert.That(services.PendingLesson.RecommendationId, Is.EqualTo(replay.recommendationId));
            Assert.That(practice.Log.ExerciseId, Is.EqualTo(replay.exerciseId));
            Assert.That(practice.Log.RecommendationId, Is.EqualTo(replay.recommendationId));
            Assert.That(practice.Log.Input, Is.EqualTo(replay.input));
            yield return Solve(lesson, practice);
            sync = account.SyncAsync();
            yield return Until(() => sync.IsCompleted, "recommended replay upload");
            sync.GetAwaiter().GetResult();
            Assert.That(account.SyncStatus, Is.Null.Or.Empty);
            var knowledge = account.LoadKnowledgeStateAsync(CancellationToken.None);
            yield return Until(() => knowledge.IsCompleted, "verified observation readback");
            var state = knowledge.GetAwaiter().GetResult();
            int minigameMoves = minigame.Log.Events.Count(row => row.Kind == "move");
            int replayMoves = practice.Log.Events.Count(row => row.Kind == "move");
            Assert.That(state.ObservationCount, Is.EqualTo(minigameMoves + replayMoves));
            Assert.That(state.ModelObservationCount, Is.EqualTo(minigameMoves));

            var reloaded = new GameAccountService("http://127.0.0.1:18081", directory);
            var fresh = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), reloaded, new Audio());
            var reopen = fresh.SignInAsync(session, CancellationToken.None);
            yield return Until(() => reopen.IsCompleted, "read saved next action from the server");
            reopen.GetAwaiter().GetResult();
            var savedAdvice = fresh.Progress.BubbleNextAction;
            Assert.That(savedAdvice?.attemptId, Is.EqualTo(minigame.ClientAttemptId));
            Assert.That(savedAdvice.replay.recommendationId, Is.EqualTo(replay.recommendationId));
            Assert.That(savedAdvice.replay.input, Is.EqualTo(replay.input));

            // A new next-play suggestion takes precedence. Check the saved replay before it arrives.
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var catalog = Field<CurriculumCatalog>(map, "catalog");
            var cards = MapNotificationResolver.Resolve(catalog, fresh.Progress, Array.Empty<GameNotification>(),
                suggestion: null, resultKey: null, canPractice: true);
            var selected = cards.AiLesson;
            Assert.That(selected?.RecommendationId, Is.EqualTo(replay.recommendationId));
            Assert.That(selected.PracticeExercise.Id, Is.EqualTo(replay.exerciseId));
            Assert.That(selected.PracticeExercise.Input, Is.EqualTo(replay.input));
            File.WriteAllLines(EvidencePath("result-replay-e2e.txt"), new[]
            {
                "Source minigame: " + minigame.ClientAttemptId,
                "Recommendation: " + replay.recommendationId + "; exercise: " + replay.exerciseId,
                "Model: " + replay.modelVersion + "; policy: " + replay.policyVersion + "; predicted first swap: " + replay.predictedCorrectness,
                "Completed replay: " + practice.ClientAttemptId + "; verified moves: " + replayMoves,
                "The map resolved the saved replay after sign-in with the original recommendation, exercise and board."
            });
        }

        [UnityTest]
        public IEnumerator BellShowsTheOrdinaryRouteWithoutTheSavedAiExercise()
        {
            ReplaceCanvas();
            LessonLaunch selected = null;
            var screen = typeof(WorldMapFlow).Assembly.GetType("AlgoVenture.Features.WorldMap.NextActionsScreen", true);
            var bell = screen.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { _canvas.transform, TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset,
                    (Action)(() => { }), (Action<LessonLaunch>)(launch => selected = launch),
                    (Action<GameNotification>)(_ => { }) });
            var replay = new BubbleReplay
            {
                exerciseId = "bubble-right-5-v1", version = 1, difficulty = "easy", input = new[] { 1, 2, 3, 5, 4 },
                recommendationId = Guid.NewGuid().ToString(), modelArchitecture = "simplekt",
                policyVersion = AdaptivePractice.Policy, predictionTarget = AdaptivePractice.Target, predictedCorrectness = .68,
                practiceFocus = "right"
            };
            var advice = new BubbleNextAction { attemptId = Guid.NewGuid().ToString(), kind = "play", replay = replay };
            var route = new LessonLaunch("selection", "Selection Sort", LearningMode.Challenge);
            Call(bell, "Show", route, advice, "Bubble Sort", false, Array.Empty<GameNotification>(),
                (Func<string, string>)(id => id), (Func<GameNotification, LessonLaunch>)(_ => null), false);
            yield return null;
            var labels = _canvas.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
            string heading = GameLanguage.IsEnglish ? "Recommended next lesson" : "Bài nên chơi tiếp theo";
            Assert.That(labels.Count(label => label == heading), Is.EqualTo(1));
            Assert.That(labels, Does.Contain(GameLanguage.Text(route.Title)));
            Assert.That(labels.Any(label => label.Contains(GameLanguage.IsEnglish ? "right half" : "nửa phải")), Is.False);
            Button(GameLanguage.IsEnglish ? "Play this lesson" : "Chơi bài này").onClick.Invoke();
            Assert.That(selected, Is.SameAs(route));
        }

        [UnityTest]
        public IEnumerator BellShowsClassAndMapOutcomesWithoutDuplicateCardsOrInventedLevels()
        {
            ReplaceCanvas();
            var screen = typeof(WorldMapFlow).Assembly.GetType("AlgoVenture.Features.WorldMap.NextActionsScreen", true);
            GameNotification selected = null;
            LessonLaunch launched = null;
            var bell = screen.GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null,
                new object[] { _canvas.transform, TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset,
                    (Action)(() => { }), (Action<LessonLaunch>)(launch => launched = launch),
                    (Action<GameNotification>)(item => selected = item) });
            var items = new[] {
                new GameNotification { Kind = "assignment_completed", ClassroomId = "one", AssignmentId = "a", AssignmentTitle = "Sort exercises" },
                new GameNotification { Kind = "lesson_timed_out", ClassroomId = "two", AssignmentId = "b", AssignmentTitle = "Graph exercises", LessonId = "dfs" },
                new GameNotification { Kind = "map_timed_out", LessonId = "matrix", Level = 1 }
            };
            Func<string, string> lessonTitle = id => id == "dfs" ? "Graph DFS" : id;
            var next = new LessonLaunch("selection", "Selection Sort", LearningMode.Challenge);
            Func<GameNotification, LessonLaunch> nextLesson = item => item.LessonId == "stack-push" ? next : null;
            Call(bell, "Show", next, null, "Bubble Sort", false, items, lessonTitle, nextLesson, false);
            Call(bell, "Show", next, null, "Bubble Sort", false, items, lessonTitle, nextLesson, false);
            yield return null;
            var labels = _canvas.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
            Assert.That(labels.Count(value => value.Contains("Sort exercises")), Is.EqualTo(1));
            Assert.That(labels.Count(value => value.Contains("Graph exercises") && value.Contains("Graph DFS")), Is.EqualTo(1));
            string selectionTitle = AlgoVenture.UI.GameLanguage.IsEnglish ? "Selection Sort" : "Sắp xếp chọn";
            Assert.That(labels, Does.Contain(selectionTitle));
            var assignments = _canvas.GetComponentsInChildren<Button>()
                .Where(button => button.name is "Xem bài giao" or "View assignment").ToArray();
            Assert.That(assignments, Has.Length.EqualTo(2));
            assignments[1].onClick.Invoke();
            Assert.That(selected, Is.SameAs(items[1]));
            Assert.That(labels.Any(value => value.Contains("matrix") && (value.Contains("Chặng 2") || value.Contains("Stage 2"))), Is.True);
            Button("Xem demo").onClick.Invoke();
            Assert.That(launched.Mode, Is.EqualTo(LearningMode.Demo));
            Assert.That(launched.LessonId, Is.EqualTo("matrix"));
            Assert.That(launched.BubbleLevel, Is.Null);
            items[2] = new GameNotification { Kind = "map_completed", LessonId = "stack-push", Level = 0 };
            Call(bell, "Show", next, null, "Bubble Sort", false, items, lessonTitle, nextLesson, false);
            yield return null;
            _canvas.GetComponentsInChildren<Button>().Single(button => button.name is "Chơi bài này" or "Play this lesson").onClick.Invoke();
            Assert.That(launched, Is.SameAs(next));
            Assert.That(_canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("stack-push ·")), Is.False);
            var attempt = Guid.NewGuid().ToString("D");
            var bubble = new GameNotification { Kind = "map_completed", LessonId = "bubble", Level = 2, AttemptId = attempt };
            var advice = new BubbleNextAction { kind = "play", attemptId = attempt, playedDifficulty = "hard", targetDifficulty = "hard" };
            var mixed = new[] { bubble, new GameNotification { Kind = "lesson_timed_out", LessonId = "bubble", AttemptId = attempt,
                AssignmentId = "a", AssignmentTitle = "Bubble review", ClassroomId = "one" } };
            var filtered = GameNotification.ForBell(mixed, advice);
            Assert.That(filtered, Is.EqualTo(new[] { mixed[1] }));
            Call(bell, "Show", null, advice, "Bubble Sort", false, filtered, lessonTitle, nextLesson, false);
            yield return null;
            Assert.That(_canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("Bubble review")), Is.True);
            Assert.That(_canvas.GetComponentsInChildren<Button>().Count(button => button.name == advice.PlayLabel), Is.EqualTo(1));
            advice.kind = "finished";
            filtered = GameNotification.ForBell(mixed, advice);
            Assert.That(filtered, Is.EqualTo(mixed));
            Call(bell, "Show", null, advice, "Bubble Sort", true, filtered, lessonTitle, nextLesson, false);
            yield return null;
            Assert.That(_canvas.GetComponentsInChildren<TMP_Text>().Any(label => label.text.StartsWith("bubble ·")), Is.True);
            advice.kind = "play";
            advice.attemptId = Guid.NewGuid().ToString("D");
            Assert.That(GameNotification.ForBell(mixed, advice), Is.EqualTo(mixed));
            bubble.AttemptId = null;
            Assert.That(GameNotification.ForBell(mixed, advice), Is.EqualTo(mixed));
            Call(bell, "Show", next, null, "Bubble Sort", false, Array.Empty<GameNotification>(), lessonTitle, nextLesson, true);
            yield return null;
            labels = _canvas.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
            Assert.That(labels.Any(value => value.Contains("Graph exercises")), Is.False);
            Assert.That(labels, Does.Contain(selectionTitle));

            Call(bell, "Show", null, null, "Bubble Sort", false, Array.Empty<GameNotification>(), lessonTitle, nextLesson, false);
            yield return null;
            labels = _canvas.GetComponentsInChildren<TMP_Text>().Select(label => label.text).ToArray();
            Assert.That(labels, Does.Contain(AlgoVenture.UI.GameLanguage.IsEnglish ? "You're all caught up" : "Bạn đã xem hết thông báo"));
            Assert.That(labels.Any(label => label.Contains("%") || label.Contains("Keep practicing") || label.Contains("Extra practice") ||
                label.Contains("Luyện tập thêm") || label.Contains("Mở luyện tập")), Is.False);
        }

        private IEnumerator Solve(MonoBehaviour lesson, BubbleAttempt attempt)
        {
            Set(lesson, "_focused", true); Set(lesson, "_applicationPaused", false);
            var model = Field<BubbleSort>(lesson, "_model");
            var canMove = lesson.GetType().GetProperty("CanMove", Fields);
            while (!model.Finished)
            {
                yield return Until(() => (bool)canMove.GetValue(lesson), "next Bubble move");
                int previousSwaps = model.Swaps;
                Call(lesson, "MoveAdjacent", model.Items[model.Pair].Id, 1);
                Assert.That(model.Swaps, Is.GreaterThan(previousSwaps), "The next valid Bubble swap must advance the board.");
            }
            yield return Until(() => attempt.Log.Events.Any(row => row.Kind == "completed"), "Bubble completion");
        }

        [UnityTest]
        public IEnumerator ChallengeFeedbackKeepsDemoAndScoredReplayUntilTheDeadline()
        {
            string file = Environment.GetEnvironmentVariable("ALGOVENTURE_CHALLENGE_FEEDBACK_FIXTURE");
            if (string.IsNullOrEmpty(file))
                Assert.Ignore("Requires a disposable Challenge Set on the isolated Backend at 28132.");
            var fixture = JsonUtility.FromJson<ChallengeFixture>(File.ReadAllText(file));
            var account = new GameAccountService("http://127.0.0.1:28132",
                Path.Combine(Path.GetTempPath(), "av-cf-" + Guid.NewGuid().ToString("N").Substring(0, 8)));
            var services = new ApplicationServices(new ProgressService(new Memory()), new Navigation(), account, new Audio());
            var login = account.LoginAsync(fixture.email, fixture.password, CancellationToken.None);
            yield return Until(() => login.IsCompleted, "fixture learner login");
            var signIn = services.SignInAsync(login.GetAwaiter().GetResult(), CancellationToken.None);
            yield return Until(() => signIn.IsCompleted, "fixture game state");
            signIn.GetAwaiter().GetResult();
            services.SetSoundEnabled(false);
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge, fixture.assignmentId);
            ReplaceCanvas();
            var lesson = (BubbleLesson)AllLessonsServerTests.Open(Child("Assigned Bubble"), "bubble", services, services.PendingLesson);
            yield return Until(() => Field<BubbleAttempt>(lesson, "_attempt") != null, "issued assignment");
            var assigned = Field<BubbleAttempt>(lesson, "_attempt");
            Assert.That(assigned.Log.AssignmentId, Is.EqualTo(fixture.assignmentId));
            // This test opens a standalone lesson without AppBootstrap. Perform its
            // in-scene clock poll on the same real board before sending input.
            var launch = services.PendingLesson;
            Assert.That(launch.AssignmentAttemptId, Is.EqualTo(Guid.Parse(assigned.ClientAttemptId)));
            var poll = account.CheckAssignmentLessonAccessAsync(launch, CancellationToken.None, starting: false);
            yield return Until(() => poll.IsCompleted, "initial assignment clock");
            poll.GetAwaiter().GetResult();
            Assert.That(launch.AssignmentRound.NeedsTimeCheck, Is.False);
            Set(lesson, "_focused", true); Set(lesson, "_applicationPaused", false);
            var model = Field<BubbleSort>(lesson, "_model");
            yield return Until(() => lesson.CanMove, "initial Bubble input");
            // The first unordered pair varies with the issued input. Choose an adjacent pair other than that one.
            Assert.That(model.SettledFrom, Is.GreaterThan(2), "The fixture needs at least three active items.");
            int otherPair = model.Pair == 0 ? 1 : 0;
            lesson.MoveAdjacent(model.Items[otherPair].Id, 1);
            Assert.That(model.Mistakes, Is.EqualTo(1));
            yield return Solve(lesson, assigned);

            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            catalog.topics = new[] { new TopicDefinition { lessons = new[] {
                new LessonDefinition { id = "bubble", title = "Bubble Sort", hasPlayableContent = true }
            } } };
            ReplaceCanvas();
            services.SetClassroomReturn(fixture.classroomId, fixture.assignmentId);
            var screen = ClassroomScreen.Create(_canvas.transform, services, catalog, TMP_Settings.defaultFontAsset,
                TMP_Settings.defaultFontAsset, () => { }, parentAlreadyInset: false);
            yield return Until(() => Field<ChallengeSetFeedback>(screen, "_challengeFeedback") != null &&
                !Field<bool>(screen, "_busy"), "returned Challenge Set feedback");
            var feedback = Field<ChallengeSetFeedback>(screen, "_challengeFeedback");
            Assert.That(feedback.CompletedLessons, Is.EqualTo(1));
            Assert.That(feedback.Lessons.Single().IncorrectFirstResponses, Is.EqualTo(1));
            Assert.That(screen.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("Chúc mừng")), Is.True);
            var buttons = screen.GetComponentsInChildren<Button>();
            Assert.That(buttons.Any(button => button.name == "Review challenge minigame"), Is.False);
            // A passed stage can still be replayed for a higher score while the assignment is open.
            var replay = buttons.Single(button => button.name == "Assigned lesson");
            Assert.That(replay.interactable, Is.True);
            Assert.That(replay.GetComponentsInChildren<TMP_Text>().Any(label =>
                label.text.Contains("Chơi lại") || label.text.Contains("Replay")), Is.True);
            Button("Review challenge demo").onClick.Invoke();
            yield return Until(() => services.PendingLesson?.Mode == LearningMode.Demo && !Field<bool>(screen, "_busy"), "review demo");
            Assert.That(services.PendingLesson.AssignmentId, Is.Null);
            var close = account.CloseAsync();
            yield return Until(() => close.IsCompleted, "close isolated game session");
            close.GetAwaiter().GetResult();
            Object.Destroy(catalog);
        }

        [Serializable]
        private sealed class ChallengeFixture
        {
            public string email, password, classroomId, assignmentId;
        }

        private async Task<AuthSession> SignIn(ApplicationServices services, GameAccountService account)
        {
            string suffix = Guid.NewGuid().ToString("N"), email = suffix + "@example.test", password = "PracticeQA1!" + suffix;
            await account.RegisterAsync("Practice integration fixture", email, password, CancellationToken.None);
            var session = await account.LoginAsync(email, password, CancellationToken.None);
            await services.SignInAsync(session, CancellationToken.None);
            return session;
        }
        private void ReplaceCanvas()
        {
            if (_canvas) Object.DestroyImmediate(_canvas);
            _canvas = new GameObject("Practice server test", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioListener));
            _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        }
        private GameObject Child(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>(); rect.SetParent(_canvas.transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            return go;
        }
        private Button Button(string name) => _canvas.GetComponentsInChildren<Button>(true).First(row => row.name == name);
        private static T Field<T>(object value, string name) => (T)LessonMember.Get(value, name);
        private static void Set(object value, string name, object input) => LessonMember.Set(value, name, input);
        private static void Call(object value, string name, params object[] args) => value.GetType().GetMethod(name, Fields).Invoke(value, args);
        private static IEnumerator Until(Func<bool> ready, string action)
        {
            float until = Time.realtimeSinceStartup + 30;
            while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "Timed out: " + action); yield return null; }
        }
        private sealed class Memory : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

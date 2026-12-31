using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class ProgressSyncContractTests : AccountApiFixture
    {
        private const string State = @"{""completed"":{},""profile"":{""name"":""Player""}}";
        private const string Post = "POST /api/game/me/completions";
        private static string Put(Guid id) => $"PUT /api/game/me/learning-attempts/{id}?format=gameplay-v1";

        private string AccountDirectory => Path.Combine(Directory.GetDirectories(Path.Combine(Root, "accounts")).Single(), "42");

        private async Task Open()
        {
            var open = Account.OpenAsync(Account.Sessions.Current, Token);
            await Reply("GET /api/game/me/sync-status", "{}", "404 Not Found");
            await Reply("GET /api/game/me/state", State);
            await open;
        }

        [UnityTest]
        public IEnumerator AShortOrUnscoredAcknowledgementKeepsBothFilesUntilConfirmation() => Run(ConfirmAfterLog());

        private async Task ConfirmAfterLog()
        {
            await Open();
            var id = Guid.NewGuid();
            var recorder = new GameplayAttemptRecorder("42", "insertion", 2, 1, null, id, new { },
                Account.QueueGameplayAttempt, () => 0, attemptId: id);
            recorder.End("completed", clientTimeScore: 900);
            Account.QueueCompletion(id, "insertion");
            string log = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
            string claim = Path.Combine(AccountDirectory, id + ".completion.pending.json");
            byte[] original = File.ReadAllBytes(log);
            foreach (string ack in new[] { @"{""acknowledgedSequence"":1,""clientTimeScore"":900}",
                @"{""acknowledgedSequence"":2,""clientTimeScore"":899}" })
            {
                var incomplete = Account.SyncAsync();
                var body = JObject.Parse(await Reply(Put(id), ack));
                Assert.That(body["ownerUserId"], Is.Null);
                Assert.That(body["events"].Count(), Is.EqualTo(2));
                await incomplete;
                Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.RetryRequired));
                Assert.That(File.ReadAllBytes(log), Is.EqualTo(original));
                Assert.That(File.Exists(claim), Is.True);
                Assert.That(Account.ResultFor(id), Is.Null);
            }

            var upload = Account.SyncAsync();
            Assert.That(Account.SyncAsync(), Is.SameAs(upload));
            await Reply(Put(id), @"{""acknowledgedSequence"":2,""clientTimeScore"":900}");
            string sent = await Reply(Post, State, beforeReply: () =>
            {
                Assert.That(File.Exists(log), Is.False);
                Assert.That(File.Exists(claim), Is.True);
            });
            await upload;
            Assert.That(JObject.Parse(sent).Properties().Select(p => p.Name),
                Is.EquivalentTo(new[] { "clientAttemptId", "stage", "lessonId" }));
            Assert.That((string)JObject.Parse(sent)["clientAttemptId"], Is.EqualTo(id.ToString()));
            Assert.That(File.Exists(claim), Is.False);
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.Confirmed));
            Assert.That(Account.RecentResult.ClientAttemptId, Is.EqualTo(id.ToString()));
            Assert.That(File.ReadAllText(Path.Combine(AccountDirectory, "last-result.v1")), Is.EqualTo(id.ToString()));

            ReplaceSession();
            var reopen = Account.OpenAsync(Account.Sessions.Current, Token);
            await Reply("GET /api/game/me/state", State);
            await Reply("GET /api/game/me/completions/" + id, @"{""status"":""CONFIRMED"",""clientAttemptId"":""" + Guid.NewGuid() + @"""}");
            await reopen;
            Assert.That(Account.RecentResult, Is.Null);
            Assert.That(Account.ResultFor(id), Is.Null);
        }

        [UnityTest]
        public IEnumerator MismatchedScoreDoesNotAcceptTheAssignmentBeforeTheCorrectReceipt() => Run(MismatchedScore());

        private async Task MismatchedScore()
        {
            await Open();
            var id = Guid.NewGuid();
            Account.QueueCompletion(id, "selection", "assigned");
            string Receipt(Guid attempt)
            {
                var reply = JObject.Parse(State);
                reply["attemptScore"] = JObject.FromObject(new { clientAttemptId = attempt, timeScore = 910 });
                return reply.ToString();
            }
            var first = Account.SyncAsync();
            var body = await Reply(Post, Receipt(Guid.NewGuid()));
            await first;
            Assert.IsFalse(Account.IsAssignmentAttemptAccepted(id));
            Assert.IsNull(Account.ResultFor(id));
            Assert.AreEqual(AttemptSyncState.RetryRequired, Account.SyncStateFor(id));

            var retry = Account.SyncAsync();
            Assert.AreEqual(body, await Reply(Post, Receipt(id)));
            await retry;
            Assert.IsTrue(Account.IsAssignmentAttemptAccepted(id));
            Assert.AreEqual(910, Account.ResultFor(id).AttemptScore.TimeScore);
        }

        [UnityTest]
        public IEnumerator ANewSessionWithTheSameUserDoesNotConsumeThePreviousReceipt() => Run(ChangeSession());

        private async Task ChangeSession()
        {
            await Open();
            var id = Guid.NewGuid();
            Account.QueueCompletion(id, "linear", "assignment");
            var sync = Account.SyncAsync();
            await Reply(Post, State.Replace("Player", "Stale"), beforeReply: ReplaceSession);
            await sync;
            Assert.That(File.Exists(Path.Combine(AccountDirectory, id + ".completion.pending.json")), Is.True);
            Assert.That(Account.ResultFor(id), Is.Null);
            Assert.That(Account.Profile.Name, Is.EqualTo("Player"));
            Assert.That(Account.IsAssignmentAttemptAccepted(id), Is.False);
        }

        [UnityTest]
        public IEnumerator AClosedClassWaitsWhileOtherClassesCanFinish() => Run(IndependentClasses());

        private async Task IndependentClasses()
        {
            await Open();
            var locked = new Guid("00000000-0000-0000-0000-000000000001");
            var active = new Guid("00000000-0000-0000-0000-000000000002");
            Account.QueueCompletion(locked, "linear", "one");
            Account.QueueCompletion(active, "linear", "two");
            var sync = Account.SyncAsync();
            var first = await Reply(Post, @"{""code"":""CLASSROOM_LOCKED""}", "409 Conflict");
            Assert.That((string)JObject.Parse(first)["assignmentId"], Is.EqualTo("one"));
            Assert.That((string)JObject.Parse(await Reply(Post, State))["assignmentId"], Is.EqualTo("two"));
            await sync;
            Assert.That(Account.SyncStateFor(locked), Is.EqualTo(AttemptSyncState.RetryRequired));
            Assert.That(Account.IsAssignmentAttemptAccepted(active), Is.True);
            var retry = Account.SyncAsync();
            Assert.That(await Reply(Post, State), Is.EqualTo(first));
            await retry;
            Assert.That(Account.IsAssignmentAttemptAccepted(locked), Is.True);
        }

        [UnityTest]
        [Explicit("Requires an isolated local Selection assignment and ALGOVENTURE_CLOCK_FIXTURE.")]
        public IEnumerator AssignedSelectionKeepsTheWinningClockAcrossDelayedDelivery()
        {
            string path = Environment.GetEnvironmentVariable("ALGOVENTURE_CLOCK_FIXTURE");
            if (string.IsNullOrEmpty(path)) Assert.Ignore("No isolated clock fixture configured.");
            return Run(DelayedSelection(JObject.Parse(File.ReadAllText(path))));
        }

        private async Task DelayedSelection(JObject fixture)
        {
            var account = new GameAccountService("http://127.0.0.1:28132", Root);
            var auth = await account.LoginAsync((string)fixture["email"], (string)fixture["password"], Token);
            await account.OpenAsync(auth, Token);
            try
            {
                string assignment = (string)fixture["assignmentId"];
                var launch = new LessonLaunch("selection", "Selection", LearningMode.Challenge, assignment);
                await account.CheckAssignmentLessonAccessAsync(launch, Token);
                var challenge = await account.IssueLessonChallengeAsync("selection", 0, assignment, Token);
                Assert.That(challenge.Input, Is.EqualTo(new[] { 2, 1, 3, 4, 5 }));
                Assert.AreEqual(300, challenge.TimeLimitSeconds);
                var id = challenge.AttemptId;
                var model = new SelectionSort(challenge.Input, challenge.SortOrder);
                var session = LessonRoundSession.ForBoard(challenge.TimeLimitSeconds, () => model);
                session.Elapsed = challenge.ElapsedSinceIssueMs / 1000f;
                session.TrackElapsedTime(() => UnityEngine.Time.realtimeSinceStartupAsDouble);
                session.BindAssignmentBoard(launch, account, id);
                var recorder = new GameplayAttemptRecorder(account.AccountId, "selection", 0, 1, assignment, id,
                    new { input = challenge.Input, sortOrder = challenge.SortOrder }, account.QueueGameplayAttempt,
                    () => Math.Max(0, (int)(session.Elapsed * 1000) - challenge.ElapsedSinceIssueMs),
                    attemptId: id, elapsedSinceIssueMs: challenge.ElapsedSinceIssueMs);
                await account.CheckAssignmentLessonAccessAsync(launch, Token, starting: false);
                await Task.Delay(250, Token);
                Assert.IsTrue(session.CanAcceptInput());
                Assert.AreEqual(SelectionPlacement.Correct, model.Place(1, 0, out var move));
                recorder.Action(move.Action, move.Index, move.Target, move.Outcome, new { target = move.Target, drag = false });
                Assert.IsTrue(session.Won);
                Assert.IsNotNull(session.RawElapsedSinceIssueMs);
                var proof = model.CopyActions();
                recorder.Attempt.Completion = new GameplayCompletionProof { Actions = proof };
                recorder.End("completed", activePlayMs: (int)(session.Elapsed * 1000), clientTimeScore: session.TimeScore,
                    rawElapsedSinceIssueMs: session.RawElapsedSinceIssueMs);

                // Leave the finished attempt in the real local queue before the first PUT.
                await Task.Delay(2200, Token);
                await account.SyncAsync();
                Assert.IsTrue(account.IsAssignmentAttemptAccepted(id), account.SyncStatus);
                Assert.AreEqual(session.TimeScore, account.ResultFor(id)?.AttemptScore?.TimeScore);
                account.QueueCompletion(id, "selection", assignment, actions: proof);
                await account.SyncAsync();
                Assert.IsNull(account.SyncStatus);
                Assert.AreEqual(session.TimeScore, account.ResultFor(id)?.AttemptScore?.TimeScore);
                TestContext.WriteLine($"Selection {id}: raw {session.RawElapsedSinceIssueMs} ms, score {session.TimeScore} after delayed upload and replay.");
            }
            finally { await account.CloseAsync(); }
        }

        [UnityTest]
        public IEnumerator RestoredAssignmentUploadsFrozenTimeAndProofWithoutRewritingTheJournal() => Run(RestoredWin(true));

        [UnityTest]
        public IEnumerator MissingRawClockStillSendsTheAssignedProofWithoutInventingElapsedTime() => Run(RestoredWin(false));

        private async Task RestoredWin(bool rawClock)
        {
            await Open();
            var id = Guid.NewGuid();
            var launch = new LessonLaunch("linear", "Search", LearningMode.Challenge, "a");
            var board = new SearchRound(SearchKind.Linear, new[] { 1, 2, 3, 4, 5 }, 1);
            var original = new GameplayAttemptRecorder("42", "linear", 0, 1, "a", id,
                board.InputSnapshot(), Account.QueueGameplayAttempt, () => 0, attemptId: id);
            original.Action("scan", 0, null, "accepted");
            var checkpoint = Account.SyncAsync();
            var first = JObject.Parse(await Reply(Put(id), @"{""acknowledgedSequence"":2}"));
            await checkpoint;
            Assert.IsNull(first["completion"]);
            Assert.IsTrue(File.Exists(Path.Combine(AccountDirectory, id + ".classroom.resume")));

            var issue = Account.IssueLessonChallengeAsync("linear", 0, "a", Token);
            string request = File.ReadAllText(Directory.GetFiles(AccountDirectory, "*.request").Single());
            await Reply("POST /api/game/me/search-challenges?lessonId=linear&difficulty=easy&acceptAssignedDifficulty=true&assignmentId=a&clientRequestId=" + request,
                $@"{{""clientAttemptId"":""{id}"",""input"":[1,2,3,4,5],""target"":1,""difficulty"":""easy"",""timeLimitSeconds"":100,""elapsedSinceIssueMs"":20000}}");
            var challenge = await issue;
            float tick = 0;
            var round = board.StartSession(100);
            round.TrackElapsedTime(() => tick);
            round.BindAssignmentBoard(launch, Account, id);
            var log = new GameplayAttemptSession(Account, () => tick, error => Assert.Fail(error.ToString()), launch);
            log.Begin("linear", 0, 1, "a", id, board.InputSnapshot(), serverIssued: true,
                elapsedSinceIssueMs: challenge.ElapsedSinceIssueMs);
            Assert.IsTrue(log.Replay(e => ClassroomReplay.Replay(board, e)));
            var check = Account.CheckAssignmentLessonAccessAsync(launch, Token, starting: false);
            await Reply("GET /api/game/me/assignment-lesson-access?assignmentId=a&lessonId=linear&stage=1&timing=true&clientAttemptId=" + id,
                rawClock ? @"{""elapsedSinceIssueMs"":20000,""rawElapsedSinceIssueMs"":50000}" : @"{""elapsedSinceIssueMs"":20000}");
            await check;
            tick = 1;
            Assert.IsTrue(round.CanAcceptInput());
            Assert.AreEqual(SearchAction.Found, board.Tap(0, out var action));
            log.Action(action, 0, null, true);
            log.Complete(round.Elapsed, round.TimeScore, actions: board.CopyActions());
            tick += 40;
            var sync = Account.SyncAsync();
            string file = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
            var saved = JObject.Parse(File.ReadAllText(file));
            Assert.IsNull(saved["log"]["completion"]);
            var body = JObject.Parse(await Reply(Put(id), @"{""acknowledgedSequence"":4,""clientTimeScore"":790}"));
            Assert.IsTrue(JToken.DeepEquals(saved["completion"], body["completion"]));
            Assert.That((string)body["completion"]["actions"][0]["action"], Is.EqualTo("scan"));
            Assert.That(body["events"].Take(3).All(e => e["rawElapsedSinceIssueMs"] == null), Is.True);
            var terminal = body["events"].Last;
            if (rawClock) Assert.AreEqual(51000, (long)terminal["rawElapsedSinceIssueMs"]);
            else Assert.IsNull(terminal["rawElapsedSinceIssueMs"]);
            Assert.AreEqual(21000, (int)terminal["details"]["activePlayMs"]);
            Assert.AreEqual(790, (int)terminal["clientTimeScore"]);
            var claim = JObject.Parse(await Reply(Post, State));
            await sync;
            Assert.IsTrue(JToken.DeepEquals(claim["actions"], body["completion"]["actions"]));
            Assert.IsTrue(Account.IsAssignmentAttemptAccepted(id));
        }

        [UnityTest]
        public IEnumerator AssignmentAccessSendsTheClientSceneVersion() => Run(CheckSceneVersion());

        private async Task CheckSceneVersion()
        {
            await Open();
            var lesson = new LessonLaunch("linked-list", "Linked", LearningMode.Challenge, "a", assignmentStage: 3);
            var access = Account.CheckAssignmentLessonAccessAsync(lesson, Token);
            await Reply("GET /api/game/me/assignment-lesson-access?assignmentId=a&lessonId=linked-list&stage=3&timing=true&starting=true", "{}");
            await access;
        }

        [UnityTest]
        public IEnumerator InstructorSendsOnlyTheStagePreviewSceneVersion() => Run(CheckPreviewVersion());

        private async Task CheckPreviewVersion()
        {
            Account.Sessions.Replace(new AuthSession("42", "Teacher", "test-session", role: "INSTRUCTOR"));
            var stage = Account.LoadStagePreviewAsync("child", "bubble", 3, Token);
            await Reply("GET /api/game/instructor-preview/assignments/child?lessonId=bubble&stage=3", "{}");
            await stage;
            var quiz = Account.LoadAssignmentPreviewAsync("quiz", Token);
            await Reply("GET /api/game/instructor-preview/assignments/quiz", "{}");
            await quiz;
        }

        [UnityTest]
        public IEnumerator AlgorithmMaintenanceRetriesTheSameClassroomClaim() => Run(MaintenanceRetry());

        private async Task MaintenanceRetry()
        {
            await Open();
            var id = Guid.NewGuid();
            Account.QueueCompletion(id, "graph-basics", "assigned");
            string path = Path.Combine(AccountDirectory, id + ".completion.pending.json");
            byte[] original = File.ReadAllBytes(path);
            var sync = Account.SyncAsync();
            string body = await Reply(Post, @"{""code"":""ALGORITHM_MAINTENANCE""}", "409 Conflict");
            await sync;
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.RetryRequired));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            var retry = Account.SyncAsync();
            Assert.That(await Reply(Post, State), Is.EqualTo(body));
            await retry;
            Assert.That(Account.IsAssignmentAttemptAccepted(id), Is.True);
            Assert.That(File.Exists(path), Is.False);
        }

        [UnityTest]
        public IEnumerator AlgorithmMaintenancePreservesAnInProgressCheckpoint() => Run(MaintenanceCheckpoint());

        private async Task MaintenanceCheckpoint()
        {
            await Open();
            var id = Guid.NewGuid();
            _ = new GameplayAttemptRecorder("42", "linear", 0, 1, "assigned", id, new { },
                Account.QueueGameplayAttempt, () => 0, attemptId: id);
            string path = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
            byte[] original = File.ReadAllBytes(path);
            var sync = Account.SyncAsync();
            string body = await Reply(Put(id), @"{""code"":""ALGORITHM_MAINTENANCE""}", "409 Conflict");
            await sync;
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.RetryRequired));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            var retry = Account.SyncAsync();
            Assert.That(await Reply(Put(id), @"{""acknowledgedSequence"":1}"), Is.EqualTo(body));
            await retry;
            Assert.That(File.Exists(path), Is.False);
            Assert.That(File.ReadAllBytes(Path.Combine(AccountDirectory, id + ".classroom.resume")), Is.EqualTo(original));
        }

        [UnityTest]
        public IEnumerator IncompatibleScenePreservesEvidenceWithoutRetryingTheOldBoard() => Run(SceneReplaced());

        private async Task SceneReplaced()
        {
            await Open();
            var id = Guid.NewGuid();
            var recorder = new GameplayAttemptRecorder("42", "insertion", 2, 1, "assigned", id, new { },
                Account.QueueGameplayAttempt, () => 0, attemptId: id);
            recorder.End("completed", clientTimeScore: 900);
            Account.QueueCompletion(id, "insertion", "assigned");
            var sync = Account.SyncAsync();
            await Reply(Put(id), @"{""code"":""CHALLENGE_VERSION_CHANGED""}", "409 Conflict");
            await sync;
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.AwaitingVerification));
            Assert.That(Directory.GetFiles(AccountDirectory, id + ".*.verification"), Has.Length.EqualTo(2));
            Assert.That(Directory.GetFiles(AccountDirectory, id + ".*.pending.json"), Is.Empty);
            Assert.That(Directory.GetFiles(AccountDirectory, "*.rejected"), Is.Empty);
            var other = Guid.NewGuid();
            Account.QueueCompletion(other, "linear", "another");
            var retry = Account.SyncAsync();
            Assert.That((string)JObject.Parse(await Reply(Post, State))["assignmentId"], Is.EqualTo("another"));
            await retry;
            Assert.That(Account.IsAssignmentAttemptAccepted(other), Is.True);
        }

        [UnityTest]
        public IEnumerator AMapWinCanOpenBeforeUnrelatedClassworkFinishes() => Run(PrioritizeMap());

        private async Task PrioritizeMap()
        {
            await Open();
            var other = new Guid("00000000-0000-0000-0000-000000000001");
            var win = new Guid("00000000-0000-0000-0000-000000000002");
            Account.QueueCompletion(other, "linear", "one");
            Account.QueueMapCourseWin(win, "tree-dfs", 2);
            var resolve = Account.ResolvePendingMapWinsAsync("tree-dfs", Token);
            var sync = Account.SyncAsync();
            var body = JObject.Parse(await Reply(Post, State));
            Assert.That((string)body["clientAttemptId"], Is.EqualTo(win.ToString()));
            Assert.That((int)body["stage"], Is.EqualTo(2));
            Assert.That(body["mapCourse"], Is.Null);
            await resolve;
            Assert.That(sync.IsCompleted, Is.False);
            Assert.That(Account.SyncStateFor(win), Is.EqualTo(AttemptSyncState.Confirmed));
            await Reply(Post, State);
            await sync;
            Assert.That(Account.IsAssignmentAttemptAccepted(other), Is.True);
        }

        [UnityTest]
        public IEnumerator ActionDuringUploadSurvivesBothLateSuccessAndLateRejection() => Run(LateReply());

        private async Task LateReply()
        {
            await Open();
            foreach (string status in new[] { "200 OK", "400 Bad Request" })
            {
                var id = Guid.NewGuid();
                var recorder = new GameplayAttemptRecorder("42", "linear", 0, 1, null, id, new { },
                    Account.QueueGameplayAttempt, () => 0, attemptId: id);
                var sync = Account.SyncAsync();
                await Reply(Put(id), @"{""acknowledgedSequence"":1}", status,
                    () => recorder.Action("scan", 0, null, "accepted"));
                await sync;
                string log = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
                Assert.That(JObject.Parse(File.ReadAllText(log))["log"]["events"].Count(), Is.EqualTo(2));
                Assert.That(Directory.GetFiles(AccountDirectory, "*.rejected"), Is.Empty);
                var next = Account.SyncAsync();
                var body = await Reply(Put(id), @"{""acknowledgedSequence"":2}");
                await next;
                Assert.That(JObject.Parse(body)["events"].Count(), Is.EqualTo(2));
                Assert.That(File.Exists(log), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator SyncRequestedByAStatusListenerJoinsTheCurrentUpload() => Run(ReentrantSync());

        private async Task ReentrantSync()
        {
            await Open();
            var id = Guid.NewGuid();
            Account.QueueCompletion(id, "linear");
            Task nested = null;
            void SyncAgain()
            {
                Account.SyncChanged -= SyncAgain;
                nested = Account.SyncAsync();
            }

            Account.SyncChanged += SyncAgain;
            var outer = Account.SyncAsync();
            string first = await Reply(Post, State);
            Assert.That(nested, Is.Not.Null);
            if (nested != outer)
            {
                string duplicate = await Reply(Post, State);
                await Task.WhenAll(outer, nested);
                Assert.That(duplicate, Is.EqualTo(first));
                Assert.Fail("Reentering SyncAsync submitted the same completion twice.");
            }
            await outer;
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.Confirmed));
        }

        [UnityTest]
        public IEnumerator CancellingOneMapWaitDoesNotReleaseTheOtherWaitersRejection() => Run(CancelOneWaiter());

        private async Task CancelOneWaiter()
        {
            await Open();
            var id = Guid.NewGuid();
            Account.QueueMapCourseWin(id, "tree-dfs", 2);
            using var cancel = new CancellationTokenSource();
            var first = Account.ResolvePendingMapWinsAsync("tree-dfs", cancel.Token);
            var second = Account.ResolvePendingMapWinsAsync("tree-dfs", Token);
            cancel.Cancel();
            try { await first; Assert.Fail("The first wait was not cancelled."); }
            catch (OperationCanceledException) { }
            await Reply(Post, @"{""message"":""Stage denied""}", "409 Conflict");
            try { await second; Assert.Fail("A rejected stage was treated as resolved."); }
            catch (GameServiceException error) { Assert.That(error.Message, Is.EqualTo("Stage denied")); }
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.Rejected));
        }

        [UnityTest]
        public IEnumerator EmptyLogAcknowledgementLeavesTheCheckpointPending() => Run(MissingAck());

        private async Task MissingAck()
        {
            await Open();
            var id = Guid.NewGuid();
            _ = new GameplayAttemptRecorder("42", "linear", 0, 1, null, id, new { },
                Account.QueueGameplayAttempt, () => 0, attemptId: id);
            string file = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
            var before = File.ReadAllBytes(file);
            var sync = Account.SyncAsync();
            await Reply(Put(id), "", "204 No Content");
            await sync;
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
            Assert.That(Account.SyncStatus, Is.EqualTo("Máy chủ chưa nhận đủ nhật ký lượt chơi."));
        }

        [UnityTest]
        public IEnumerator ADeferredWinStopsTheRetryOfAnOlderCheckpoint() => Run(DeferredWin());

        private async Task DeferredWin()
        {
            await Open();
            var id = Guid.NewGuid();
            var recorder = new GameplayAttemptRecorder("42", "tree-dfs", 0, 1, null, id, new { },
                Account.QueueGameplayAttempt, () => 0, attemptId: id);
            string file = Path.Combine(AccountDirectory, id + ".gameplay.pending.json");
            string blocked = Path.Combine(AccountDirectory, id + ".gameplay.win.tmp");
            var before = File.ReadAllBytes(file);
            Directory.CreateDirectory(blocked);
            var sync = Account.SyncAsync();
            await Reply(Put(id), "", beforeReply: () =>
            {
                recorder.Attempt.Completion = new GameplayCompletionProof { MapStage = 1 };
                Assert.That(Assert.Catch(() => recorder.End("completed")),
                    Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            }, dropResponse: true);
            while (!sync.IsCompleted && !RequestWaiting) await UnityEngine.Awaitable.NextFrameAsync(Token);
            if (RequestWaiting)
            {
                await Reply(Put(id), @"{""acknowledgedSequence"":1}");
                await sync;
                Assert.Fail("A retry sent a checkpoint superseded by the deferred win.");
            }
            await sync;
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
            Assert.That(Account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.LocalPending));
            Assert.That(Account.HasPendingMapWin("tree-dfs"), Is.True);
        }
    }
}

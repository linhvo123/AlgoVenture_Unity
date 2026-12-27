using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class GameplayAttemptTests
    {
        [TestCase("PUT", "/me/learning-attempts/123?format=gameplay-v1", true, 0, true)]
        [TestCase("POST", "/me/completions", true, -1, true)]
        [TestCase("POST", "/me/completions", true, 503, false)]
        [TestCase("POST", "/me/completions", false, 0, false)]
        [TestCase("POST", "/me/bubble-next-actions/123", true, 0, false)]
        [TestCase("POST", "/me/search-challenges", true, 0, false)]
        public void RetryOnlyIdempotentUploadsWithoutHttpResponse(string method, string path, bool connection, long status, bool expected)
        {
            var retry = typeof(GameAccountService).GetMethod("RetryableUpload", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.AreEqual(expected, retry.Invoke(null, new object[] { method, path, connection, status }));
        }

        [Test]
        public void DelayedRetryCannotCrossAccountsOrResumeAfterBackgroundOrBypassNewLog()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-upload-retry-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var retry = typeof(GameAccountService).GetMethod("RetryStillCurrent", flags);
                var session = typeof(GameAccountService).GetField("_session", flags).GetValue(service);
                var id = Guid.NewGuid();
                service.QueueCompletion(id, "linear");
                string file = Directory.GetFiles(directory).Single(), original = File.ReadAllText(file);
                bool Current(object owner, string payload) => (bool)retry.Invoke(service, new[] { owner, 0, file, payload });
                Assert.IsTrue(Current(session, original));
                Assert.IsFalse(Current(session, "old snapshot"));
                Assert.IsFalse(Current(new AuthSession("second", "Second", "test"), original));
                string log = Path.Combine(directory, id + ".gameplay.pending.json");
                File.WriteAllText(log, "{}");
                Assert.IsFalse(Current(session, original));
                File.Delete(log);
                service.InForeground = false;
                Assert.IsFalse(Current(session, original));
                service.InForeground = true;
                Assert.IsFalse(Current(session, original));
                Assert.AreEqual(original, File.ReadAllText(file));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void GuestBubbleCheckpointStaysOnDiskAndOnlyTheClaimedTrialIsPendingForUpload()
        {
            string root = Path.Combine(Path.GetTempPath(), "av-guest-bubble-" + Guid.NewGuid().ToString("N"));
            string accountDirectory = Path.Combine(root, "account");
            var trialId = Guid.NewGuid();
            var attempt = BubbleAttempt.Start(null, 0, new[] { 4, 1, 2, 3, 5 });
            attempt.Log.GuestTrialId = trialId;
            var model = BubbleSort.Challenge(attempt.Log.Input);
            attempt.Move(model, model.Items[model.Pair].Id, model.Pair + 1, "mouse", 450);
            new GameAccountService("http://127.0.0.1:1", root).SaveGuestBubbleAttempt(attempt);
            string trialDirectory = Path.Combine(root, "guest-bubble", trialId.ToString("D"));
            string file = Directory.GetFiles(trialDirectory).Single();
            try
            {
                var saved = JsonConvert.DeserializeObject<BubbleAttempt>(File.ReadAllText(file));
                Assert.That(saved.Log.GuestTrialId, Is.EqualTo(trialId));
                Assert.That(saved.Log.Events.Single().ElapsedMs, Is.EqualTo(450));
                var otherLogin = new GameAccountService("http://127.0.0.1:1", root);
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var pending = typeof(GameAccountService).GetMethod("SessionPendingFiles", flags);
                Assert.That(pending.Invoke(otherLogin, new object[] { accountDirectory }), Is.Empty);
                var registration = typeof(GameAccountService).GetProperty("RegisteredGuestTrialId");
                registration.SetValue(otherLogin, (Guid?)Guid.NewGuid());
                Assert.That(pending.Invoke(otherLogin, new object[] { accountDirectory }), Is.Empty);
                registration.SetValue(otherLogin, (Guid?)trialId);
                Assert.That(pending.Invoke(otherLogin, new object[] { accountDirectory }), Is.EqualTo(new[] { file }));
            }
            finally
            {
                File.Delete(file);
                Directory.Delete(trialDirectory);
                Directory.Delete(Path.GetDirectoryName(trialDirectory));
                Directory.Delete(root);
            }
        }

        [Test]
        public void WrongInputsUndoPauseAndTerminationPersistInOriginalOrder()
        {
            var snapshots = new List<string>();
            int elapsed = 100;
            var recorder = new GameplayAttemptRecorder("owner", "insertion", 0, 1, null, null,
                new { input = new[] { 3, 1, 2 } }, value => snapshots.Add(JsonConvert.SerializeObject(value)), () => elapsed);
            recorder.Action("lift", 2, null, "rejected");
            recorder.Action("lift", 1, null, "accepted");
            recorder.Action("lift", 1, null, "undone");
            elapsed = 10; // Đồng hồ lùi lại cũng không được làm sai thứ tự sự kiện.
            recorder.Pause(true, "hidden");
            recorder.Pause(true, "hidden");
            recorder.Pause(false);
            recorder.End("abandoned", "restart");
            recorder.Action("lift", 1, null, "accepted");
            recorder.End("completed");
            var events = recorder.Attempt.Log.Events;
            Assert.That(events.Select(x => x.Kind), Is.EqualTo(new[] { "started", "action", "action", "action", "pause", "resume", "abandoned" }));
            Assert.That(events.Select(x => x.Sequence), Is.EqualTo(Enumerable.Range(1, 7)));
            Assert.That(events.Select(x => x.EventId).Distinct().Count(), Is.EqualTo(7));
            Assert.That(events.All(x => x.ElapsedMs == 100), Is.True);
            Assert.That(snapshots.Count, Is.EqualTo(7));
            Assert.That(JObject.Parse(snapshots[0])["Log"]["Events"].Count(), Is.EqualTo(1));
            Assert.That(recorder.Attempt.Log.TimingRulesVersion, Is.EqualTo(1));
            var legacy = JObject.Parse(snapshots[0])["Log"].ToObject<JObject>();
            legacy.Remove("TimingRulesVersion");
            Assert.That(JObject.FromObject(legacy.ToObject<GameplayAttemptLog>())["TimingRulesVersion"], Is.Null);
            Assert.That(events[1].ClientOutcome, Is.EqualTo("rejected"));
            Assert.That(recorder.Attempt.Log.ServerChallengeId, Is.Null);
        }

        [Test]
        public void InitialAndStageSnapshotsCannotBeChangedByGameplayMutations()
        {
            int[] input = { 9, 1, 5 };
            var recorder = new GameplayAttemptRecorder("owner", "selection", 1, 1, "assignment", Guid.NewGuid(),
                new { input }, _ => { }, () => 0);
            input[0] = 99;
            recorder.Stage(new { input });
            input[0] = 42;
            Assert.That((int)recorder.Attempt.Log.InputSnapshot["input"][0], Is.EqualTo(9));
            Assert.That((int)recorder.Attempt.Log.Events[1].InputSnapshot["input"][0], Is.EqualTo(99));
            Assert.That(recorder.Attempt.Log.Source, Is.EqualTo("classroom"));
            Assert.That(recorder.Attempt.ClientAttemptId, Is.Not.EqualTo(recorder.Attempt.Log.ServerChallengeId));
        }

        [TestCase("easy", "completed", true)]
        [TestCase("medium", "completed", true)]
        [TestCase("hard", "completed", false)]
        [TestCase("easy", "started", false)]
        [TestCase("easy", "timed_out", false)]
        public void PendingMapWinOnlyWaitsForAnUnlockOnTheSameAccount(string difficulty, string outcome, bool pending)
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-map-unlock-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "learner");
                var attempt = new GameplayAttempt
                {
                    OwnerUserId = "learner", ClientAttemptId = Guid.NewGuid().ToString("D"),
                    Log = new GameplayAttemptLog { LessonId = "merge", Difficulty = difficulty }
                };
                attempt.Log.Events.Add(new GameplayAttemptEvent { Kind = outcome });
                service.QueueGameplayAttempt(attempt);
                Assert.That(service.HasPendingMapWin("merge"), Is.EqualTo(pending));
                var verified = new ProgressService(new AlgoVenture.Infrastructure.Persistence.JsonProgressStore(
                    Path.Combine(directory, "progress.json")));
                verified.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["merge"] = new[] { "easy", "medium" } });
                var otherService = QueueService(directory, "learner");
                typeof(GameAccountService).GetField("_progress", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(otherService, verified);
                Assert.That(otherService.HasPendingMapWin("merge"), Is.False);
                Assert.That(service.HasPendingMapWin("selection"), Is.False);
                Assert.That(QueueService(directory, "other").HasPendingMapWin("merge"), Is.False);
                attempt.Log.Mode = "practice";
                service.QueueGameplayAttempt(attempt);
                Assert.That(service.HasPendingMapWin("merge"), Is.False);
                attempt.Log.Mode = "play";
                attempt.Log.AssignmentId = "homework";
                service.QueueGameplayAttempt(attempt);
                Assert.That(service.HasPendingMapWin("merge"), Is.False);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void QueueSurvivesNewServiceInstanceAndNeverCrossesAccountBoundary()
        {
            string directory = Path.Combine(Path.GetTempPath(), "algoventure-gameplay-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var recorder = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { values = new[] { 1, 3, 2 }, target = 3 }, service.QueueGameplayAttempt, () => 0);
                recorder.Action("scan", 2, null, "rejected");
                var restored = QueueService(directory, "first");
                recorder.Action("scan", 0, null, "accepted");
                recorder.End("completed", activePlayMs: 150_000, clientTimeScore: 500);
                string file = Directory.GetFiles(directory, "*.gameplay.pending.json").Single();
                var payload = JObject.Parse(File.ReadAllText(file));
                Assert.That(payload["log"]["events"].Count(), Is.EqualTo(4));
                Assert.That(payload["log"]["events"][1]["clientOutcome"].Value<string>(), Is.EqualTo("rejected"));
                Assert.That(payload["log"]["events"][2]["clientTimeScore"], Is.Null);
                Assert.That(payload["log"]["events"][3]["clientTimeScore"].Value<int>(), Is.EqualTo(500));
                Assert.That(payload.ToString(), Does.Not.Contain("memory-only-test-token"));
                Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);
                Assert.DoesNotThrow(() => restored.QueueGameplayAttempt(recorder.Attempt));
                string beforeRejectedWrite = File.ReadAllText(file);
                var other = QueueService(directory, "second");
                Assert.Throws<GameServiceException>(() => other.QueueGameplayAttempt(recorder.Attempt));
                Assert.That(File.ReadAllText(file), Is.EqualTo(beforeRejectedWrite));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void DeferredWritesKeepLatestLogAndCompletionIsolatedUntilStorageRecovers()
        {
            string root = Path.Combine(Path.GetTempPath(), "av-write-retry-" + Guid.NewGuid().ToString("N"));
            string directory = Path.Combine(root, "first");
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(directory, "simulate unavailable account directory");
                var service = QueueService(directory, "first");
                var id = Guid.NewGuid();
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, id,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0, persistImmediately: false, attemptId: id);
                Assert.Throws<IOException>(log.Flush);
                Assert.Throws<IOException>(() => log.End("completed", activePlayMs: 1000, clientTimeScore: 950));
                Assert.Throws<IOException>(() => service.QueueCompletion(id, "linear"));
                Assert.That(service.SyncStatus, Does.Contain("Chưa lưu"));
                File.Delete(directory);
                var retry = typeof(GameAccountService).GetMethod("RetryDeferredWrites", BindingFlags.NonPublic | BindingFlags.Instance);
                retry.Invoke(service, new object[] { Path.Combine(root, "second") });
                Assert.That(Directory.Exists(directory), Is.False);
                retry.Invoke(service, new object[] { directory });
                var files = Directory.GetFiles(directory);
                Assert.That(files.Length, Is.EqualTo(2));
                Assert.That(File.Exists(Path.Combine(directory, id + ".completion.pending.json")), Is.True);
                var saved = JsonConvert.DeserializeObject<GameplayAttempt>(File.ReadAllText(Path.Combine(directory, id + ".gameplay.pending.json")));
                Assert.That(saved.Log.Events.Select(entry => entry.Kind), Is.EqualTo(new[] { "started", "completed" }));
                Assert.That(saved.Log.Events.Last().EventId, Is.EqualTo(log.Attempt.Log.Events.Last().EventId));
                Assert.That(saved.Log.Events.Last().ClientTimeScore, Is.EqualTo(950));
                foreach (var file in files) File.Delete(file);
                retry.Invoke(service, new object[] { directory });
                Assert.That(Directory.GetFiles(directory), Is.Empty);
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void RejectedLogsDoNotBlockUnrelatedRecommendationsButPendingEvidenceDoes()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-rejected-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var service = QueueService(directory, "first");
                var pending = typeof(GameAccountService).GetMethod("HasPendingPracticeEvidence", BindingFlags.NonPublic | BindingFlags.Instance);
                string rejected = Path.Combine(directory, Guid.NewGuid() + ".gameplay.pending.json.old.rejected");
                File.WriteAllText(rejected, "{}");
                File.WriteAllText(Path.Combine(directory, Guid.NewGuid() + ".level-advice.pending.json"), "advice");
                Assert.That(pending.Invoke(service, null), Is.False);
                // A retired request can be cleared offline, without discarding unrelated logs.
                Assert.That(service.SyncAsync().IsCompletedSuccessfully, Is.True);
                Assert.That(Directory.GetFiles(directory), Is.EquivalentTo(new[] { rejected }));
                service.QueueCompletion(Guid.NewGuid(), "linear");
                Assert.That(pending.Invoke(service, null), Is.True);
            }
            finally { Directory.Delete(directory, true); }
        }

        [Test]
        public void MovesDuringAnUploadDoNotRequestAnotherPassUntilExplicitSync()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-batching-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var inFlight = new TaskCompletionSource<bool>();
                FieldInfo Field(string name) => typeof(GameAccountService).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
                Field("_syncSession").SetValue(service, Field("_session").GetValue(service));
                Field("_sync").SetValue(service, inFlight.Task);
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0);
                Assert.That(service.SyncAsync(), Is.SameAs(inFlight.Task));
                long requested = (long)Field("_requestedVersion").GetValue(service);
                for (int i = 0; i < 10; i++) log.Action("scan", i, null, "accepted");
                Assert.That(Field("_requestedVersion").GetValue(service), Is.EqualTo(requested));
                Assert.That(service.SyncAsync(), Is.SameAs(inFlight.Task));
                Assert.That(Field("_requestedVersion").GetValue(service), Is.GreaterThan(requested));
                inFlight.SetResult(true);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LateReplyForAnOlderSnapshotCannotRemoveOrRejectTheWinningLog(bool accepted)
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-late-reply-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0);
                string file = Directory.GetFiles(directory).Single();
                string sent = File.ReadAllText(file);
                log.End("completed", activePlayMs: 1000, clientTimeScore: 950);
                string win = File.ReadAllText(file);
                var finish = typeof(GameAccountService).GetMethod("FinishUpload", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.That(finish.Invoke(null, new object[] { file, sent, accepted }), Is.False);
                Assert.That(File.ReadAllText(file), Is.EqualTo(win));
                string old = file + ".older.rejected";
                File.WriteAllText(old, sent);
                Assert.That(finish.Invoke(null, new object[] { file, win, true }), Is.True);
                Assert.That(File.Exists(file), Is.False);
                Assert.That(File.Exists(old), Is.False);
                Assert.That(File.ReadAllText(old + ".superseded"), Is.EqualTo(sent));
                Assert.That(finish.Invoke(null, new object[] { file, win, true }), Is.False);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestCase(MatrixAlgorithm.RowTraversal)]
        [TestCase(MatrixAlgorithm.Transpose)]
        [TestCase(MatrixAlgorithm.Spiral)]
        [TestCase(MatrixAlgorithm.BreadthFirst)]
        [TestCase(MatrixAlgorithm.DepthFirst)]
        public void MatrixSnapshotContainsInitialBoardForEveryStage(MatrixAlgorithm algorithm)
        {
            var model = new MatrixExercise(42, algorithm);
            for (int stage = 1; stage <= 3; stage++)
            {
                var snapshot = JObject.FromObject(model.InputSnapshot());
                Assert.That(snapshot["stage"].Value<int>(), Is.EqualTo(stage));
                Assert.That(snapshot["walls"].Count(), Is.EqualTo(model.CellCount));
                Assert.That(snapshot["values"].Count(), Is.EqualTo(model.CellCount));
                Assert.That(snapshot["holes"].Count(), Is.EqualTo(model.CardCount));
                while (!model.PhaseComplete) model.StepCorrect();
                if (!model.Finished) Assert.That(model.Advance(), Is.True);
            }
        }

        private static GameAccountService QueueService(string directory, string owner)
        {
            var service = new GameAccountService("http://127.0.0.1:1", directory);
            typeof(GameAccountService).GetField("_session", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(service, new AuthSession(owner, "Test", "memory-only-test-token"));
            typeof(GameAccountService).GetField("_directory", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(service, directory);
            return service;
        }
    }
}

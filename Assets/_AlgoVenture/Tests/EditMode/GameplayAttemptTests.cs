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
        public void RecoveredSearchKeepsTheOriginalTimerAndDoesNotCountTheWaitTwice()
        {
            var now = new DateTime(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
            int elapsed = 0;
            var id = Guid.NewGuid();
            var recorder = new GameplayAttemptRecorder("owner", "linear", 2, 1, "assignment", id,
                new { target = 5 }, _ => { }, () => elapsed, () => now.AddMilliseconds(elapsed),
                attemptId: id, elapsedSinceIssueMs: 7500);
            elapsed = 1200;
            recorder.Action("scan", 0, null, "accepted");
            elapsed = 2000;
            recorder.End("completed", activePlayMs: 9500);
            var log = recorder.Attempt.Log;
            Assert.That(log.StartedAt, Is.EqualTo(now.AddMilliseconds(-7500).ToString("O")));
            Assert.That(log.Events[0].OccurredAt, Is.EqualTo(log.StartedAt));
            Assert.That(log.Events.Select(e => e.ElapsedMs), Is.EqualTo(new[] { 0, 8700, 9500 }));
            Assert.That(log.Events[2].Details["activePlayMs"].Value<int>(), Is.EqualTo(9500));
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
        public void ActionsAppendDurableRecordsAndTerminalSnapshotRemainsPortable()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-gameplay-journal-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0);
                string file = Directory.GetFiles(directory).Single();
                string first = File.ReadAllText(file);
                Assert.That(JObject.Parse(first)["log"]["events"].Count(), Is.EqualTo(1));
                Assert.That(ReadLog(first).Log.Events.Single().Kind, Is.EqualTo("started"));
                log.Action("scan", 0, null, "accepted", new { text = "dòng\n\u001e" });
                string second = File.ReadAllText(file);
                Assert.That(second, Does.StartWith(first.Substring(0, first.Length - 3) + "\n,"));
                Assert.That(JsonConvert.DeserializeObject<GameplayAttempt>(second).Log.Events.Count, Is.EqualTo(2));
                log.Action("scan", 1, null, "rejected");
                string third = File.ReadAllText(file);
                Assert.That(third, Does.StartWith(second.Substring(0, second.Length - 3) + "\n,"));
                Assert.That(JsonConvert.DeserializeObject<GameplayAttempt>(third).Log.Events.Count, Is.EqualTo(3));
                AssertInterruptedAppend(second, third, value => ReadLog(value).Log.Events.Count, 2);
                Assert.That(third.Substring(second.Length), Does.Not.Contain(log.Attempt.Log.Events[1].EventId));
                var restored = ReadLog(third);
                Assert.That(restored.Log.Events.Select(e => e.EventId), Is.EqualTo(log.Attempt.Log.Events.Select(e => e.EventId)));
                Assert.That((string)restored.Log.Events[1].Details["text"], Is.EqualTo("dòng\n\u001e"));
                Assert.That(restored.Log.Events[2].ClientOutcome, Is.EqualTo("rejected"));
                Assert.That(restored.OwnerUserId, Is.EqualTo("first"));
                log.Pause(true, "hidden");
                Assert.That(JObject.Parse(File.ReadAllText(file))["log"]["events"].Count(), Is.EqualTo(4));
                log.Pause(false);
                log.Action("scan", 1, null, "accepted");
                log.End("completed", activePlayMs: 1000, clientTimeScore: 950);
                var completed = JObject.Parse(File.ReadAllText(file));
                Assert.That(completed["log"]["events"].Count(), Is.EqualTo(7));
                Assert.That((int)completed["log"]["events"][6]["clientTimeScore"], Is.EqualTo(950));
                Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(1));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [Test]
        public void TornLastWriteKeepsCompleteActionsButInvalidCommittedRecordsAreRejected()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-torn-log-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0);
                log.Action("scan", 0, null, "accepted");
                string file = Directory.GetFiles(directory).Single();
                string saved = File.ReadAllText(file);
                string priorFormat = saved + "\u001e{\"kind\":\"action\",\"sequence\":3,\"eventId\":\"third\"}\n";
                Assert.That(ReadLog(priorFormat).Log.Events.Last().EventId, Is.EqualTo("third"));
                File.AppendAllText(file, "\u001e{\"eventId\":\"partial");
                var recovered = ReadLog(File.ReadAllText(file));
                Assert.That(recovered.Log.Events.Select(e => e.EventId), Is.EqualTo(log.Attempt.Log.Events.Select(e => e.EventId)));
                Assert.Throws<JsonSerializationException>(() => ReadLog(saved + "\u001e{\"kind\":\"action\",\"eventId\":\"bad\",\"sequence\":7}\n"));
                log.Action("scan", 1, null, "accepted");
                Assert.That(JObject.Parse(File.ReadAllText(file))["log"]["events"].Count(), Is.EqualTo(3));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static void AssertInterruptedAppend(string previous, string saved, Func<string, int> count, int expected)
        {
            // An interrupted overwrite shorter than three bytes leaves the old closing bytes in place.
            for (int end = previous.Length - 2; end < saved.Length; end++)
            {
                var torn = saved.Substring(0, end) + (end < previous.Length ? previous.Substring(end) : "");
                Assert.That(count(torn), Is.EqualTo(expected), "Write ended at " + end);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BubbleMoveJournalKeepsBothReadersAndSurvivesStaleReplies(bool guest)
        {
            string root = Path.Combine(Path.GetTempPath(), "av-bubble-journal-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = guest ? new GameAccountService("http://127.0.0.1:1", root) : QueueService(root, "owner");
                var attempt = BubbleAttempt.Start(null, 0, new[] { 4, 3, 2, 1, 5 });
                if (guest) attempt.Log.GuestTrialId = Guid.NewGuid();
                else attempt.OwnerUserId = "owner";
                var board = BubbleSort.Challenge(attempt.Log.Input);
                void Save()
                {
                    if (guest) service.SaveGuestBubbleAttempt(attempt);
                    else service.Queue(attempt);
                }
                attempt.Move(board, board.Items[board.Pair].Id, board.Pair + 1, "mouse", 100);
                Save();
                string file = Directory.GetFiles(root, "*.pending.json", SearchOption.AllDirectories).Single();
                string first = File.ReadAllText(file);
                attempt.Move(board, board.Items[board.Pair].Id, board.Pair + 1, "mouse", 200);
                Save();
                string second = File.ReadAllText(file);
                Assert.That(second, Does.StartWith(first.Substring(0, first.Length - 3) + "\n,"));
                var legacy = JsonConvert.DeserializeObject<BubbleAttempt>(second);
                Assert.That(legacy.Log.Events.Select(e => e.EventId), Is.EqualTo(attempt.Log.Events.Select(e => e.EventId)));
                Assert.That(legacy.Log.Events[1].Before.Items, Has.Length.EqualTo(5));
                var read = (Func<string, BubbleAttempt>)typeof(GameAccountService)
                    .GetMethod("ReadBubbleAttempt", BindingFlags.NonPublic | BindingFlags.Static)
                    .CreateDelegate(typeof(Func<string, BubbleAttempt>));
                AssertInterruptedAppend(first, second, value => read(value).Log.Events.Count, 1);
                var finish = typeof(GameAccountService).GetMethod("FinishUpload", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.That(finish.Invoke(null, new object[] { file, first, true }), Is.False);
                attempt.RecordLifecycle("abandoned", 400, "leave");
                Save();
                var final = File.ReadAllText(file);
                Assert.That(final, Does.Not.Contain("\n,"));
                Assert.That(read(final).Log.Events.Last().Kind, Is.EqualTo("abandoned"));
                Assert.That(finish.Invoke(null, new object[] { file, second, false }), Is.False);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LateUploadCannotRetireAppendedActionsAndNewActionsRecreateDeletedSnapshots(bool accepted)
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-late-action-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = QueueService(directory, "first");
                var log = new GameplayAttemptRecorder("first", "linear", 0, 1, null, null,
                    new { target = 2 }, service.QueueGameplayAttempt, () => 0);
                string file = Directory.GetFiles(directory).Single();
                log.Action("scan", 0, null, "accepted");
                string sent = File.ReadAllText(file);
                log.Action("scan", 1, null, "accepted");
                var finish = typeof(GameAccountService).GetMethod("FinishUpload", BindingFlags.NonPublic | BindingFlags.Static);
                Assert.That(finish.Invoke(null, new object[] { file, sent, accepted }), Is.False);
                string current = File.ReadAllText(file);
                Assert.That(ReadLog(current).Log.Events.Count, Is.EqualTo(3));
                Assert.That(finish.Invoke(null, new object[] { file, current, true }), Is.True);
                Assert.That(File.Exists(file), Is.False);
                log.Action("scan", 2, null, "accepted");
                Assert.That(JObject.Parse(File.ReadAllText(file))["log"]["events"].Count(), Is.EqualTo(4));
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

        [TestCase("selection", "homework", 1, false)]
        [TestCase("linked-traversal", "homework", 2, false)]
        [TestCase("stack-mixed", null, 1, false)]
        [TestCase("matrix-dfs", null, 3, true)]
        [TestCase("tree-dfs", "homework", 1, false)]
        public void RestartAfterTerminalSaveRestoresOnlyTheMatchingOfficialProof(
            string lesson, string assignment, int stage, bool course)
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-proof-" + Guid.NewGuid().ToString("N"));
            try
            {
                var account = QueueService(directory, "owner");
                HoldUploads(account);
                var session = new GameplayAttemptSession(account, () => 1f, e => Assert.Fail(e.ToString()));
                var id = Guid.NewGuid();
                session.Begin(lesson, 2, stage, assignment, id, new { input = new[] { 2, 1 } }, serverIssued: true);
                var actions = course || lesson == "stack-mixed" ? null
                    : new[] { new GameplayAction { Action = "swap", Index = 0, Target = 1 } };
                session.Complete(1f, 100, actions: actions, mapStage: course ? stage : 0);
                var file = Directory.GetFiles(directory, "*.gameplay.pending.json").Single();
                string claim = Path.Combine(directory, id + ".completion.pending.json");
                var legacyClaim = File.ReadAllText(claim);
                Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(2));
                var saved = File.ReadAllText(file);
                var terminal = ReadLog(saved);
                Assert.That(terminal.Log.Events.Last().Kind, Is.EqualTo("completed"));
                Assert.That(JObject.Parse(saved)["log"]["completion"], Is.Null);

                // Simulate the previous format with only an embedded proof.
                File.Delete(claim);
                var restarted = QueueService(directory, "owner");
                var restore = typeof(GameAccountService).GetMethod("RestoreCompletion", BindingFlags.NonPublic | BindingFlags.Instance);
                void Restore() => restore.Invoke(restarted, new object[] { file, terminal });
                terminal.OwnerUserId = "other";
                Assert.That(Assert.Throws<TargetInvocationException>(Restore).InnerException, Is.TypeOf<JsonSerializationException>());
                terminal.OwnerUserId = "owner";
                terminal.Log.Events.Last().Kind = "abandoned";
                Assert.That(Assert.Throws<TargetInvocationException>(Restore).InnerException, Is.TypeOf<JsonSerializationException>());
                Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(1));
                terminal.Log.Events.Last().Kind = "completed";

                // The claim write can still fail during recovery. A second restart must
                // be able to recover exclusively from the unchanged terminal log.
                Directory.CreateDirectory(claim + ".tmp");
                Assert.That(Assert.Throws<TargetInvocationException>(Restore).InnerException,
                    Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
                Assert.That(File.Exists(claim), Is.False);
                Assert.That(File.ReadAllText(file), Is.EqualTo(saved));
                Directory.Delete(claim + ".tmp");
                restarted = QueueService(directory, "owner");
                terminal = ReadLog(File.ReadAllText(file));
                Restore();
                Restore();
                Assert.That(File.ReadAllText(claim), Is.EqualTo(legacyClaim));
                var completion = JObject.Parse(File.ReadAllText(claim));
                Assert.That((string)completion["clientAttemptId"], Is.EqualTo(id.ToString()));
                Assert.That((string)completion["assignmentId"], Is.EqualTo(assignment));
                Assert.That((string)completion["lessonId"], Is.EqualTo(lesson));
                Assert.That((int)completion["stage"], Is.EqualTo(stage));
                Assert.That((bool?)completion["mapCourse"] ?? false, Is.EqualTo(course));
                if (actions == null) Assert.That(completion["actions"], Is.Null);
                else Assert.That((int)completion["actions"][0]["target"], Is.EqualTo(1));
                Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(2));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OldClientCannotConsumeTheOnlyCopyOfAnInterruptedWin(bool blockLog)
        {
            string root = Path.Combine(Path.GetTempPath(), "av-downgrade-" + Guid.NewGuid().ToString("N"));
            try
            {
                var account = QueueService(root, "owner");
                HoldUploads(account);
                var failed = new List<Exception>();
                var session = new GameplayAttemptSession(account, () => 1f, failed.Add);
                var id = Guid.NewGuid();
                session.Begin("selection", 2, 1, "homework", id, new { }, serverIssued: true);
                string gameplay = Path.Combine(root, id + ".gameplay.pending.json");
                string claim = Path.Combine(root, id + ".completion.pending.json");
                string blocked = (blockLog ? gameplay : claim) + ".tmp";
                Directory.CreateDirectory(blocked);
                session.Complete(1f, 100, actions: new[] { new GameplayAction { Action = "swap", Index = 0, Target = 1 } });
                Assert.That(failed, Has.Count.EqualTo(1));
                Assert.That(File.Exists(claim), Is.False);
                string win = Directory.GetFiles(root, "*.gameplay.win").Single();
                string snapshot = File.ReadAllText(win);
                Assert.That(ReadLog(snapshot).Log.Events.Last().Kind, Is.EqualTo("completed"));
                // A previous client acknowledges and removes every log visible to it.
                Assert.That(Directory.GetFiles(root, "*.pending.json"), Is.EquivalentTo(new[] { gameplay }));
                File.Delete(gameplay);
                var retry = typeof(GameAccountService).GetMethod("RetryDeferredWrites", BindingFlags.NonPublic | BindingFlags.Instance);
                var restarted = QueueService(root, "owner");
                Assert.That(restarted.SyncStateFor(id), Is.EqualTo(AttemptSyncState.LocalPending));
                retry.Invoke(restarted, new object[] { root });
                Assert.That(File.ReadAllText(win), Is.EqualTo(snapshot));
                Assert.That(File.Exists(claim), Is.False);
                Directory.Delete(blocked);
                restarted = QueueService(root, "owner");
                retry.Invoke(restarted, new object[] { root });
                retry.Invoke(restarted, new object[] { root });
                Assert.That(File.Exists(win), Is.False);
                Assert.That(File.ReadAllText(gameplay), Is.EqualTo(snapshot));
                var restored = JObject.Parse(File.ReadAllText(claim));
                Assert.That((string)restored["clientAttemptId"], Is.EqualTo(id.ToString()));
                Assert.That((string)restored["assignmentId"], Is.EqualTo("homework"));
                Assert.That((int)restored["actions"][0]["target"], Is.EqualTo(1));
                Assert.That(Directory.GetFiles(root), Has.Length.EqualTo(2));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MapWinWaitsForTheReceiptAndDoesNotRewriteIdenticalLogsWhenSpaceIsTight(bool blockFirstWrite)
        {
            string root = Path.Combine(Path.GetTempPath(), "av-win-space-" + Guid.NewGuid().ToString("N"));
            try
            {
                var account = QueueService(root, "owner");
                HoldUploads(account);
                var failed = new List<Exception>();
                var session = new GameplayAttemptSession(account, () => 1f, failed.Add);
                var id = Guid.NewGuid();
                session.Begin("matrix-dfs", 2, 3, null, id, new { }, serverIssued: true);
                string gameplay = Path.Combine(root, id + ".gameplay.pending.json");
                string claim = Path.Combine(root, id + ".completion.pending.json");
                string win = Path.Combine(root, id + ".gameplay.win");
                Directory.CreateDirectory((blockFirstWrite ? win : claim) + ".tmp");
                session.Complete(1f, 100, mapStage: 3);
                Assert.That(failed, Has.Count.EqualTo(1));
                Assert.That(File.Exists(win), Is.EqualTo(!blockFirstWrite));
                Assert.That(account.SyncStateFor(id), Is.EqualTo(AttemptSyncState.LocalPending));
                Assert.That(account.HasPendingMapWin("matrix-dfs"), Is.True);
                Assert.That(QueueService(root, "other").HasPendingMapWin("matrix-dfs"), Is.False);
                Assert.That(account.HasPendingMapWin("tree-dfs"), Is.False);
                if (blockFirstWrite) Directory.Delete(win + ".tmp");
                else
                {
                    // Only the small confirmation can be written on retry.
                    Directory.Delete(claim + ".tmp");
                    Directory.CreateDirectory(win + ".tmp");
                    Directory.CreateDirectory(gameplay + ".tmp");
                }
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(GameAccountService).GetMethod("RetryDeferredWrites", flags).Invoke(account, new object[] { root });
                Assert.That(File.Exists(win), Is.False);
                Assert.That(File.Exists(claim), Is.True);
                var pending = typeof(GameAccountService).GetMethod("StillPending", flags);
                bool Waiting() => (bool)pending.Invoke(account, new object[] { win });
                Assert.That(Waiting(), Is.True);
                File.Delete(gameplay);
                Assert.That(Waiting(), Is.True);
                File.Delete(claim);
                Assert.That(Waiting(), Is.False);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void LocalPracticeNeverQueuesAnOfficialClaimOnRecovery()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-local-win-" + Guid.NewGuid().ToString("N"));
            try
            {
                var account = QueueService(directory, "owner");
                HoldUploads(account);
                var session = new GameplayAttemptSession(account, () => 1f, e => Assert.Fail(e.ToString()));
                session.Begin("selection", 0, 1, null, Guid.NewGuid(), new { }, serverIssued: true);
                session.Complete(1f, 100, expectOfficialResult: false, actions: Array.Empty<GameplayAction>());
                Assert.That(ReadLog(File.ReadAllText(Directory.GetFiles(directory).Single())).Completion, Is.Null);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static void HoldUploads(GameAccountService account)
        {
            FieldInfo Field(string name) => typeof(GameAccountService).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Field("_syncSession").SetValue(account, Field("_session").GetValue(account));
            Field("_sync").SetValue(account, new TaskCompletionSource<bool>().Task);
        }

        [Test]
        public void CompletionCannotOutliveATerminalLogThatFailedToSave()
        {
            string root = Path.Combine(Path.GetTempPath(), "av-blocked-terminal-" + Guid.NewGuid().ToString("N"));
            try
            {
                var account = QueueService(root, "owner");
                HoldUploads(account);
                var failed = new List<Exception>();
                var session = new GameplayAttemptSession(account, () => 1f, failed.Add);
                var id = Guid.NewGuid();
                session.Begin("selection", 2, 1, "homework", id, new { }, serverIssued: true);
                var gameplay = Path.Combine(root, id + ".gameplay.pending.json");
                var claim = Path.Combine(root, id + ".completion.pending.json");
                Directory.CreateDirectory(gameplay + ".tmp");
                var actions = new[] { new GameplayAction { Action = "swap", Index = 0, Target = 1 } };
                session.Complete(1f, 100, actions: actions);
                Assert.That(failed, Has.Count.EqualTo(1));
                Assert.Throws<IOException>(() => account.QueueCompletion(id, "selection", "homework", actions: actions));
                Assert.That(File.Exists(claim), Is.False);
                Assert.That(ReadLog(File.ReadAllText(gameplay)).Log.Events.Last().Kind, Is.EqualTo("started"));
                Directory.Delete(gameplay + ".tmp");
                var retry = typeof(GameAccountService).GetMethod("RetryDeferredWrites", BindingFlags.NonPublic | BindingFlags.Instance);
                retry.Invoke(account, new object[] { root });
                Assert.That(ReadLog(File.ReadAllText(gameplay)).Log.Events.Last().Kind, Is.EqualTo("completed"));
                Assert.That(File.Exists(claim), Is.True);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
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

        [Test]
        public void RejectedLogsFitWindowsAccountPathsAndPreserveSiblingAttempts()
        {
            // Reproduce a 74-character Windows LocalLow save root under the test directory.
            string root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            root = root.PadRight(74, 'x');
            string directory = Path.Combine(root, "accounts", new string('A', 64), Guid.NewGuid().ToString("D"));
            Directory.CreateDirectory(directory);
            try
            {
                var service = QueueService(directory, "first");
                var id = Guid.NewGuid();
                var sibling = Guid.NewGuid();
                string file = Path.Combine(directory, id + ".gameplay.pending.json");
                string other = Path.Combine(directory, sibling + ".gameplay.pending.json");
                var finish = typeof(GameAccountService).GetMethod("FinishUpload", BindingFlags.NonPublic | BindingFlags.Static);
                void Finish(string path, string contents, bool accepted)
                {
                    File.WriteAllText(path, contents);
                    Assert.That(finish.Invoke(null, new object[] { path, contents, accepted }), Is.True);
                }
                Finish(file, "first", false);
                Finish(file, "second", false);
                Finish(other, "sibling", false);
                Assert.That(service.SyncStateFor(id), Is.EqualTo(AttemptSyncState.Rejected));
                Assert.That(Directory.GetFiles(directory, id + ".*.rejected").Select(File.ReadAllText),
                    Is.EquivalentTo(new[] { "first", "second" }));
                // Older versions could move a log to a path too long for File.ReadAllText.
                File.WriteAllText(file, "legacy");
                File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".rejected");
                Finish(file, "final", true);
                Assert.That(service.SyncStateFor(id), Is.EqualTo(AttemptSyncState.Unknown));
                Assert.That(service.SyncStateFor(sibling), Is.EqualTo(AttemptSyncState.Rejected));
                Assert.That(Directory.GetFiles(directory, "*.superseded").Select(File.ReadAllText),
                    Is.EquivalentTo(new[] { "first", "second", "legacy" }));

                Finish(Path.Combine(directory, id + ".pending.json"), "bubble", false);
                Finish(Path.Combine(directory, id + ".completion.pending.json"), "completion", false);
                Finish(file, "retry", true);
                Assert.That(Directory.GetFiles(directory, id + ".*.rejected").Select(File.ReadAllText),
                    Is.EquivalentTo(new[] { "bubble", "completion" }));
                var logs = typeof(GameAccountService).GetMethod("RejectedLogs", BindingFlags.NonPublic | BindingFlags.Static);
                var blockedBy = (IEnumerable<string>)logs.Invoke(null, new object[] { directory, id.ToString(), true });
                Assert.That(blockedBy.Select(File.ReadAllText), Is.EquivalentTo(new[] { "bubble" }));
            }
            finally { Directory.Delete(root, true); }
        }

        private static readonly Func<string, GameplayAttempt> ReadLog = (Func<string, GameplayAttempt>)
            typeof(GameAccountService).GetMethod("ReadGameplayAttempt", BindingFlags.NonPublic | BindingFlags.Static)
                .CreateDelegate(typeof(Func<string, GameplayAttempt>));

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

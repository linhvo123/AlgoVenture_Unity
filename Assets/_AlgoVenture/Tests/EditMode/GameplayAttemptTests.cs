using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class GameplayAttemptTests
    {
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
            elapsed = 10; // The clock going backwards must never corrupt event ordering.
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
                string file = Directory.GetFiles(directory, "*.gameplay.pending.json").Single();
                var payload = JObject.Parse(File.ReadAllText(file));
                Assert.That(payload["log"]["events"].Count(), Is.EqualTo(3));
                Assert.That(payload["log"]["events"][1]["clientOutcome"].Value<string>(), Is.EqualTo("rejected"));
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

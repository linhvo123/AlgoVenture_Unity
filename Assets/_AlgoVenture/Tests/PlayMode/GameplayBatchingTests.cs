using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class GameplayBatchingTests
    {
        private sealed class Account : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public int Writes, Uploads;
            public bool DiskFull;
            public GameplayAttempt Gameplay;
            public BubbleAttempt LastBubble;

            void IAccountGame.QueueGameplayAttempt(GameplayAttempt attempt)
            {
                Gameplay = attempt;
                Write();
            }

            void IAccountGame.Queue(BubbleAttempt attempt)
            {
                LastBubble = attempt;
                Write();
            }

            private void Write()
            {
                Writes++;
                if (DiskFull) throw new IOException();
            }

            Task IAccountGame.SyncAsync(bool refresh)
            {
                Assert.That(refresh, Is.False);
                Uploads++;
                return Task.CompletedTask;
            }
        }

        private sealed class Services : IProgressStore, ISceneNavigator, IAudioService
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => throw new NotSupportedException();
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
            public bool DiskFull;
            public ProgressSnapshot Saved;
            public ProgressSnapshot Load() => new();
            public void Save(ProgressSnapshot snapshot)
            {
                if (DiskFull) throw new IOException();
                Saved = snapshot;
            }
        }

        private readonly Account _account = new();
        private readonly List<Exception> _errors = new();
        private float _now;

        [SetUp]
        public void Reset()
        {
            _account.Uploads = _account.Writes = 0;
            _account.DiskFull = false;
            _account.IsSignedIn = true;
            _account.GuestBubbleAttempts.Clear();
            _errors.Clear();
            _now = 0;
        }

        private GameplayAttemptSession Begin(Guid? attempt = null)
        {
            var session = new GameplayAttemptSession(_account, () => _now, _errors.Add);
            session.Begin("selection", 1, 1, null, attempt ?? Guid.NewGuid(), new { input = new[] { 2, 1 } }, serverIssued: true);
            return session;
        }

        [Test]
        public void CheckpointsEachMoveButOnlyUploadsChangedBatches()
        {
            var session = Begin();
            for (int second = 1; second <= 14; second++)
            {
                _now = second;
                session.Action("pick", 0, 1, true);
                session.Update(null, false);
            }
            Assert.That(_account.Writes, Is.EqualTo(15));
            Assert.That(_account.Uploads, Is.Zero);
            _now = 30;
            session.Update(null, false);
            Assert.That(_account.Uploads, Is.EqualTo(1));
            for (_now = 31; _now < 300; _now++) session.Update(null, false);
            Assert.That(_account.Uploads, Is.EqualTo(1));
            session.Action("pick", 0, 1, true);
            session.Update(null, false);
            Assert.That(_account.Uploads, Is.EqualTo(2));
            Assert.That(_errors, Is.Empty);
        }

        [Test]
        public void StudentsStartingTogetherDoNotAllUploadAtTheSameSecond()
        {
            var firstUploads = new HashSet<int>();
            for (int student = 1; student <= 2000; student++)
            {
                _now = 0;
                _account.Uploads = 0;
                var session = Begin(new Guid(student * 7919, 0, 0, new byte[8]));
                for (int second = 1; second <= 30; second++)
                {
                    _now = second;
                    session.Update(null, false);
                    if (_account.Uploads == 0) continue;
                    firstUploads.Add(second);
                    break;
                }
                Assert.That(_account.Uploads, Is.EqualTo(1));
            }
            Assert.That(firstUploads.Min(), Is.GreaterThanOrEqualTo(15));
            Assert.That(firstUploads.Count, Is.GreaterThan(10));
        }

        [Test]
        public void PauseStageAndFinishFlushOnceEvenWhenLifecycleCallbacksRepeat()
        {
            var session = Begin();
            session.Update(null, true);
            session.Update(null, true);
            _now = 60;
            session.Update(null, true);
            Assert.That(_account.Uploads, Is.EqualTo(1));
            session.Update(null, false);
            int beforeStage = _account.Uploads;
            session.CompleteStage(1, 990);
            Assert.That(_account.Uploads, Is.EqualTo(beforeStage + 1));
            session.Complete(2, 980);
            session.End("abandoned", "leave");
            Assert.That(_account.Uploads, Is.EqualTo(beforeStage + 2));
            Assert.That(_account.Gameplay.Log.Events.Select(entry => entry.Kind),
                Is.EqualTo(new[] { "started", "pause", "resume", "stage_completed", "completed" }));
        }

        [Test]
        public void DelayedBoardSampleCannotPutTheFinishBeforeTheWinningAction()
        {
            var id = Guid.NewGuid();
            var launch = new LessonLaunch("selection", "Selection", LearningMode.Challenge, "work");
            var model = new SelectionSort(new[] { 2, 1 });
            var round = LessonRoundSession.ForBoard(100, () => model);
            round.TrackElapsedTime(() => _now);
            round.BindAssignmentDeadline(launch, () => DateTimeOffset.UtcNow, id);
            var log = new GameplayAttemptSession(_account, () => _now, _errors.Add, launch);
            log.Begin("selection", 0, 1, "work", id, new { input = new[] { 2, 1 } }, serverIssued: true);
            _now = 1.5f;
            round.AcceptBoardTime(125, null, 125);
            _now = 1.75f;
            Assert.IsTrue(round.CanAcceptInput());
            Assert.AreEqual(SelectionPlacement.Correct, model.Place(1, 0, out var move));
            log.Action(move.Action, move.Index, move.Target, move.Outcome);
            Assert.AreEqual(375, round.RawElapsedSinceIssueMs);
            _now = 4;
            log.Update(null, true);
            _now = 8;
            _account.DiskFull = true;
            log.Complete(round.Elapsed, round.TimeScore, actions: model.CopyActions());
            _now = 14;
            _account.DiskFull = false;
            log.Update(null, false);
            var terminal = _account.Gameplay.Log.Events.Single(e => e.Kind == "completed");
            Assert.AreEqual(1750, terminal.RawElapsedSinceIssueMs);
            Assert.AreEqual(8000, terminal.ElapsedMs);
            Assert.AreEqual(375, (int)terminal.Details["activePlayMs"]);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BubbleUsesTheLastMoveAsTheLowerBoundOnlyWithARawSample(bool hasSample)
        {
            var attempt = BubbleAttempt.Start(null, 0, new[] { 3, 2, 1 });
            attempt.Log.AssignmentId = "work";
            var model = BubbleSort.Challenge(attempt.Log.Input);
            int elapsed = 0;
            while (!model.Finished)
            {
                int pair = model.Pair;
                Assert.AreEqual(BubbleMoveResult.Correct,
                    attempt.Move(model, model.Items[pair].Id, pair + 1, "tap", elapsed += 1000));
            }
            attempt.RecordLifecycle("completed", 8000, rawElapsedSinceIssueMs: hasSample ? 100 : null);
            var terminal = attempt.Log.Events.Last();
            if (hasSample) Assert.AreEqual(elapsed, terminal.RawElapsedSinceIssueMs);
            else Assert.IsNull(terminal.RawElapsedSinceIssueMs);
            Assert.AreEqual(8000, terminal.ElapsedMs);
        }

        [Test]
        public void FailedTerminalWriteIsRetriedWithTheSameIdAndScore()
        {
            var id = Guid.NewGuid();
            var session = Begin(id);
            _account.DiskFull = true;
            session.Complete(2, 980);
            string eventId = _account.Gameplay.Log.Events.Last().EventId;
            _now = 4;
            session.Update(null, false);
            Assert.That(_account.Writes, Is.EqualTo(2));
            Assert.That(_account.Uploads, Is.Zero);
            _account.DiskFull = false;
            _now = 5;
            session.Update(null, false);
            session.End("abandoned");
            Assert.That(_account.Uploads, Is.EqualTo(1));
            Assert.That(_errors.Single(), Is.TypeOf<IOException>());
            Assert.That(_account.Gameplay.Log.Events.Count, Is.EqualTo(2));
            Assert.That(_account.Gameplay.Log.Events.Last().EventId, Is.EqualTo(eventId));
            Assert.That(_account.Gameplay.Log.Events.Last().ClientTimeScore, Is.EqualTo(980));
            Assert.That(session.CompletedAttempt, Is.EqualTo(id));
        }

        private BubbleLessonRound Bubble(Services services = null)
        {
            services ??= new Services();
            var setup = new BubbleLessonSetup(0, null, null, null, _ => 300);
            var challenge = new BubbleChallenge { ClientAttemptId = Guid.NewGuid().ToString(), Input = new[] { 3, 2, 1 } };
            setup.Resolve(challenge, () => SortDirection.Ascending);
            var round = new BubbleLessonRound(setup,
                new ApplicationServices(new ProgressService(services), services, _account, services));
            round.StartAttempt(challenge, true, null);
            return round;
        }

        [Test]
        public void AssignedBubbleKeepsRawFinishTimeWhenSavingTheWinIsDelayed()
        {
            var storage = new Services();
            var services = new ApplicationServices(new ProgressService(storage), storage, _account, storage);
            services.SelectLesson("bubble", "Bubble", LearningMode.Challenge, "work");
            var id = Guid.NewGuid();
            var challenge = new BubbleChallenge { ClientAttemptId = id.ToString(), Input = new[] { 2, 1 },
                ElapsedSinceIssueMs = 20000, TimeLimitSeconds = 100, SortOrder = "ascending" };
            var setup = new BubbleLessonSetup(0, null, null, "work", _ => 100);
            setup.Resolve(challenge, () => SortDirection.Ascending);
            var round = new BubbleLessonRound(setup, services);
            round.StartAttempt(challenge, true, null);
            round.Session.TrackElapsedTime(() => _now);
            round.Session.BindAssignmentDeadline(services.PendingLesson, () => DateTimeOffset.UtcNow, id);
            round.Session.AcceptBoardTime(20000, null, 50000);
            _now = 1;
            Assert.AreEqual(BubbleMoveResult.Correct, round.Move(0, 1, "tap"));
            Assert.IsTrue(round.Session.Won);
            _now = 10;
            _account.DiskFull = true;
            Assert.IsNull(round.SaveWin(_errors.Add));
            _now = 50;
            _account.DiskFull = false;
            Assert.AreEqual(BubbleLessonSetup.Completion.OfficialResult, round.SaveWin(_errors.Add));
            var events = _account.LastBubble.Log.Events;
            Assert.IsNull(events[0].RawElapsedSinceIssueMs);
            Assert.AreEqual(51000, events.Last().RawElapsedSinceIssueMs);
            Assert.AreEqual(21000, events.Last().ElapsedMs);
            Assert.AreEqual(790, events.Last().ClientTimeScore);
        }

        [Test]
        public void BubbleBatchesMovesAndSendsPauseOnce()
        {
            var round = Bubble();
            round.Move(0, 1, "mouse");
            round.Checkpoint();
            round.UpdateSync(14);
            Assert.That(_account.Uploads, Is.Zero);
            round.UpdateSync(30);
            round.UpdateSync(90);
            Assert.That(_account.Uploads, Is.EqualTo(1));
            round.SetPaused(true, true);
            round.Checkpoint();
            round.UpdateSync(91);
            round.UpdateSync(92);
            Assert.That(_account.Uploads, Is.EqualTo(2));
        }

        [Test]
        public void BubbleWinRemainsRetryableWithoutAppendingAnotherTerminalEvent()
        {
            var round = Bubble();
            while (!round.Model.Finished)
            {
                int pair = round.Model.Pair;
                Assert.That(round.Move(round.Model.Items[pair].Id, pair + 1, "mouse"), Is.EqualTo(BubbleMoveResult.Correct));
            }
            _account.DiskFull = true;
            Assert.That(round.SaveWin(_errors.Add), Is.Null);
            Assert.That(round.NeedsSaveRetry, Is.True);
            var id = round.Attempt.ClientAttemptId;
            var terminal = round.Attempt.Log.Events.Last().EventId;
            Assert.That(round.SetPaused(true, true), Is.False);
            Assert.That(_account.Uploads, Is.Zero);
            _account.DiskFull = false;
            Assert.That(round.SaveWin(_errors.Add), Is.EqualTo(BubbleLessonSetup.Completion.OfficialResult));
            Assert.That(round.SaveWin(_errors.Add), Is.Null);
            Assert.That(round.Leave(), Is.False);
            Assert.That(round.Attempt, Is.Null);
            Assert.That(round.AttemptQueued, Is.True);
            Assert.That(round.NeedsSaveRetry, Is.False);
            Assert.That(_account.Uploads, Is.EqualTo(1));
            Assert.That(_errors.Single(), Is.TypeOf<IOException>());
            Assert.That(round.OfficialResultAttempt, Is.EqualTo(Guid.Parse(id)));
            Assert.That(_account.LastBubble.Log.Events.Single(entry => entry.Kind == "completed").EventId, Is.EqualTo(terminal));
        }

        [Test]
        public void GuestProgressCanRetryIndependentlyAfterTheWinningLogWasSaved()
        {
            _account.IsSignedIn = false;
            var storage = new Services();
            var round = Bubble(storage);
            while (!round.Model.Finished)
            {
                int pair = round.Model.Pair;
                Assert.That(round.Move(round.Model.Items[pair].Id, pair + 1, "mouse"), Is.EqualTo(BubbleMoveResult.Correct));
            }
            storage.DiskFull = true;
            Assert.Throws<IOException>(() => round.SaveWin(_errors.Add));
            Assert.That(round.NeedsSaveRetry, Is.True);
            Assert.That(round.Attempt, Is.Null);
            Assert.That(round.AttemptQueued, Is.True);
            var log = _account.GuestBubbleAttempts.Values.Single().Log;
            Assert.That(log.Events.Last().Kind, Is.EqualTo("completed"));
            storage.DiskFull = false;
            Assert.That(round.SaveWin(_errors.Add), Is.EqualTo(BubbleLessonSetup.Completion.LocalProgress));
            Assert.That(round.NeedsSaveRetry, Is.False);
            Assert.That(round.AttemptQueued, Is.True);
            Assert.That(storage.Saved.bubbleLevels, Is.EqualTo(1));
            Assert.That(storage.Saved.bubbleNextAction, Is.Not.Null);
            Assert.That(log.Events.Count(entry => entry.Kind == "completed"), Is.EqualTo(1));
            Assert.That(_account.Uploads, Is.Zero);
        }

        [Test]
        public void FailedTimeoutRetainsTheOriginalOutcomeOnLeave()
        {
            var round = Bubble();
            _account.DiskFull = true;
            Assert.Throws<IOException>(() => round.End("timed_out", "timeout"));
            string id = round.Attempt.Log.Events.Single().EventId;
            _account.DiskFull = false;
            Assert.That(round.Leave(), Is.True);
            Assert.That(_account.LastBubble.Log.Events.Single().Kind, Is.EqualTo("timed_out"));
            Assert.That(_account.LastBubble.Log.Events.Single().EventId, Is.EqualTo(id));
            Assert.That(_account.Uploads, Is.EqualTo(1));
        }
    }
}

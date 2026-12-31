using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class MaintenanceAccessTests
    {
        [Test]
        public void MaintenanceBlocksGuestEntryAndDirectLessonSelection()
        {
            var account = new GameAccountService("http://127.0.0.1:18081", Path.Combine(Path.GetTempPath(), "av-maint-" + Guid.NewGuid()));
            var services = new ApplicationServices(new ProgressService(new Store()), new Navigation(), account, new Audio());
            Assert.That(services.CanAccessLesson("bubble"), Is.True);
            account.Settings.Maintenance = true;
            Assert.That(services.CanAccessLesson("bubble"), Is.False);
            var error = Assert.Throws<GameServiceException>(() => services.SelectLesson("bubble", "Bubble", LearningMode.Challenge));
            Assert.That(error.Code, Is.EqualTo("MAINTENANCE"));
            Assert.That(error.StatusCode, Is.EqualTo(503));
            Assert.That(services.PendingLesson, Is.Null);
        }

        [Test]
        public void BubblePausedDuringTheFinalCheckDoesNotPinItsNextMoveToTheProvisionalLimit()
        {
            var account = new GameAccountService("http://127.0.0.1:1", Path.Combine(Path.GetTempPath(), "av-maint-" + Guid.NewGuid()));
            account.Sessions.Replace(new AuthSession("learner", "Test", "test-session"));
            var services = new ApplicationServices(new ProgressService(new Store()), new Navigation(), account, new Audio());
            services.SelectLesson("bubble", "Bubble", LearningMode.Challenge, "work");
            var challenge = new BubbleChallenge {
                ClientAttemptId = Guid.NewGuid().ToString(), TimeLimitSeconds = 300, ElapsedSinceIssueMs = 290000,
                Difficulty = "easy", SortOrder = "ascending", Input = new[] { 2, 1, 3, 4, 5 }
            };
            var setup = new BubbleLessonSetup(0, null, null, "work", _ => 300);
            setup.Resolve(challenge, () => "ascending");
            var round = new BubbleLessonRound(setup, services);
            round.StartAttempt(challenge, true, null);
            double seconds = 290;
            round.Session.TrackElapsedTime(() => seconds);
            round.Session.AcceptBoardTime(290000, null);
            while (seconds < 300) { seconds++; round.Session.Advance(1); }
            Assert.IsTrue(round.Session.NeedsTimeCheck);
            Assert.AreEqual(BubbleMoveResult.Ignored, round.Move(0, 1, "tap"));
            Assert.IsTrue(round.SetPaused(true, true));
            seconds = 310;
            round.Session.AcceptBoardTime(295000, null);
            Assert.IsTrue(round.SetPaused(false, true));
            Assert.IsTrue(round.Session.CanAcceptInput());
            Assert.AreEqual(BubbleMoveResult.Correct, round.Move(0, 1, "tap"));
            Assert.AreEqual(295000, round.Attempt.Log.Events[^1].ElapsedMs);
        }

        [Test]
        public void RecoveryCannotResumeTheOldLaunchOrEraseSavedGuestProgress()
        {
            var progress = new ProgressService(new Store());
            progress.CompleteBubbleLevel(0);
            var account = new GameAccountService("http://127.0.0.1:18081", Path.Combine(Path.GetTempPath(), "av-maint-" + Guid.NewGuid()));
            var services = new ApplicationServices(progress, new Navigation(), account, new Audio());
            services.SelectLesson("bubble", "Bubble", LearningMode.Challenge);
            services.MaintenanceActive = true;
            services.ClearPendingLessonForMaintenance();
            Assert.That(services.CanAccessLesson("bubble"), Is.False, "Recovery must finish before another launch is allowed.");
            Assert.That(services.PendingLesson, Is.Null);
            Assert.That(services.Progress, Is.SameAs(progress));
            Assert.That(progress.IsBubbleLevelCompleted(0), Is.True);
            services.MaintenanceActive = false;
            Assert.That(services.CanAccessLesson("bubble"), Is.True);
            Assert.That(services.PendingLesson, Is.Null, "Ending maintenance must not select the interrupted attempt.");
        }

        private sealed class Store : IProgressStore
        {
            private ProgressSnapshot _data = new();
            public ProgressSnapshot Load() => _data.Copy();
            public void Save(ProgressSnapshot data) => _data = data.Copy();
        }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

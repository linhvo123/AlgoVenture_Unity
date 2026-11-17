using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AssignmentPreviewTests
    {
        [Test]
        public void CompletingPreviewUsesTemporaryProgressAndNoAccountOrAssignmentSubmission()
        {
            var store = new CountingStore();
            var original = new ApplicationServices(new ProgressService(store), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var preview = Challenge();
            var isolated = preview.CreateLessonServices(original, "bubble", "Bubble");
            isolated.Progress.CompleteBubbleLevel(2);
            Assert.That(isolated.Progress.IsCompleted("bubble"), Is.True);
            Assert.That(original.Progress.IsCompleted("bubble"), Is.False);
            Assert.That(store.Writes, Is.Zero);
            Assert.That(isolated.Account, Is.Null);
            Assert.That(isolated.PendingLesson.AssignmentId, Is.Null);
            Assert.That(isolated.PendingLesson.Preview, Is.SameAs(preview));
            Assert.That(isolated.Progress.LessonTimeLimit("bubble", 300), Is.EqualTo(90));
            Assert.That(isolated.Progress.LessonStartingDifficulty("bubble", 0), Is.Zero);
            Assert.That(preview.CreateLessonServices(original, "bubble", "Bubble").Progress.IsCompleted("bubble"), Is.False);
        }

        [Test]
        public void PreviewRejectsLessonsOutsideTheAssignmentAndUnpublishedLessons()
        {
            var original = new ApplicationServices(new ProgressService(new CountingStore()), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var preview = Challenge();
            Assert.Throws<GameServiceException>(() => preview.CreateLessonServices(original, "quick", "Quick"));
            preview.LessonRules[0].Published = false;
            Assert.Throws<GameServiceException>(() => preview.CreateLessonServices(original, "bubble", "Bubble"));
        }

        [Test]
        public void QuizPreviewGradesWeightedAnswersLocallyAndRejectsIncompleteDrafts()
        {
            var assignment = new ClassroomAssignment { Id = "quiz", Kind = "quiz", Questions = new[] {
                new ClassroomQuizQuestion { Id = "a", Prompt = "A?", Options = new[] { "yes", "no" }, Points = 3, CorrectIndex = 0 },
                new ClassroomQuizQuestion { Id = "b", Prompt = "B?", Options = new[] { "yes", "no" }, Points = 1, CorrectIndex = 1 }
            } };
            var attempt = new ClassroomQuizAttempt(assignment);
            attempt.Select(0, 0);
            var preview = new AssignmentPreview { Assignment = assignment };
            var submission = attempt.PrepareSubmission();
            var result = preview.GradeQuiz(submission);
            Assert.That(result.ScorePercent, Is.EqualTo(75));
            Assert.That(result.CorrectCount, Is.EqualTo(1));
            Assert.That(preview.GradeQuiz(submission).Id, Is.EqualTo(result.Id));
            assignment.Questions[0].CorrectIndex = null;
            Assert.Throws<GameServiceException>(() => preview.GradeQuiz(submission));
        }

        private static AssignmentPreview Challenge() => new AssignmentPreview {
            Assignment = new ClassroomAssignment { Id = "assignment", Kind = "challenge", LessonIds = new[] { "bubble" },
                LessonConfigs = new() { ["bubble"] = new PreviewLessonConfiguration {
                    Difficulty = "easy", TimeLimitSeconds = 90, Input = new[] { 8, 3, -1, 3, 2 } } } },
            LessonRules = new[] { new SearchLessonRule { Id = "bubble", Published = true, TimeLimit = 300 } }
        };

        private sealed class CountingStore : IProgressStore
        {
            public int Writes;
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { Writes++; }
        }
        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }
        private sealed class Audio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}

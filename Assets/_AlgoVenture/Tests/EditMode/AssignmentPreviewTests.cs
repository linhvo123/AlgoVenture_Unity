using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AssignmentPreviewTests
    {
        [Test]
        public void LessonRulesRoundTripBetweenTheApiArrayAndAssignmentPreview()
        {
            const string payload = @"[{""id"":""queue-peek"",""published"":true,""name"":""Hàng đợi"",
                ""difficulty"":""Medium"",""timeLimit"":137,""timeLimitsByDifficulty"":{""medium"":211},
                ""prerequisites"":[""queue-dequeue""],""starThresholds"":[110,220,330],
                ""hintsAllowed"":false,""sortOrder"":""ascending""}]";
            var settings = GameJson.Json;
            var preview = JsonConvert.DeserializeObject<AssignmentPreview>("{\"lessonRules\":" + payload + "}", settings);
            var rules = JsonConvert.DeserializeObject<LessonRule[]>(payload, settings);
            Assert.That(preview.LessonRules[0].TimeLimitsByDifficulty["medium"], Is.EqualTo(211));
            var expected = JArray.Parse(payload);
            Assert.That(JToken.DeepEquals(expected, JArray.Parse(JsonConvert.SerializeObject(rules, settings))), Is.True);
            var saved = JObject.Parse(JsonConvert.SerializeObject(preview, settings));
            Assert.That(JToken.DeepEquals(expected, saved["lessonRules"]), Is.True);
        }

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

        [TestCase("graph-basics", null, null, 0, 300)]
        [TestCase("graph-basics", "hard", null, 2, 90)]
        [TestCase("graph-basics", "medium", 75, 1, 75)]
        [TestCase("bfs", null, null, 2, 90)]
        [TestCase("dfs", null, null, 2, 90)]
        [TestCase("dijkstra", null, null, 2, 90)]
        [TestCase("linear", null, null, 2, 90)]
        [TestCase("binary", null, null, 2, 90)]
        public void SearchAndGraphPreviewUseAssignedDifficultyAndClock(string id, string difficulty, int? time,
            int expectedLevel, int expectedSeconds)
        {
            var original = new ApplicationServices(new ProgressService(new CountingStore()), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var preview = Challenge();
            preview.Assignment.LessonIds = new[] { id };
            preview.Assignment.LessonConfigs = difficulty == null ? null : new() {
                [id] = new PreviewLessonConfiguration { Difficulty = difficulty, TimeLimitSeconds = time }
            };
            preview.LessonRules[0] = new LessonRule { Id = id, Published = true, TimeLimit = 240,
                TimeLimitsByDifficulty = new() { ["easy"] = 300, ["medium"] = 150, ["hard"] = 90 } };
            var progress = preview.CreateLessonServices(original, id, id).Progress;
            int level = progress.LessonStartingDifficulty(id, 0);
            Assert.That(level, Is.EqualTo(expectedLevel));
            Assert.That(progress.LessonTimeLimit(id, 240, level), Is.EqualTo(expectedSeconds));
        }

        [Test]
        public void LinkedLessonUsesOnlyTheSelectedClassroomOrPreviewStage()
        {
            const string lesson = "linked-list";
            var services = new ApplicationServices(new ProgressService(new CountingStore()), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var assignment = new ClassroomAssignment {
                Id = "set", LessonConfigs = new System.Collections.Generic.Dictionary<string, PreviewLessonConfiguration> {
                    [lesson] = new PreviewLessonConfiguration { Stages = new[] {
                        new AssignedStage { Stage = 1 }, new AssignedStage { Stage = 3 }
                    } }
                }
            };
            services.SelectLesson(lesson, lesson, LearningMode.Challenge, assignment.Id, assignment: assignment);
            Assert.AreEqual(new[] { 1, 3 }, services.PendingLesson.AssignedStages);
            var assigned = new LinkedLessonProgress(services.Progress, null, lesson, assignment.Id, services.PendingLesson);
            Assert.IsFalse(assigned.CanAdvance(1));
            Assert.IsNull(services.SuggestedDifficulty(0, true));
            services.SelectPreviewLesson(new AssignmentPreview { Assignment = assignment }, lesson, lesson, 3);
            var preview = new LinkedLessonProgress(services.Progress, null, lesson, null, services.PendingLesson);
            Assert.AreEqual(3, preview.LaunchStage);
            Assert.IsFalse(preview.CanAdvance(1));
            Assert.IsNull(services.SuggestedDifficulty(0, true));
            services.SelectLesson(lesson, lesson, LearningMode.Challenge);
            Assert.IsTrue(new LinkedLessonProgress(services.Progress, null, lesson, null, services.PendingLesson).CanAdvance(1));
            Assert.AreEqual(1, services.SuggestedDifficulty(0, true));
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
            LessonRules = new[] { new LessonRule { Id = "bubble", Published = true, TimeLimit = 300 } }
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

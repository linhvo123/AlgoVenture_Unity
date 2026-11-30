using System;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class AdaptivePracticeTests
    {
        [TestCase("bubble"), TestCase("selection"), TestCase("insertion"), TestCase("merge"), TestCase("quick")]
        [TestCase("linear"), TestCase("binary"), TestCase("stack-mixed"), TestCase("queue-mixed")]
        [TestCase("graph-basics"), TestCase("bfs"), TestCase("dfs"), TestCase("dijkstra")]
        public void LevelAdviceAcceptsWholeAttemptProbabilitiesOnlyForSelectableMapLessons(string lesson)
        {
            var row = new LevelRecommendation { Id = Guid.NewGuid().ToString(), AttemptId = Guid.NewGuid().ToString(),
                LessonId = lesson, PredictionTarget = "attempt_pass", TargetCorrectness = 0.7, Source = "ai",
                ModelVersion = "test", RecommendedDifficulty = "hard", MediumProbability = .9, HardProbability = .69 };
            Assert.That(row.ToLaunch("Test").DifficultyLevel, Is.EqualTo(2));
            Assert.That(row.Description(true), Does.Contain("90%").And.Contains("69%").And.Contains("70%"));
            row.AssignmentId = Guid.NewGuid().ToString();
            Assert.That(row.ToLaunch("Test"), Is.Null);
            row.AssignmentId = null;
            row.HardProbability = double.NaN;
            Assert.That(row.IsPlayable, Is.False);
            row.Source = "rules";
            row.RecommendedDifficulty = "medium";
            row.HardProbability = row.MediumProbability = null;
            Assert.That(row.ToLaunch("Test").DifficultyLevel, Is.EqualTo(1));
            Assert.That(row.Description(true), Does.Not.Contain("%"));
            row.PredictionTarget = "first_swap_opportunity";
            Assert.That(row.IsPlayable, Is.False);
        }

        private PracticeExercise Exercise() => new() { Id = "bubble-short-v1", LessonId = "bubble", Version = 1,
            CandidateKind = "playable_exercise", Input = new[] { 4, 1, 3, 2 } };
        private PracticeRecommendation Recommendation() => new() { Id = Guid.NewGuid().ToString(), Status = "ready",
            ExerciseId = "bubble-short-v1", LessonId = "bubble", EncodingVersion = "bubble-board-v1",
            PredictionTarget = AdaptivePractice.Target, PolicyVersion = AdaptivePractice.Policy, ModelArchitecture = "simplekt", PredictedCorrectness = .68 };

        [Test] public void RecommendationResolvesOnlyAnExactPlayableCatalogExercise()
        {
            var exercise = Exercise(); var recommendation = Recommendation();
            Assert.That(AdaptivePractice.Resolve(recommendation, new[] { exercise }), Is.SameAs(exercise));
            Assert.That(AdaptivePractice.Resolve(recommendation, Array.Empty<PracticeExercise>()), Is.Null);
            Assert.That(AdaptivePractice.Resolve(recommendation, new[] { exercise, exercise }), Is.Null);
            exercise.CandidateKind = "review_state";
            Assert.That(AdaptivePractice.Resolve(recommendation, new[] { exercise }), Is.Null);
        }

        [Test] public void CompletionProbabilitiesAndOtherPoliciesCannotLaunchPractice()
        {
            var recommendation = Recommendation(); var catalog = new[] { Exercise() };
            recommendation.PredictionTarget = "bubble_level_completion";
            Assert.That(AdaptivePractice.Resolve(recommendation, catalog), Is.Null);
            recommendation.PredictionTarget = AdaptivePractice.Target;
            recommendation.PolicyVersion = "target-correctness-v1:0.80";
            Assert.That(AdaptivePractice.Resolve(recommendation, catalog), Is.Null);
        }

        [Test] public void SyntheticAndMalformedProbabilitiesCannotBePresentedAsAnAIRecommendation()
        {
            var recommendation = Recommendation(); var catalog = new[] { Exercise() };
            recommendation.TestOnly = true;
            Assert.That(AdaptivePractice.Resolve(recommendation, catalog), Is.Null);
            recommendation.TestOnly = false;
            foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, -.01, 1.01 })
            {
                recommendation.PredictedCorrectness = invalid;
                Assert.That(AdaptivePractice.Resolve(recommendation, catalog), Is.Null);
            }
        }
    }
}

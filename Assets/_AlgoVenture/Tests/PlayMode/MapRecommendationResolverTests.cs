using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    public sealed class MapRecommendationResolverTests
    {
        private sealed class Memory : IProgressStore
        {
            public ProgressSnapshot Load() => new();
            public void Save(ProgressSnapshot progress) { }
        }

        private CurriculumCatalog _catalog;
        private ProgressService _progress;
        private MapRecommendationResolver _lessons;

        [SetUp]
        public void SetUp()
        {
            _catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            LessonDefinition Lesson(string id) => new() { id = id, title = id, hasPlayableContent = true };
            _catalog.topics = new[] { new TopicDefinition
            {
                id = "test", lessons = new[] { Lesson("bubble"), Lesson("merge"), Lesson("quick"),
                    Lesson("queue-peek"), Lesson("matrix"), Lesson("bfs") }
            } };
            _progress = new ProgressService(new Memory());
            _progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "merge", "queue-peek", "matrix", "bfs" },
                Array.Empty<string>());
            _lessons = new MapRecommendationResolver(_catalog, _progress);
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_catalog);

        [TestCase("unknown", 0, "route")]
        [TestCase("quick", 0, "route")]
        [TestCase("merge", -1, "route")]
        [TestCase("merge", 3, "route")]
        [TestCase("merge", 2, "increase_difficulty")]
        [TestCase("queue-peek", 1, "route")]
        [TestCase("bubble", 0, "route")]
        [TestCase("merge", 0, "unknown")]
        public void InvalidSuggestionFallsBackToFirstAvailableLesson(string lesson, int level, string reason)
        {
            var suggestion = new NextPlaySuggestion { LessonId = lesson, Level = level, ReasonCode = reason };
            Assert.That(_lessons.NextPlayLaunch(suggestion, null, true), Is.Null);
            Assert.That(_lessons.RecommendMapLesson(null).LessonId, Is.EqualTo("merge"));
        }

        [TestCase("bubble", "review_history")]
        [TestCase("merge", "route")]
        [TestCase("bfs", "queue_ready")]
        [TestCase("matrix", "continue_stage")]
        public void OrdinaryReasonsKeepTheirDestination(string lesson, string reason)
        {
            var suggestion = new NextPlaySuggestion { LessonId = lesson, Level = 0, ReasonCode = reason };
            var launch = _lessons.NextPlayLaunch(suggestion, null, false);
            Assert.That(launch.LessonId, Is.EqualTo(lesson));
            Assert.That(launch.NextPlayReasonCode, Is.EqualTo(reason));
            Assert.That(launch.Mode, Is.EqualTo(LearningMode.Challenge));
        }

        [Test]
        public void OnlyTheUnlockingAttemptCanTurnARouteIntoADemo()
        {
            var attempt = Guid.NewGuid();
            _progress.ApplyServerMapUnlock(attempt, "merge", null);
            var item = new GameNotification { Kind = "map_completed", LessonId = "bubble", Level = 0, AttemptId = attempt.ToString() };
            var suggestion = new NextPlaySuggestion { LessonId = "merge", Level = 0, ReasonCode = "route" };
            var launch = _lessons.NextPlayLaunch(suggestion, item, true);
            Assert.That(launch.ProgressionDemo, Is.True);
            Assert.That(launch.Mode, Is.EqualTo(LearningMode.Demo));
            Assert.That(_lessons.RecommendMapLesson(item).LessonId, Is.EqualTo("merge"));
            item.AttemptId = "historical";
            Assert.That(_lessons.NextPlayLaunch(suggestion, item, true).ProgressionDemo, Is.False);
            Assert.That(_lessons.NextLessonAfterNotice(item), Is.Null);
        }

        [Test]
        public void RetryingOrAdvancingUsesCurrentProgress()
        {
            var result = new GameNotification { Kind = "map_timed_out", LessonId = "merge", Level = 0 };
            Assert.That(_lessons.RecommendMapLesson(result).DifficultyLevel, Is.EqualTo(0));
            _progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["merge"] = new[] { "easy" } });
            result.Kind = "map_completed";
            Assert.That(_lessons.RecommendMapLesson(result).DifficultyLevel, Is.EqualTo(1));
            var suggestion = new NextPlaySuggestion { LessonId = "merge", Level = 1, ReasonCode = "increase_difficulty" };
            Assert.That(_lessons.NextPlayLaunch(suggestion, result, false).DifficultyLevel, Is.EqualTo(1));
            _progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble" }, Array.Empty<string>());
            Assert.That(_lessons.NextPlayLaunch(suggestion, result, false), Is.Null);
        }

        [Test]
        public void MapExerciseNeedsBothFeaturesAndKeepsItsId()
        {
            var suggestion = new NextPlaySuggestion { LessonId = "merge", ExerciseId = "abc", Level = 0, ReasonCode = "review_ai" };
            Assert.That(_lessons.NextPlayLaunch(suggestion, null, false), Is.Null);
            Assert.That(_lessons.NextPlayLaunch(suggestion, null, true).MapExerciseId, Is.EqualTo("abc"));
            suggestion.LessonId = "bubble";
            Assert.That(_lessons.NextPlayLaunch(suggestion, null, true), Is.Null);
        }
    }
}

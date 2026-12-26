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

        private MapNotificationState Resolve(GameNotification[] feed, NextPlaySuggestion suggestion = null,
            bool canPractice = true) => MapNotificationResolver.Resolve(_catalog, _progress, feed, suggestion, "result", canPractice);

        [Test]
        public void AiAndBellKeepSeparateActionsAndKeys()
        {
            var feed = new[]
            {
                new GameNotification { Kind = "assignment_completed", AssignmentId = "a" },
                new GameNotification { Kind = "map_timed_out", LessonId = "merge", Level = 0, AttemptId = "AB" }
            };
            var suggestion = new NextPlaySuggestion
                { LessonId = "merge", Level = 0, ExerciseId = "exercise", ModelVersion = "v1", ReasonCode = "review_ai" };
            var state = Resolve(feed, suggestion);
            Assert.That(state.AiLesson.MapExerciseId, Is.EqualTo("exercise"));
            Assert.That(state.AiId, Is.EqualTo("merge:exercise:result"));
            Assert.That(state.Continuation, Is.Null);
            Assert.That(state.Keys, Is.EqualTo(new[] { "assignment:a", "attempt:ab" }));
            state = Resolve(feed, suggestion, false);
            Assert.That(state.AiId, Is.Null);
            Assert.That(state.Continuation.LessonId, Is.EqualTo("merge"));
            Assert.That(state.Continuation.MapExerciseId, Is.Null);
        }

        [Test]
        public void BubbleAdviceReplacesOnlyItsOwnResult()
        {
            _progress.SetBubbleNextAction(new BubbleNextAction { kind = "demo", attemptId = "ABC" });
            var result = new GameNotification { Kind = "map_timed_out", LessonId = "bubble", AttemptId = "abc" };
            var archived = new GameNotification { Kind = "classroom_archived", ClassroomId = "c" };
            var state = Resolve(new[] { archived, result });
            Assert.That(state.Advice.IsDemo, Is.True);
            Assert.That(state.VisibleFeed, Is.EqualTo(new[] { archived }));
            Assert.That(state.Keys, Is.EqualTo(new[] { NotificationInbox.Key(archived), "attempt:abc" }));
            var newer = new GameNotification { Kind = "map_timed_out", LessonId = "queue-peek", Level = 0, AttemptId = "def" };
            state = Resolve(new[] { archived, newer, result });
            Assert.That(state.Advice, Is.Null);
            Assert.That(state.Continuation.LessonId, Is.EqualTo("queue-peek"));
            Assert.That(state.VisibleFeed, Has.Length.EqualTo(3));
        }

        [Test]
        public void BubbleReplayMustMatchTheSelectedExerciseAndFeatureFlags()
        {
            var replay = new BubbleReplay
            {
                exerciseId = "bubble-ai", recommendationId = Guid.NewGuid().ToString(), version = 1,
                input = new[] { 1, 2, 3, 5, 4 }, difficulty = "easy", modelArchitecture = "simplekt",
                policyVersion = AdaptivePractice.Policy, predictionTarget = AdaptivePractice.Target, predictedCorrectness = .68
            };
            var suggestion = new NextPlaySuggestion
                { LessonId = "bubble", ExerciseId = "other", ModelVersion = "test", BubbleReplay = replay };
            Assert.That(Resolve(Array.Empty<GameNotification>(), suggestion).AiLesson, Is.Null);
            suggestion.ExerciseId = replay.exerciseId;
            var state = Resolve(Array.Empty<GameNotification>(), suggestion);
            Assert.That(state.AiLesson.PracticeExercise.Id, Is.EqualTo(replay.exerciseId));
            Assert.That(state.AiId, Is.EqualTo(replay.recommendationId));
            Assert.That(state.Keys, Is.Empty);
            _progress.SetBubbleNextAction(new BubbleNextAction { kind = "play", replay = replay, attemptId = "ABC" });
            Assert.That(Resolve(Array.Empty<GameNotification>()).AiReplay, Is.Not.Null);
            Assert.That(Resolve(Array.Empty<GameNotification>(), canPractice: false).AiLesson, Is.Null);
        }

        [Test]
        public void JourneyKeyAppearsOnlyForContinuationWithoutMapResults()
        {
            var state = Resolve(Array.Empty<GameNotification>());
            Assert.That(state.Keys, Is.EqualTo(new[] { NotificationInbox.JourneyKey(state.Continuation) }));
            Assert.That(state.JourneyComplete, Is.False);
            Assert.That(state.Continuation.LessonId, Is.EqualTo("merge"));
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

using System;

namespace AlgoVenture.Core
{
    internal readonly struct MapDifficultyRules
    {
        private readonly LocalLessonProgress _local;
        private readonly MapProgressState _map;
        private readonly LessonRuleSet _rules;

        internal MapDifficultyRules(LocalLessonProgress local, MapProgressState map, LessonRuleSet rules)
        {
            _local = local;
            _map = map;
            _rules = rules;
        }

        internal bool IsMapRoundCleared(string lessonId, int level)
        {
            if (level == 0) return _map.HasPassedMapEasy(lessonId);
            return ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => true,
                ChallengeProgression.Kind.SelectableDifficulties => IsSelectableDifficultyCleared(lessonId, level),
                ChallengeProgression.Kind.SequentialStages => _local.IsCompleted(lessonId) ||
                    (lessonId.StartsWith("linked-", StringComparison.Ordinal)
                        ? _local.IsLinkedStageCompleted(lessonId, level + 1)
                        : _map.ClearedMapCourseStages(lessonId) > level),
                _ => true
            };
        }

        internal bool HasClearedAllLessonRounds(string lessonId) => ChallengeProgression.ForLesson(lessonId) switch
        {
            ChallengeProgression.Kind.SelectableDifficulties =>
                IsSelectableDifficultyCleared(lessonId, 0) && IsSelectableDifficultyCleared(lessonId, 1) &&
                IsSelectableDifficultyCleared(lessonId, 2),
            ChallengeProgression.Kind.SequentialStages => _local.IsCompleted(lessonId) || _map.ClearedMapCourseStages(lessonId) >= 3 ||
                (lessonId.StartsWith("linked-", StringComparison.Ordinal) && _local.IsLinkedStageCompleted(lessonId, 1) &&
                    _local.IsLinkedStageCompleted(lessonId, 2) && _local.IsLinkedStageCompleted(lessonId, 3)),
            _ => _local.IsCompleted(lessonId)
        };

        internal bool CanStartMapRound(string lessonId, int level) =>
            level is >= 0 and <= 2 && (ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => level == 0,
                ChallengeProgression.Kind.SelectableDifficulties => CanSelectDifficulty(lessonId, level),
                ChallengeProgression.Kind.SequentialStages => level == 0 || CanSelectDifficulty(lessonId, level),
                _ => false
            });

        internal int? FirstUnclearedDifficulty(string lessonId, int? except = null, int minimum = 0)
        {
            for (int level = minimum; level < 3; level++)
            {
                if (level == except) continue;
                if (!IsSelectableDifficultyCleared(lessonId, level)) return level;
            }
            return null;
        }

        internal bool OffersDifficultyChoice(string lessonId) => MapDifficultyCount(lessonId) > 0;

        internal int MapDifficultyCount(string lessonId) => ChallengeProgression.ForLesson(lessonId) switch
        {
            ChallengeProgression.Kind.SingleStage => 1,
            ChallengeProgression.Kind.SelectableDifficulties => 3,
            ChallengeProgression.Kind.SequentialStages when lessonId.StartsWith("linked-", StringComparison.Ordinal) ||
                _map.HasMapCourse(lessonId) => 3,
            _ => 0
        };

        internal bool IsDifficultyCleared(string lessonId, int level)
        {
            if (level is < 0 or > 2) return false;
            return ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => level == 0 && (_map.HasPassedMapEasy(lessonId) || _local.IsCompleted(lessonId)),
                ChallengeProgression.Kind.SelectableDifficulties => IsSelectableDifficultyCleared(lessonId, level),
                ChallengeProgression.Kind.SequentialStages when lessonId.StartsWith("linked-", StringComparison.Ordinal) =>
                    _local.IsLinkedStageCompleted(lessonId, level + 1) || level == 0 && _map.HasPassedMapEasy(lessonId),
                ChallengeProgression.Kind.SequentialStages =>
                    _local.IsCompleted(lessonId) || _map.ClearedMapCourseStages(lessonId) > level || level == 0 && _map.HasPassedMapEasy(lessonId),
                _ => false
            };
        }

        internal bool CanSelectDifficulty(string lessonId, int level)
        {
            if (level < 0 || level >= MapDifficultyCount(lessonId)) return false;
            int minimum = ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties
                ? _rules.LessonDifficulty(lessonId, 0) : 0;
            for (int prerequisite = minimum; prerequisite < level; prerequisite++)
                if (!IsDifficultyCleared(lessonId, prerequisite)) return false;
            return true;
        }

        private bool IsSelectableDifficultyCleared(string lessonId, int level) =>
            _map.HasVerifiedMapDifficulty(lessonId, level) || (lessonId switch
        {
            "bubble" => _local.IsBubbleLevelCompleted(level),
            "selection" => _local.IsSelectionLevelCompleted(level),
            "insertion" => _local.IsInsertionLevelCompleted(level),
            "merge" => _local.IsMergeLevelCompleted(level),
            "quick" => _local.IsQuickLevelCompleted(level),
            "linear" => _local.IsSearchLevelCompleted(SearchKind.Linear, level),
            "binary" => _local.IsSearchLevelCompleted(SearchKind.Binary, level),
            "stack-mixed" or "queue-mixed" => _local.HasMixedLevelBit(lessonId, level),
            _ when GraphLessonData.TryGetLesson(lessonId, out var graph) => _local.IsGraphLevelCompleted(graph, level),
            _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
        });

        internal int LessonStartingDifficulty(string id, int nextLevel)
        {
            int minimum = _rules.LessonDifficulty(id, 0);
            if (ChallengeProgression.ForLesson(id) != ChallengeProgression.Kind.SelectableDifficulties ||
                nextLevel >= minimum && (nextLevel != 0 || !_map.HasPassedMapEasy(id)))
                return nextLevel;
            return FirstUnclearedDifficulty(id, minimum: minimum) ?? minimum;
        }
    }
}

using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    internal sealed class MapProgressState
    {
        private readonly Dictionary<(string Lesson, int Level), int> _mapBestStars = new();
        private IReadOnlyDictionary<string, int> _mapCourseStages;
        private readonly HashSet<string> _earnedTopicIds = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, string> _topicUnlockAttempts = new();
        private readonly Dictionary<Guid, string> _lessonUnlockAttempts = new();
        private HashSet<string> _mapEasyPassed = new(StringComparer.Ordinal);
        private HashSet<string> _mapUnlockedLessons;
        private readonly HashSet<(string Lesson, int Level)> _verifiedMapDifficulties = new();

        internal bool HasEarnedTopicAccess(string topicId) => topicId != null && _earnedTopicIds.Contains(topicId);
        internal bool HasServerMapProgress => _mapUnlockedLessons != null;
        internal bool HasPassedMapEasy(string lessonId) => _mapEasyPassed.Contains(lessonId);

        internal bool HasVerifiedMapDifficulty(string lessonId, int level) =>
            level == 0 && HasPassedMapEasy(lessonId) || _verifiedMapDifficulties.Contains((lessonId, level));
        internal bool HasMapLessonAccess(string lessonId) => _mapUnlockedLessons?.Contains(lessonId) == true;
        internal IReadOnlyCollection<string> UnlockedMapLessons => (IReadOnlyCollection<string>)_mapUnlockedLessons ?? Array.Empty<string>();
        internal IReadOnlyCollection<string> UnlockedMapTopics => _earnedTopicIds;

        internal bool ApplyServerMapProgress(IEnumerable<string> easyPassedLessonIds, IEnumerable<string> unlockedLessonIds,
            IEnumerable<string> unlockedTopicIds)
        {
            if (easyPassedLessonIds == null || unlockedLessonIds == null || unlockedTopicIds == null) return false;
            var passed = new HashSet<string>(easyPassedLessonIds, StringComparer.Ordinal);
            // Yêu cầu gửi trước có thể trả về sau một lượt thắng đã xác minh. Nó không được ghi đè kết quả thắng đó.
            if (!_mapEasyPassed.IsSubsetOf(passed)) return false;
            var unlocked = new HashSet<string>(unlockedLessonIds, StringComparer.Ordinal);
            var topics = new HashSet<string>(unlockedTopicIds, StringComparer.Ordinal);
            if (_mapUnlockedLessons != null && _mapEasyPassed.SetEquals(passed) && _mapUnlockedLessons.SetEquals(unlocked) &&
                _earnedTopicIds.SetEquals(topics)) return false;
            _mapEasyPassed = passed;
            _mapUnlockedLessons = unlocked;
            _earnedTopicIds.Clear();
            _earnedTopicIds.UnionWith(topics);
            return true;
        }

        internal string UnlockedLessonForAttempt(Guid attempt) => _lessonUnlockAttempts.GetValueOrDefault(attempt);

        internal bool ApplyServerMapUnlock(Guid attempt, string lessonId, string topicId)
        {
            if (attempt == Guid.Empty || string.IsNullOrEmpty(lessonId) || _lessonUnlockAttempts.ContainsKey(attempt)) return false;
            _lessonUnlockAttempts[attempt] = lessonId;
            if (!string.IsNullOrEmpty(topicId)) _topicUnlockAttempts[attempt] = topicId;
            return true;
        }

        internal string UnlockedTopicForAttempt(Guid attempt) => _topicUnlockAttempts.GetValueOrDefault(attempt);

        internal bool ApplyServerMapDifficulties(IReadOnlyDictionary<string, string[]> difficulties)
        {
            if (difficulties == null) return false;
            bool changed = false;
            foreach (var entry in difficulties)
                foreach (var difficulty in entry.Value ?? Array.Empty<string>())
                    if (difficulty is "easy" or "medium" or "hard")
                        changed |= _verifiedMapDifficulties.Add((entry.Key, difficulty == "easy" ? 0 : difficulty == "medium" ? 1 : 2));
            return changed;
        }

        internal bool ApplyServerMapBestStars(IReadOnlyDictionary<string, Dictionary<int, int>> ratings)
        {
            if (ratings == null) return false;
            bool changed = false;
            foreach (var lesson in ratings)
            {
                if (lesson.Value == null) continue;
                foreach (var rating in lesson.Value)
                {
                    var key = (lesson.Key, rating.Key - 1);
                    if (rating.Key is < 1 or > 3 || rating.Value is < 1 or > 3 ||
                        rating.Value <= _mapBestStars.GetValueOrDefault(key)) continue;
                    _mapBestStars[key] = rating.Value;
                    changed = true;
                }
            }
            return changed;
        }

        internal bool ApplyServerCourseStages(IReadOnlyDictionary<string, int> stages)
        {
            bool changed = _mapCourseStages?.Count != stages?.Count;
            if (!changed && stages != null)
                foreach (var pair in stages)
                    if (!_mapCourseStages.TryGetValue(pair.Key, out int old) || old != pair.Value) { changed = true; break; }
            _mapCourseStages = stages;
            return changed;
        }

        internal bool HasMapCourse(string lessonId) => _mapCourseStages?.ContainsKey(lessonId) == true;

        internal int ClearedMapCourseStages(string lessonId) =>
            _mapCourseStages != null && _mapCourseStages.TryGetValue(lessonId, out int stages) ? stages : 0;

        internal bool TryGetBestStars(string lesson, int level, out int stars) =>
            _mapBestStars.TryGetValue((lesson, level), out stars);
    }
}

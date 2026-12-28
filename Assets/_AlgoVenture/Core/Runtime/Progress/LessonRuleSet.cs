using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    internal sealed class LessonRuleSet
    {
        private Dictionary<string, LessonRule> _lessonRules;

        internal bool Apply(LessonRule[] rules)
        {
            if (rules == null) return false;
            var next = new Dictionary<string, LessonRule>(StringComparer.Ordinal);
            foreach (var rule in rules)
                if (!string.IsNullOrEmpty(rule?.Id)) next[rule.Id] = rule;

            bool changed = _lessonRules == null || _lessonRules.Count != next.Count;
            if (!changed)
                foreach (var (id, rule) in next)
                {
                    if (_lessonRules.TryGetValue(id, out var previous) && Equivalent(rule, previous)) continue;
                    changed = true;
                    break;
                }
            _lessonRules = next;
            return changed;
        }

        private static bool Equivalent(LessonRule rule, LessonRule previous)
        {
            if (rule.Published != previous.Published || rule.Name != previous.Name ||
                rule.Difficulty != previous.Difficulty || rule.TimeLimit != previous.TimeLimit ||
                EffectiveSortOrder(rule) != EffectiveSortOrder(previous) || rule.HintsAllowed != previous.HintsAllowed)
                return false;

            for (int level = 0; level < 3; level++)
                if (GetDifficultyTimeLimitOverride(rule, level) != GetDifficultyTimeLimitOverride(previous, level))
                    return false;
            return (rule.StarThresholds ?? Array.Empty<int>()).SequenceEqual(previous.StarThresholds ?? Array.Empty<int>()) &&
                (rule.Prerequisites ?? Array.Empty<string>()).SequenceEqual(previous.Prerequisites ?? Array.Empty<string>());
        }

        internal string LessonName(string id, string fallback) =>
            !string.IsNullOrWhiteSpace(id) && _lessonRules?.GetValueOrDefault(id)?.Name is string name && name.Length > 0 ? name : fallback;

        internal int LessonDifficulty(string id, int fallback) => _lessonRules?.GetValueOrDefault(id)?.Difficulty switch
        {
            "Easy" => 0,
            "Medium" => 1,
            "Hard" => 2,
            _ => fallback
        };

        internal int LessonTimeLimit(string id, int fallback, int difficulty = -1)
        {
            var rule = _lessonRules?.GetValueOrDefault(id);
            int? limit = GetDifficultyTimeLimitOverride(rule, difficulty) ?? rule?.TimeLimit;
            return limit is >= 10 and <= 86400 ? limit.Value : fallback;
        }

        private static int? GetDifficultyTimeLimitOverride(LessonRule rule, int difficulty)
        {
            string key = difficulty switch { 0 => "easy", 1 => "medium", 2 => "hard", _ => null };
            return key != null && rule?.TimeLimitsByDifficulty?.TryGetValue(key, out int limit) == true &&
                limit is >= 10 and <= 86400 ? limit : null;
        }

        private static string EffectiveSortOrder(LessonRule rule) => rule?.SortOrder ?? "random";

        internal string LessonSortOrder(string id) => EffectiveSortOrder(_lessonRules?.GetValueOrDefault(id));

        internal bool LessonHintsAllowed(string id) => _lessonRules?.GetValueOrDefault(id)?.HintsAllowed ?? true;

        internal int[] LessonStarThresholds(string id) =>
            _lessonRules?.GetValueOrDefault(id)?.StarThresholds is { Length: 3 } points &&
            points[0] > 0 && points[0] < points[1] && points[1] < points[2] ? (int[])points.Clone() : null;

        internal bool LessonPublished(string id) => _lessonRules == null || _lessonRules.GetValueOrDefault(id)?.Published == true;

        internal string[] Prerequisites(string id) => _lessonRules?.GetValueOrDefault(id)?.Prerequisites;
    }
}

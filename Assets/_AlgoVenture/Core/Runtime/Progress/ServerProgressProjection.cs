using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    internal static class ServerProgressProjection
    {
        internal static ProgressSnapshot Completions(ProgressSnapshot current,
            IEnumerable<string> lessonIds, IEnumerable<int> linkedConstructionStages,
            IEnumerable<int> linkedTraversalStages, IEnumerable<int> linkedSearchStages,
            IEnumerable<int> linkedInsertionStages, IEnumerable<int> linkedDeletionStages,
            IEnumerable<int> linkedReversalStages, IEnumerable<string> bubbleDifficulties)
        {
            var completed = new List<string>(lessonIds);
            completed.Sort(StringComparer.Ordinal);
            var next = current.Copy();
            next.completedLessonIds = completed;
            next.linkedConstructionStages = ServerStages("linked-list", linkedConstructionStages, next.linkedConstructionStages);
            next.linkedTraversalStages = ServerStages(LinkedTraversal.LessonId, linkedTraversalStages, next.linkedTraversalStages);
            next.linkedSearchStages = ServerStages(LinkedTraversal.SearchLessonId, linkedSearchStages, next.linkedSearchStages);
            next.linkedInsertionStages = ServerStages(LinkedInsertion.LessonId, linkedInsertionStages, next.linkedInsertionStages);
            next.linkedDeletionStages = ServerStages(LinkedInsertion.DeletionLessonId, linkedDeletionStages, next.linkedDeletionStages);
            next.linkedReversalStages = ServerStages(LinkedReversal.LessonId, linkedReversalStages, next.linkedReversalStages);
            // Máy chủ cũ chỉ trả trạng thái hoàn thành bài Bubble, vốn tương ứng với mức Hard.
            if (bubbleDifficulties == null)
                next.bubbleLevels = (next.bubbleLevels & 3) | (completed.Contains("bubble") ? 4 : 0);
            else
            {
                next.bubbleLevels = (next.bubbleLevels & 3) | DifficultyMask(bubbleDifficulties);
            }
            next.selectionLevels = (next.selectionLevels & 3) | (completed.Contains("selection") ? 4 : 0);
            next.insertionLevels = (next.insertionLevels & 3) | (completed.Contains("insertion") ? 4 : 0);
            next.mergeLevels = (next.mergeLevels & 3) | (completed.Contains("merge") ? 4 : 0);
            next.quickLevels = (next.quickLevels & 3) | (completed.Contains("quick") ? 4 : 0);
            if (next.bubbleLevels == current.bubbleLevels &&
                next.selectionLevels == current.selectionLevels &&
                next.insertionLevels == current.insertionLevels &&
                next.mergeLevels == current.mergeLevels &&
                next.quickLevels == current.quickLevels &&
                next.linkedConstructionStages == current.linkedConstructionStages &&
                next.linkedTraversalStages == current.linkedTraversalStages &&
                next.linkedSearchStages == current.linkedSearchStages &&
                next.linkedInsertionStages == current.linkedInsertionStages &&
                next.linkedDeletionStages == current.linkedDeletionStages &&
                next.linkedReversalStages == current.linkedReversalStages &&
                current.completedLessonIds.Count == completed.Count &&
                current.completedLessonIds.TrueForAll(completed.Contains)) return null;
            return next;

            int ServerStages(string id, IEnumerable<int> stages, int previous)
            {
                if (completed.Contains(id)) return 7;
                if (stages == null) return previous;
                int mask = 0;
                foreach (int stage in stages)
                    if (stage is >= 1 and <= 3) mask |= 1 << (stage - 1);
                return mask;
            }
        }

        internal static ProgressSnapshot MixedLevels(ProgressSnapshot current,
            IReadOnlyDictionary<string, string[]> difficulties)
        {
            // Backend cũ có thể không trả mô hình dữ liệu này. Khi đó, giữ trạng thái cục bộ được xác minh gần nhất.
            if (difficulties == null) return null;
            var stack = MixedLevelMask(difficulties, "stack-mixed");
            var queue = MixedLevelMask(difficulties, "queue-mixed");
            if (current.mixedStackLevels == stack && current.mixedQueueLevels == queue) return null;
            var next = current.Copy();
            next.mixedStackLevels = stack;
            next.mixedQueueLevels = queue;
            return next;
        }

        private static int MixedLevelMask(IReadOnlyDictionary<string, string[]> difficulties, string lessonId)
        {
            return difficulties.TryGetValue(lessonId, out var levels) && levels != null ? DifficultyMask(levels) : 0;
        }

        private static int DifficultyMask(IEnumerable<string> levels)
        {
            int mask = 0;
            foreach (string level in levels) mask |= level switch { "easy" => 1, "medium" => 2, "hard" => 4, _ => 0 };
            return mask;
        }
    }
}

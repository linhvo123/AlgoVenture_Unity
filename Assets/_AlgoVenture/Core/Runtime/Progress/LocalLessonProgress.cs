using System;

namespace AlgoVenture.Core
{
    internal readonly struct LocalLessonProgress
    {
        private readonly ProgressSnapshot _snapshot;
        private readonly MapProgressState _map;

        internal LocalLessonProgress(ProgressSnapshot snapshot, MapProgressState map)
        {
            _snapshot = snapshot;
            _map = map;
        }

        internal int NextSelectionLevel => NextSortLevel(_snapshot.selectionLevels);
        internal int NextInsertionLevel => NextSortLevel(_snapshot.insertionLevels);
        internal int NextMergeLevel => NextSortLevel(_snapshot.mergeLevels);
        internal int NextQuickLevel => NextSortLevel(_snapshot.quickLevels);

        private static int NextSortLevel(int levels)
        {
            for (int level = 0; level <= 2; level++)
                if (!IsLevelCompleted(levels, level)) return level;
            return 0;
        }

        internal bool IsCompleted(string lessonId) => _snapshot.completedLessonIds.Contains(lessonId);

        internal bool IsBubbleLevelCompleted(int level) => IsLevelCompleted(_snapshot.bubbleLevels, level);
        internal bool IsSelectionLevelCompleted(int level) => IsLevelCompleted(_snapshot.selectionLevels, level);
        internal bool IsInsertionLevelCompleted(int level) => IsLevelCompleted(_snapshot.insertionLevels, level);
        internal bool IsMergeLevelCompleted(int level) => IsLevelCompleted(_snapshot.mergeLevels, level);
        internal bool IsQuickLevelCompleted(int level) => IsLevelCompleted(_snapshot.quickLevels, level);

        private static bool IsLevelCompleted(int levels, int level) => (levels & LevelBit(level)) != 0;

        private static int LevelBit(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return 1 << level;
        }

        internal ProgressSnapshot CompleteSortLevel(string lesson, int level, bool guest)
        {
            int bit = LevelBit(level);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            int previous = SortLevels(_snapshot, lesson);
            int levels = previous | bit;
            bool markLesson = level == 2 && !IsCompleted(lesson);
            string day = level == 2 ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            if (levels == previous && !markLesson && !recordDay) return null;

            var next = _snapshot.Copy();
            SortLevels(next, lesson) = levels;
            if (markLesson) next.completedLessonIds.Add(lesson);
            if (recordDay) next.guestPracticeDays.Add(day);
            return next;
        }

        private static ref int SortLevels(ProgressSnapshot snapshot, string lesson)
        {
            switch (lesson)
            {
                case "selection": return ref snapshot.selectionLevels;
                case "insertion": return ref snapshot.insertionLevels;
                case "merge": return ref snapshot.mergeLevels;
                case "quick": return ref snapshot.quickLevels;
                default: throw new ArgumentOutOfRangeException(nameof(lesson));
            }
        }

        internal int NextSearchLevel(SearchKind kind) => !IsSearchLevelCompleted(kind, 0) ? 0 :
            !IsSearchLevelCompleted(kind, 1) ? 1 : !IsSearchLevelCompleted(kind, 2) ? 2 : 0;

        internal bool IsSearchLevelCompleted(SearchKind kind, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return level == 2 ? IsCompleted(kind == SearchKind.Linear ? "linear" : "binary")
                : (_snapshot.searchLevels & (1 << ((int)kind * 2 + level))) != 0;
        }

        internal ProgressSnapshot CompleteSearchLevel(SearchKind kind, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2)
            {
                if (!guest) throw new InvalidOperationException("Account completion requires server confirmation.");
                return GuestProfileProgress.CompleteLesson(_snapshot,
                    kind == SearchKind.Linear ? "linear" : "binary", true, out _);
            }
            if (IsSearchLevelCompleted(kind, level)) return null;
            var next = _snapshot.Copy();
            next.searchLevels |= 1 << ((int)kind * 2 + level);
            return next;
        }

        internal bool IsLinkedStageCompleted(string lessonId, int stage)
        {
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            int stages = lessonId switch
            {
                "linked-list" => _snapshot.linkedConstructionStages,
                LinkedTraversal.LessonId => _snapshot.linkedTraversalStages,
                LinkedTraversal.SearchLessonId => _snapshot.linkedSearchStages,
                LinkedInsertion.LessonId => _snapshot.linkedInsertionStages,
                LinkedInsertion.DeletionLessonId => _snapshot.linkedDeletionStages,
                LinkedReversal.LessonId => _snapshot.linkedReversalStages,
                _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
            };
            return IsCompleted(lessonId) || (stages & (1 << (stage - 1))) != 0;
        }

        internal int NextLinkedStage(string lessonId)
        {
            for (int stage = 1; stage <= 3; stage++)
                if (!IsLinkedStageCompleted(lessonId, stage)) return stage;
            return 1;
        }

        internal ProgressSnapshot CompleteGuestLinkedStage(string lessonId, int stage)
        {
            if (IsLinkedStageCompleted(lessonId, stage)) return null;
            if (stage > 1 && !IsLinkedStageCompleted(lessonId, stage - 1))
                throw new InvalidOperationException("The previous stage must be complete.");
            var next = _snapshot.Copy();
            int bit = 1 << (stage - 1);
            int stages = lessonId switch
            {
                LinkedTraversal.LessonId => next.linkedTraversalStages |= bit,
                LinkedTraversal.SearchLessonId => next.linkedSearchStages |= bit,
                LinkedInsertion.LessonId => next.linkedInsertionStages |= bit,
                LinkedInsertion.DeletionLessonId => next.linkedDeletionStages |= bit,
                LinkedReversal.LessonId => next.linkedReversalStages |= bit,
                _ => next.linkedConstructionStages |= bit
            };
            if (stages == 7)
            {
                next.completedLessonIds.Add(lessonId);
                string day = PlayerProfile.DayKey(VietnamTime.Today);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            return next;
        }

        internal bool IsCollectionLevelCompleted(CollectionOperation lesson, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            return level == 2 ? IsCompleted(id) : (CollectionLevels(lesson) & CollectionLevelBit(lesson, level)) != 0;
        }

        internal int NextCollectionLevel(CollectionOperation lesson) => !IsCollectionLevelCompleted(lesson, 0) ? 0 :
            !IsCollectionLevelCompleted(lesson, 1) ? 1 : !IsCollectionLevelCompleted(lesson, 2) ? 2 : 0;

        internal ProgressSnapshot CompleteCollectionLevel(CollectionOperation lesson, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            var next = _snapshot.Copy();
            if (level < 2)
            {
                int previous = CollectionLevels(lesson);
                int updated = previous | CollectionLevelBit(lesson, level);
                if (previous == updated) return null;
                if (CollectionExercise.IsQueue(lesson)) next.queueLevels = updated;
                else next.stackLevels = updated;
            }
            else
            {
                string day = PlayerProfile.DayKey(VietnamTime.Today);
                if (!IsCompleted(id)) next.completedLessonIds.Add(id);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
                if (next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                    next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return null;
            }
            return next;
        }

        internal bool IsMixedCollectionLevelCompleted(string lessonId, int level)
        {
            if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
            int completed = lessonId switch
            {
                "stack-mixed" => _snapshot.mixedStackLevels,
                "queue-mixed" => _snapshot.mixedQueueLevels,
                _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
            };
            // Hồ sơ cũ có thể ghi nhận bài đã hoàn thành mà không có xác nhận riêng cho mức Hard.
            return level == 0 && _map.HasPassedMapEasy(lessonId) || (completed & (1 << level)) != 0 ||
                (completed & 4) == 0 && IsCompleted(lessonId);
        }

        internal int NextMixedCollectionLevel(string lessonId, int minimum)
        {
            if (minimum is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(minimum));
            for (int level = minimum; level <= 2; level++)
                if (!IsMixedCollectionLevelCompleted(lessonId, level)) return level;
            return minimum;
        }

        private int CollectionLevels(CollectionOperation lesson) =>
            CollectionExercise.IsQueue(lesson) ? _snapshot.queueLevels : _snapshot.stackLevels;

        private static int CollectionLevelBit(CollectionOperation lesson, int level) =>
            1 << (((int)lesson % 3) * 2 + level);

        internal bool IsGraphLevelCompleted(GraphLessonKind lesson, int level)
        {
            if (lesson == GraphLessonKind.Basics)
            {
                bool completed = IsCompleted(GraphLessonData.LessonId(lesson));
                bool won = (_snapshot.graphLevels & GraphLevelBit(lesson, level)) != 0;
                // Các phiên bản cũ ghi nhận hoàn thành bài sau bàn đầu tiên của phiên bản gốc.
                return level == 0 ? won || completed : level == 1 ? won : won && completed;
            }
            if (level == 2) return IsCompleted(GraphLessonData.LessonId(lesson));
            return (_snapshot.graphLevels & GraphLevelBit(lesson, level)) != 0;
        }

        internal int NextGraphLevel(GraphLessonKind lesson) =>
            !IsGraphLevelCompleted(lesson, 0) ? 0 : !IsGraphLevelCompleted(lesson, 1) ? 1 :
            !IsGraphLevelCompleted(lesson, 2) ? 2 : 0;

        internal ProgressSnapshot CompleteGraphPractice(GraphLessonKind lesson, int level)
        {
            int nextLevels = _snapshot.graphLevels | GraphLevelBit(lesson, level);
            if (nextLevels == _snapshot.graphLevels) return null;
            var next = _snapshot.Copy();
            next.graphLevels = nextLevels;
            return next;
        }

        private static int GraphLevelBit(GraphLessonKind lesson, int level)
        {
            if (lesson == GraphLessonKind.Basics)
            {
                if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
                return 1 << (6 + level);
            }
            if (lesson < GraphLessonKind.Bfs || lesson > GraphLessonKind.Dijkstra) throw new ArgumentOutOfRangeException(nameof(lesson));
            if (level < 0 || level > 1) throw new ArgumentOutOfRangeException(nameof(level));
            return 1 << (((int)lesson - 1) * 2 + level);
        }

        internal bool HasMixedLevelBit(string lesson, int level)
        {
            int mask = lesson == "stack-mixed" ? _snapshot.mixedStackLevels : _snapshot.mixedQueueLevels;
            return (mask & (1 << level)) != 0;
        }
    }
}

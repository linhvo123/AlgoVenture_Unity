using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    [Serializable]
    public sealed class ProgressSnapshot
    {
        public const int CurrentVersion = 1;
        public int schemaVersion = CurrentVersion;
        public string guestName = "";
        public string guestAvatarImage = "";
        public List<string> guestPracticeDays = new List<string>();
        public bool soundEnabled = true;
        public int bubbleLevels;
        public int selectionLevels;
        public int insertionLevels;
        public int mergeLevels;
        public int quickLevels;
        // Two local difficulty bits per operation. Hard is stored as a lesson completion.
        public int stackLevels;
        public int queueLevels;
        public int graphLevels;
        public List<string> completedLessonIds = new List<string>();

        public ProgressSnapshot Copy() => new ProgressSnapshot
        {
            schemaVersion = schemaVersion,
            guestName = guestName,
            guestAvatarImage = guestAvatarImage ?? "",
            guestPracticeDays = new List<string>(guestPracticeDays ?? new List<string>()),
            soundEnabled = soundEnabled,
            bubbleLevels = bubbleLevels,
            selectionLevels = selectionLevels,
            insertionLevels = insertionLevels,
            mergeLevels = mergeLevels,
            quickLevels = quickLevels,
            stackLevels = stackLevels,
            queueLevels = queueLevels,
            graphLevels = graphLevels,
            completedLessonIds = new List<string>(completedLessonIds ?? new List<string>())
        };

        public void Validate()
        {
            if (schemaVersion != CurrentVersion)
                throw new NotSupportedException($"Unsupported progress schema: {schemaVersion}. Expected {CurrentVersion}.");
            if (guestName == null || guestName.Length > 24 || completedLessonIds == null ||
                bubbleLevels < 0 || bubbleLevels > 7 || selectionLevels < 0 || selectionLevels > 7 ||
                insertionLevels < 0 || insertionLevels > 7 || mergeLevels < 0 || mergeLevels > 7 ||
                quickLevels < 0 || quickLevels > 7 || stackLevels < 0 || stackLevels > 63 ||
                queueLevels < 0 || queueLevels > 63 || graphLevels < 0 || graphLevels > 63)
                throw new FormatException("Invalid progress data.");
            if (!PlayerProfile.IsValidAvatar(guestAvatarImage) ||
                (guestPracticeDays != null && !guestPracticeDays.TrueForAll(PlayerProfile.IsPracticeDay)))
                throw new FormatException("Invalid guest profile.");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in completedLessonIds)
                if (string.IsNullOrWhiteSpace(id) || !unique.Add(id)) throw new FormatException("Invalid completed lesson ID.");
        }
    }

    public interface IProgressStore
    {
        ProgressSnapshot Load();
        void Save(ProgressSnapshot snapshot);
    }

    public sealed class ProgressService
    {
        private readonly IProgressStore _store;
        private ProgressSnapshot _snapshot;
        public string GuestName => _snapshot.guestName;
        public PlayerProfile GuestProfile => new PlayerProfile(
            _snapshot.guestName, "fox", _snapshot.guestAvatarImage, _snapshot.guestPracticeDays);
        public bool SoundEnabled => _snapshot.soundEnabled;
        public int CompletedCount => _snapshot.completedLessonIds.Count;
        public int NextBubbleLevel => !IsBubbleLevelCompleted(0) ? 0 : !IsBubbleLevelCompleted(1) ? 1 : 2;
        public int NextSelectionLevel => !IsSelectionLevelCompleted(0) ? 0 : !IsSelectionLevelCompleted(1) ? 1 :
            !IsSelectionLevelCompleted(2) ? 2 : 0;
        public int NextInsertionLevel => !IsInsertionLevelCompleted(0) ? 0 : !IsInsertionLevelCompleted(1) ?
            1 : !IsInsertionLevelCompleted(2) ? 2 : 0;
        public int NextMergeLevel => !IsMergeLevelCompleted(0) ? 0 : !IsMergeLevelCompleted(1) ? 1 :
            !IsMergeLevelCompleted(2) ? 2 : 0;
        public int NextQuickLevel => !IsQuickLevelCompleted(0) ? 0 : !IsQuickLevelCompleted(1) ? 1 :
            !IsQuickLevelCompleted(2) ? 2 : 0;
        public event Action Changed;

        public ProgressService(IProgressStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _snapshot = store.Load() ?? throw new FormatException("Progress store returned no snapshot.");
            _snapshot.Validate();
            _snapshot = _snapshot.Copy();
        }

        public bool IsCompleted(string lessonId) => _snapshot.completedLessonIds.Contains(lessonId);

        public bool IsBubbleLevelCompleted(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return (_snapshot.bubbleLevels & (1 << level)) != 0;
        }

        public bool IsSelectionLevelCompleted(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return (_snapshot.selectionLevels & (1 << level)) != 0;
        }

        public bool IsInsertionLevelCompleted(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return (_snapshot.insertionLevels & (1 << level)) != 0;
        }

        public bool IsMergeLevelCompleted(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return (_snapshot.mergeLevels & (1 << level)) != 0;
        }

        public bool IsQuickLevelCompleted(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return (_snapshot.quickLevels & (1 << level)) != 0;
        }

        public bool IsCollectionLevelCompleted(CollectionOperation lesson, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            return level == 2 ? IsCompleted(id) : (CollectionLevels(lesson) & CollectionLevelBit(lesson, level)) != 0;
        }

        public int NextCollectionLevel(CollectionOperation lesson) => !IsCollectionLevelCompleted(lesson, 0) ? 0 :
            !IsCollectionLevelCompleted(lesson, 1) ? 1 : !IsCollectionLevelCompleted(lesson, 2) ? 2 : 0;

        public void CompleteCollectionLevel(CollectionOperation lesson, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            var next = _snapshot.Copy();
            if (level < 2)
            {
                int previous = CollectionLevels(lesson);
                int updated = previous | CollectionLevelBit(lesson, level);
                if (previous == updated) return;
                if (CollectionExercise.IsQueue(lesson)) next.queueLevels = updated;
                else next.stackLevels = updated;
            }
            else
            {
                string day = PlayerProfile.DayKey(DateTime.Now);
                if (!IsCompleted(id)) next.completedLessonIds.Add(id);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
                if (next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                    next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            }
            Commit(next);
        }

        private int CollectionLevels(CollectionOperation lesson) =>
            CollectionExercise.IsQueue(lesson) ? _snapshot.queueLevels : _snapshot.stackLevels;

        private static int CollectionLevelBit(CollectionOperation lesson, int level) =>
            1 << (((int)lesson % 3) * 2 + level);

        public bool IsGraphLevelCompleted(GraphLessonKind lesson, int level)
        {
            if (level == 2 || lesson == GraphLessonKind.Basics) return IsCompleted(GraphLessonData.LessonId(lesson));
            return (_snapshot.graphLevels & GraphLevelBit(lesson, level)) != 0;
        }

        public int NextGraphLevel(GraphLessonKind lesson) => lesson == GraphLessonKind.Basics ? 0 :
            !IsGraphLevelCompleted(lesson, 0) ? 0 : !IsGraphLevelCompleted(lesson, 1) ? 1 :
            !IsGraphLevelCompleted(lesson, 2) ? 2 : 0;

        public void CompleteGraphPractice(GraphLessonKind lesson, int level)
        {
            int nextLevels = _snapshot.graphLevels | GraphLevelBit(lesson, level);
            if (nextLevels == _snapshot.graphLevels) return;
            var next = _snapshot.Copy();
            next.graphLevels = nextLevels;
            Commit(next);
        }

        private static int GraphLevelBit(GraphLessonKind lesson, int level)
        {
            if (lesson < GraphLessonKind.Bfs || lesson > GraphLessonKind.Dijkstra) throw new ArgumentOutOfRangeException(nameof(lesson));
            if (level < 0 || level > 1) throw new ArgumentOutOfRangeException(nameof(level));
            return 1 << (((int)lesson - 1) * 2 + level);
        }

        public bool CanPlay(IEnumerable<string> prerequisites)
        {
            if (prerequisites == null) throw new ArgumentNullException(nameof(prerequisites));
            foreach (string id in prerequisites) if (!IsCompleted(id)) return false;
            return true;
        }

        public void SetGuestName(string name) => SetGuestProfile(name, _snapshot.guestAvatarImage);

        public void SetGuestProfile(string name, string avatarImage)
        {
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (!PlayerProfile.IsValidAvatar(avatarImage)) throw new ArgumentException("Ảnh đại diện không hợp lệ.", nameof(avatarImage));
            name = name.Trim();
            avatarImage ??= "";
            if (GuestName == name && _snapshot.guestAvatarImage == avatarImage) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.guestName = name;
            next.guestAvatarImage = avatarImage;
            Commit(next);
        }

        // Call only after a real lesson win has been accepted by the game rules.
        public bool CompleteLesson(string lessonId, bool recordGuestPractice = false)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("Lesson ID is required.", nameof(lessonId));
            bool completed = IsCompleted(lessonId);
            string day = recordGuestPractice ? PlayerProfile.DayKey(DateTime.Now) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            if (completed && !recordDay) return false;
            ProgressSnapshot next = _snapshot.Copy();
            if (!completed) next.completedLessonIds.Add(lessonId);
            if (recordDay) next.guestPracticeDays.Add(day);
            Commit(next);
            return !completed;
        }

        public void SetSoundEnabled(bool enabled)
        {
            if (SoundEnabled == enabled) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.soundEnabled = enabled;
            Commit(next);
        }

        public void CompleteBubbleLevel(int level, bool recordGuestPractice = true)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            int completed = _snapshot.bubbleLevels | (1 << level);
            bool markLesson = level == 2 && !IsCompleted("bubble");
            string day = recordGuestPractice && level == 2 ? PlayerProfile.DayKey(DateTime.Now) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            if (completed == _snapshot.bubbleLevels && !markLesson && !recordDay) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.bubbleLevels = completed;
            if (markLesson) next.completedLessonIds.Add("bubble");
            if (recordDay) next.guestPracticeDays.Add(day);
            Commit(next);
        }

        public void ApplyServerCompletions(IEnumerable<string> lessonIds)
        {
            var completed = new List<string>(lessonIds);
            completed.Sort(StringComparer.Ordinal);
            var next = _snapshot.Copy();
            next.completedLessonIds = completed;
            // The server stores the lesson completion, while the first two difficulties are device-local.
            next.bubbleLevels = (next.bubbleLevels & 3) | (completed.Contains("bubble") ? 4 : 0);
            next.selectionLevels = (next.selectionLevels & 3) | (completed.Contains("selection") ? 4 : 0);
            next.insertionLevels = (next.insertionLevels & 3) | (completed.Contains("insertion") ? 4 : 0);
            next.mergeLevels = (next.mergeLevels & 3) | (completed.Contains("merge") ? 4 : 0);
            next.quickLevels = (next.quickLevels & 3) | (completed.Contains("quick") ? 4 : 0);
            if (next.bubbleLevels == _snapshot.bubbleLevels &&
                next.selectionLevels == _snapshot.selectionLevels &&
                next.insertionLevels == _snapshot.insertionLevels &&
                next.mergeLevels == _snapshot.mergeLevels &&
                next.quickLevels == _snapshot.quickLevels &&
                _snapshot.completedLessonIds.Count == completed.Count &&
                _snapshot.completedLessonIds.TrueForAll(completed.Contains)) return;
            Commit(next);
        }

        public void CompleteSelectionLevel(int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");
            var next = _snapshot.Copy();
            next.selectionLevels |= 1 << level;
            if (level == 2)
            {
                if (!IsCompleted("selection")) next.completedLessonIds.Add("selection");
                string day = PlayerProfile.DayKey(DateTime.Now);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            if (next.selectionLevels == _snapshot.selectionLevels &&
                next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            Commit(next);
        }

        public void CompleteInsertionLevel(int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");
            var next = _snapshot.Copy();
            next.insertionLevels |= 1 << level;
            if (level == 2)
            {
                if (!IsCompleted("insertion")) next.completedLessonIds.Add("insertion");
                string day = PlayerProfile.DayKey(DateTime.Now);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            if (next.insertionLevels == _snapshot.insertionLevels &&
                next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            Commit(next);
        }

        public void CompleteMergeLevel(int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");
            var next = _snapshot.Copy();
            next.mergeLevels |= 1 << level;
            if (level == 2)
            {
                if (!IsCompleted("merge")) next.completedLessonIds.Add("merge");
                string day = PlayerProfile.DayKey(DateTime.Now);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            if (next.mergeLevels == _snapshot.mergeLevels &&
                next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            Commit(next);
        }

        public void CompleteQuickLevel(int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");
            var next = _snapshot.Copy();
            next.quickLevels |= 1 << level;
            if (level == 2)
            {
                if (!IsCompleted("quick")) next.completedLessonIds.Add("quick");
                string day = PlayerProfile.DayKey(DateTime.Now);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            if (next.quickLevels == _snapshot.quickLevels &&
                next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            Commit(next);
        }

        private void Commit(ProgressSnapshot next)
        {
            next.Validate();
            _store.Save(next.Copy()); // Persist first: a disk failure must not commit an in-memory win.
            _snapshot = next;
            Changed?.Invoke();
        }
    }
}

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
        public bool soundEnabled = true;
        public List<string> completedLessonIds = new List<string>();

        public ProgressSnapshot Copy() => new ProgressSnapshot
        {
            schemaVersion = schemaVersion,
            guestName = guestName,
            soundEnabled = soundEnabled,
            completedLessonIds = new List<string>(completedLessonIds ?? new List<string>())
        };

        public void Validate()
        {
            if (schemaVersion != CurrentVersion)
                throw new NotSupportedException($"Unsupported progress schema: {schemaVersion}. Expected {CurrentVersion}.");
            if (guestName == null || guestName.Length > 24 || completedLessonIds == null)
                throw new FormatException("Invalid progress data.");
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
        public bool SoundEnabled => _snapshot.soundEnabled;
        public int CompletedCount => _snapshot.completedLessonIds.Count;
        public event Action Changed;

        public ProgressService(IProgressStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _snapshot = store.Load() ?? throw new FormatException("Progress store returned no snapshot.");
            _snapshot.Validate();
            _snapshot = _snapshot.Copy();
        }

        public bool IsCompleted(string lessonId) => _snapshot.completedLessonIds.Contains(lessonId);

        public bool CanPlay(IEnumerable<string> prerequisites)
        {
            if (prerequisites == null) throw new ArgumentNullException(nameof(prerequisites));
            foreach (string id in prerequisites) if (!IsCompleted(id)) return false;
            return true;
        }

        public void SetGuestName(string name)
        {
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (GuestName == name.Trim()) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.guestName = name.Trim();
            Commit(next);
        }

        // Call only after a real lesson win has been accepted by the game rules.
        public bool CompleteLesson(string lessonId)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("Lesson ID is required.", nameof(lessonId));
            if (IsCompleted(lessonId)) return false;
            ProgressSnapshot next = _snapshot.Copy();
            next.completedLessonIds.Add(lessonId);
            Commit(next);
            return true;
        }

        public void SetSoundEnabled(bool enabled)
        {
            if (SoundEnabled == enabled) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.soundEnabled = enabled;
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

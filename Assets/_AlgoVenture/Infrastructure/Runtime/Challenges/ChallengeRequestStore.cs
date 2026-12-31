using System;
using System.Collections.Generic;
using System.Globalization;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.ProgressSync;
using System.IO;
using AlgoVenture.Infrastructure.Classrooms;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class ChallengeRequestStore
    {
        // Multiple clients can reopen the same account directory. Never hold this lock across HTTP.
        private static readonly object FileGate = new();
        private readonly Func<string> _directory;

        private readonly ClassroomDevice _device;
        private readonly Dictionary<Guid, PendingRequest> _active = new();

        // Keep the idempotency key until the terminal event is durable. The next process can request
        // the same challenge and combine its authoritative elapsed time with the saved actions.
        internal void Accept(PendingRequest pending, Guid attempt)
        {
            if (_device != null && pending.IsAssigned) _active[attempt] = pending;
            else pending.Retire();
        }

        internal void Clear() => _active.Clear();

        // Retire only this board's request key. Preserve the journal and any newer retry on disk.
        internal void RetireSupersededBoard(Guid id)
        {
            if (!_active.TryGetValue(id, out var request)) return;
            request.Retire();
            _active.Remove(id);
        }

        internal void Finish(Guid id, string kind)
        {
            if (!ClassroomReplay.Terminal(kind) || !_active.TryGetValue(id, out var request)) return;
            request.Retire();
            File.Delete(AttemptJournal.ResumePath(_directory(), id));
            _active.Remove(id);
        }

        internal string ReadAttempt(Guid id, bool bubble)
        {
            if (!_active.ContainsKey(id)) return null;
            string path = Path.Combine(_directory(), id + (bubble ? ".pending.json" : ".gameplay.pending.json"));
            if (!File.Exists(path)) path = AttemptJournal.ResumePath(_directory(), id);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        internal ChallengeRequestStore(Func<string> directory, ClassroomDevice device = null)
        {
            _directory = directory;
            _device = device;
        }

        internal int StageFor(string assignmentId, string lessonId, int fallback) =>
            _device?.StageFor(assignmentId, lessonId, fallback) ?? fallback;

        internal string PendingPathFor(string assignmentId, string lessonId, int stage) =>
            PathFor(assignmentId, lessonId, StageFor(assignmentId, lessonId, stage));

        internal string PathFor(string assignmentId, string lessonId, int stage = 1)
        {
            if (string.IsNullOrEmpty(assignmentId)) return null;
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            string key = Uri.EscapeDataString(lessonId) + "-" + Uri.EscapeDataString(assignmentId);
            if (stage > 1) key += "-" + stage.ToString(CultureInfo.InvariantCulture);
            return Path.Combine(_directory(), key + ".request");
        }

        public bool HasPendingBubbleChallenge(string assignmentId) => HasPendingLessonChallenge(assignmentId, "bubble");

        public bool HasPendingLessonChallenge(string assignmentId, string lessonId, int stage = 1) =>
            _directory() != null && !string.IsNullOrEmpty(lessonId) && File.Exists(PathFor(assignmentId, lessonId, stage));

        internal readonly struct PendingRequest
        {
            private readonly string _path;
            internal Guid Id { get; }
            internal bool IsAssigned => _path != null;

            internal PendingRequest(string path)
            {
                _path = path;
                Id = path == null ? Guid.Empty : GetOrCreate(path);
            }

            internal void Retire()
            {
                if (!IsAssigned) return;
                lock (FileGate)
                {
                    // Another attempt can reuse the path while this response is in flight.
                    if (File.Exists(_path) && Guid.TryParse(File.ReadAllText(_path), out var current) && current == Id)
                        File.Delete(_path);
                }
            }
        }

        internal static Guid GetOrCreate(string path)
        {
            lock (FileGate) return GetOrCreateLocked(path);
        }

        private static Guid GetOrCreateLocked(string path)
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
                try
                {
                    var id = Guid.NewGuid();
                    File.WriteAllText(temporary, id.ToString("D"));
                    try { File.Move(temporary, path); return id; }
                    catch (IOException) when (File.Exists(path)) { } // Một lượt khởi chạy đồng thời đã lưu khóa trước.
                }
                finally { File.Delete(temporary); }
            }
            return Guid.Parse(File.ReadAllText(path));
        }
    }
}

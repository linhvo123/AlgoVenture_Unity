using System;
using System.Globalization;
using System.IO;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class ChallengeRequestStore
    {
        private readonly Func<string> _directory;

        internal ChallengeRequestStore(Func<string> directory) => _directory = directory;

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

        internal static void Retire(string path)
        {
            if (path != null) File.Delete(path);
        }

        internal static Guid GetOrCreate(string path)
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

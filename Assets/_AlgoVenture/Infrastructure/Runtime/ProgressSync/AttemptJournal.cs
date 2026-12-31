using System;
using System.IO;
using System.Text;
using AlgoVenture.Core;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class AttemptJournal
    {
        // Một lượt đang chơi. Nếu luân phiên nhiều lượt, lượt kế tiếp sẽ ghi lại bản đầy đủ.
        private (string Path, string EventId, long Length) _gameplayTail;
        private const char RecordSeparator = '\u001e';
        private const string EntryBoundary = "\n,";
        private const string ArrayEnd = "]}}";
        private const string JournalEnd = "\n" + ArrayEnd;

        internal void Reset() => _gameplayTail = default;

        internal void Remember(string path, string eventId, long length) => _gameplayTail = (path, eventId, length);

        internal bool TryAppend(string path, string eventId, string previousId, object entry)
        {
            var tail = _gameplayTail;
            _gameplayTail = default;
            if (tail.Path == path && !string.IsNullOrEmpty(previousId) && previousId == tail.EventId && File.Exists(path))
            {
                try
                {
                    // Both Log and Events serialize last. Replace only the three closing bytes.
                    // Older clients can deserialize every committed checkpoint as ordinary JSON.
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    if (stream.Length == tail.Length && stream.Length >= ArrayEnd.Length &&
                        stream.Seek(-ArrayEnd.Length, SeekOrigin.End) >= 0 &&
                        stream.ReadByte() == ']' && stream.ReadByte() == '}' && stream.ReadByte() == '}')
                    {
                        var bytes = Encoding.UTF8.GetBytes(EntryBoundary + JsonConvert.SerializeObject(entry, Formatting.None, Json) + JournalEnd);
                        stream.Seek(-ArrayEnd.Length, SeekOrigin.End);
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                        _gameplayTail = (path, eventId, stream.Length);
                        return true;
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // Ghi lại toàn bộ qua cơ chế thay thế nguyên tử hoặc giữ bản mới nhất trong RAM.
                }
            }
            return false;
        }

        // Do not change the original string used by FinishUpload to reject stale acknowledgements.
        // A partial write can replace just the first closing byte or stop anywhere after the comma.
        private static string RecoverLog(string payload)
        {
            if (payload.EndsWith(JournalEnd, StringComparison.Ordinal)) return payload;
            if (payload.EndsWith("\n}}", StringComparison.Ordinal))
                return payload.Substring(0, payload.Length - ArrayEnd.Length) + ArrayEnd;
            int boundary = payload.LastIndexOf(EntryBoundary, StringComparison.Ordinal);
            return boundary < 0 ? payload : payload.Substring(0, boundary) + ArrayEnd;
        }

        internal static string ResumePath(string directory, Guid id) => Path.Combine(directory, id + ".classroom.resume");

        // Acknowledged entries no longer belong in the upload queue, but may still be needed after a cold start.
        internal static void RetainCheckpoint(string path, string payload, Guid id)
        {
            if (!File.Exists(path) || File.ReadAllText(path) != payload) return;
            string resume = ResumePath(Path.GetDirectoryName(path), id);
            if (File.Exists(resume)) File.Replace(path, resume, null);
            else File.Move(path, resume);
        }

        internal static BubbleAttempt ReadBubbleAttempt(string payload) =>
            JsonConvert.DeserializeObject<BubbleAttempt>(RecoverLog(payload), Json);

        internal static GameplayAttempt ReadGameplayAttempt(string payload)
        {
            // Retain support for existing record-separated journals.
            int start = payload.IndexOf(RecordSeparator);
            if (start < 0) return JsonConvert.DeserializeObject<GameplayAttempt>(RecoverLog(payload), Json);
            var attempt = JsonConvert.DeserializeObject<GameplayAttempt>(payload.Substring(0, start), Json);
            var events = attempt?.Log?.Events ?? throw new JsonSerializationException("Missing gameplay snapshot.");
            while (start < payload.Length)
            {
                if (payload[start] != RecordSeparator) throw new JsonSerializationException("Invalid gameplay record.");
                int end = payload.IndexOf('\n', start + 1);
                if (end < 0) break; // Mất điện giữa lần ghi cuối. Giữ tất cả sự kiện trước đó.
                var entry = JsonConvert.DeserializeObject<GameplayAttemptEvent>(payload.Substring(start + 1, end - start - 1), Json);
                if (entry?.Kind != "action" || entry.Sequence != events.Count + 1 || string.IsNullOrEmpty(entry.EventId))
                    throw new JsonSerializationException("Invalid gameplay event sequence.");
                events.Add(entry);
                start = end + 1;
            }
            return attempt;
        }
    }
}

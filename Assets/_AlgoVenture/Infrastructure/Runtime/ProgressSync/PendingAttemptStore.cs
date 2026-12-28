using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AlgoVenture.Core;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class PendingAttemptStore
    {
        internal const string SaveFailed = "Chưa lưu được tiến độ trên thiết bị. Game đang thử lại. Hãy kiểm tra dung lượng trống.";
        private readonly Dictionary<string, byte[]> _deferredWrites = new();
        private readonly AttemptJournal _journal = new();
        private readonly string _saveRoot;
        private readonly Action<string> _setStatus;
        internal long Version { get; private set; }

        internal PendingAttemptStore(string saveRoot, Action<string> setStatus)
        {
            _saveRoot = saveRoot;
            _setStatus = setStatus;
        }

        internal IEnumerable<string> Files(AttemptScope scope) =>
            SessionPendingFiles(scope.Directory, _saveRoot, scope.GuestTrialId);

        internal bool HasPendingPracticeEvidence(AttemptScope scope) =>
            UnpublishedWins(scope.Directory).Any() || Files(scope).Concat(DeferredPaths(scope.Directory, scope.GuestTrialId))
                .Any(path => !path.EndsWith(LegacyAdviceSuffix, StringComparison.Ordinal));

        internal bool HasUnpublishedChanges(AttemptScope scope, Guid id) =>
            File.Exists(Path.Combine(scope.Directory, id + WinSuffix)) ||
            _deferredWrites.Count != 0 && DeferredPaths(scope.Directory, scope.GuestTrialId).Any(path => PendingAttemptId(path) == id);

        internal static bool HasPendingLog(string directory, string attempt) =>
            File.Exists(Path.Combine(directory, attempt + ".pending.json")) ||
            File.Exists(Path.Combine(directory, attempt + ".gameplay.pending.json"));

        internal bool IsDeferred(string path) => _deferredWrites.ContainsKey(path);

        internal bool TryGetDeferred(string path, out byte[] bytes) => _deferredWrites.TryGetValue(path, out bytes);

        internal void Defer(string path, byte[] bytes)
        {
            _deferredWrites[path] = bytes;
            _setStatus(SaveFailed);
        }

        internal void ResetJournal() => _journal.Reset();

        internal void SaveBubbleSnapshot(string filename, string directory, BubbleAttempt attempt)
        {
            var events = attempt.Log?.Events ?? throw new ArgumentException("Missing Bubble log.", nameof(attempt));
            var last = events.LastOrDefault();
            WriteLog(filename, directory, attempt, last?.EventId,
                events.Count >= 2 && last?.Kind == "move" && last.Sequence == events.Count ? events[^2]?.EventId : null, last);
        }

        internal void WriteLog(string filename, string directory, object attempt, string eventId, string previousId, object entry)
        {
            string path = Path.Combine(directory, filename);
            if (_journal.TryAppend(path, eventId, previousId, entry))
            {
                Version++;
                return;
            }
            int length = WriteSnapshot(path, attempt).Length;
            _journal.Remember(path, eventId, length);
        }

        internal byte[] WriteSnapshot(string path, object attempt)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(attempt, Json));
            Version++;
            try
            {
                PersistSnapshot(path, bytes);
                return bytes;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                // Chỉ giữ bản mới nhất của từng tệp, kể cả khi màn chơi đã bị đóng.
                Defer(path, bytes);
                throw;
            }
        }

        internal void PersistSnapshot(string path, byte[] bytes)
        {
            // A small claim can fit on disk even if its larger final log did not.
            // Keep both in the retry queue until the terminal evidence is durable.
            if (_deferredWrites.Count > 0 && path.EndsWith(".completion.pending.json", StringComparison.Ordinal) &&
                (_deferredWrites.ContainsKey(Path.Combine(Path.GetDirectoryName(path), PendingAttemptId(path) + ".gameplay.pending.json")) ||
                 _deferredWrites.ContainsKey(Path.Combine(Path.GetDirectoryName(path), PendingAttemptId(path) + WinSuffix))))
                throw new IOException("Terminal gameplay log is not saved yet.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                // Thay thế nguyên tử để không làm hỏng bản chụp trước khi ứng dụng bị gián đoạn.
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                _deferredWrites.Remove(path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal IEnumerable<string> DeferredPaths(string directory, Guid? guestTrialId)
        {
            if (_deferredWrites.Count == 0) return Array.Empty<string>();
            string account = Path.GetFullPath(directory);
            var guest = guestTrialId is Guid trialId ? Path.GetFullPath(GuestDirectory(_saveRoot, trialId)) : null;
            return _deferredWrites.Keys.Where(path =>
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(path));
                return parent == account || guest != null && parent == guest;
            });
        }

        internal void EnsureSnapshot(string path, byte[] bytes)
        {
            // Recovery may have space for just the small claim, not another full log.
            if (File.Exists(path) && new FileInfo(path).Length == bytes.Length &&
                File.ReadAllBytes(path).SequenceEqual(bytes))
                _deferredWrites.Remove(path);
            else
                PersistSnapshot(path, bytes);
        }

        internal static bool FinishUpload(string file, string sent, bool accepted)
        {
            // Phản hồi của bản trước không được xóa hoặc cách ly bản có thêm thao tác.
            if (!File.Exists(file) || File.ReadAllText(file) != sent) return false;
            if (!accepted) Reject(file);
            else
            {
                // Bản đầy đủ đã được chấp nhận nên lỗi của bản cũ không còn chặn xác nhận hoàn thành.
                if (file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
                    foreach (string old in RejectedLogs(Path.GetDirectoryName(file), PendingAttemptId(file).ToString("D"), includeBubble: false))
                        Archive(old, old + ".superseded", "g", ".superseded");
                File.Delete(file);
            }
            return true;
        }
    }
}

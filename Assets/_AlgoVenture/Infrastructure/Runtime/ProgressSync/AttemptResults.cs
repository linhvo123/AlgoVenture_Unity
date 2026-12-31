using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class AttemptResults
    {
        private const string LastResultFile = "last-result.v1";
        private readonly Dictionary<Guid, ServerAttemptResult> _attemptResults = new();
        private readonly HashSet<string> _knownAchievementIds = new(StringComparer.Ordinal);
        private readonly HashSet<Guid> _acceptedAssignmentAttempts = new();
        private readonly PendingAttemptStore _store;
        private readonly ProgressSyncCoordinator _sync;
        private readonly IGameApi _api;
        private readonly Action _notify;
        internal event Action<string> AchievementEarned;

        internal AttemptResults(PendingAttemptStore store, ProgressSyncCoordinator sync, IGameApi api, Action notify)
        {
            _store = store;
            _sync = sync;
            _api = api;
            _notify = notify;
        }

        internal bool IsAssignmentAttemptAccepted(Guid id) => _acceptedAssignmentAttempts.Contains(id);

        internal IReadOnlyList<EarnedAchievement> Achievements { get; private set; } = Array.Empty<EarnedAchievement>();
        internal ServerAttemptResult RecentResult { get; private set; }

        internal ServerAttemptResult ResultFor(Guid attemptId) =>
            _attemptResults.TryGetValue(attemptId, out var result) ? result : null;

        internal AttemptSyncState SyncStateFor(string directory, Guid attemptId)
        {
            if (directory == null || attemptId == Guid.Empty) return AttemptSyncState.Unknown;
            if (_attemptResults.ContainsKey(attemptId)) return AttemptSyncState.Confirmed;
            if (_sync.UploadingAttempt == attemptId) return AttemptSyncState.Syncing;
            string stem = attemptId.ToString("D");
            string win = Path.Combine(directory, stem + WinSuffix);
            if (_store.IsDeferred(win) || File.Exists(win)) return AttemptSyncState.LocalPending;
            if (!Directory.Exists(directory)) return AttemptSyncState.Unknown;
            if (UnderVerification(directory, attemptId)) return AttemptSyncState.AwaitingVerification;
            if (Directory.GetFiles(directory, stem + ".*.rejected").Length != 0) return AttemptSyncState.Rejected;
            if (!File.Exists(Path.Combine(directory, stem + ".completion.pending.json")) &&
                !File.Exists(Path.Combine(directory, stem + ".gameplay.pending.json")) &&
                !File.Exists(Path.Combine(directory, stem + ".pending.json"))) return AttemptSyncState.Unknown;
            return _sync.RetryAttempt == attemptId ? AttemptSyncState.RetryRequired : AttemptSyncState.LocalPending;
        }

        internal void Reset(EarnedAchievement[] achievements = null, ServerAttemptResult recent = null)
        {
            _acceptedAssignmentAttempts.Clear();
            _attemptResults.Clear();
            RecentResult = null;
            if (recent != null && Guid.TryParse(recent.ClientAttemptId, out var resultId))
                _attemptResults[resultId] = RecentResult = recent;
            Achievements = AchievementCatalog.FromServer(achievements);
            _knownAchievementIds.Clear();
            foreach (var badge in Achievements) _knownAchievementIds.Add(badge.Id);
        }

        internal bool UpdateAchievements(EarnedAchievement[] awards)
        {
            if (awards == null) return false;
            bool changed = !Achievements.Select(item => item.Id).SequenceEqual(awards.Select(item => item.Id));
            Achievements = awards;
            return changed;
        }

        internal void AnnounceAchievements(IEnumerable<EarnedAchievement> achievements)
        {
            foreach (var badge in achievements)
                if (_knownAchievementIds.Add(badge.Id)) AchievementEarned?.Invoke(badge.Id);
        }

        internal async Task<ServerAttemptResult> LoadRecentResultAsync(AuthSession session, string directory,
            CancellationToken cancellation)
        {
            try
            {
                string marker = Path.Combine(directory, LastResultFile);
                if (!File.Exists(marker) || !Guid.TryParse(File.ReadAllText(marker), out var id)) return null;
                var result = await _api.SendAsync<ServerAttemptResult>("GET",
                    "/me/completions/" + id.ToString("D"), session, null, cancellation);
                if (result?.Status != "CONFIRMED" || !Guid.TryParse(result.ClientAttemptId, out var returned) || id != returned)
                    return null;
                result.NewAchievements = AchievementCatalog.FromServer(result.NewAchievements);
                return result;
            }
            catch (GameServiceException)
            {
                // Chỉ hiện kết quả sau khi phiên hiện tại xác minh được với máy chủ.
                return null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal void RememberResult(Guid id, PendingCompletion completion, GameState state,
            string directory, ProgressService progress)
        {
            if (completion.AssignmentId != null) _acceptedAssignmentAttempts.Add(id);
            string lesson = completion.LessonId;
            var score = state.AttemptScore;
            if (score != null && (!Guid.TryParse(score.ClientAttemptId, out var scoredId) || scoredId != id))
                throw new GameServiceException("Kết quả từ máy chủ không khớp lượt chơi.");
            var result = new ServerAttemptResult
            {
                ClientAttemptId = id.ToString("D"), LessonId = lesson, Status = "CONFIRMED",
                AttemptScore = score, NewAchievements = AchievementCatalog.FromServer(state.NewAchievements)
            };
            bool earned = result.NewAchievements.Length != 0;
            if (lesson == "insertion" || (earned && RecentResult?.AttemptScore == null))
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, LastResultFile);
                string temporary = path + ".tmp";
                try
                {
                    // Chỉ giữ ID ở thiết bị. Sau khi khởi động lại, máy chủ trả kết quả chính thức cho phiên đã xác thực.
                    File.WriteAllText(temporary, id.ToString("D"));
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                RecentResult = result;
            }
            _attemptResults[id] = result;
            if (completion.AssignmentId == null) state.ApplyUnlock(progress, id);
            _sync.Confirm(id);
            _notify();
        }
    }
}

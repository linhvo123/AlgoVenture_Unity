using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAttemptResults
    {
        private const string LastResultFile = "last-result.v1";
        private readonly Dictionary<Guid, ServerAttemptResult> _attemptResults = new();
        private Guid _uploadingAttempt, _retryAttempt;
        private readonly Queue<string> _achievementNotices = new();
        private readonly HashSet<string> _knownAchievementIds = new(StringComparer.Ordinal);
        public event Action<string> AchievementEarned;

        public IReadOnlyList<EarnedAchievement> Achievements { get; private set; } = Array.Empty<EarnedAchievement>();
        public ServerAttemptResult RecentResult { get; private set; }

        public ServerAttemptResult ResultFor(Guid attemptId) =>
            _attemptResults.TryGetValue(attemptId, out var result) ? result : null;

        public AttemptSyncState SyncStateFor(Guid attemptId)
        {
            if (_directory == null || attemptId == Guid.Empty) return AttemptSyncState.Unknown;
            if (_attemptResults.ContainsKey(attemptId)) return AttemptSyncState.Confirmed;
            if (_uploadingAttempt == attemptId) return AttemptSyncState.Syncing;
            if (!Directory.Exists(_directory)) return AttemptSyncState.Unknown;
            string stem = attemptId.ToString("D");
            if (Directory.GetFiles(_directory, stem + ".*.rejected").Length != 0) return AttemptSyncState.Rejected;
            if (!File.Exists(Path.Combine(_directory, stem + ".completion.pending.json")) &&
                !File.Exists(Path.Combine(_directory, stem + ".pending.json"))) return AttemptSyncState.Unknown;
            return _retryAttempt == attemptId ? AttemptSyncState.RetryRequired : AttemptSyncState.LocalPending;
        }

        public string TakeAchievementNotice() => _achievementNotices.TryDequeue(out var notice) ? notice : null;

        private void ResetResults(EarnedAchievement[] achievements = null)
        {
            _attemptResults.Clear();
            _achievementNotices.Clear();
            RecentResult = null;
            Achievements = AchievementCatalog.FromServer(achievements);
            _knownAchievementIds.Clear();
            foreach (var badge in Achievements) _knownAchievementIds.Add(badge.Id);
            _uploadingAttempt = _retryAttempt = Guid.Empty;
        }

        private void AnnounceAchievements(IEnumerable<EarnedAchievement> achievements)
        {
            foreach (var badge in achievements)
                if (_knownAchievementIds.Add(badge.Id)) AchievementEarned?.Invoke(badge.Id);
        }

        private async Task<ServerAttemptResult> LoadRecentResultAsync(AuthSession session, string directory,
            CancellationToken cancellation)
        {
            try
            {
                string marker = Path.Combine(directory, LastResultFile);
                if (!File.Exists(marker) || !Guid.TryParse(File.ReadAllText(marker), out var id)) return null;
                var result = await SendAsync<ServerAttemptResult>("GET",
                    "/me/completions/" + id.ToString("D"), session, null, cancellation);
                if (result?.Status != "CONFIRMED" || !Guid.TryParse(result.ClientAttemptId, out var returned) || id != returned)
                    return null;
                result.NewAchievements = AchievementCatalog.FromServer(result.NewAchievements);
                return result;
            }
            catch (GameServiceException)
            {
                // A result is displayed only after this session can verify it with the server.
                return null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private void RememberResult(Guid id, string lesson, GameState state)
        {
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
                Directory.CreateDirectory(_directory);
                string path = Path.Combine(_directory, LastResultFile);
                string temporary = path + ".tmp";
                try
                {
                    // Keep only the ID locally. On restart the authenticated server supplies the authoritative result.
                    File.WriteAllText(temporary, id.ToString("D"));
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                RecentResult = result;
            }
            if (lesson != "insertion" && earned && !_attemptResults.ContainsKey(id))
                _achievementNotices.Enqueue(string.Join(", ", Array.ConvertAll(result.NewAchievements, item => item.Name)));
            _attemptResults[id] = result;
            if (_retryAttempt == id) _retryAttempt = Guid.Empty;
            SyncChanged?.Invoke();
        }

        private static Guid PendingAttemptId(string file)
        {
            string name = Path.GetFileName(file);
            int separator = name.IndexOf('.');
            return separator > 0 && Guid.TryParse(name.Substring(0, separator), out var id) ? id : Guid.Empty;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using Newtonsoft.Json;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IMapLessonResume, IMapCourseAccount
    {
        private readonly Dictionary<Guid, string> _prioritizedMapWins = new();
        private long _mapWinPriorityVersion;

        public bool CanResumeMapCourse(string lessonId) =>
            IsSignedIn && SupportsMapCourse(lessonId) && _progress?.HasMapCourse(lessonId) == true;

        public int ClearedMapCourseStages(string lessonId) =>
            _progress?.ClearedMapCourseStages(lessonId) ?? 0;

        public Task<LessonChallenge> IssueMapCourseChallengeAsync(string lessonId, CancellationToken cancellation, int? stage = null) =>
            IssueMapCourseChallenge(lessonId, cancellation, stage);

        private async Task<LessonChallenge> IssueMapCourseChallenge(string lessonId, CancellationToken cancellation,
            int? stage, string exerciseId = null)
        {
            if (!SupportsMapCourse(lessonId)) throw new ArgumentException("Unsupported map course.", nameof(lessonId));
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            await ResolvePendingMapWinsAsync(lessonId, cancellation);
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
            if (stage.HasValue) query += "&stage=" + stage.Value;
            var challenge = await SendAsync<LessonChallenge>("POST", "/me/map-course-challenges" + query + ExerciseQuery(exerciseId), session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (!ValidMapCourseChallenge(lessonId, challenge) || stage.HasValue && challenge.MapStage != stage.Value)
                throw new GameServiceException("Đề chặng trả về không hợp lệ.");
            return challenge;
        }

        public void QueueMapCourseWin(Guid attemptId, string lessonId, int stage) =>
            QueueCompletionFile(attemptId, lessonId, null, stage, null, mapCourse: true);

        private static bool SupportsMapCourse(string lessonId) =>
            TreeLessonRound.TryGetLesson(lessonId, out _) || MatrixExercise.TryGetAlgorithm(lessonId, out _);

        private static bool ValidMapCourseChallenge(string lessonId, LessonChallenge challenge)
        {
            if (challenge == null || challenge.MapStage is < 1 or > 3 || challenge.StageTimeLimits == null ||
                !ValidStageTimeLimits(challenge.StageTimeLimits) ||
                challenge.TimeLimitSeconds != challenge.TimeLimitForStage(challenge.MapStage - 1) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.PreviousValidMoves < 0 || challenge.PreviousErrors < 0) return false;
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _)) return challenge.Boards?.Length == 3;
            if (challenge.Rounds?.Length != 3 || challenge.Rounds.Any(round => round?.Nodes == null)) return false;
            return lessonId is "tree-dfs" or "tree-bfs"
                ? challenge.TreeActionVersion == LessonChallenge.ManualTreeActionVersion &&
                    TreeLessonRound.ValidTraversalChallenge(lessonId == "tree-bfs", challenge.Rounds)
                : challenge.Rounds.All(round => round.Tasks != null && round.LayoutSlots != null);
        }

        public bool HasPendingMapWin(string lessonId) => PendingMapWins(lessonId).Any();

        public async Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation)
        {
            var session = _session;
            var wins = PendingMapWins(lessonId).ToArray();
            if (wins.Length == 0) return;
            cancellation.ThrowIfCancellationRequested();

            var attempts = wins.Select(PendingAttemptId).Distinct().ToArray();
            foreach (Guid attempt in attempts) _prioritizedMapWins[attempt] = null;
            _mapWinPriorityVersion++;
            try
            {
                var sync = SyncAsync();
                // Dừng chờ ngay khi việc ghi dữ liệu của bài này đã được xử lý. Các lượt tải lên khác có thể tiếp tục.
                while (ReferenceEquals(_session, session) && wins.Any(StillPending) && !sync.IsCompleted)
                    await UnityEngine.Awaitable.NextFrameAsync(cancellation);

                cancellation.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
                foreach (Guid attempt in attempts)
                    if (!_attemptResults.ContainsKey(attempt) && _prioritizedMapWins.TryGetValue(attempt, out string error) && error != null)
                        throw new GameServiceException(error);
                if (wins.Any(StillPending))
                    throw new GameServiceException("Chưa xác nhận được nấc đã vượt. Kiểm tra kết nối rồi mở lại bài.");
            }
            finally
            {
                if (ReferenceEquals(_session, session))
                    foreach (Guid attempt in attempts) _prioritizedMapWins.Remove(attempt);
            }
        }

        private bool StillPending(string file)
        {
            var id = PendingAttemptId(file);
            if (_attemptResults.ContainsKey(id)) return false;
            if (_deferredWrites.ContainsKey(file) || File.Exists(file)) return true;
            // Publishing an interrupted win changes the paths before either upload is acknowledged.
            return file.EndsWith(WinSuffix, StringComparison.Ordinal) &&
                (File.Exists(Path.Combine(_directory, id + ".gameplay.pending.json")) ||
                 File.Exists(Path.Combine(_directory, id + ".completion.pending.json")));
        }

        private IEnumerable<string> PendingMapWins(string lessonId)
        {
            if (_session == null || _directory == null) yield break;
            bool checkCompletions = SupportsPendingMapWin(lessonId);
            bool gameplay = lessonId != "bubble" &&
                ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties;
            if (!checkCompletions && !gameplay) yield break;
            var wins = UnpublishedWins(_directory).Union(DeferredPaths(_directory)
                .Where(path => path.EndsWith(WinSuffix, StringComparison.Ordinal)));
            foreach (string file in PendingFiles(_directory).Concat(wins))
            {
                Guid attemptId = PendingAttemptId(file);
                if (attemptId == Guid.Empty) continue;
                if (file.EndsWith(WinSuffix, StringComparison.Ordinal))
                {
                    var win = ReadPendingMapWin<GameplayAttempt>(file, ReadGameplayAttempt);
                    if (win?.OwnerUserId == AccountId && win.Log?.LessonId == lessonId && win.Log.AssignmentId == null)
                        yield return file;
                }
                else if (checkCompletions && file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                {
                    var completion = ReadPendingMapWin<LessonCompletion>(file);
                    if (completion?.LessonId == lessonId && completion.AssignmentId == null &&
                        (completion.OwnerUserId == null || completion.OwnerUserId == AccountId) &&
                        (!IsLinkedMapLesson(lessonId) || completion.Stage is >= 1 and <= 3 &&
                            !_progress.IsLinkedStageCompleted(lessonId, completion.Stage)))
                        yield return file;
                }
                // Các bài chọn độ khó có thể mở mức tiếp theo chỉ bằng nhật ký lượt chơi.
                // Không đợi bản lưu dở, bài giao, bài luyện hoặc lượt không mở thêm mức.
                else if (gameplay && file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
                {
                    var attempt = ReadPendingMapWin<GameplayAttempt>(file, ReadGameplayAttempt);
                    var log = attempt?.Log;
                    if (attempt?.OwnerUserId == AccountId && log?.LessonId == lessonId &&
                        log.Source == "map" && log.Mode == "play" && log.AssignmentId == null &&
                        log.Difficulty is "easy" or "medium" && log.Events?.LastOrDefault()?.Kind == "completed" &&
                        _progress?.HasVerifiedMapDifficulty(lessonId, log.Difficulty == "easy" ? 0 : 1) != true)
                        yield return file;
                }
                else if (lessonId == "bubble" && Path.GetFileName(file) == attemptId.ToString("D") + ".pending.json")
                {
                    var attempt = ReadPendingMapWin<BubbleAttempt>(file, ReadBubbleAttempt);
                    var log = attempt?.Log;
                    if ((attempt?.OwnerUserId == null || attempt.OwnerUserId == AccountId) &&
                        log?.LessonId == "bubble" && log.Source == "map" && log.Mode == "play" &&
                        log.AssignmentId == null && log.Activity == null && log.ExerciseId == null && log.GuestTrialId == null &&
                        log.Difficulty is "easy" or "medium" or "hard" &&
                        !_progress.IsBubbleLevelCompleted(log.Difficulty == "hard" ? 2 : log.Difficulty == "medium" ? 1 : 0) &&
                        log.Events?.LastOrDefault()?.Kind == "completed")
                        yield return file;
                }
            }
        }

        private static bool SupportsPendingMapWin(string lessonId) =>
            lessonId == "bubble" || IsLinkedMapLesson(lessonId) || CollectionMixedExercise.Supports(lessonId) ||
            SupportsMapCourse(lessonId);

        private static bool IsLinkedMapLesson(string lessonId) => lessonId is "linked-list" or LinkedTraversal.LessonId or
            LinkedTraversal.SearchLessonId or LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId;

        private T ReadPendingMapWin<T>(string path, Func<string, T> read = null) where T : class
        {
            try
            {
                string payload = _deferredWrites.TryGetValue(path, out var bytes)
                    ? System.Text.Encoding.UTF8.GetString(bytes) : File.ReadAllText(path);
                return read == null ? JsonConvert.DeserializeObject<T>(payload, Json) : read(payload);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }
    }
}

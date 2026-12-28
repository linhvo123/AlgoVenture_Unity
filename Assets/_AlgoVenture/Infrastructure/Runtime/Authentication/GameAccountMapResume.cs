using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptJournal;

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
            var session = Sessions.Require("Hãy đăng nhập để nhận đề.");
            await ResolvePendingMapWinsAsync(lessonId, cancellation);
            return await _challenges.LoadMapCourseAsync(session, lessonId, stage, exerciseId, cancellation);
        }

        public void QueueMapCourseWin(Guid attemptId, string lessonId, int stage) =>
            QueueCompletionFile(attemptId, lessonId, null, stage, null, mapCourse: true);

        private static bool SupportsMapCourse(string lessonId) =>
            TreeLessonRound.TryGetLesson(lessonId, out _) || MatrixExercise.TryGetAlgorithm(lessonId, out _);

        public bool HasPendingMapWin(string lessonId) => PendingMapWins(lessonId).Any();

        public async Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation)
        {
            var session = Sessions.Current;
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
                while (ReferenceEquals(Sessions.Current, session) && wins.Any(StillPending) && !sync.IsCompleted)
                    await UnityEngine.Awaitable.NextFrameAsync(cancellation);

                cancellation.ThrowIfCancellationRequested();
                Sessions.CheckCurrent(session);
                if (Sessions.RequiresSignIn()) throw new GameServiceException(AccountSession.SignInAgain, 401);
                foreach (Guid attempt in attempts)
                    if (!_attemptResults.ContainsKey(attempt) && _prioritizedMapWins.TryGetValue(attempt, out string error) && error != null)
                        throw new GameServiceException(error);
                if (wins.Any(StillPending))
                    throw new GameServiceException("Chưa xác nhận được nấc đã vượt. Kiểm tra kết nối rồi mở lại bài.");
            }
            finally
            {
                if (ReferenceEquals(Sessions.Current, session))
                    foreach (Guid attempt in attempts) _prioritizedMapWins.Remove(attempt);
            }
        }

        private bool StillPending(string file)
        {
            var id = PendingAttemptId(file);
            if (_attemptResults.ContainsKey(id)) return false;
            if (Pending.IsDeferred(file) || File.Exists(file)) return true;
            // Publishing an interrupted win changes the paths before either upload is acknowledged.
            return file.EndsWith(WinSuffix, StringComparison.Ordinal) &&
                (File.Exists(Path.Combine(_directory, id + ".gameplay.pending.json")) ||
                 File.Exists(Path.Combine(_directory, id + ".completion.pending.json")));
        }

        private IEnumerable<string> PendingMapWins(string lessonId)
        {
            if (Sessions.Current == null || _directory == null) yield break;
            bool checkCompletions = SupportsPendingMapWin(lessonId);
            bool gameplay = lessonId != "bubble" &&
                ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties;
            if (!checkCompletions && !gameplay) yield break;
            var wins = UnpublishedWins(_directory).Union(Pending.DeferredPaths(_directory, RegisteredGuestTrialId)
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
                string payload = Pending.TryGetDeferred(path, out var bytes)
                    ? System.Text.Encoding.UTF8.GetString(bytes) : File.ReadAllText(path);
                return read == null ? JsonConvert.DeserializeObject<T>(payload, Json) : read(payload);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }
    }
}

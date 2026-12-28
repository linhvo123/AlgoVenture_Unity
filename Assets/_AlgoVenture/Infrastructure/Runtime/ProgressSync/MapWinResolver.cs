using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptJournal;
using static AlgoVenture.Infrastructure.ProgressSync.WinRecovery;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class MapWinResolver
    {
        private readonly AccountSession _sessions;
        private readonly PendingAttemptStore _store;
        private readonly ProgressSyncCoordinator _sync;
        private readonly AttemptResults _results;

        internal MapWinResolver(AccountSession sessions, PendingAttemptStore store,
            ProgressSyncCoordinator sync, AttemptResults results)
        {
            _sessions = sessions;
            _store = store;
            _sync = sync;
            _results = results;
        }

        internal bool HasPendingMapWin(AttemptScope scope, ProgressService progress, string lessonId) =>
            PendingMapWins(scope, progress, lessonId).Any();

        internal async Task ResolveAsync(AttemptScope scope, ProgressService progress, string lessonId, CancellationToken cancellation)
        {
            var session = scope.Session;
            var wins = PendingMapWins(scope, progress, lessonId).ToArray();
            if (wins.Length == 0) return;
            cancellation.ThrowIfCancellationRequested();

            var attempts = wins.Select(PendingAttemptId).Distinct().ToArray();
            _sync.Prioritize(attempts);
            try
            {
                var sync = _sync.SyncAsync(scope);
                bool Waiting() => wins.Any(file => StillPending(scope.Directory, file));
                // Dừng chờ ngay khi việc ghi dữ liệu của bài này đã được xử lý. Các lượt tải lên khác có thể tiếp tục.
                while (ReferenceEquals(_sessions.Current, session) && Waiting() && !sync.IsCompleted)
                    await UnityEngine.Awaitable.NextFrameAsync(cancellation);

                cancellation.ThrowIfCancellationRequested();
                _sessions.CheckCurrent(session);
                if (_sessions.RequiresSignIn()) throw new GameServiceException(AccountSession.SignInAgain, 401);
                foreach (Guid attempt in attempts)
                    if (_results.ResultFor(attempt) == null && _sync.FailureFor(attempt) is string error)
                        throw new GameServiceException(error);
                if (Waiting())
                    throw new GameServiceException("Chưa xác nhận được nấc đã vượt. Kiểm tra kết nối rồi mở lại bài.");
            }
            finally
            {
                if (ReferenceEquals(_sessions.Current, session))
                    _sync.Release(attempts);
            }
        }

        internal bool StillPending(string directory, string file)
        {
            var id = PendingAttemptId(file);
            if (_results.ResultFor(id) != null) return false;
            if (_store.IsDeferred(file) || File.Exists(file)) return true;
            // Publishing an interrupted win changes the paths before either upload is acknowledged.
            return file.EndsWith(WinSuffix, StringComparison.Ordinal) &&
                (File.Exists(Path.Combine(directory, id + ".gameplay.pending.json")) ||
                 File.Exists(Path.Combine(directory, id + ".completion.pending.json")));
        }

        private IEnumerable<string> PendingMapWins(AttemptScope scope, ProgressService progress, string lessonId)
        {
            if (scope.Session == null || scope.Directory == null) yield break;
            bool checkCompletions = SupportsPendingMapWin(lessonId);
            bool gameplay = lessonId != "bubble" &&
                ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties;
            if (!checkCompletions && !gameplay) yield break;
            var wins = UnpublishedWins(scope.Directory).Union(_store.DeferredPaths(scope.Directory, scope.GuestTrialId)
                .Where(path => path.EndsWith(WinSuffix, StringComparison.Ordinal)));
            foreach (string file in PendingFiles(scope.Directory).Concat(wins))
            {
                Guid attemptId = PendingAttemptId(file);
                if (attemptId == Guid.Empty) continue;
                if (file.EndsWith(WinSuffix, StringComparison.Ordinal))
                {
                    var win = ReadPendingMapWin<GameplayAttempt>(file, ReadGameplayAttempt);
                    if (win?.OwnerUserId == scope.Session.UserId && win.Log?.LessonId == lessonId && win.Log.AssignmentId == null)
                        yield return file;
                }
                else if (checkCompletions && file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                {
                    var completion = ReadPendingMapWin<PendingCompletion>(file);
                    if (completion?.LessonId == lessonId && completion.AssignmentId == null &&
                        (completion.OwnerUserId == null || completion.OwnerUserId == scope.Session.UserId) &&
                        (!IsLinkedMapLesson(lessonId) || completion.Stage is >= 1 and <= 3 &&
                            !progress.IsLinkedStageCompleted(lessonId, completion.Stage)))
                        yield return file;
                }
                // Các bài chọn độ khó có thể mở mức tiếp theo chỉ bằng nhật ký lượt chơi.
                // Không đợi bản lưu dở, bài giao, bài luyện hoặc lượt không mở thêm mức.
                else if (gameplay && file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
                {
                    var attempt = ReadPendingMapWin<GameplayAttempt>(file, ReadGameplayAttempt);
                    var log = attempt?.Log;
                    if (attempt?.OwnerUserId == scope.Session.UserId && log?.LessonId == lessonId &&
                        log.Source == "map" && log.Mode == "play" && log.AssignmentId == null &&
                        log.Difficulty is "easy" or "medium" && log.Events?.LastOrDefault()?.Kind == "completed" &&
                        progress?.HasVerifiedMapDifficulty(lessonId, log.Difficulty == "easy" ? 0 : 1) != true)
                        yield return file;
                }
                else if (lessonId == "bubble" && Path.GetFileName(file) == attemptId.ToString("D") + ".pending.json")
                {
                    var attempt = ReadPendingMapWin<BubbleAttempt>(file, ReadBubbleAttempt);
                    var log = attempt?.Log;
                    if ((attempt?.OwnerUserId == null || attempt.OwnerUserId == scope.Session.UserId) &&
                        log?.LessonId == "bubble" && log.Source == "map" && log.Mode == "play" &&
                        log.AssignmentId == null && log.Activity == null && log.ExerciseId == null && log.GuestTrialId == null &&
                        log.Difficulty is "easy" or "medium" or "hard" &&
                        !progress.IsBubbleLevelCompleted(log.Difficulty == "hard" ? 2 : log.Difficulty == "medium" ? 1 : 0) &&
                        log.Events?.LastOrDefault()?.Kind == "completed")
                        yield return file;
                }
            }
        }

        private static bool SupportsPendingMapWin(string lessonId) =>
            lessonId == "bubble" || IsLinkedMapLesson(lessonId) || CollectionMixedExercise.Supports(lessonId) ||
            SupportsMapCourse(lessonId);

        private T ReadPendingMapWin<T>(string path, Func<string, T> read = null) where T : class
        {
            try
            {
                string payload = _store.TryGetDeferred(path, out var bytes)
                    ? System.Text.Encoding.UTF8.GetString(bytes) : File.ReadAllText(path);
                return read == null ? JsonConvert.DeserializeObject<T>(payload, Json) : read(payload);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }
    }
}

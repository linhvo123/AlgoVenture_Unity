using System;
using System.IO;
using System.Linq;
using System.Text;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptJournal;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class WinRecovery
    {
        private readonly PendingAttemptStore _store;
        private readonly AccountSession _sessions;
        private readonly Action<string> _setStatus;
        internal event Action CompletionQueued;

        internal WinRecovery(PendingAttemptStore store, AccountSession sessions, Action<string> setStatus)
        {
            _store = store;
            _sessions = sessions;
            _setStatus = setStatus;
        }

        internal void QueueGameplayAttempt(AttemptScope scope, GameplayAttempt attempt)
        {
            if (scope.Session == null || attempt?.OwnerUserId != scope.Session.UserId)
                throw new GameServiceException("The gameplay log belongs to a different account.");
            if (!Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty || attempt.Log?.Events == null)
                throw new ArgumentException("Invalid gameplay attempt.", nameof(attempt));
            var events = attempt.Log.Events;
            var last = events.LastOrDefault();
            if (attempt.Completion != null)
            {
                _store.ResetJournal();
                ValidateTerminal(scope, id, attempt);
                string path = Path.Combine(scope.Directory, id + WinSuffix);
                byte[] bytes = _store.WriteSnapshot(path, attempt);
                try { PublishWin(scope, path, attempt, bytes); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    _store.Defer(path, bytes);
                    throw;
                }
                return;
            }
            _store.WriteLog(id.ToString("D") + ".gameplay.pending.json", scope.Directory, attempt, last?.EventId,
                events.Count >= 2 && last?.Kind == "action" && last.Sequence == events.Count ? events[^2]?.EventId : null, last);
        }

        // A legacy client can acknowledge and delete a gameplay log without reading its
        // embedded proof. Keep the full win outside its *.pending.json scan until both
        // legacy files exist. Replaying the same attempt and event IDs is idempotent.
        private void PublishWin(AttemptScope scope, string path, GameplayAttempt attempt, byte[] bytes)
        {
            _store.EnsureSnapshot(Path.Combine(scope.Directory, attempt.ClientAttemptId + ".gameplay.pending.json"), bytes);
            RestoreCompletion(scope, path, attempt);
            File.Delete(path);
        }

        internal void RetryDeferredWrites(AttemptScope scope)
        {
            string directory = scope.Directory;
            var wins = UnpublishedWins(directory);
            foreach (var path in _store.DeferredPaths(directory, scope.GuestTrialId).Union(wins)
                .OrderBy(path => path.EndsWith(".completion.pending.json", StringComparison.Ordinal)).ToArray())
            {
                byte[] bytesForRetry = null;
                try
                {
                    _store.TryGetDeferred(path, out bytesForRetry);
                    if (!path.EndsWith(WinSuffix, StringComparison.Ordinal))
                    {
                        if (bytesForRetry != null) _store.PersistSnapshot(path, bytesForRetry);
                        continue;
                    }
                    if (bytesForRetry != null) _store.EnsureSnapshot(path, bytesForRetry);
                    else bytesForRetry = File.ReadAllBytes(path);
                    var attempt = ReadGameplayAttempt(Encoding.UTF8.GetString(bytesForRetry));
                    ValidateTerminal(scope, PendingAttemptId(path), attempt);
                    PublishWin(scope, path, attempt, bytesForRetry);
                }
                catch (JsonException)
                {
                    Reject(path);
                    _setStatus("Không đọc được một lượt chơi chờ đồng bộ.");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    if (path.EndsWith(WinSuffix, StringComparison.Ordinal) && bytesForRetry != null)
                        _store.Defer(path, bytesForRetry);
                    else _setStatus(PendingAttemptStore.SaveFailed);
                }
            }
        }

        internal void QueueCompletionFile(AttemptScope scope, Guid attemptId, string lessonId, string assignmentId, int stage,
            GameplayAction[] actions, bool mapCourse)
        {
            if (attemptId == Guid.Empty || string.IsNullOrWhiteSpace(lessonId))
                throw new ArgumentException("A completion requires an attempt and lesson ID.");
            if (!ValidCompletionStage(lessonId, stage, assignmentId, mapCourse)) throw new ArgumentOutOfRangeException(nameof(stage));
            WritePending(scope, attemptId.ToString() + ".completion.pending.json", new PendingCompletion
            {
                ClientAttemptId = attemptId.ToString(),
                OwnerUserId = scope.Session?.UserId,
                LessonId = lessonId,
                Stage = stage,
                AssignmentId = assignmentId,
                Actions = actions,
                MapCourse = mapCourse ? true : null
            });
        }

        private static void ValidateTerminal(AttemptScope scope, Guid id, GameplayAttempt attempt)
        {
            var proof = attempt?.Completion;
            var log = attempt?.Log;
            if (proof == null || log?.Events == null)
                throw new JsonSerializationException("Missing terminal gameplay proof.");
            bool course = proof.MapStage != 0;
            if (id == Guid.Empty || attempt.OwnerUserId != scope.Session?.UserId || attempt.ClientAttemptId != id.ToString("D") ||
                log.ServerChallengeId != attempt.ClientAttemptId || log.Mode != "play" ||
                log.Source != (log.AssignmentId == null ? "map" : "classroom") ||
                log.Events.LastOrDefault()?.Kind != "completed" || string.IsNullOrWhiteSpace(log.LessonId) ||
                !ValidCompletionStage(log.LessonId, log.Stage, log.AssignmentId, course) ||
                (course ? proof.MapStage != log.Stage || proof.Actions != null
                    : proof.Actions == null && !CollectionMixedExercise.Supports(log.LessonId)))
                throw new JsonSerializationException("Invalid terminal gameplay proof.");
        }

        // Also recover embedded proofs saved by versions predating the paired files.
        internal void RestoreCompletion(AttemptScope scope, string file, GameplayAttempt attempt)
        {
            if (attempt.Completion == null) return;
            var id = PendingAttemptId(file);
            ValidateTerminal(scope, id, attempt);
            var log = attempt.Log;
            QueueCompletionFile(scope, id, log.LessonId, log.AssignmentId, log.Stage, attempt.Completion.Actions,
                attempt.Completion.MapStage != 0);
        }

        internal static bool ValidCompletionStage(string lessonId, int stage, string assignmentId, bool mapCourse) =>
            mapCourse ? assignmentId == null && SupportsMapCourse(lessonId) && stage is >= 1 and <= 3 :
                stage == 1 || (IsLinkedMapLesson(lessonId) || !string.IsNullOrEmpty(assignmentId) && SupportsMapCourse(lessonId))
                    && stage is 2 or 3;

        private void WritePending(AttemptScope scope, string filename, object payload)
        {
            if (scope.Session == null) throw new GameServiceException("Phiên tài khoản đã kết thúc.");
            if (File.Exists(Path.Combine(scope.Directory, filename))) return;
            _store.WriteSnapshot(Path.Combine(scope.Directory, filename), payload);
            CompletionQueued?.Invoke();
            if (!_sessions.Invalidated) _setStatus("Đang chờ đồng bộ…");
        }

        internal static bool SupportsMapCourse(string lessonId) =>
            TreeLessonRound.TryGetLesson(lessonId, out _) || MatrixExercise.TryGetAlgorithm(lessonId, out _);

        internal static bool IsLinkedMapLesson(string lessonId) => lessonId is "linked-list" or LinkedTraversal.LessonId or
            LinkedTraversal.SearchLessonId or LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId;
    }
}

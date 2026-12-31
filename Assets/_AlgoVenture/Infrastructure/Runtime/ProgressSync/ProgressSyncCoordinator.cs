using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using UnityEngine;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class ProgressSyncCoordinator
    {
        private readonly AccountSession _sessions;
        private readonly PendingAttemptStore _store;
        private readonly WinRecovery _wins;
        private readonly AttemptUploadRetry _uploads;
        private readonly Func<AuthSession, Task> _refresh;
        private readonly Action<string> _setStatus;
        private readonly Action _notify;
        private sealed class MapWinPriority
        {
            internal int Waiters;
            internal string Failure;
        }

        private readonly Dictionary<Guid, MapWinPriority> _prioritizedMapWins = new();
        private long _mapWinPriorityVersion;
        private AuthSession _syncSession;
        private Task _sync;
        private long _requestedVersion;
        private bool _refreshRequested;
        internal Guid UploadingAttempt { get; private set; }
        internal Guid RetryAttempt { get; private set; }

        internal ProgressSyncCoordinator(AccountSession sessions, PendingAttemptStore store, WinRecovery wins,
            AttemptUploadRetry uploads, Func<AuthSession, Task> refresh, Action<string> setStatus, Action notify)
        {
            _sessions = sessions;
            _store = store;
            _wins = wins;
            _uploads = uploads;
            _refresh = refresh;
            _setStatus = setStatus;
            _notify = notify;
            _wins.CompletionQueued += () => _requestedVersion = _store.Version;
        }

        internal void Reset()
        {
            _prioritizedMapWins.Clear();
            _refreshRequested = false;
            UploadingAttempt = RetryAttempt = Guid.Empty;
        }

        internal void Confirm(Guid id)
        {
            if (RetryAttempt == id) RetryAttempt = Guid.Empty;
        }

        internal void Prioritize(Guid[] attempts)
        {
            foreach (var id in attempts)
            {
                if (!_prioritizedMapWins.TryGetValue(id, out var priority))
                {
                    priority = new MapWinPriority();
                    _prioritizedMapWins.Add(id, priority);
                }
                priority.Waiters++;
            }
            _mapWinPriorityVersion++;
        }

        internal string FailureFor(Guid id) => _prioritizedMapWins.TryGetValue(id, out var priority) ? priority.Failure : null;

        internal void Release(Guid[] attempts)
        {
            foreach (var id in attempts)
            {
                if (!_prioritizedMapWins.TryGetValue(id, out var priority)) continue;
                priority.Waiters--;
                if (priority.Waiters == 0) _prioritizedMapWins.Remove(id);
            }
        }

        // Older servers do not yet send a code for this reversible conflict.
        private static bool ClassroomLocked(GameServiceException error) => error.StatusCode == 409 &&
            (error.Code == "CLASSROOM_LOCKED" || string.IsNullOrEmpty(error.Code) && error.Message == "Lớp học đã lưu trữ.");

        private const string AwaitingVerification = "Màn chơi đã thay đổi. Dữ liệu lượt cũ được giữ để xác minh.";

        internal Task SyncAsync(AttemptScope scope, bool refresh = false)
        {
            if (scope.Session == null || _sessions.RequiresSignIn()) return Task.CompletedTask;
            _refreshRequested |= refresh;
            _requestedVersion = _store.Version;
            if (ReferenceEquals(_sessions.Current, _syncSession) && _sync != null && !_sync.IsCompleted) return _sync;
            _syncSession = scope.Session;
            // SetStatus can synchronously invoke a listener that requests another sync.
            // Publish the shared task before the first notification or disk operation.
            var start = new TaskCompletionSource<Task>();
            var current = start.Task.Unwrap();
            _sync = current;
            start.SetResult(SynchronizeQueuedAsync(scope));
            return current;
        }

        private async Task SynchronizeQueuedAsync(AttemptScope scope)
        {
            var session = scope.Session;
            while (ReferenceEquals(_sessions.Current, session) && !_sessions.RequiresSignIn())
            {
                long version = _requestedVersion;
                long priorityVersion = _mapWinPriorityVersion;
                bool refresh = _refreshRequested;
                _refreshRequested = false;
                await SynchronizeAsync(scope, refresh, priorityVersion);
                // Chỉ chạy thêm khi có yêu cầu mới hoặc kết quả cần gửi. Ghi thao tác cục bộ không tạo vòng lặp HTTP.
                if (version == _requestedVersion && priorityVersion == _mapWinPriorityVersion && !_refreshRequested) return;
            }
        }

        private async Task SynchronizeAsync(AttemptScope scope, bool refresh, long priorityVersion)
        {
            var session = scope.Session;
            string directory = scope.Directory;
            try
            {
                _wins.RetryDeferredWrites(scope);
                var files = _store.Files(scope)
                    .OrderBy(file => _prioritizedMapWins.ContainsKey(PendingAttemptId(file)) ? 0 : 1)
                    .ThenBy(file => file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                    .ThenBy(file => file, StringComparer.Ordinal).ToArray();
                if (!refresh && files.Length == 0) return;
                string rejection = null;
                if (files.Length != 0) _setStatus("Đang đồng bộ…");
                foreach (string file in files)
                {
                    if (!ReferenceEquals(_sessions.Current, session)) return;
                    if (priorityVersion != _mapWinPriorityVersion)
                    {
                        _refreshRequested |= refresh;
                        return;
                    }
                    var attemptId = PendingAttemptId(file);
                    // Không gửi bản cũ hay xác nhận hoàn thành khi bản mới nhất vẫn chỉ còn trong RAM.
                    if (_store.HasUnpublishedChanges(scope, attemptId))
                        continue;
                    // A failed log and its separate completion share one attempt id.
                    if (attemptId != Guid.Empty && UnderVerification(directory, attemptId))
                    {
                        RetainForVerification(file);
                        rejection ??= AwaitingVerification;
                        continue;
                    }
                    if (file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                    {
                        string attempt = Path.GetFileName(file).Replace(".completion.pending.json", "");
                        bool pendingLog = PendingAttemptStore.HasPendingLog(directory, attempt);
                        if (pendingLog || RejectedLogs(directory, attempt, includeBubble: true).Any())
                        {
                            rejection ??= "Cần đồng bộ nhật ký lượt chơi trước khi ghi hoàn thành.";
                            if (!pendingLog)
                            {
                                if (_prioritizedMapWins.TryGetValue(attemptId, out var priority)) priority.Failure ??= rejection;
                                Reject(file);
                            }
                            continue;
                        }
                    }
                    rejection = await UploadFileAsync(scope, file, attemptId) ?? rejection;
                }
                if (refresh) await _refresh(session);
                if (!ReferenceEquals(_sessions.Current, session)) return;
                bool waitingForDisk = _store.DeferredPaths(directory, scope.GuestTrialId).Any() || UnpublishedWins(directory).Any();
                if (waitingForDisk) _setStatus(PendingAttemptStore.SaveFailed);
                else _setStatus(rejection ?? (_store.Files(scope).Any() ? "Đang chờ đồng bộ…" : null));
            }
            catch (GameServiceException error)
            {
                if (ReferenceEquals(_sessions.Current, session)) _setStatus(error.Message);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Progress sync failed (" + error.GetType().Name + ").");
                if (ReferenceEquals(_sessions.Current, session)) _setStatus("Chưa đồng bộ được tiến độ. Game sẽ tự thử lại.");
            }
        }

        private async Task<string> UploadFileAsync(AttemptScope scope, string file, Guid attemptId)
        {
            var session = scope.Session;
            string uploadedSnapshot = null;
            UploadingAttempt = attemptId;
            _notify();
            try
            {
                _sessions.CheckCurrent(session);
                uploadedSnapshot = File.ReadAllText(file);
                await _uploads.UploadWithRetryAsync(scope, file, uploadedSnapshot);
                if (!ReferenceEquals(_sessions.Current, session)) return null;
                PendingAttemptStore.FinishUpload(file, uploadedSnapshot, accepted: true);
            }
            catch (GameServiceException error) when (ClassroomLocked(error) ||
                error.StatusCode == 409 && error.Code == "ALGORITHM_MAINTENANCE")
            {
                if (!ReferenceEquals(_sessions.Current, session)) return null;
                // Leave this file pending for the next sync, without blocking other classes.
                RetryAttempt = attemptId;
                return error.Code == "ALGORITHM_MAINTENANCE"
                    ? "Màn chơi đang bảo trì. Kết quả sẽ được gửi lại khi bảo trì kết thúc."
                    : "Lớp đang khóa. Game sẽ gửi lại kết quả khi lớp mở.";
            }
            catch (GameServiceException error) when (error.StatusCode == 409 && error.Code == "CHALLENGE_VERSION_CHANGED")
            {
                if (!ReferenceEquals(_sessions.Current, session) || !File.Exists(file) ||
                    File.ReadAllText(file) != uploadedSnapshot) return null;
                RetainForVerification(file);
                if (RetryAttempt == attemptId) RetryAttempt = Guid.Empty;
                return AwaitingVerification;
            }
            catch (GameServiceException error) when (error.StatusCode == 400 || error.StatusCode == 404 || error.StatusCode == 409)
            {
                if (!ReferenceEquals(_sessions.Current, session)) return null;
                if (!PendingAttemptStore.FinishUpload(file, uploadedSnapshot, accepted: false)) return null;
                if (_prioritizedMapWins.TryGetValue(attemptId, out var priority)) priority.Failure = error.Message;
                return error.Message;
            }
            catch (JsonException)
            {
                if (!ReferenceEquals(_sessions.Current, session)) return null;
                if (!PendingAttemptStore.FinishUpload(file, uploadedSnapshot, accepted: false)) return null;
                const string rejection = "Không đọc được một lượt chơi chờ đồng bộ.";
                if (_prioritizedMapWins.TryGetValue(attemptId, out var priority)) priority.Failure = rejection;
                return rejection;
            }
            catch (Exception) when (ReferenceEquals(_sessions.Current, session))
            {
                RetryAttempt = UploadingAttempt;
                throw;
            }
            finally
            {
                if (ReferenceEquals(_sessions.Current, session))
                {
                    UploadingAttempt = Guid.Empty;
                    _notify();
                }
            }
            return null;
        }
    }
}

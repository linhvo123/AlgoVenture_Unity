using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Configuration;
using AlgoVenture.Infrastructure.Http;
using UnityEngine;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class AttemptUploadRetry
    {
        private readonly AccountSession _sessions;
        private readonly GameConfigurationService _configuration;
        private readonly PendingAttemptStore _store;
        private readonly AttemptUploader _uploader;

        internal AttemptUploadRetry(AccountSession sessions, GameConfigurationService configuration,
            PendingAttemptStore store, AttemptUploader uploader)
        {
            _sessions = sessions;
            _configuration = configuration;
            _store = store;
            _uploader = uploader;
        }

        private int _backgroundVersion;
        private bool _inForeground = true;
        internal bool InForeground
        {
            get => _inForeground;
            set
            {
                if (_inForeground != value) _backgroundVersion++;
                _inForeground = value;
            }
        }

        private readonly System.Random _uploadSchedule = new(Guid.NewGuid().GetHashCode());

        internal bool RetryStillCurrent(AttemptScope scope, int backgroundVersion, string file, string payload)
        {
            if (!ReferenceEquals(scope.Session, _sessions.Current) || !InForeground || backgroundVersion != _backgroundVersion ||
                _configuration.Settings.Maintenance || _sessions.RequiresSignIn() || _store.IsDeferred(file) ||
                !File.Exists(file) || File.ReadAllText(file) != payload) return false;
            if (!file.EndsWith(".completion.pending.json", StringComparison.Ordinal)) return true;
            // A later log for this attempt must be acknowledged before retrying the completion.
            var id = PendingAttemptId(file);
            return !_store.DeferredPaths(scope.Directory, scope.GuestTrialId).Any(path => PendingAttemptId(path) == id) &&
                !File.Exists(Path.Combine(scope.Directory, id + ".pending.json")) &&
                !File.Exists(Path.Combine(scope.Directory, id + ".gameplay.pending.json"));
        }

        internal async Task UploadWithRetryAsync(AttemptScope scope, string file, string payload)
        {
            var session = scope.Session;
            int foreground = _backgroundVersion;
            try { await _uploader.UploadAsync(scope, file, payload); }
            catch (GameServiceException error) when (error.StatusCode <= 0 && error.Code == GameApiClient.PendingConnectionError)
            {
                // Stay in the serial queue. Reuse the same attempt ID once, never replay
                // a superseded checkpoint or an unrelated POST such as a recommendation.
                if (!RetryStillCurrent(scope, foreground, file, payload)) throw;
                double retryAt = Time.realtimeSinceStartupAsDouble +
                    AccountRefreshPolicy.RetryInterval((float)_uploadSchedule.NextDouble(), 1, 0);
                while (Time.realtimeSinceStartupAsDouble < retryAt)
                {
                    await Awaitable.NextFrameAsync();
                    if (!ReferenceEquals(session, _sessions.Current) || !InForeground || foreground != _backgroundVersion) throw;
                }
                if (!RetryStillCurrent(scope, foreground, file, payload)) throw;
                await _uploader.UploadAsync(scope, file, payload);
            }
        }
    }
}

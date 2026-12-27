using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountRevisions
    {
        public int NotificationRevision { get; private set; }
        public int ClassroomRevision { get; private set; }
        private int _backgroundVersion;
        private bool _inForeground = true;
        public bool InForeground
        {
            get => _inForeground;
            set
            {
                if (_inForeground != value) _backgroundVersion++;
                _inForeground = value;
            }
        }
        private AccountVersions _versions, _configurationVersions;
        private bool _stateDeferred;
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private TimeSpan _probeAfter, _sampleTime;
        private DateTimeOffset _serverAtSample;
        private bool _hasServerTime;
        public DateTimeOffset ServerNow => _serverAtSample == default
            ? DateTimeOffset.UtcNow
            : _serverAtSample + (_clock.Elapsed - _sampleTime);

        // Advance a server sample independently of edits to the device's wall clock.
        private void CalibrateClock(DateTimeOffset sample, bool precise)
        {
            if (_hasServerTime && !precise) return;
            _sampleTime = _clock.Elapsed;
            _serverAtSample = sample;
            _hasServerTime = precise;
        }

        public bool HasCurrentOpeningCheck(ProgressService progress) =>
            _session != null && ReferenceEquals(progress, _progress) && !Settings.Maintenance &&
            !_stateDeferred && string.IsNullOrEmpty(SyncStatus) &&
            _session.ExpiresAtUnixMs > ServerNow.AddSeconds(AccountRefreshPolicy.StatusInterval(1f)).ToUnixTimeMilliseconds() &&
            AccountRefreshPolicy.CanReuseOpeningCheck(_configurationVersions, _versions, ServerNow);

        private async Task<AccountVersions> ReadVersionsAsync(AuthSession session, CancellationToken cancellation)
        {
            if (_clock.Elapsed < _probeAfter) return null;
            try
            {
                var versions = await SendAsync<AccountVersions>("GET", session == null ? "/sync-status" : "/me/sync-status",
                    session, null, cancellation);
                if (versions.ServerTime == default || session != null && versions.ProgressVersion == 0)
                    throw new GameServiceException("Dữ liệu phiên bản không hợp lệ.");
                CalibrateClock(versions.ServerTime, precise: true);
                return versions;
            }
            catch (GameServiceException error) when (error.StatusCode is 404 or 405)
            {
                // Keep the previous HTTP API usable during a rolling deployment.
                _probeAfter = _clock.Elapsed + TimeSpan.FromMinutes(5);
                return null;
            }
        }

        private async Task<AccountVersions> OpeningVersionsAsync(AuthSession session, CancellationToken cancellation)
        {
            try { return await ReadVersionsAsync(session, cancellation); }
            catch (GameServiceException error) when (error.StatusCode != 401 && error.StatusCode != 403)
            {
                return null; // The full snapshot remains authoritative.
            }
        }

        private void OpenRevisions(AccountVersions versions, bool rulesLoaded)
        {
            _versions = versions;
            _stateDeferred = !rulesLoaded;
            NotificationRevision++;
            ClassroomRevision++;
        }

        public async Task RefreshChangesAsync(ProgressService progress, CancellationToken cancellation)
        {
            var session = _session;
            void CheckSession()
            {
                cancellation.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_session, session) || session != null && !ReferenceEquals(progress, _progress))
                    throw new OperationCanceledException();
            }
            CheckSession();
            var latest = await ReadVersionsAsync(session, cancellation);
            CheckSession();
            var config = AccountRefreshPolicy.Compare(_configurationVersions, latest, false);
            var changes = AccountRefreshPolicy.Compare(_versions, latest, session != null);
            if ((config & AccountChanges.Settings) != 0 || latest?.Maintenance != Settings.Maintenance)
            {
                await RefreshConfigurationAsync(cancellation);
                CheckSession();
            }
            if (Settings.Maintenance)
            {
                // Only the settings data has been applied. Refresh flags and state on recovery.
                _stateDeferred = true;
                _configurationVersions = latest;
                return;
            }
            if ((config & AccountChanges.Features) != 0 || _configurationVersions?.Maintenance == true)
            {
                await RefreshFeaturesAsync(cancellation);
                CheckSession();
            }
            _configurationVersions = latest;
            if (session != null)
            {
                await SyncAsync();
                CheckSession();
                if ((changes & AccountChanges.Notifications) != 0) NotificationRevision++;
                if ((changes & AccountChanges.Classrooms) != 0) ClassroomRevision++;
                _stateDeferred |= (changes & AccountChanges.Progress) != 0;
                if (_stateDeferred && !HasPendingPracticeEvidence())
                {
                    var state = await UpdateStateAsync(session, "GET", "/me/state", null, cancellation);
                    CheckSession();
                    _stateDeferred = false;
                    if (state.LessonRules != null) changes &= ~AccountChanges.Rules;
                    else changes |= AccountChanges.Rules;
                }
            }
            if ((changes & AccountChanges.Rules) != 0)
            {
                await RefreshLessonRulesAsync(progress, cancellation);
                CheckSession();
            }
            _versions = latest;
        }
    }
}

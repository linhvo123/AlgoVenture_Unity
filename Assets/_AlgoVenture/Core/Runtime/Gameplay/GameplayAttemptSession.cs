using System;

namespace AlgoVenture.Core
{
    // Mỗi lượt chỉ yêu cầu đồng bộ khi có sự kiện mới. Hàng đợi tài khoản chịu trách nhiệm thử lại HTTP.
    internal sealed class GameplayUploadSchedule
    {
        private readonly float _interval;
        private float _nextUpload;
        private int _requestedCount;

        public GameplayUploadSchedule(Guid attempt, float now)
        {
            _interval = 15f + ((uint)attempt.GetHashCode() % 15001) / 1000f;
            _nextUpload = now + _interval;
        }

        public bool Request(float now, int count, bool urgent)
        {
            if (count <= _requestedCount || !urgent && now < _nextUpload) return false;
            _requestedCount = count;
            _nextUpload = now + _interval;
            return true;
        }
    }

    /// <summary>Ghi lại các lượt chơi của một bài bằng đồng hồ đơn điệu và nơi lưu tài khoản do môi trường chạy cung cấp.</summary>
    public sealed class GameplayAttemptSession
    {
        private readonly IAccountGame _account;
        private readonly Func<float> _now;
        private readonly LessonLaunch _launch;
        private readonly Action<Exception> _reportError;
        private GameplayAttemptRecorder _recorder;
        private Guid _issuedAttempt;
        private GameplayUploadSchedule _uploads;
        private float _started, _retryWriteAt;
        private bool _urgent, _canSuspend;
        private GameplayAttempt _restored;
        public Guid CompletedAttempt { get; private set; }
        public Guid CompletedLogId { get; private set; }
        public bool LimitReached { get; private set; }

        public GameplayAttemptSession(IAccountGame account, Func<float> now, Action<Exception> reportError, LessonLaunch launch = null)
        {
            _account = account;
            _now = now;
            _reportError = reportError;
            _launch = launch;
        }

        public Guid Begin(string lesson, int difficulty, int stage, string assignment, Guid challenge, object input,
            bool demo = false, bool serverIssued = false, int elapsedSinceIssueMs = 0)
        {
            End("abandoned", "restart");
            CompletedAttempt = Guid.Empty;
            CompletedLogId = Guid.Empty;
            bool canonical = serverIssued && challenge != _issuedAttempt;
            _issuedAttempt = serverIssued ? challenge : Guid.Empty;
            _recorder = null;
            _urgent = false;
            _canSuspend = false;
            _restored = null;
            LimitReached = false;
            if (demo || _account?.IsSignedIn != true || challenge == Guid.Empty) return challenge;
            _started = _now();
            if (canonical && assignment != null && ClassroomReplay.Supports(lesson) && _account is IClassroomRecovery recovery)
            {
                _canSuspend = true;
                _restored = recovery.RestoreGameplay(challenge);
            }
            int LogElapsed()
            {
                int elapsed = Math.Max(0, (int)Math.Round((_now() - _started) * 1000));
                // The board clock can advance past local wall time when delivery was delayed.
                // Keep the log at least as long as active play. The recorder adds the resume offset.
                if (assignment != null && _launch?.AssignmentAttemptId == challenge)
                    elapsed = Math.Max(elapsed, (int)(_launch.AssignmentRound.TotalElapsed * 1000) - elapsedSinceIssueMs);
                return elapsed;
            }
            _recorder = new GameplayAttemptRecorder(_account.AccountId, lesson, difficulty, stage,
                assignment, serverIssued ? challenge : (Guid?)null, input, _account.QueueGameplayAttempt,
                LogElapsed, persistImmediately: false,
                attemptId: canonical ? challenge : (Guid?)null, elapsedSinceIssueMs: elapsedSinceIssueMs, resume: _restored);
            Try(() => _recorder?.Flush());
            var id = Guid.Parse(_recorder.Attempt.ClientAttemptId);
            _uploads = new GameplayUploadSchedule(id, _started);
            return id;
        }

        public bool Replay(Action<GameplayAttemptEvent> action)
        {
            if (_restored == null) return false;
            foreach (var e in _restored.Log.Events)
                if (e.Kind is "action" or "stage") action(e);
            _restored = null;
            Try(() => _recorder.Pause(false));
            return true;
        }

        public void Action(string action, int? index, int? target, bool accepted, object details = null) =>
            Action(action, index, target, accepted ? "accepted" : "rejected", details);
        public void Action(string action, int? index, int? target, string outcome, object details = null)
        {
            Try(() => _recorder?.Action(action, index, target, outcome, details));
            CheckLimit();
        }
        public void Stage(object snapshot, float activeSeconds)
        {
            CompletedLogId = Guid.Empty;
            Try(() => _recorder?.Stage(snapshot, (int)Math.Floor(activeSeconds * 1000)));
        }
        public void CompleteStage(float activeSeconds, int? clientTimeScore)
        {
            if (_recorder == null || _recorder.Ended) return;
            CompletedLogId = Guid.Parse(_recorder.Attempt.ClientAttemptId);
            Try(() => _recorder.CompleteStage((int)Math.Floor(activeSeconds * 1000), clientTimeScore));
            RequestUpload(_now(), urgent: true);
        }

        public void Complete(float activeSeconds, int? clientTimeScore, bool expectOfficialResult = true,
            GameplayAction[] actions = null, int mapStage = 0)
        {
            if (_recorder?.Ended == false) CompletedLogId = Guid.Parse(_recorder.Attempt.ClientAttemptId);
            if (expectOfficialResult && _recorder?.Ended == false)
            {
                CompletedAttempt = _issuedAttempt;
                // Only the canonical server-issued attempt can restore an official claim.
                if (CompletedLogId == _issuedAttempt &&
                    (actions != null || mapStage > 0 || CollectionMixedExercise.Supports(_recorder.Attempt.Log.LessonId)))
                    _recorder.Attempt.Completion = new GameplayCompletionProof { Actions = actions, MapStage = mapStage };
            }
            End("completed", activeSeconds: activeSeconds, clientTimeScore: clientTimeScore);
        }

        public void End(string kind, string reason = null, float? activeSeconds = null, int? clientTimeScore = null)
        {
            if (_recorder == null || _recorder.Ended && !_recorder.NeedsFlush) return;
            if (_recorder.Ended) Try(_recorder.Flush);
            else if (_canSuspend && kind == "abandoned" && reason is "leave" or "application_quit")
                Try(() => _recorder.Pause(true, "hidden"));
            else Try(() => _recorder.End(kind, reason, activeSeconds.HasValue ? (int)Math.Floor(activeSeconds.Value * 1000) : null,
                    clientTimeScore, _issuedAttempt != Guid.Empty && _launch?.AssignmentAttemptId == _issuedAttempt
                        ? _launch.AssignmentRound.RawElapsedSinceIssueMs : null));
            RequestUpload(_now(), urgent: true);
        }

        public void Update(Func<bool> paused, bool hidden)
        {
            if (_recorder == null || _recorder.Ended && !_recorder.NeedsFlush) return;
            float now = _now();
            if (!_recorder.Ended)
            {
                bool pause = hidden || (paused?.Invoke() ?? false);
                if (pause != _recorder.Paused)
                {
                    try { _recorder.Pause(pause, hidden ? "hidden" : "settings"); }
                    catch (Exception error) { ReportWriteError(error); }
                    _urgent |= pause;
                    CheckLimit();
                }
            }
            if (_recorder.NeedsFlush && now >= _retryWriteAt) Try(_recorder.Flush);
            if (_urgent || _issuedAttempt != Guid.Empty) RequestUpload(now, _urgent);
        }

        private void RequestUpload(float now, bool urgent)
        {
            _urgent |= urgent;
            if (_recorder.NeedsFlush || !_account.IsSignedIn || _account.AccountId != _recorder.Attempt.OwnerUserId) return;
            if (_uploads.Request(now, _recorder.Attempt.Log.Events.Count, _urgent)) _ = _account.SyncAsync();
            _urgent = false;
        }
        private void CheckLimit()
        {
            if (LimitReached || _recorder == null || _recorder.Ended || _recorder.Attempt.Log.Events.Count < 9000) return;
            LimitReached = true;
            End("abandoned", "event_limit");
        }

        private void Try(Action write)
        {
            try { write(); }
            catch (Exception error) { ReportWriteError(error); }
        }

        private void ReportWriteError(Exception error)
        {
            _retryWriteAt = _now() + 5f;
            _reportError(error);
        }
    }
}

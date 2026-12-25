using System;

namespace AlgoVenture.Core
{
    /// <summary>Ghi lại các lượt chơi của một bài bằng đồng hồ đơn điệu và nơi lưu tài khoản do môi trường chạy cung cấp.</summary>
    public sealed class GameplayAttemptSession
    {
        private readonly IAccountGame _account;
        private readonly Func<float> _now;
        private readonly Action<Exception> _reportError;
        private GameplayAttemptRecorder _recorder;
        private Guid _issuedAttempt;
        private float _started, _nextFlush;
        public Guid CompletedAttempt { get; private set; }
        public Guid CompletedLogId { get; private set; }
        public bool LimitReached { get; private set; }

        public GameplayAttemptSession(IAccountGame account, Func<float> now, Action<Exception> reportError)
        {
            _account = account;
            _now = now;
            _reportError = reportError;
        }

        public Guid Begin(string lesson, int difficulty, int stage, string assignment, Guid challenge, object input,
            bool demo = false, bool serverIssued = false, LessonLaunch launch = null)
        {
            End("abandoned", "restart");
            CompletedAttempt = Guid.Empty;
            CompletedLogId = Guid.Empty;
            bool canonical = serverIssued && challenge != _issuedAttempt;
            _issuedAttempt = serverIssued ? challenge : Guid.Empty;
            _recorder = null;
            LimitReached = false;
            if (demo || _account?.IsSignedIn != true || challenge == Guid.Empty) return challenge;
            _started = _now();
            Try(() => _recorder = new GameplayAttemptRecorder(_account.AccountId, lesson, difficulty, stage,
                assignment, serverIssued ? challenge : (Guid?)null, input, _account.QueueGameplayAttempt,
                () => Math.Max(0, (int)Math.Round((_now() - _started) * 1000)), persistImmediately: false,
                attemptId: canonical ? challenge : (Guid?)null));
            if (_recorder != null && serverIssued)
                _recorder.Attempt.Log.DifficultyRecommendationId = launch?.TakeLevelRecommendation(lesson, difficulty, assignment, _account.AccountId);
            Try(() => _recorder?.Flush());
            return _recorder == null ? challenge : Guid.Parse(_recorder.Attempt.ClientAttemptId);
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
            _ = _account.SyncAsync();
        }

        public void Complete(float activeSeconds, int? clientTimeScore, bool expectOfficialResult = true)
        {
            if (_recorder?.Ended == false) CompletedLogId = Guid.Parse(_recorder.Attempt.ClientAttemptId);
            if (expectOfficialResult && _recorder?.Ended == false) CompletedAttempt = _issuedAttempt;
            End("completed", activeSeconds: activeSeconds, clientTimeScore: clientTimeScore);
        }

        public void End(string kind, string reason = null, float? activeSeconds = null, int? clientTimeScore = null)
        {
            bool active = _recorder != null && !_recorder.Ended;
            Try(() => _recorder?.End(kind, reason, activeSeconds.HasValue ? (int)Math.Floor(activeSeconds.Value * 1000) : null,
                clientTimeScore));
            if (active && _account?.IsSignedIn == true) _ = _account.SyncAsync();
        }
        public void Update(Func<bool> paused, bool hidden)
        {
            Try(() => _recorder?.Pause(hidden || (paused?.Invoke() ?? false), hidden ? "hidden" : "settings"));
            float now = _now();
            if (now < _nextFlush) return;
            _nextFlush = now + 2;
            CheckLimit();
            Try(() => _recorder?.Flush());
            if (_issuedAttempt != Guid.Empty && _recorder?.Ended == false) _ = _account.SyncAsync();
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
            catch (Exception error) { _reportError(error); }
        }
    }
}

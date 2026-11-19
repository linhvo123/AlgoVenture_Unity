using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    /// <summary>Shared lifecycle and durable input logging; gameplay controllers supply actual inputs.</summary>
    internal sealed class GameplayTelemetry : MonoBehaviour
    {
        private IAccountGame _account;
        private Func<bool> _paused;
        private Action _restart;
        internal bool LimitReached { get; private set; }
        private GameplayAttemptRecorder _recorder;
        private float _started, _nextFlush;
        private bool _background, _unfocused;
        private Guid _issuedAttempt, _completedAttempt;
        private Action _refreshResult;

        internal IAccountGame Account => _account;
        internal Guid CompletedAttempt => _completedAttempt;

        internal static GameplayTelemetry Attach(GameObject owner, IAccountGame account, Func<bool> paused, Action restart)
        {
            var telemetry = owner.AddComponent<GameplayTelemetry>();
            telemetry._account = account;
            telemetry._paused = paused;
            telemetry._restart = restart;
            return telemetry;
        }

        internal Guid Begin(string lesson, int difficulty, int stage, string assignment, Guid challenge, object input, bool demo = false, bool serverIssued = false)
        {
            End("abandoned", "restart");
            WatchResult(null);
            _completedAttempt = Guid.Empty;
            bool canonical = serverIssued && challenge != _issuedAttempt;
            _issuedAttempt = serverIssued ? challenge : Guid.Empty;
            _recorder = null;
            LimitReached = false;
            if (demo || _account?.IsSignedIn != true || challenge == Guid.Empty) return challenge;
            _started = Time.realtimeSinceStartup;
            Try(() => _recorder = new GameplayAttemptRecorder(_account.AccountId, lesson, difficulty, stage,
                assignment, serverIssued ? challenge : (Guid?)null, input, _account.QueueGameplayAttempt,
                () => Mathf.Max(0, Mathf.RoundToInt((Time.realtimeSinceStartup - _started) * 1000)), persistImmediately: false,
                attemptId: canonical ? challenge : (Guid?)null));
            Try(() => _recorder?.Flush());
            return _recorder == null ? challenge : Guid.Parse(_recorder.Attempt.ClientAttemptId);
        }

        internal void Action(string action, int? index, int? target, bool accepted, object details = null) =>
            Action(action, index, target, accepted ? "accepted" : "rejected", details);
        internal void Action(string action, int? index, int? target, string outcome, object details = null)
        {
            Try(() => _recorder?.Action(action, index, target, outcome, details));
            CheckLimit();
        }
        internal void Stage(object snapshot, float activeSeconds) =>
            Try(() => _recorder?.Stage(snapshot, Mathf.FloorToInt(activeSeconds * 1000)));
        internal void CompleteStage(float activeSeconds, int? clientTimeScore)
        {
            if (_recorder == null || _recorder.Ended) return;
            Try(() => _recorder.CompleteStage(Mathf.FloorToInt(activeSeconds * 1000), clientTimeScore));
            _ = _account.SyncAsync();
        }

        internal void Complete(float activeSeconds, int? clientTimeScore, bool expectOfficialResult = true)
        {
            if (expectOfficialResult && _recorder?.Ended == false) _completedAttempt = _issuedAttempt;
            End("completed", activeSeconds: activeSeconds, clientTimeScore: clientTimeScore);
        }

        internal void End(string kind, string reason = null, float? activeSeconds = null, int? clientTimeScore = null)
        {
            bool active = _recorder != null && !_recorder.Ended;
            Try(() => _recorder?.End(kind, reason, activeSeconds.HasValue ? Mathf.FloorToInt(activeSeconds.Value * 1000) : null,
                clientTimeScore));
            if (active && _account?.IsSignedIn == true) _ = _account.SyncAsync();
        }
        private void Update()
        {
            Try(() => _recorder?.Pause(_background || _unfocused || (_paused?.Invoke() ?? false),
                _background || _unfocused ? "hidden" : "settings"));
            if (Time.realtimeSinceStartup < _nextFlush) return;
            _nextFlush = Time.realtimeSinceStartup + 2;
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

        private void OnGUI()
        {
            if (!LimitReached) return;
            float width = Mathf.Min(460, Screen.width - 32);
            GUILayout.BeginArea(new Rect((Screen.width - width) / 2, Screen.height / 2 - 80, width, 160), GUI.skin.box);
            GUILayout.Label("Lượt chơi quá dài. Nhật ký đã được giữ lại. Hãy bắt đầu lượt mới để tiếp tục.");
            if (GUILayout.Button("Bắt đầu lượt mới", GUILayout.Height(44))) _restart?.Invoke();
            GUILayout.EndArea();
        }

        private void OnApplicationFocus(bool focus) { _unfocused = !focus; Update(); }
        private void OnApplicationPause(bool pause) { _background = pause; Update(); }
        private void OnApplicationQuit() => End("abandoned", "application_quit");
        internal void WatchResult(Action refresh)
        {
            if (_account == null) return;
            if (_refreshResult != null) _account.SyncChanged -= _refreshResult;
            _refreshResult = refresh;
            if (refresh != null) _account.SyncChanged += refresh;
        }

        private void OnDestroy()
        {
            WatchResult(null);
            End("abandoned", "leave");
        }
        private static void Try(Action write)
        {
            try { write(); }
            catch (Exception error) { Debug.LogWarning("Gameplay log could not be persisted (" + error.GetType().Name + ")."); }
        }
    }
}

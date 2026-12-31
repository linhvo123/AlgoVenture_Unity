using System;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    /// <summary>Quản lý vòng đời và lưu bền vững nhật ký thao tác dùng chung. Các bộ điều khiển gameplay cung cấp thao tác thực tế.</summary>
    internal sealed class GameplayTelemetry : MonoBehaviour
    {
        private IAccountGame _account;
        private LessonLaunch _launch;
        private Func<bool> _paused;
        private Action _restart;
        private GameplayAttemptSession _attempt;
        private bool _background, _unfocused;
        private Action _refreshResult;

        internal bool LimitReached => _attempt.LimitReached;
        internal IAccountGame Account => _account;
        internal Guid CompletedAttempt => _attempt.CompletedAttempt;
        internal Guid CompletedLogId => _attempt.CompletedLogId;

        internal static GameplayTelemetry Attach(GameObject owner, ApplicationServices services, Func<bool> paused, Action restart)
        {
            var telemetry = owner.AddComponent<GameplayTelemetry>();
            telemetry._account = services.Account;
            telemetry._launch = services.PendingLesson;
            telemetry._attempt = new GameplayAttemptSession(services.Account, () => Time.realtimeSinceStartup, error =>
                Debug.LogWarning("Gameplay log could not be persisted (" + error.GetType().Name + ")."), telemetry._launch);
            telemetry._paused = paused;
            telemetry._restart = restart;
            return telemetry;
        }

        internal void TrackAssignmentTime(LessonRoundSession session, Guid attempt)
        {
            session.TrackElapsedTime(() => Time.realtimeSinceStartupAsDouble);
            session.BindAssignmentBoard(_launch, _account, attempt);
        }

        internal Guid Begin(string lesson, int difficulty, int stage, string assignment, Guid challenge, object input,
            bool demo = false, bool serverIssued = false, int elapsedSinceIssueMs = 0)
        {
            WatchResult(null);
            return _attempt.Begin(lesson, difficulty, stage, assignment, challenge, input, demo, serverIssued, elapsedSinceIssueMs);
        }

        internal bool Replay(Action<GameplayAttemptEvent> action) => _attempt.Replay(action);

        internal void Action(LessonMoveEvent move) =>
            _attempt.Action(move.Action, move.Index, move.Target, move.Outcome, move.Details);
        internal void Action(string action, int? index, int? target, bool accepted, object details = null) =>
            _attempt.Action(action, index, target, accepted, details);
        internal void Action(string action, int? index, int? target, string outcome, object details = null) =>
            _attempt.Action(action, index, target, outcome, details);
        internal void Stage(object snapshot, float activeSeconds) => _attempt.Stage(snapshot, activeSeconds);
        internal void CompleteStage(float activeSeconds, int? clientTimeScore) =>
            _attempt.CompleteStage(activeSeconds, clientTimeScore);
        internal void Complete(float activeSeconds, int? clientTimeScore, bool expectOfficialResult = true,
            GameplayAction[] actions = null, int mapStage = 0) =>
            _attempt.Complete(activeSeconds, clientTimeScore, expectOfficialResult, actions, mapStage);
        internal void CompleteLinked(LinkedLessonProgress progress, LessonRoundSession round, int stage, Guid attempt,
            Func<GameplayAction[]> proof)
        {
            try { progress.CompleteIfWon(round, stage, attempt, proof, _attempt); }
            catch (Exception error) { Debug.LogWarning($"Could not save linked-list progress ({error.GetType().Name})."); }
        }

        internal void End(string kind, string reason = null, float? activeSeconds = null, int? clientTimeScore = null) =>
            _attempt.End(kind, reason, activeSeconds, clientTimeScore);

        private void Update() => _attempt?.Update(_paused, _background || _unfocused);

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
    }
}

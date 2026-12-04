using System;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public sealed class BubbleLessonRound
    {
        private readonly BubbleLessonSetup _setup;
        private readonly ApplicationServices _services;
        private bool _paused, _winSaved, _limitReached;
        private string _resultAttemptId;
        private BubbleNextAction _guestAdvice;

        public BubbleSort Model { get; }
        public LessonRoundSession Session { get; }
        public BubbleAttempt Attempt { get; private set; }
        public Guid OfficialResultAttempt { get; private set; }
        public Guid ResultLogId => Guid.TryParse(_resultAttemptId, out var id) ? id : Guid.Empty;
        public bool AttemptQueued { get; private set; }
        public Task ResultSync { get; private set; }

        public BubbleLessonRound(BubbleLessonSetup setup, ApplicationServices services)
        {
            _setup = setup;
            _services = services;
            Model = BubbleSort.Challenge(setup.Input, setup.SortOrder);
            Session = new LessonRoundSession(setup.TimeLimit, () => Model.Finished, () => Model.Mistakes, () => _limitReached);
            Session.Elapsed = setup.Elapsed;
        }

        public void StartAttempt(BubbleChallenge challenge, bool difficultyIssued, string recommendationId, LessonLaunch launch = null)
        {
            if (!_services.IsSignedIn && !(_setup.UsesNextActions && _services.Authentication is IGuestBubbleTransfers)) return;
            var attempt = BubbleAttempt.Start(challenge?.ClientAttemptId, _setup.Level, _setup.Input);
            if (challenge?.ElapsedSinceIssueMs > 0)
                attempt.Log.StartedAt = DateTime.UtcNow.AddMilliseconds(-challenge.ElapsedSinceIssueMs).ToString("O");
            attempt.ServerIssuedDifficulty = challenge != null && difficultyIssued;
            if (_services.IsSignedIn && attempt.ServerIssuedDifficulty && _setup.UsesNextActions)
                attempt.Log.DifficultyRecommendationId = launch?.TakeLevelRecommendation("bubble", _setup.Level, _setup.AssignmentId, _services.Account.AccountId);
            if (_services.IsSignedIn) attempt.OwnerUserId = _services.Account.AccountId;
            else attempt.Log.GuestTrialId = _services.GuestProgress.StartGuestBubbleTrial();
            attempt.Log.TimeLimitSeconds = _setup.TimeLimit;
            attempt.Log.TimingRulesVersion = 1;
            attempt.Log.SortOrder = _setup.SortOrder;
            if (_setup.AssignmentId != null)
            {
                attempt.Log.AssignmentId = _setup.AssignmentId;
                attempt.Log.Source = "classroom";
            }
            if (_setup.Practice != null)
            {
                attempt.Log.Activity = "supplementary";
                attempt.Log.ExerciseId = _setup.Practice.Id;
                attempt.Log.RecommendationId = recommendationId;
            }
            Attempt = attempt;
        }

        private int ElapsedMs => Math.Min(_setup.TimeLimit * 1000 - 1, (int)(Session.Elapsed * 1000));

        public BubbleMoveResult Move(int id, int target, string inputMethod) =>
            Session.Ended ? BubbleMoveResult.Ignored : Attempt?.Move(Model, id, target, inputMethod, ElapsedMs) ?? Model.Move(id, target);

        public bool SetPaused(bool paused, bool hidden)
        {
            if (Attempt == null || _paused == paused) return false;
            _paused = paused;
            Attempt.RecordLifecycle(paused ? "pause" : "resume", ElapsedMs, paused ? (hidden ? "hidden" : "settings") : null);
            return true;
        }

        private void Save(BubbleAttempt attempt)
        {
            if (attempt.Log.GuestTrialId.HasValue && _services.Authentication is IGuestBubbleTransfers guest)
                guest.SaveGuestBubbleAttempt(attempt);
            else _services.Account.Queue(attempt);
        }

        public bool Checkpoint()
        {
            if (Attempt?.Log.Events.Count is not > 0) return false;
            Save(Attempt);
            return _limitReached = Attempt.Log.Events.Count >= 1900;
        }

        public bool Leave() => End(Model.Finished ? "completed" : "abandoned", Model.Finished ? null : "leave");

        public bool End(string kind, string reason = null)
        {
            if (kind == "timed_out") CaptureResult(false);
            var attempt = Attempt;
            Attempt = null;
            if (attempt == null) return false;
            int timestamp = kind == "timed_out" && Session.Elapsed >= Session.TimeLimit ? _setup.TimeLimit * 1000 : ElapsedMs;
            attempt.RecordLifecycle(kind, timestamp, reason, kind == "completed" ? Session.TimeScore : null);
            Save(attempt);
            if (!attempt.Log.GuestTrialId.HasValue)
            {
                var sync = _services.Account.SyncAsync();
                if (_setup.UsesNextActions && kind is "completed" or "timed_out") ResultSync = sync;
            }
            return true;
        }

        public BubbleLessonSetup.Completion? SaveWin(Action<Exception> reportQueueError)
        {
            if (_winSaved || !Session.Won) return null;
            _winSaved = true;
            CaptureResult(true);
            var completion = _setup.CompletionFor(_services.Account, Attempt, out var official);
            OfficialResultAttempt = official;
            try { AttemptQueued = End("completed"); }
            catch (Exception error) { reportQueueError(error); }
            if (completion == BubbleLessonSetup.Completion.LocalProgress)
                _services.Progress.CompleteBubbleLevel(_setup.Level, recordGuestPractice: !_services.IsSignedIn,
                    stars: _setup.UsesNextActions ? Session.Stars : 0);
            return completion;
        }

        private void CaptureResult(bool completed)
        {
            if (!_setup.UsesNextActions) return;
            _resultAttemptId = Attempt?.Log.GuestTrialId == null ? Attempt?.ClientAttemptId : null;
            if (_resultAttemptId != null) return;
            _guestAdvice = BubbleNextAction.FromGuestResult(_setup.Level, completed, (int)Session.Elapsed, Model.Swaps, Model.Mistakes);
            _services.Progress.SetBubbleNextAction(_guestAdvice);
        }

        public BubbleNextAction ResultAdvice(bool journeyComplete)
        {
            if (!_setup.UsesNextActions || journeyComplete) return null;
            var saved = _services.Progress.BubbleNextAction;
            return _resultAttemptId != null && saved?.attemptId == _resultAttemptId ? saved : _guestAdvice;
        }

        public bool WaitingForReplay(BubbleNextAction advice, bool journeyComplete) =>
            advice == null && _setup.UsesNextActions && ResultSync is { IsCompleted: false } &&
            BubbleLessonSetup.CanUseAdaptiveReplay(_services.Account) && !journeyComplete;
    }
}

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
        private string _terminalKind;
        private BubbleLessonSetup.Completion? _completion;
        private GameplayUploadSchedule _uploads;
        private BubbleNextAction _guestAdvice;

        public BubbleSort Model { get; }
        public LessonRoundSession Session { get; }
        public BubbleAttempt Attempt { get; private set; }
        public Guid OfficialResultAttempt { get; private set; }
        public Guid ResultLogId => Guid.TryParse(_resultAttemptId, out var id) ? id : Guid.Empty;
        public bool AttemptQueued { get; private set; }
        public bool NeedsSaveRetry { get; private set; }
        public bool Ending => _terminalKind != null;
        public Task ResultSync { get; private set; }

        public BubbleLessonRound(BubbleLessonSetup setup, ApplicationServices services)
        {
            _setup = setup;
            _services = services;
            Model = BubbleSort.Challenge(setup.Input, setup.SortOrder);
            Session = new LessonRoundSession(setup.TimeLimit, () => Model.Finished, () => Model.Mistakes, () => _limitReached);
            Session.Elapsed = setup.Elapsed;
            if (setup.AssignmentId != null && services?.PendingLesson?.AssignmentId == setup.AssignmentId)
                Session.BindAssignmentDeadline(services.PendingLesson, () => AccountRefreshPolicy.NowFor(services.Account));
        }

        public void StartAttempt(BubbleChallenge challenge, bool difficultyIssued, string recommendationId, float now = 0)
        {
            if (!_services.IsSignedIn && !(_setup.UsesNextActions && _services.Authentication is IGuestBubbleTransfers)) return;
            var attempt = BubbleAttempt.Start(challenge?.ClientAttemptId, _setup.Level, _setup.Input);
            if (challenge?.ElapsedSinceIssueMs > 0)
                attempt.Log.StartedAt = DateTime.UtcNow.AddMilliseconds(-challenge.ElapsedSinceIssueMs).ToString("O");
            attempt.ServerIssuedDifficulty = challenge != null && difficultyIssued;
            if (_services.IsSignedIn) attempt.OwnerUserId = _services.Account.AccountId;
            else attempt.Log.GuestTrialId = _services.GuestProgress.StartGuestBubbleTrial();
            attempt.Log.TimeLimitSeconds = _setup.TimeLimit;
            attempt.Log.TimingRulesVersion = 1;
            attempt.Log.SortOrder = _setup.SortOrder;
            if (_setup.AssignmentId != null)
            {
                if (_services.PendingLesson?.AssignmentId == _setup.AssignmentId &&
                    Guid.TryParse(challenge?.ClientAttemptId, out var board))
                    Session.BindAssignmentBoard(_services.PendingLesson, _services.Account, board);
                attempt.Log.AssignmentId = _setup.AssignmentId;
                attempt.Log.Source = "classroom";
            }
            if (_setup.Practice != null)
            {
                attempt.Log.Activity = "supplementary";
                attempt.Log.ExerciseId = _setup.Practice.Id;
                attempt.Log.RecommendationId = recommendationId;
            }
            if (_setup.AssignmentId != null && _services.Account is IClassroomRecovery recovery &&
                Guid.TryParse(challenge?.ClientAttemptId, out var issued) && recovery.RestoreBubble(issued) is BubbleAttempt saved)
            {
                ClassroomReplay.Replay(Model, attempt, saved);
                attempt = saved;
                _paused = saved.Log.Events[^1].Kind == "pause";
                Session.Elapsed = Math.Max(Session.Elapsed, saved.Log.Events[^1].ElapsedMs / 1000f);
            }
            Attempt = attempt;
            if (_services.IsSignedIn && Guid.TryParse(attempt.ClientAttemptId, out var id))
                _uploads = new GameplayUploadSchedule(id, now);
        }

        private int ElapsedMs => Math.Min(_setup.TimeLimit * 1000 - 1, (int)(Session.Elapsed * 1000));

        public BubbleMoveResult Move(int id, int target, string inputMethod) =>
            Ending || !Session.CanAcceptInput() ? BubbleMoveResult.Ignored : Attempt?.Move(Model, id, target, inputMethod, ElapsedMs) ?? Model.Move(id, target);

        public bool SetPaused(bool paused, bool hidden)
        {
            if (Attempt == null || Ending || Session.Ended || _paused == paused) return false;
            _paused = paused;
            // Bubble events are append-only and nondecreasing. A provisional clock
            // at the limit must not pin the next move above the server's correction.
            int timestamp = Session.NeedsTimeCheck ? (int)(_setup.Elapsed * 1000) : ElapsedMs;
            Attempt.RecordLifecycle(paused ? "pause" : "resume", timestamp, paused ? (hidden ? "hidden" : "settings") : null);
            return true;
        }

        private void Save(BubbleAttempt attempt)
        {
            if (attempt.Log.GuestTrialId.HasValue && _services.Authentication is IGuestBubbleTransfers guest)
                guest.SaveGuestBubbleAttempt(attempt);
            else _services.Account.Queue(attempt);
        }

        public void UpdateSync(float now)
        {
            if (Attempt == null || Ending || NeedsSaveRetry || _uploads == null ||
                !_services.IsSignedIn || _services.Account.AccountId != Attempt.OwnerUserId) return;
            if (_uploads.Request(now, Attempt.Log.Events.Count, urgent: _paused)) _ = _services.Account.SyncAsync();
        }

        public bool Checkpoint()
        {
            if (Ending || Attempt?.Log.Events.Count is not > 0) return false;
            NeedsSaveRetry = true;
            Save(Attempt);
            NeedsSaveRetry = false;
            return _limitReached = Attempt.Log.Events.Count >= 1900;
        }

        public bool Leave() => End(Model.Finished ? "completed" : "abandoned", Model.Finished ? null : "leave");

        public bool End(string kind, string reason = null)
        {
            if (_setup.AssignmentId != null && _services.Account is IClassroomRecovery && Attempt != null &&
                !Ending && kind == "abandoned" && reason == "leave")
            {
                SetPaused(true, true);
                Checkpoint();
                UpdateSync(0);
                return false;
            }
            var attempt = Attempt;
            // Khách không có nhật ký chuyển tài khoản vẫn có đề xuất sau khi hết giờ.
            if (attempt == null && (Ending && !NeedsSaveRetry || (_terminalKind ?? kind) != "timed_out")) return false;
            // Giữ nguyên sự kiện kết thúc, kể cả khi thoát màn sau một lần ghi thất bại.
            if (!Ending)
            {
                int timestamp = kind == "timed_out" && Session.Elapsed >= Session.TimeLimit ? _setup.TimeLimit * 1000 : ElapsedMs;
                attempt?.RecordLifecycle(kind, timestamp, reason, kind == "completed" ? Session.TimeScore : null,
                    Session.RawElapsedSinceIssueMs);
                _terminalKind = kind;
            }
            NeedsSaveRetry = true;
            if (_terminalKind == "timed_out") CaptureResult(false);
            if (attempt != null) Save(attempt);
            if (_terminalKind == "timed_out" && _guestAdvice != null)
                _services.Progress.SetBubbleNextAction(_guestAdvice);
            NeedsSaveRetry = false;
            if (attempt == null) return false;
            Attempt = null;
            if (!attempt.Log.GuestTrialId.HasValue)
            {
                var sync = _services.Account.SyncAsync();
                if (_setup.UsesNextActions && _terminalKind is "completed" or "timed_out") ResultSync = sync;
            }
            return true;
        }

        public BubbleLessonSetup.Completion? SaveWin(Action<Exception> reportQueueError)
        {
            if (_winSaved || !Session.Won) return null;
            NeedsSaveRetry = true;
            if (!_completion.HasValue)
            {
                CaptureResult(true);
                _completion = _setup.CompletionFor(_services.Account, Attempt, out var official);
                OfficialResultAttempt = official;
            }
            try { AttemptQueued |= End("completed"); }
            catch (Exception error) { reportQueueError(error); return null; }
            NeedsSaveRetry = true;
            if (_completion == BubbleLessonSetup.Completion.LocalProgress)
                _services.Progress.CompleteBubbleLevel(_setup.Level, recordGuestPractice: !_services.IsSignedIn,
                    stars: _setup.UsesNextActions ? Session.Stars : 0);
            if (_guestAdvice != null) _services.Progress.SetBubbleNextAction(_guestAdvice);
            NeedsSaveRetry = false;
            _winSaved = true;
            return _completion;
        }

        private void CaptureResult(bool completed)
        {
            if (!_setup.UsesNextActions) return;
            _resultAttemptId = Attempt?.Log.GuestTrialId == null ? Attempt?.ClientAttemptId : null;
            if (_resultAttemptId != null) return;
            _guestAdvice ??= BubbleNextAction.FromGuestResult(_setup.Level, completed, (int)Session.Elapsed, Model.Swaps, Model.Mistakes);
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

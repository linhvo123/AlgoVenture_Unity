using System;

namespace AlgoVenture.Core
{
    public interface ILessonBoard
    {
        bool Finished { get; }
        int Mistakes { get; }
    }
    // LessonRoundSession giữ thời gian và kết quả tạm tính.
    public sealed class LessonRoundSession
    {
        private readonly Func<bool> _completed;
        private readonly Func<int> _mistakes;
        private readonly Func<bool> _failed;
        private Func<double> _clock;
        private LessonLaunch _assignment;
        private Func<DateTimeOffset> _serverNow;
        private double _stageStart, _lastAdvance;
        private double? _issueTick;
        private const double GapSeconds = 2;
        private bool _pollBoard, _retriedStaleSample, _expiryChecked;
        private bool TracksBoard => _pollBoard && _clock != null && _assignment?.AssignmentRound == this;
        private bool StageExpired => LessonTiming.Expired(Elapsed, TimeLimit, _mistakes());
        public bool NeedsTimeCheck { get; private set; }
        public float Elapsed { get; set; }
        public float TimeLimit { get; private set; }
        public float ElapsedBeforeStage { get; private set; }
        public float TotalElapsed => ElapsedBeforeStage + Elapsed;
        // Freeze at the last gameplay tick, before animations, disk writes and network retries.
        // Only the server knows how much maintenance elapsed before a restored board.
        public long? RawElapsedSinceIssueMs => _issueTick is double issued
            ? Math.Max((long)Math.Floor(TotalElapsed * 1000), (long)Math.Round((_lastAdvance - issued) * 1000))
            : null;
        public bool TimedOut { get; private set; }
        public bool Won => !TimedOut && _completed();
        public bool Failed => _failed?.Invoke() == true;
        public bool Ended => TimedOut || _completed() || Failed;
        private float StageRemaining => LessonTiming.Remaining(Elapsed, TimeLimit, _mistakes());
        private float AssignmentRemaining => _assignment?.AssignmentDeadline is DateTimeOffset due
            ? Math.Max(0, (float)(due - _serverNow()).TotalSeconds) : float.PositiveInfinity;
        public float Remaining => Math.Min(StageRemaining, AssignmentRemaining);
        public float Used => LessonTiming.GetCappedElapsedWithPenalty(Elapsed, TimeLimit, _mistakes());
        // The calendar deadline limits play, but must not count as a time penalty for scoring.
        public int TimeScore => LessonTiming.TimeScore((int)Math.Ceiling(StageRemaining), TimeLimit);
        public int Stars => TimedOut || Failed ? 0 : LessonTiming.Stars(Elapsed, TimeLimit, _mistakes());

        public LessonRoundSession(float timeLimit, Func<bool> completed, Func<int> mistakes, Func<bool> failed = null)
        {
            _completed = completed;
            _mistakes = mistakes;
            _failed = failed;
            TimeLimit = timeLimit;
        }

        public static LessonRoundSession ForBoard(float limit, Func<ILessonBoard> currentBoard) =>
            new LessonRoundSession(limit, () => currentBoard().Finished, () => currentBoard().Mistakes);

        // An assigned attempt keeps running in the background. A resumed process is initialized
        // with the server's elapsed time, which already excludes any maintenance interval.
        public void TrackElapsedTime(Func<double> monotonicClock)
        {
            _clock = monotonicClock ?? throw new ArgumentNullException(nameof(monotonicClock));
            _lastAdvance = _clock();
            _stageStart = _lastAdvance - Elapsed;
        }

        // Clients without a server clock can still record the board ID and enforce
        // the local deadline. They cannot resolve an asynchronous timing request.
        public void BindAssignmentBoard(LessonLaunch launch, IAccountGame account, Guid attempt) =>
            BindAssignmentDeadline(launch, () => AccountRefreshPolicy.NowFor(account), attempt, account is IAccountRevisions);

        public void BindAssignmentDeadline(LessonLaunch launch, Func<DateTimeOffset> serverNow, Guid attempt = default,
            bool pollBoard = true)
        {
            _assignment = launch?.AssignmentId != null ? launch : null;
            _serverNow = serverNow ?? throw new ArgumentNullException(nameof(serverNow));
            if (_assignment != null && attempt != Guid.Empty)
            {
                if (_assignment.AssignmentAttemptId != attempt) _issueTick = null;
                _assignment.BindBoard(attempt, this);
                NeedsTimeCheck = _pollBoard = pollBoard;
            }
        }

        // Called once on receipt of a board and on subsequent access polls. The server has
        // already deducted overlapping maintenance. Legacy courses share a board across stages.
        public void AcceptBoardTime(long? elapsedMs, DateTimeOffset? sampledAt, long? rawElapsedSinceIssueMs = null)
        {
            bool requested = NeedsTimeCheck;
            NeedsTimeCheck = false;
            if (!TracksBoard || Ended) return;
            double tick = _clock();
            if (elapsedMs is >= 0)
            {
                double transit = sampledAt.HasValue ? Math.Max(0, (_serverNow() - sampledAt.Value).TotalSeconds) : 0;
                // A shared-board sample can predate the start of this stage. Subtract
                // earlier stages after including transit, then clamp the net duration.
                double boardSeconds = elapsedMs.Value / 1000d;
                double atSample = Math.Max(0, boardSeconds - ElapsedBeforeStage);
                double atReceipt = Math.Max(0, boardSeconds + transit - ElapsedBeforeStage);
                // An in-flight poll can predate a suspension or the final tick. Request one
                // fresh reading instead of treating the whole interval as network delay.
                bool crossedLimit = !LessonTiming.Expired((float)atSample, TimeLimit, _mistakes()) &&
                    LessonTiming.Expired((float)atReceipt, TimeLimit, _mistakes());
                if (!_retriedStaleSample && (crossedLimit || transit > GapSeconds &&
                    (requested || tick - _lastAdvance > GapSeconds)))
                {
                    NeedsTimeCheck = _retriedStaleSample = true;
                    ChargeTime(tick);
                    return;
                }
                if (rawElapsedSinceIssueMs is long raw && raw >= elapsedMs.Value)
                {
                    // A delayed sample may advance the estimate but must never rewind this clock.
                    double issued = tick - (raw / 1000d + transit);
                    _issueTick = Math.Min(_issueTick ?? issued, issued);
                }
                _stageStart = tick - atReceipt;
            }
            _retriedStaleSample = false;
            // A failed check counts all local time. A successful one can restore time
            // only from the board sample net of server-confirmed maintenance.
            _lastAdvance = tick;
            Elapsed = Math.Min(TimeLimit, (float)(_lastAdvance - _stageStart));
            _expiryChecked = StageExpired;
        }

        private void ChargeTime(double tick)
        {
            if (TracksBoard && tick - _lastAdvance > GapSeconds) NeedsTimeCheck = true;
            _lastAdvance = tick;
            Elapsed = Math.Min(TimeLimit, Math.Max(Elapsed, (float)(tick - _stageStart)));
        }

        // Unity can dispatch a pointer event before the lesson's Update. Sample again
        // at the input boundary so the last move never wins on a pre-suspension clock.
        public bool CanAcceptInput()
        {
            if (Ended) return false;
            if (!TracksBoard) return true;
            ChargeTime(_clock());
            if (StageExpired && !_expiryChecked) NeedsTimeCheck = true;
            return !NeedsTimeCheck && !StageExpired && AssignmentRemaining > 0;
        }

        public bool Advance(float delta)
        {
            if (!Ended)
            {
                if (_clock == null) Elapsed = Math.Min(TimeLimit, Elapsed + delta);
                else ChargeTime(_clock());
                CheckDeadline();
            }
            return TimedOut;
        }

        public bool CheckDeadline()
        {
            if (Ended) return TimedOut;
            // An entire maintenance interval can fit between two normal polls, even
            // without dropped frames. The instructor's calendar deadline always wins.
            if (AssignmentRemaining <= 0) TimedOut = true;
            else if (StageExpired)
            {
                if (TracksBoard && !_expiryChecked) NeedsTimeCheck = true;
                else TimedOut = true;
            }
            if (TimedOut) NeedsTimeCheck = false;
            return TimedOut;
        }

        public void StartStage(float timeLimit, bool resetAttempt = false)
        {
            ElapsedBeforeStage = resetAttempt ? 0 : TotalElapsed;
            Elapsed = 0;
            if (_clock != null) _stageStart = _lastAdvance = _clock();
            _expiryChecked = _retriedStaleSample = false;
            TimedOut = false;
            TimeLimit = timeLimit;
        }
    }
}

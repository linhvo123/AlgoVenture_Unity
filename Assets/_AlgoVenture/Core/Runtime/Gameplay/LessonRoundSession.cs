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
        public float Elapsed { get; set; }
        public float TimeLimit { get; private set; }
        public float ElapsedBeforeStage { get; private set; }
        public float TotalElapsed => ElapsedBeforeStage + Elapsed;
        public bool TimedOut { get; private set; }
        public bool Won => !TimedOut && _completed();
        public bool Failed => _failed?.Invoke() == true;
        public bool Ended => TimedOut || _completed() || Failed;
        public float Remaining => LessonTiming.Remaining(Elapsed, TimeLimit, _mistakes());
        public float Used => LessonTiming.GetCappedElapsedWithPenalty(Elapsed, TimeLimit, _mistakes());
        public int TimeScore => LessonTiming.TimeScore((int)Math.Ceiling(Remaining), TimeLimit);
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

        public bool Advance(float delta)
        {
            if (!Ended)
            {
                Elapsed = Math.Min(TimeLimit, Elapsed + delta);
                TimedOut = LessonTiming.Expired(Elapsed, TimeLimit, _mistakes());
            }
            return TimedOut;
        }

        public bool CheckDeadline()
        {
            if (!Ended) TimedOut = LessonTiming.Expired(Elapsed, TimeLimit, _mistakes());
            return TimedOut;
        }

        public void StartStage(float timeLimit, bool resetAttempt = false)
        {
            ElapsedBeforeStage = resetAttempt ? 0 : TotalElapsed;
            Elapsed = 0;
            TimedOut = false;
            TimeLimit = timeLimit;
        }
    }
}

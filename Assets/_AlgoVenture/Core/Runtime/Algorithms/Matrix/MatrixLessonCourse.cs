using System;

namespace AlgoVenture.Core
{
    public sealed class MatrixLessonCourse
    {
        public event Action<LessonMoveEvent> Moved;
        public LessonCourseStages Stages { get; }
        public MatrixExercise Board { get; private set; }
        public LessonRoundSession Session { get; }

        public MatrixLessonCourse(MatrixAlgorithm algorithm, LessonChallenge challenge, bool demo, float fallbackLimit, int previewStage = 0)
        {
            Stages = new LessonCourseStages(demo, challenge, fallbackLimit, previewStage);
            Board = MatrixExercise.ForLesson(algorithm, challenge, demo, previewStage);
            Session = new LessonRoundSession(Stages.TimeLimit(Board.Stage), () => Board.PhaseComplete, () => Board.StageMistakes);
        }

        public LessonStageChange Next(AttemptSyncState? receipt) => Stages.Next(Session.Won, Board.Finished, receipt);

        public bool Advance()
        {
            if (Next(null) != LessonStageChange.AdvanceLocally || !Board.Advance()) return false;
            Session.StartStage(Stages.TimeLimit(Board.Stage));
            return true;
        }

        public bool Select(int cell)
        {
            if (Session.Ended) return false;
            bool accepted = Board.Select(cell);
            Moved?.Invoke(new LessonMoveEvent("select", cell, null, accepted ? "accepted" : "rejected"));
            return accepted;
        }

        public bool Place(int card, int cell)
        {
            if (Session.Ended) return false;
            bool accepted = Board.Place(card, cell);
            Moved?.Invoke(new LessonMoveEvent("place", card, cell, accepted ? "accepted" : "rejected"));
            return accepted;
        }

        public bool Backtrack()
        {
            int from = Board.DepthCurrent;
            if (Session.Ended || !Board.Backtrack()) return false;
            Moved?.Invoke(new LessonMoveEvent("backtrack", from, null, "accepted"));
            return true;
        }

        public void SeekDemo(int actions) => Board = MatrixDemo.Seek(Board.Algorithm, Board.Graph, actions);
    }
}

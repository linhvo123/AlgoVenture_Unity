using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class TreeLessonCourse
    {
        private readonly TreeLessonKind _lesson;
        private readonly bool _demo;
        private readonly LessonChallenge _challenge;
        private readonly Random _random = new Random();
        private int _seed;
        public LessonCourseStages Stages { get; }
        public LessonRoundSession Session { get; }
        public TreeLessonRound State { get; private set; }
        public int Index { get; private set; }
        public int Mistakes { get; set; }
        public bool Final => Stages.ClassroomStage > 0 || Index + 1 == TreeLessonRound.RoundCount(_lesson, _demo);
        public GameplayAction[][] Proof { get; } = new GameplayAction[3][];

        public TreeLessonCourse(TreeLessonKind lesson, bool demo, LessonChallenge challenge, float limit, int previewStage = 0)
        {
            _lesson = lesson;
            _demo = demo;
            _challenge = challenge;
            Stages = new LessonCourseStages(demo, challenge, limit, previewStage);
            Session = new LessonRoundSession(limit, () => State.Finished, () => Mistakes);
        }

        public void Begin(int round, bool resetClock)
        {
            Session.StartStage(Stages.TimeLimit(round), resetClock);
            if (resetClock) Array.Clear(Proof, 0, Proof.Length);
            Index = round;
            _seed = _random.Next();
            State = NewState();
            Mistakes = 0;
        }

        public LessonStageChange Next(AttemptSyncState? receipt) => Stages.Next(Session.Won, Final, receipt);

        public TreeLessonRound NewState() => !_demo && _challenge?.Rounds != null
            ? TreeLessonRound.FromChallenge(_lesson, Index, _challenge.Rounds[Stages.ClassroomStage > 0 ? 0 : Index])
            : TreeLessonRound.Create(_lesson, Index, _demo, new Random(_seed));

        public TreeMove PrepareTraversalTap(int slot, out TreeMove? preparation)
        {
            var move = new TreeMove(State.Expected.Kind, slot);
            preparation = null;
            if (_lesson == TreeLessonKind.Dfs && move.Kind == TreeMoveKind.Expand && State.IsLeaf(slot) && State.TryApply(move))
            {
                preparation = move;
                return State.Expected;
            }
            return move;
        }

        public bool Play(TreeMove move)
        {
            if (Session.Ended) return false;
            if (!State.TryApply(move))
            {
                Mistakes++;
                return false;
            }
            if (State.Finished) Proof[Index] = State.CopyActions(Index);
            return true;
        }

        public LessonMoveEvent DescribeMove(TreeMove move, bool accepted, int parentSlot)
        {
            string outcome = accepted ? "accepted" : "rejected";
            if (move.Kind is TreeMoveKind.Expand or TreeMoveKind.AddChild)
            {
                string operation = move.Kind == TreeMoveKind.Expand ? "expand" : _lesson == TreeLessonKind.Bfs ? "enqueue" : "push";
                string action = _challenge?.TreeActionVersion == LessonChallenge.ManualTreeActionVersion ? operation : "inspect";
                return new LessonMoveEvent(action, move.Slot, Index, outcome, new { roundIndex = Index, operation, parentSlot });
            }
            bool traversal = _lesson is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
            int index = move.Kind == TreeMoveKind.Replace ? move.Item : move.Slot;
            int? target = traversal ? Index : move.Kind == TreeMoveKind.Replace ? move.Slot
                : move.Kind is TreeMoveKind.Place or TreeMoveKind.Label ? move.Item : (int?)null;
            string name = move.Kind switch
            {
                TreeMoveKind.Visit => "visit", TreeMoveKind.Place => _lesson == TreeLessonKind.Basics ? "node" : "insert",
                TreeMoveKind.Label => "label", TreeMoveKind.Remove => "remove", _ => "replace"
            };
            return new LessonMoveEvent(name, index, target, outcome, new { roundIndex = Index });
        }

        public object InputSnapshot() => _lesson is TreeLessonKind.Dfs or TreeLessonKind.Bfs
            ? new { breadthFirst = _lesson == TreeLessonKind.Bfs, flexibleWithinLevel = false,
                sizes = _challenge?.Rounds?.Select(round => round.Nodes.Count).ToArray(),
                roundIndex = Index, nodes = State.Nodes, rounds = _challenge?.Rounds }
            : new { rounds = _challenge?.Rounds, roundIndex = Index, currentRound = new { nodes = State.Nodes,
                tasks = _lesson == TreeLessonKind.Basics ? Array.Empty<int>() : State.Supply, layoutSlots = State.LayoutSlots.ToArray() } };

        public GameplayAction[] CopyActions() => Proof.SelectMany(actions => actions ?? Array.Empty<GameplayAction>()).ToArray();

        public TreeLessonRound BeforeMove()
        {
            var snapshot = NewState();
            State.ReplayInto(snapshot);
            return snapshot;
        }

        public void SeekDemo(IReadOnlyList<TreeDemoStep> steps, int count)
        {
            State = NewState();
            for (int i = 0; i < count; i++)
                if (steps[i].Commits) State.TryApply(steps[i].Move);
        }
    }
}

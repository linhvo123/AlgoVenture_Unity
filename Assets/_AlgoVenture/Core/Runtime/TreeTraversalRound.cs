using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    internal sealed class TreeTraversalRound : TreeLessonRound
    {
        private readonly List<(int Slot, int[] Pending)> _visits = new();
        private readonly bool _bfs;
        private readonly bool _chooseWithinLevel;
        private readonly int _order;
        private int _step;

        internal TreeTraversalRound(bool bfs, int round, bool demo, Random random)
            : this(bfs, round, demo, demo ? (bfs ? Reference(40, 20, 60, 10, 30, 50, 70) : Reference(40, 20, 60, 10, 30)) :
                Randomized(Enumerable.Range(0, bfs ? 3 + round * 2 : 7), random))
        {
        }

        internal TreeTraversalRound(bool bfs, int round, TreeChallengeRound plan)
            : this(bfs, round, false, new Dictionary<int, int>(plan.Nodes))
        {
        }

        private TreeTraversalRound(bool bfs, int round, bool demo, Dictionary<int, int> nodes) : base(nodes)
        {
            _bfs = bfs;
            _chooseWithinLevel = bfs && !demo;
            _order = round;
            Cursor = 0;
            if (_chooseWithinLevel) return;
            if (bfs || round == 0) BuildFrontier();
            else
            {
                var stack = new List<int>();
                Walk(0, stack);
            }
        }

        public override string Title => _bfs ? "Level order · BFS" : new[] { "Preorder · DFS", "Inorder · DFS", "Postorder · DFS" }[_order];
        public override string PendingName => _chooseWithinLevel ? "Cùng tầng" : _bfs ? "Queue · Front" : "Stack · Top";
        public override string Instruction => _chooseWithinLevel ? "Duyệt hết tầng hiện tại rồi mới xuống tầng tiếp theo." :
            _bfs ? "Duyệt từng tầng, từ trái sang phải." : _order switch
        {
            0 => "Gốc → Trái → Phải",
            1 => "Trái → Gốc → Phải",
            _ => "Trái → Phải → Gốc"
        };

        public override IReadOnlyList<int> Pending => _step == 0 ? Array.Empty<int>() : VisitFrontier;
        public override IReadOnlyList<int> VisitFrontier => _chooseWithinLevel ? LevelFrontier() : FrontierAt(_step);
        public override IReadOnlyList<int> PendingAfterVisit(TreeMove move) =>
            _chooseWithinLevel ? LevelFrontier(move.Slot) : FrontierAt(_step + 1);
        public override TreeMove Expected => Finished ? default :
            new TreeMove(TreeMoveKind.Visit, _chooseWithinLevel ? LevelFrontier()[0] : _visits[_step].Slot);

        public override bool Accepts(TreeMove move) => _chooseWithinLevel
            ? !Finished && move.Kind == TreeMoveKind.Visit && move.Item == -1 && LevelFrontier().Contains(move.Slot)
            : base.Accepts(move);

        private IReadOnlyList<int> FrontierAt(int step) => step < _visits.Count ? _visits[step].Pending : Array.Empty<int>();

        private int[] LevelFrontier(int omit = -1)
        {
            var remaining = Board.Keys.Where(slot => slot != omit && !Path.Contains(slot)).OrderBy(slot => slot).ToArray();
            if (remaining.Length == 0) return remaining;
            int depth = Depth(remaining[0]);
            return remaining.TakeWhile(slot => Depth(slot) == depth).ToArray();
        }

        private void BuildFrontier()
        {
            var pending = new List<int> { 0 };
            while (pending.Count > 0)
            {
                int index = _bfs ? 0 : pending.Count - 1;
                int slot = pending[index];
                _visits.Add((slot, pending.ToArray()));
                pending.RemoveAt(index);
                int left = Left(slot), right = Right(slot);
                if (Board.ContainsKey(_bfs ? left : right)) pending.Add(_bfs ? left : right);
                if (Board.ContainsKey(_bfs ? right : left)) pending.Add(_bfs ? right : left);
            }
        }

        private void Walk(int slot, List<int> stack)
        {
            if (!Board.ContainsKey(slot)) return;
            stack.Add(slot);
            Walk(Left(slot), stack);
            if (_order == 1)
            {
                _visits.Add((slot, stack.ToArray()));
                stack.RemoveAt(stack.Count - 1);
                Walk(Right(slot), stack);
                return;
            }
            Walk(Right(slot), stack);
            _visits.Add((slot, stack.ToArray()));
            stack.RemoveAt(stack.Count - 1);
        }

        protected override void Apply(TreeMove move)
        {
            Cursor = move.Slot;
            Path.Add(Cursor);
            Result.Add(Board[Cursor]);
            Finished = ++_step == Board.Count;
        }
    }
}

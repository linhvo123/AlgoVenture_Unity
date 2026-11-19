using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    internal sealed class TreeTraversalRound : TreeLessonRound
    {
        private const int SlotLimit = 15;
        private static readonly string[] DepthOrders = { "preorder", "inorder", "postorder" };
        private static readonly string[] BreadthOrders = { "left-first", "right-first" };
        private readonly List<(int Slot, int[] Pending)> _visits = new();
        private readonly bool _bfs;
        private readonly bool _showInitialQueue;
        private readonly string _order;
        private int _step;

        internal TreeTraversalRound(bool bfs, int round, bool demo, Random random)
            : this(bfs, round, demo, demo
                ? new TreeChallengeRound { Nodes = bfs ? Reference(40, 20, 60, 10, 30, 50, 70) : Reference(40, 20, 60, 10, 30) }
                : RandomRound(bfs, round, random))
        {
        }

        internal TreeTraversalRound(bool bfs, int round, TreeChallengeRound plan) : this(bfs, round, false, plan)
        {
        }

        private TreeTraversalRound(bool bfs, int round, bool demo, TreeChallengeRound plan)
            : base(new Dictionary<int, int>(plan.Nodes))
        {
            _bfs = bfs;
            _showInitialQueue = bfs && !demo;
            _order = plan.Order ?? (bfs ? BreadthOrders[0] : DepthOrders[round]);
            Cursor = 0;
            if (bfs || _order == "preorder") BuildFrontier();
            else Walk(0, new List<int>());
        }

        internal static bool ValidChallenge(bool bfs, IReadOnlyList<TreeChallengeRound> rounds)
        {
            if (rounds == null || rounds.Count != 3) return false;
            bool randomRules = rounds[0]?.Order != null;
            var orders = bfs ? BreadthOrders : DepthOrders;
            for (int round = 0; round < rounds.Count; round++)
            {
                var plan = rounds[round];
                if (plan?.Nodes == null || !plan.Nodes.ContainsKey(0)) return false;
                int size = plan.Nodes.Count;
                if (randomRules)
                {
                    if (!orders.Contains(plan.Order) || size < 5 + 3 * round || size > 7 + 3 * round) return false;
                }
                else if (plan.Order != null || size != (bfs ? 3 + 2 * round : 7)) return false;
                if (plan.Nodes.Keys.Any(slot => slot < 0 || slot >= SlotLimit || (!randomRules && slot >= size)
                        || (slot != 0 && !plan.Nodes.ContainsKey(Parent(slot))))
                    || plan.Nodes.Values.Any(value => value is < 1 or > 99) || plan.Nodes.Values.Distinct().Count() != size)
                    return false;
            }
            return true;
        }

        private static TreeChallengeRound RandomRound(bool bfs, int round, Random random)
        {
            int size = random.Next(5 + round * 3, 8 + round * 3);
            var shape = new List<int> { 0, 1, 2 };
            var open = new List<int> { 3, 4, 5, 6 };
            while (shape.Count < size)
            {
                int index = random.Next(open.Count);
                int slot = open[index];
                open.RemoveAt(index);
                shape.Add(slot);
                if (Left(slot) >= SlotLimit) continue;
                open.Add(Left(slot));
                open.Add(Right(slot));
            }
            var orders = bfs ? BreadthOrders : DepthOrders;
            return new TreeChallengeRound { Nodes = Randomized(shape, random), Order = orders[random.Next(orders.Length)] };
        }

        public override string Title => _order switch
        {
            "preorder" => "Preorder · DFS",
            "inorder" => "Inorder · DFS",
            "postorder" => "Postorder · DFS",
            _ => "Level order · BFS"
        };
        public override string PendingName => _bfs ? "Queue · Front" : "Stack · Top";
        public override string Instruction => _order switch
        {
            "preorder" => "Preorder · Gốc → Trái → Phải",
            "inorder" => "Inorder · Trái → Gốc → Phải",
            "postorder" => "Postorder · Trái → Phải → Gốc",
            "right-first" => "BFS · Đưa con phải vào trước · Lấy nút đầu hàng (FIFO)",
            _ => "BFS · Đưa con trái vào trước · Lấy nút đầu hàng (FIFO)"
        };

        public override IReadOnlyList<int> Pending => _step == 0 && !_showInitialQueue ? Array.Empty<int>() : VisitFrontier;
        public override IReadOnlyList<int> VisitFrontier => FrontierAt(_step);
        public override IReadOnlyList<int> PendingAfterVisit(TreeMove move) => FrontierAt(_step + 1);
        public override TreeMove Expected => Finished ? default :
            new TreeMove(TreeMoveKind.Visit, _visits[_step].Slot);

        private IReadOnlyList<int> FrontierAt(int step) => step < _visits.Count ? _visits[step].Pending : Array.Empty<int>();

        private void BuildFrontier()
        {
            var pending = new List<int> { 0 };
            while (pending.Count > 0)
            {
                int index = _bfs ? 0 : pending.Count - 1;
                int slot = pending[index];
                _visits.Add((slot, pending.ToArray()));
                pending.RemoveAt(index);
                bool leftFirst = _bfs && _order == "left-first";
                int first = leftFirst ? Left(slot) : Right(slot);
                int second = leftFirst ? Right(slot) : Left(slot);
                if (Board.ContainsKey(first)) pending.Add(first);
                if (Board.ContainsKey(second)) pending.Add(second);
            }
        }

        private void Walk(int slot, List<int> stack)
        {
            if (!Board.ContainsKey(slot)) return;
            stack.Add(slot);
            Walk(Left(slot), stack);
            if (_order == "inorder")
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

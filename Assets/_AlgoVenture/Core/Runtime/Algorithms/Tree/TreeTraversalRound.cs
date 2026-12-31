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
        private readonly List<int> _pending = new();
        private readonly List<int> _children = new(2);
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
            ManualTraversal = !demo && round > 0;
            if (ManualTraversal) _pending.Add(0);
            else if (bfs || _order == "preorder") BuildFrontier();
            else Walk(0, new List<int>());
        }

        internal static bool ValidChallenge(bool bfs, IReadOnlyList<TreeChallengeRound> rounds, int classroomStage)
        {
            if (classroomStage is < 0 or > 3 || rounds?.Count != (classroomStage > 0 ? 1 : 3)) return false;
            bool randomRules = rounds[0]?.Order != null;
            var orders = bfs ? BreadthOrders : DepthOrders;
            for (int i = 0; i < rounds.Count; i++)
            {
                int round = classroomStage > 0 ? classroomStage - 1 : i;
                var plan = rounds[i];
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
            "preorder" => "Preorder (gốc, trái, phải)",
            "inorder" => "Inorder (trái, gốc, phải)",
            "postorder" => "Postorder (trái, phải, gốc)",
            "right-first" => "Duyệt từng tầng. Đưa con phải vào hàng đợi trước con trái.",
            _ => "Duyệt từng tầng. Đưa con trái vào hàng đợi trước con phải."
        };

        public override bool ManualTraversal { get; }
        public override IReadOnlyList<int> ChildrenToAdd => _children;
        public override IReadOnlyList<int> Pending => !ManualTraversal && _step == 0 && !_showInitialQueue ? Array.Empty<int>() : VisitFrontier;
        public override IReadOnlyList<int> VisitFrontier => ManualTraversal ? _pending : FrontierAt(_step);
        public override IReadOnlyList<int> PendingAfterVisit(TreeMove move) => !ManualTraversal
            ? FrontierAt(_step + 1)
            : _bfs ? _pending.Skip(1).ToArray() : _pending.Take(_pending.Count - 1).ToArray();
        public override TreeMove Expected => Finished ? default :
            ManualTraversal ? ManualMove() : new TreeMove(TreeMoveKind.Visit, _visits[_step].Slot);

        private bool DeferredDfs => !_bfs && _order != "preorder";
        private int TakeIndex => _bfs ? 0 : _pending.Count - 1;

        private TreeMove ManualMove()
        {
            if (_children.Count > 0) return new TreeMove(TreeMoveKind.AddChild, _children[0]);
            int entry = _pending[TakeIndex];
            // Một chỉ số lấy bù bit trong stack DFS biểu thị lượt thăm được hoãn.
            if (entry < 0) return new TreeMove(TreeMoveKind.Visit, ~entry);
            return new TreeMove(DeferredDfs ? TreeMoveKind.Expand : TreeMoveKind.Visit, entry);
        }

        private void ApplyManual(TreeMove move)
        {
            if (move.Kind == TreeMoveKind.AddChild)
            {
                _pending.Add(move.Slot);
                _children.RemoveAt(0);
                if (_order == "inorder" && move.Slot == Right(Cursor)) _pending.Add(~Cursor);
                return;
            }

            int entry = _pending[TakeIndex];
            _pending.RemoveAt(TakeIndex);
            Cursor = move.Slot;
            if (entry >= 0)
            {
                int left = Left(Cursor), right = Right(Cursor);
                bool hasRight = Board.ContainsKey(right);
                if (_order == "postorder" || (_order == "inorder" && !hasRight)) _pending.Add(~Cursor);
                if (_bfs && _order == "left-first")
                {
                    if (Board.ContainsKey(left)) _children.Add(left);
                    if (hasRight) _children.Add(right);
                }
                else
                {
                    if (hasRight) _children.Add(right);
                    if (Board.ContainsKey(left)) _children.Add(left);
                }
            }

            if (move.Kind == TreeMoveKind.Visit) RecordVisit();
            Finished = _pending.Count == 0 && _children.Count == 0;
        }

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
            if (ManualTraversal)
            {
                ApplyManual(move);
                return;
            }

            Cursor = move.Slot;
            RecordVisit();
            Finished = ++_step == Board.Count;
        }

        private void RecordVisit()
        {
            Path.Add(Cursor);
            Result.Add(Board[Cursor]);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    internal sealed class TreeBasicsRound : TreeLessonRound
    {
        private static readonly string[] Names = { "Gốc", "Lá", "Cha", "Độ sâu 2", "Độ sâu 0", "Độ sâu 1" };
        private static readonly int[] LabelExamples = { 0, 3, 1, 4, 0, 1 };
        private readonly Dictionary<int, int> _reference;
        private readonly Dictionary<int, int> _labels = new();
        private readonly bool _demo;
        private readonly int _round;
        private bool _labeling;

        internal TreeBasicsRound(int round, bool demo, Random random)
            : this(round, demo, demo ? Reference(40, 20, 60, 10, 30) :
                Randomized(Enumerable.Range(0, round == 0 ? 3 : 7), random)) { }

        internal TreeBasicsRound(int round, bool demo, Dictionary<int, int> reference) : base(new Dictionary<int, int>())
        {
            _round = round;
            _demo = demo;
            _reference = reference;
            if (round != 1) return;
            _labeling = true;
            foreach (var node in _reference) Board.Add(node.Key, node.Value);
        }

        internal TreeBasicsRound(int round, TreeChallengeRound plan) : base(new Dictionary<int, int>())
        {
            _round = round;
            _reference = new Dictionary<int, int>(plan.Nodes);
            _labeling = round == 1;
            if (_labeling) foreach (var node in _reference) Board.Add(node.Key, node.Value);
        }

        public override GameplayAction[] CopyActions(int round)
        {
            var trace = new GameplayTrace();
            trace.Add("round", round);
            if (_labeling) foreach (var label in _labels) trace.Add("label", label.Value, label.Key);
            else foreach (var node in Board.OrderBy(node => node.Key)) trace.Add("node", node.Key, node.Value);
            return trace.CopyActions();
        }

        public override string Title => _demo ? "Dựng cây và nhận biết các nút" : _round switch
        {
            0 => "Dựng cây đầu tiên",
            1 => "Ai là gốc, ai là lá?",
            _ => "Khám phá cây lớn hơn"
        };

        public override string Instruction => _labeling
            ? "Gắn nhãn theo vai trò của nút. Độ sâu là số cạnh tính từ gốc."
            : "Chọn thẻ và đặt vào cây. Trong BST, nhỏ đi trái và lớn đi phải.";

        public override IReadOnlyList<int> Supply => _labeling
            ? Enumerable.Range(0, Names.Length).Where(i => !_labels.ContainsKey(i)).ToArray()
            : _reference.OrderBy(node => node.Key).Select(node => node.Value).Where(value => !Board.ContainsValue(value)).ToArray();

        public override IEnumerable<int> OpenSlots => _labeling ? Array.Empty<int>() : Board.Count == 0
            ? new[] { 0 }
            : Board.Keys.SelectMany(slot => new[] { Left(slot), Right(slot) })
                .Where(slot => !Board.ContainsKey(slot) && (!_demo || _reference.ContainsKey(slot)));

        public override IEnumerable<int> LayoutSlots => _demo ? _reference.Keys : base.LayoutSlots;

        public override TreeMove Expected
        {
            get
            {
                if (Finished) return default;
                int item = Supply[0];
                return _labeling ? new TreeMove(TreeMoveKind.Label, LabelExamples[item], item) :
                    new TreeMove(TreeMoveKind.Place, Search(Board, item).Last(), item);
            }
        }

        public override string ItemText(int item) => _labeling ? Names[item] : base.ItemText(item);
        public override string LabelAt(int slot) => string.Join(" · ", _labels.Where(pair => pair.Value == slot).Select(pair => Names[pair.Key]));

        public override bool Accepts(TreeMove move)
        {
            if (Finished) return false;
            if (_labeling)
            {
                if (move.Kind != TreeMoveKind.Label || !Supply.Contains(move.Item) || !Board.ContainsKey(move.Slot)) return false;
                bool hasChildren = Board.ContainsKey(Left(move.Slot)) || Board.ContainsKey(Right(move.Slot));
                return move.Item switch
                {
                    0 => move.Slot == 0,
                    1 => !hasChildren,
                    2 => hasChildren,
                    _ => Depth(move.Slot) == (move.Item + 2) % 3
                };
            }
            if (move.Kind == TreeMoveKind.Remove) return Board.ContainsKey(move.Slot);
            return move.Kind == TreeMoveKind.Place && Supply.Contains(move.Item) && Search(Board, move.Item).Last() == move.Slot;
        }

        protected override void Apply(TreeMove move)
        {
            Cursor = move.Slot;
            if (move.Kind == TreeMoveKind.Label)
            {
                _labels.Add(move.Item, move.Slot);
                Finished = _labels.Count == Names.Length;
                return;
            }
            if (move.Kind == TreeMoveKind.Remove)
            {
                Detach(move.Slot);
                Cursor = -1;
                return;
            }
            Board.Add(move.Slot, move.Item);
            if (Board.Count != _reference.Count) return;
            if (_demo) _labeling = true;
            else Finished = true;
        }

        private void Detach(int slot)
        {
            if (!Board.Remove(slot)) return;
            Detach(Left(slot));
            Detach(Right(slot));
        }
    }
}

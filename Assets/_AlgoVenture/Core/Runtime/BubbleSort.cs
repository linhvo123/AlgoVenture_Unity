using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum BubbleStepKind { Introduction, Compare, Explain, Swap, Keep, PassFinished, Finished }
    public enum BubbleMoveResult { Ignored, Incorrect, Correct }

    public readonly struct BubbleItem
    {
        public int Id { get; }
        public int Value { get; }
        public BubbleItem(int id, int value) { Id = id; Value = value; }
    }

    public sealed class BubbleStep
    {
        public BubbleStepKind Kind { get; }
        public IReadOnlyList<BubbleItem> Items { get; }
        public int Pair { get; }
        public int SettledFrom { get; }
        public int Comparisons { get; }
        public int Swaps { get; }
        public int Left { get; }
        public int Right { get; }
        public bool Early { get; }

        internal BubbleStep(BubbleStepKind kind, BubbleSort model, int pair, int left, int right, int comparisons)
        {
            Kind = kind;
            Items = Array.AsReadOnly(model.CopyItems());
            Pair = pair;
            SettledFrom = model.SettledFrom;
            Comparisons = comparisons;
            Swaps = model.Swaps;
            Left = left;
            Right = right;
            Early = model.Finished && !model.Changed;
        }
    }

    /// <summary>Bubble Sort ổn định với chiều sắp xếp được chỉ định rõ. Mô hình không phụ thuộc vào cách hiển thị hay thời gian.</summary>
    public sealed class BubbleSort
    {
        public string Order { get; }
        private readonly BubbleItem[] _items;
        private int _end;
        private bool _passFinished;
        public IReadOnlyList<BubbleItem> Items { get; }
        public int Pair { get; private set; }
        public int Pass { get; private set; } = 1;
        public int Comparisons { get; private set; }
        public int Swaps { get; private set; }
        public int Mistakes { get; private set; }
        public bool Changed { get; private set; }
        public bool Finished { get; private set; }
        public int SettledFrom => Finished ? 0 : _end + 1;
        public int Steps => Swaps + Mistakes;
        public double Accuracy => Steps == 0 ? (Finished ? 1 : 0) : (double)Swaps / Steps;
        public int PassesCompared => Comparisons == 0 ? 0 : !Finished && !_passFinished && Pair == 0 ? Pass - 1 : Pass;

        private BubbleSort(IReadOnlyList<int> input, string order = SortDirection.Ascending)
        {
            if (input == null || input.Count < 2 || input.Count > 8)
                throw new ArgumentException("Cần từ 2 đến 8 số nguyên trong khoảng −99 đến 99.", nameof(input));
            Order = order;
            _items = new BubbleItem[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                if (input[i] < -99 || input[i] > 99) throw new ArgumentOutOfRangeException(nameof(input));
                _items[i] = new BubbleItem(i, input[i]);
            }
            Items = Array.AsReadOnly(_items);
            _end = _items.Length - 1;
        }

        public static BubbleSort Challenge(IReadOnlyList<int> input, string order = SortDirection.Ascending)
        {
            var model = new BubbleSort(input, order);
            model.SkipOrderedPairs();
            return model;
        }

        public int IndexOf(int itemId) => Array.FindIndex(_items, item => item.Id == itemId);

        public BubbleMoveResult Move(int itemId, int target)
        {
            int from = IndexOf(itemId);
            if (Finished || from < 0 || target < 0 || target >= SettledFrom || from == target)
                return BubbleMoveResult.Ignored;
            if (!((from == Pair && target == Pair + 1) || (from == Pair + 1 && target == Pair)))
            {
                Mistakes++;
                return BubbleMoveResult.Incorrect;
            }
            Compare(true);
            SkipOrderedPairs();
            return BubbleMoveResult.Correct;
        }

        public static IReadOnlyList<BubbleStep> Demonstrate(IReadOnlyList<int> input, string order = SortDirection.Ascending)
        {
            var model = new BubbleSort(input, order);
            var steps = new List<BubbleStep>();
            void Add(BubbleStepKind kind, int pair = -1, int left = 0, int right = 0, int extraComparison = 0)
                => steps.Add(new BubbleStep(kind, model, pair, left, right, model.Comparisons + extraComparison));

            Add(BubbleStepKind.Introduction);
            while (!model.Finished)
            {
                if (model._passFinished)
                {
                    Add(BubbleStepKind.PassFinished);
                    model.NextPass();
                }
                int pair = model.Pair, left = model._items[pair].Value, right = model._items[pair + 1].Value;
                Add(BubbleStepKind.Compare, pair, left, right, 1);
                Add(BubbleStepKind.Explain, pair, left, right, 1);
                bool swap = SortDirection.Compare(left, right, model.Order) > 0;
                model.Compare(swap);
                Add(swap ? BubbleStepKind.Swap : BubbleStepKind.Keep, pair, left, right);
            }
            Add(BubbleStepKind.Finished);
            return steps.AsReadOnly();
        }

        internal BubbleItem[] CopyItems() => (BubbleItem[])_items.Clone();

        private void SkipOrderedPairs()
        {
            while (!Finished)
            {
                if (_passFinished) NextPass();
                if (SortDirection.Compare(_items[Pair].Value, _items[Pair + 1].Value, Order) > 0) return;
                Compare(false);
            }
        }

        private void Compare(bool swap)
        {
            Comparisons++;
            if (swap)
            {
                (_items[Pair], _items[Pair + 1]) = (_items[Pair + 1], _items[Pair]);
                Swaps++;
                Changed = true;
            }
            if (Pair + 1 < _end) { Pair++; return; }
            Finished = !Changed || _end == 1;
            if (!Finished) { _end--; _passFinished = true; }
        }

        private void NextPass()
        {
            Pair = 0;
            Pass++;
            Changed = false;
            _passFinished = false;
        }
    }
}

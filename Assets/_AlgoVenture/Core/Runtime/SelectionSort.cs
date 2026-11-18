using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum SelectionPlacement { Ignored, FixedSource, WrongMinimum, FixedTarget, WrongTarget, Correct }
    public enum SelectionStepKind { Introduction, Scan, Choose, Place, Finished }

    public sealed class SelectionStep
    {
        public SelectionStepKind Kind { get; }
        public IReadOnlyList<BubbleItem> Items { get; }
        public int SettledCount { get; }
        public int Left { get; }
        public int Right { get; }
        public int Comparisons { get; }
        public int Swaps { get; }
        public string Narration { get; }
        public string Cue { get; }
        public float Seconds { get; }

        internal SelectionStep(SelectionStepKind kind, BubbleItem[] items, int settled, int left, int right,
            int comparisons, int swaps, string narration, string cue, float seconds)
        {
            Kind = kind;
            Items = Array.AsReadOnly((BubbleItem[])items.Clone());
            SettledCount = settled;
            Left = left;
            Right = right;
            Comparisons = comparisons;
            Swaps = swaps;
            Narration = narration;
            Cue = cue;
            Seconds = seconds;
        }
    }

    public sealed class SelectionSort
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public string Order { get; }
        private readonly BubbleItem[] _items;
        public IReadOnlyList<BubbleItem> Items { get; }
        public int SettledCount { get; private set; }
        public int Rounds { get; private set; }
        public int Swaps { get; private set; }
        public bool Finished => SettledCount == _items.Length;

        public SelectionSort(IReadOnlyList<int> input, string order = SortDirection.Ascending) : this(input, true, order) { }

        private SelectionSort(IReadOnlyList<int> input, bool skipSortedPrefix, string order = SortDirection.Ascending)
        {
            if (input == null || input.Count < 2 || input.Count > 8)
                throw new ArgumentException("Cần từ 2 đến 8 số nguyên.", nameof(input));
            Order = order;
            _items = new BubbleItem[input.Count];
            for (int i = 0; i < input.Count; i++) _items[i] = new BubbleItem(i, input[i]);
            Items = Array.AsReadOnly(_items);
            if (skipSortedPrefix) SkipSortedPrefix(0);
        }

        public int IndexOf(int id) => Array.FindIndex(_items, item => item.Id == id);

        public SelectionPlacement Place(int id, int target)
        {
            int from = IndexOf(id);
            if (Finished || from < 0 || target < 0 || target >= _items.Length || from == target)
                return SelectionPlacement.Ignored;
            if (from < SettledCount) return SelectionPlacement.FixedSource;
            for (int i = SettledCount; i < _items.Length; i++)
                if (SortDirection.Compare(_items[i].Value, _items[from].Value, Order) < 0) return SelectionPlacement.WrongMinimum;
            if (target < SettledCount) return SelectionPlacement.FixedTarget;
            if (target != SettledCount) return SelectionPlacement.WrongTarget;
            _trace.Add("select", id);
            Exchange(from, target);
            SkipSortedPrefix(target + 1);
            return SelectionPlacement.Correct;
        }

        private void Exchange(int from, int target)
        {
            Rounds++;
            if (from == target) return;
            (_items[from], _items[target]) = (_items[target], _items[from]);
            Swaps++;
        }

        private void SkipSortedPrefix(int from)
        {
            // A position needs work if a smaller value still appears to its right.
            int first = _items.Length;
            int best = _items[_items.Length - 1].Value;
            for (int i = _items.Length - 1; i >= from; i--)
            {
                if (SortDirection.Compare(_items[i].Value, best, Order) > 0) first = i;
                if (SortDirection.Compare(_items[i].Value, best, Order) < 0) best = _items[i].Value;
            }
            SettledCount = first;
        }

        public static IReadOnlyList<SelectionStep> Demonstrate(IReadOnlyList<int> input)
        {
            var sort = new SelectionSort(input, false);
            var frames = new List<SelectionStep>();
            int comparisons = 0;
            void Add(SelectionStepKind kind, string narration, string cue, float seconds, int a = -1, int b = -1)
            {
                frames.Add(new SelectionStep(kind, sort._items, sort.SettledCount, Math.Min(a, b), Math.Max(a, b),
                    comparisons, sort.Swaps, narration, cue, seconds));
            }

            Add(SelectionStepKind.Introduction, "Xếp dãy tăng dần. Mỗi lượt, đưa số nhỏ nhất về đầu phần chưa xếp.", "scan", 1.1f);
            for (int start = 0; start < input.Count - 1; start++)
            {
                int minimum = start;
                for (int scan = start + 1; scan < input.Count; scan++)
                {
                    int old = minimum;
                    int comparison = sort._items[scan].Value.CompareTo(sort._items[old].Value);
                    if (comparison < 0) minimum = scan;
                    comparisons++;
                    string narration = comparison < 0 ? "Tìm thấy số nhỏ hơn! Tạm giữ số này nhé."
                        : comparison == 0 ? "Hai số bằng nhau. Giữ số đang chọn nhé."
                        : "Số mới lớn hơn. Giữ số nhỏ nhất đã thấy.";
                    Add(SelectionStepKind.Scan, narration, comparison < 0 ? "small" : "keep", 1.05f, old, scan);
                }

                if (minimum != start)
                    Add(SelectionStepKind.Choose, "Đã xem hết các ô còn lại. Chốt số nhỏ nhất!",
                        "pivot", .85f, start, minimum);
                sort.Exchange(minimum, start);
                bool done = start == input.Count - 2;
                sort.SettledCount = done ? input.Count : start + 1;
                Add(done ? SelectionStepKind.Finished : SelectionStepKind.Place,
                    done ? "Dãy đã tăng dần. Mỗi lượt chốt một số nhỏ nhất ở đầu phần chưa xếp."
                    : "Ô này đã đúng chỗ. Tìm số nhỏ nhất trong phần còn lại.",
                    minimum == start ? "correct" : "bubble-swap", 1, start, minimum);
            }
            return frames.AsReadOnly();
        }
    }
}

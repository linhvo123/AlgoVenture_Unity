using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum SelectionPlacement { Ignored, FixedSource, WrongMinimum, FixedTarget, WrongTarget, Correct }
    public enum SelectionStepKind { Introduction, Scan, Choose, Place, Finished, RoundStart }

    public sealed class SelectionStep
    {
        public SelectionStepKind Kind { get; }
        public IReadOnlyList<BubbleItem> Items { get; }
        public int SettledCount { get; }
        public int Left { get; }
        public int Right { get; }
        public int ScanSlot => Kind == SelectionStepKind.Scan ? Right : -1;
        public int MinimumBefore { get; }
        public int MinimumAfter { get; }
        public int Comparisons { get; }
        public int Swaps { get; }
        public string Narration { get; }
        public string Cue { get; }
        public float Seconds { get; }

        internal SelectionStep(SelectionStepKind kind, BubbleItem[] items, int settled, int left, int right,
            int minimumBefore, int minimumAfter, int comparisons, int swaps, string narration, string cue, float seconds)
        {
            Kind = kind;
            Items = Array.AsReadOnly((BubbleItem[])items.Clone());
            SettledCount = settled;
            Left = left;
            Right = right;
            MinimumBefore = minimumBefore;
            MinimumAfter = minimumAfter;
            Comparisons = comparisons;
            Swaps = swaps;
            Narration = narration;
            Cue = cue;
            Seconds = seconds;
        }
    }

    public sealed class SelectionSort : ILessonBoard
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public string Order { get; }
        private readonly BubbleItem[] _items;
        public IReadOnlyList<BubbleItem> Items { get; }
        public int SettledCount { get; private set; }
        public int Mistakes { get; private set; }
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

        public SelectionPlacement Place(int id, int target) => Place(id, target, out _);

        public SelectionPlacement Place(int id, int target, out LessonMoveEvent move)
        {
            int firstUnsorted = SettledCount;
            int from = IndexOf(id);
            int other = target >= 0 && target < _items.Length ? _items[target].Id : -1;
            var result = ApplyPlacement(id, target);
            bool correct = result == SelectionPlacement.Correct;
            if (!correct && result != SelectionPlacement.Ignored) Mistakes++;
            // Bản phát lại vẫn xác định được thẻ nhỏ nhất khi người chơi kéo theo chiều ngược lại.
            bool reversed = correct && from == firstUnsorted;
            move = new LessonMoveEvent("select", reversed ? other : id, reversed ? from : target, correct ? "accepted" : result == SelectionPlacement.Ignored ? "ignored" : "rejected");
            return result;
        }

        private SelectionPlacement ApplyPlacement(int id, int target)
        {
            int from = IndexOf(id);
            if (Finished || from < 0 || target < 0 || target >= _items.Length || from == target)
                return SelectionPlacement.Ignored;
            if (from < SettledCount) return SelectionPlacement.FixedSource;
            if (from == SettledCount && target > SettledCount)
                (from, target) = (target, from);
            for (int i = SettledCount; i < _items.Length; i++)
                if (SortDirection.Compare(_items[i].Value, _items[from].Value, Order) < 0) return SelectionPlacement.WrongMinimum;
            if (target < SettledCount) return SelectionPlacement.FixedTarget;
            if (target != SettledCount) return SelectionPlacement.WrongTarget;
            _trace.Add("select", _items[from].Id);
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
            // Một vị trí vẫn cần xử lý nếu bên phải còn giá trị nhỏ hơn.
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
            void Add(SelectionStepKind kind, string narration, string cue, float seconds, int a = -1, int b = -1,
                int minimumBefore = -1, int minimumAfter = -1)
            {
                frames.Add(new SelectionStep(kind, sort._items, sort.SettledCount, Math.Min(a, b), Math.Max(a, b),
                    minimumBefore, minimumAfter, comparisons, sort.Swaps, narration, cue, seconds));
            }

            Add(SelectionStepKind.Introduction, "Ta sẽ xếp các số từ bé đến lớn, từ trái sang phải.", "scan", 1.5f);
            for (int start = 0; start < input.Count - 1; start++)
            {
                int minimum = start;
                int first = sort._items[start].Value;
                Add(SelectionStepKind.RoundStart, start == 0
                    ? $"Bắt đầu ở ô đầu tiên. Tạm chọn {first} là số nhỏ nhất đã thấy, rồi xét từng ô bên phải."
                    : $"Tạm chọn {first} ở đầu phần chưa xếp. Xét tiếp từng ô bên phải.",
                    "tap", 1.75f, minimumBefore: start, minimumAfter: start);
                for (int scan = start + 1; scan < input.Count; scan++)
                {
                    int old = minimum;
                    int value = sort._items[scan].Value;
                    int best = sort._items[old].Value;
                    int comparison = value.CompareTo(best);
                    if (comparison < 0) minimum = scan;
                    comparisons++;
                    string narration = comparison < 0 ? $"Xét {value}. Vì {value} nhỏ hơn {best}, ta ghi nhớ {value}."
                        : comparison == 0 ? $"Xét {value}. Hai số bằng nhau, nên giữ thẻ đang được đánh dấu."
                        : $"Xét {value}. Vì {value} lớn hơn {best}, ta vẫn ghi nhớ {best}.";
                    Add(SelectionStepKind.Scan, narration, "scan", 1.45f, old, scan, old, minimum);
                }

                int chosen = sort._items[minimum].Value;
                Add(SelectionStepKind.Choose, minimum == start
                    ? $"{chosen} là số nhỏ nhất của lượt này và đã ở đúng ô. Chốt tại chỗ."
                    : $"{chosen} là số nhỏ nhất của lượt này. Đổi chỗ {chosen} với {first} để đưa {chosen} về đầu phần chưa xếp.",
                    "correct", 1.7f, start, minimum, minimum, minimum);
                sort.Exchange(minimum, start);
                bool done = start == input.Count - 2;
                sort.SettledCount = done ? input.Count : start + 1;
                Add(done ? SelectionStepKind.Finished : SelectionStepKind.Place,
                    done ? "Xong! Cả dãy đã được xếp từ bé đến lớn, từ trái sang phải."
                    : $"Đã chốt {chosen} ở đầu phần chưa xếp. Sang lượt tiếp theo với các ô bên phải.",
                    minimum == start ? "correct" : "bubble-swap", 1.4f, start, minimum);
            }
            return frames.AsReadOnly();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum InsertionMoveResult { Ignored, Rejected, Applied, Undone }
    public enum InsertionGuide { None, Compare, Explain, Lift, Shift, Insert, ArrayOverview, SortedStart, Inserted }

    public sealed class InsertionFrame
    {
        public InsertionSort State { get; }
        public string Narration { get; }
        public InsertionGuide Guide { get; }
        public bool Moved { get; }
        public int Operations { get; }

        internal InsertionFrame(InsertionSort state, string narration, InsertionGuide guide, bool moved, int operations)
        {
            State = state;
            Narration = narration;
            Guide = guide;
            Moved = moved;
            Operations = operations;
        }
    }

    public sealed class InsertionSort : ILessonBoard
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public const int Temp = -1;
        public const int Outside = -2;
        public string Order { get; }
        private readonly BubbleItem?[] _items;
        private readonly int[] _finalIds;
        private readonly Stack<(InsertionSort State, int Id, int Origin)> _undo = new();

        public IReadOnlyList<BubbleItem?> Items { get; }
        public int Cursor { get; private set; } = 1;
        public int Hole { get; private set; } = 1;
        public BubbleItem? Key { get; private set; }
        public int Mistakes { get; private set; }
        public int Moves { get; private set; }
        public int Shifts { get; private set; }
        public int Insertions { get; private set; }
        public bool Finished => Cursor == _items.Length;
        public bool NeedsShift => Key.HasValue && Hole > 0 && SortDirection.Compare(_items[Hole - 1].Value.Value, Key.Value.Value, Order) > 0;
        public BubbleItem NextItem => Key.HasValue
            ? NeedsShift ? _items[Hole - 1].Value : Key.Value
            : _items[Cursor].Value;
        public int NextTarget => Key.HasValue ? Hole : Temp;

        public InsertionSort(IReadOnlyList<int> input, string order = SortDirection.Ascending) : this(input, true, order) { }

        private InsertionSort(IReadOnlyList<int> input, bool practice, string order = SortDirection.Ascending)
        {
            if (input == null || input.Count < 2 || input.Count > 8)
                throw new ArgumentException("Cần từ 2 đến 8 số nguyên.", nameof(input));
            Order = order;
            _items = new BubbleItem?[input.Count];
            for (int i = 0; i < input.Count; i++) _items[i] = new BubbleItem(i, input[i]);
            _finalIds = Enumerable.Range(0, input.Count).OrderBy(i => SortDirection.IsDescending(Order) ? -input[i] : input[i]).ToArray();
            Items = Array.AsReadOnly(_items);
            if (practice) SkipOrdered();
        }

        private InsertionSort(InsertionSort source)
        {
            Order = source.Order;
            _items = (BubbleItem?[])source._items.Clone();
            _finalIds = source._finalIds;
            Items = Array.AsReadOnly(_items);
            Mistakes = source.Mistakes;
            Restore(source);
        }

        public int Position(int id)
        {
            if (Key?.Id == id) return Temp;
            for (int i = 0; i < _items.Length; i++)
                if (_items[i]?.Id == id) return i;
            return Outside;
        }

        public bool IsSettled(int index) => index >= 0 && index < (Key.HasValue ? Hole : Cursor) &&
            _items[index]?.Id == _finalIds[index];

        public InsertionMoveResult Move(int id, int? target = null) => Move(id, target, out _);

        public InsertionMoveResult Move(int id, int? target, out LessonMoveEvent move)
        {
            string action = !Key.HasValue ? "lift" : NeedsShift ? "shift" : "insert";
            string previous = _trace.LastAction;
            var result = ApplyMove(id, target);
            if (result == InsertionMoveResult.Rejected) Mistakes++;
            move = new LessonMoveEvent(result == InsertionMoveResult.Undone ? previous ?? action : action, id, target,
                result switch { InsertionMoveResult.Undone => "undone", InsertionMoveResult.Applied => "accepted",
                    InsertionMoveResult.Ignored => "ignored", _ => "rejected" });
            return result;
        }

        private InsertionMoveResult ApplyMove(int id, int? target)
        {
            if (Finished) return InsertionMoveResult.Ignored;
            int from = Position(id);
            if (from == Outside || target == Outside || target == from) return InsertionMoveResult.Ignored;
            if (id != NextItem.Id || (target.HasValue && target != NextTarget))
            {
                if (!_undo.TryPeek(out var move) || id != move.Id || target != move.Origin)
                    return InsertionMoveResult.Rejected;
                _undo.Pop();
                Restore(move.State);
                return InsertionMoveResult.Undone;
            }

            bool inserting = Key?.Id == id;
            if (inserting) _undo.Clear();
            else _undo.Push((new InsertionSort(this), id, from));
            Advance();
            if (inserting) SkipOrdered();
            return InsertionMoveResult.Applied;
        }

        private void Advance()
        {
            _trace.Add(!Key.HasValue ? "lift" : NeedsShift ? "shift" : "insert", NextItem.Id);
            Moves++;
            if (!Key.HasValue)
            {
                Key = _items[Cursor];
                _items[Cursor] = null;
            }
            else if (NeedsShift)
            {
                _items[Hole] = _items[Hole - 1];
                _items[--Hole] = null;
                Shifts++;
            }
            else
            {
                _items[Hole] = Key;
                Key = null;
                Hole = ++Cursor;
                Insertions++;
            }
        }

        private void SkipOrdered()
        {
            while (!Finished && SortDirection.Compare(_items[Cursor - 1].Value.Value, _items[Cursor].Value.Value, Order) <= 0) Cursor++;
            Hole = Cursor;
        }

        private void Restore(InsertionSort state)
        {
            _trace.Restore(state._trace);
            Array.Copy(state._items, _items, _items.Length);
            Cursor = state.Cursor;
            Hole = state.Hole;
            Key = state.Key;
            Moves = state.Moves;
            Shifts = state.Shifts;
            Insertions = state.Insertions;
        }

        public static IReadOnlyList<InsertionFrame> Demonstrate(IReadOnlyList<int> input)
        {
            var sort = new InsertionSort(input, false);
            var frames = new List<InsertionFrame>();
            int comparisons = 0;
            void Add(string text, InsertionGuide guide = InsertionGuide.None, bool moved = false) =>
                frames.Add(new InsertionFrame(new InsertionSort(sort), text, guide, moved, comparisons + sort.Moves));

            void Compare(BubbleItem left, BubbleItem key)
            {
                comparisons++;
                bool held = sort.Key.HasValue;
                Add(held ? $"Xét {left.Value} ngay bên trái ô trống. So sánh với {key.Value}."
                    : $"Xét số {key.Value}. So sánh với {left.Value} ngay bên trái.", InsertionGuide.Compare);
                string reason = left.Value == key.Value ? "Hai số bằng nhau. Giữ số xuất hiện trước ở bên trái."
                    : left.Value < key.Value ? (held ? $"Vì {left.Value} nhỏ hơn {key.Value}, ta dừng dịch ở đây."
                        : $"Vì {left.Value} nhỏ hơn {key.Value}, {key.Value} có thể đứng ngay sau {left.Value}.")
                    : held ? $"Vì {left.Value} lớn hơn {key.Value}, ta dịch {left.Value} sang phải."
                        : $"Vì {key.Value} nhỏ hơn {left.Value}, nên {key.Value} phải đứng bên trái {left.Value}.";
                Add(reason, InsertionGuide.Explain);
            }

            Add("Ta sẽ xếp các số từ bé đến lớn, từ trái sang phải.", InsertionGuide.ArrayOverview);
            Add($"Bắt đầu với số {sort._items[0].Value.Value} ở ô đầu tiên, rồi lần lượt chèn từng số bên phải vào đúng chỗ trong phần đã xếp.",
                InsertionGuide.SortedStart);
            while (!sort.Finished)
            {
                var key = sort._items[sort.Cursor].Value;
                var left = sort._items[sort.Cursor - 1].Value;
                Compare(left, key);
                if (left.Value <= key.Value)
                {
                    sort.Hole = ++sort.Cursor;
                    Add($"{key.Value} đã đứng đúng chỗ sau {left.Value}. Phần đã xếp dài thêm một ô.");
                    continue;
                }

                Add($"Đưa {key.Value} vào ô tạm.", InsertionGuide.Lift);
                sort.Advance();
                Add($"Vị trí cũ của {key.Value} trở thành ô trống.", moved: true);
                while (sort.NeedsShift)
                {
                    Add($"Dịch {sort.NextItem.Value} sang phải một ô, vào chỗ trống.", InsertionGuide.Shift);
                    sort.Advance();
                    Add(sort.Hole == 0 ? "Ô trống đã nằm ở đầu dãy."
                        : "Ô trống lùi sang trái một vị trí. Xét tiếp số bên trái nó.", moved: true);
                    if (sort.Hole > 0) Compare(sort._items[sort.Hole - 1].Value, key);
                }
                Add(sort.Hole == 0 ? $"Đặt {key.Value} vào ô trống đầu dãy."
                    : $"Đặt {key.Value} vào ô trống, ngay sau {sort._items[sort.Hole - 1].Value.Value}.", InsertionGuide.Insert);
                sort.Advance();
                Add($"Sau khi thêm {key.Value}, phần đã xếp dài thêm một ô và vẫn theo thứ tự từ bé đến lớn.",
                    InsertionGuide.Inserted, moved: true);
            }
            Add("Xong! Cả dãy đã được xếp từ bé đến lớn, từ trái sang phải.");
            return frames.AsReadOnly();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum InsertionMoveResult { Ignored, Rejected, Applied, Undone }
    public enum InsertionGuide { None, Compare, Explain, Lift, Shift, Insert }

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

    public sealed class InsertionSort
    {
        public const int Temp = -1;
        public const int Outside = -2;
        private readonly BubbleItem?[] _items;
        private readonly int[] _finalIds;
        private readonly Stack<(InsertionSort State, int Id, int Origin)> _undo = new();

        public IReadOnlyList<BubbleItem?> Items { get; }
        public int Cursor { get; private set; } = 1;
        public int Hole { get; private set; } = 1;
        public BubbleItem? Key { get; private set; }
        public int Moves { get; private set; }
        public int Shifts { get; private set; }
        public int Insertions { get; private set; }
        public bool Finished => Cursor == _items.Length;
        public bool NeedsShift => Key.HasValue && Hole > 0 && _items[Hole - 1].Value.Value > Key.Value.Value;
        public BubbleItem NextItem => Key.HasValue
            ? NeedsShift ? _items[Hole - 1].Value : Key.Value
            : _items[Cursor].Value;
        public int NextTarget => Key.HasValue ? Hole : Temp;

        public InsertionSort(IReadOnlyList<int> input) : this(input, true) { }

        private InsertionSort(IReadOnlyList<int> input, bool practice)
        {
            if (input == null || input.Count < 2 || input.Count > 8)
                throw new ArgumentException("Cần từ 2 đến 8 số nguyên.", nameof(input));
            _items = new BubbleItem?[input.Count];
            for (int i = 0; i < input.Count; i++) _items[i] = new BubbleItem(i, input[i]);
            _finalIds = Enumerable.Range(0, input.Count).OrderBy(i => input[i]).ToArray();
            Items = Array.AsReadOnly(_items);
            if (practice) SkipOrdered();
        }

        private InsertionSort(InsertionSort source)
        {
            _items = (BubbleItem?[])source._items.Clone();
            _finalIds = source._finalIds;
            Items = Array.AsReadOnly(_items);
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

        public InsertionMoveResult Move(int id, int? target = null)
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
            while (!Finished && _items[Cursor - 1].Value.Value <= _items[Cursor].Value.Value) Cursor++;
            Hole = Cursor;
        }

        private void Restore(InsertionSort state)
        {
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
                Add($"So sánh {left.Value} với {key.Value}.", InsertionGuide.Compare);
                Add(left.Value > key.Value ? "Số bên trái lớn hơn. Dịch sang phải để nhường chỗ."
                    : "Số bên trái nhỏ hơn hoặc bằng. Có thể giữ nguyên thứ tự.", InsertionGuide.Explain);
            }

            Add("Lần lượt chèn từng số vào phần đã xếp bên trái.");
            while (!sort.Finished)
            {
                var key = sort._items[sort.Cursor].Value;
                var left = sort._items[sort.Cursor - 1].Value;
                Compare(left, key);
                if (left.Value <= key.Value)
                {
                    sort.Hole = ++sort.Cursor;
                    Add("Số này đã đúng thứ tự. Chuyển sang ô tiếp theo.");
                    continue;
                }

                Add($"Đưa {key.Value} vào ô tạm để dành chỗ dịch số.", InsertionGuide.Lift);
                sort.Advance();
                Add($"Đã giữ {key.Value} ở ô tạm.", moved: true);
                while (sort.NeedsShift)
                {
                    Add($"Dịch {sort.NextItem.Value} sang ô trống bên phải.", InsertionGuide.Shift);
                    sort.Advance();
                    Add("Ô trống vừa dịch sang trái một vị trí.", moved: true);
                    if (sort.Hole > 0) Compare(sort._items[sort.Hole - 1].Value, key);
                }
                Add($"Chèn {key.Value} vào ô trống.", InsertionGuide.Insert);
                sort.Advance();
                Add("Chèn xong! Phần đã xếp có thêm một số.", moved: true);
            }
            Add("Xếp xong rồi! Các số bằng nhau vẫn giữ thứ tự ban đầu.");
            return frames.AsReadOnly();
        }
    }
}

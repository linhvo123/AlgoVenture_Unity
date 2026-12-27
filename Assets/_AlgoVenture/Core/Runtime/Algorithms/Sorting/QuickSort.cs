using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum QuickLane { Source, Small, Equal, Large }
    public enum QuickDemoStep { Intro, Pivot, Compare, Direct, Place, Return, Settled, Next, Done }

    public sealed class QuickSort : ILessonBoard
    {
        public string OrderDirection { get; }
        private QuickLane[] OrderedLanes => SortDirection.IsDescending(OrderDirection)
            ? new[] { QuickLane.Large, QuickLane.Equal, QuickLane.Small }
            : new[] { QuickLane.Small, QuickLane.Equal, QuickLane.Large };
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();

        public GameplayAction[] CopyCompletionActions()
        {
            if (!WillFinish) return CopyActions();
            // Vị trí đặt cuối cùng đã được chốt trong khi bàn vẫn đang hiển thị phân hoạch hiện tại.
            var completed = new QuickSort(this);
            completed.CommitPartition();
            return completed.CopyActions();
        }
        private readonly List<(int Start, int Count)> _pending = new();
        private readonly int[][] _groups = { Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() };
        private readonly QuickLane[] _locations;
        private readonly bool[] _fixed;
        private readonly BubbleItem[] _items;
        private readonly int[] _order;

        public int Start { get; private set; }
        public int Count { get; private set; }
        public int Pivot { get; private set; } = -1;
        public int Mistakes { get; private set; }
        public int Partitions { get; private set; }
        public bool Finished => Count == 0;
        public bool Ready => Pivot >= 0 && _groups.Skip(1).Sum(group => group.Length) == Count;
        public bool WillFinish => Ready && _pending.Count == 1 &&
            Group(QuickLane.Small).Count <= 1 && Group(QuickLane.Large).Count <= 1;
        public IReadOnlyList<BubbleItem> Items => _items;
        public IReadOnlyList<int> Order => _order;
        public bool IsFixed(int id) => _fixed[id];
        public QuickLane Location(int id) => _locations[id];
        public IReadOnlyList<int> Group(QuickLane lane) => _groups[(int)lane];
        public bool IsActive(int id) => Array.IndexOf(_order, id, Start, Count) >= 0;
        public bool CanSelect(int id) => Pivot >= 0 ? IsActive(id) : FindBranch(id) >= 0;
        public QuickLane Compare(int id) => _items[id].Value.CompareTo(_items[Pivot].Value) switch
        {
            < 0 => QuickLane.Small,
            > 0 => QuickLane.Large,
            _ => QuickLane.Equal
        };

        public QuickSort(IReadOnlyList<int> values, string order = SortDirection.Ascending)
        {
            if (values == null || values.Count < 2 || values.Count > 8 || values.Any(value => value < -99 || value > 99))
                throw new ArgumentException("Cần 2–8 số nguyên từ −99 đến 99.", nameof(values));
            OrderDirection = order;
            _items = values.Select((value, id) => new BubbleItem(id, value)).ToArray();
            _order = Enumerable.Range(0, values.Count).ToArray();
            _fixed = new bool[values.Count];
            _locations = new QuickLane[values.Count];
            Count = values.Count;
            _pending.Add((Start, Count));
        }

        private QuickSort(QuickSort source)
        {
            OrderDirection = source.OrderDirection;
            _trace.Restore(source._trace);
            _items = source._items;
            _order = (int[])source._order.Clone();
            _fixed = (bool[])source._fixed.Clone();
            _locations = (QuickLane[])source._locations.Clone();
            _groups = (int[][])source._groups.Clone();
            _pending.AddRange(source._pending);
            Start = source.Start;
            Count = source.Count;
            Pivot = source.Pivot;
            Partitions = source.Partitions;
            Mistakes = source.Mistakes;
        }

        public string MoveError(int id, QuickLane destination)
        {
            if (destination < QuickLane.Source || destination > QuickLane.Large) return "Vị trí không hợp lệ.";
            if (!CanSelect(id)) return "Số này không thuộc nhóm đang được xét.";
            if (Location(id) == destination) return null;
            if (id == Pivot && destination == QuickLane.Source && _groups.Skip(1).Sum(group => group.Length) > 1)
                return "Hãy trả các số đã phân loại về hàng chính trước khi đổi chốt.";
            if (id == Pivot) return destination == QuickLane.Source ? null : "Chốt không thể chuyển vào nhóm khác.";
            if (destination == QuickLane.Source || destination == QuickLane.Equal && Pivot < 0) return null;
            if (Pivot < 0) return "Hãy chọn chốt trước.";
            return Compare(id) == destination ? null : "Số này không thỏa điều kiện của nhóm đã chọn.";
        }

        public bool Move(int id, QuickLane destination) => Move(id, destination, out _, out _);

        public bool Move(int id, QuickLane destination, out LessonMoveEvent move, out string error)
        {
            error = MoveError(id, destination);
            string action = Pivot < 0 && destination == QuickLane.Equal ? "pivot" : destination.ToString().ToLowerInvariant();
            if (error != null)
            {
                Mistakes++;
                move = new LessonMoveEvent(action, id, null, "rejected");
                return false;
            }
            QuickLane from = Location(id);
            if (destination == QuickLane.Source)
                action = Pivot == id ? "pivot" : from.ToString().ToLowerInvariant();
            move = new LessonMoveEvent(action, id, null, from == destination ? "ignored" : destination == QuickLane.Source ? "undone" : "accepted");
            if (from == destination) return false;
            if (from != QuickLane.Source)
                _groups[(int)from] = Group(from).Where(item => item != id).ToArray();
            if (destination != QuickLane.Source)
                _groups[(int)destination] = Group(destination).Append(id).ToArray();
            if (id == Pivot) Pivot = -1;
            else if (Pivot < 0 && destination == QuickLane.Equal)
            {
                (Start, Count) = _pending[FindBranch(id)];
                Pivot = id;
            }
            _locations[id] = destination;
            return true;
        }

        public bool Place(int id, QuickLane destination, out LessonMoveEvent move, out string error, out QuickSort partition)
        {
            partition = null;
            if (!Move(id, destination, out move, out error)) return false;
            if (Ready)
            {
                // Giữ các dãy đã hoàn tất để phát lại trong khi game chuyển ngay sang phân hoạch tiếp theo.
                partition = new QuickSort(this);
                CommitPartition();
            }
            return true;
        }

        public bool CommitPartition()
        {
            if (!Ready) return false;
            _trace.Add("pivot", Pivot);
            foreach (var lane in OrderedLanes)
                foreach (int id in Group(lane))
                    if (id != Pivot) _trace.Add(lane.ToString().ToLowerInvariant(), id);
            int position = Start;
            foreach (var lane in OrderedLanes)
                foreach (int id in Group(lane))
                {
                    _order[position++] = id;
                    _locations[id] = QuickLane.Source;
                    if (lane == QuickLane.Equal) _fixed[id] = true;
                }
            var firstLane = OrderedLanes[0];
            var lastLane = OrderedLanes[2];
            int middle = Start + Group(firstLane).Count;
            _pending.Remove((Start, Count));
            AddBranch(middle + Group(QuickLane.Equal).Count, Group(lastLane).Count);
            AddBranch(Start, Group(firstLane).Count);
            for (int lane = 1; lane < _groups.Length; lane++) _groups[lane] = Array.Empty<int>();
            Pivot = -1;
            Partitions++;
            Count = 0;
            if (_pending.Count > 0)
                (Start, Count) = _pending[_pending.Count - 1];
            return true;
        }

        private int FindBranch(int id)
        {
            int position = Array.IndexOf(_order, id);
            return _pending.FindIndex(branch => position >= branch.Start && position < branch.Start + branch.Count);
        }

        private void AddBranch(int start, int count)
        {
            if (count > 1) _pending.Add((start, count));
            else if (count == 1) _fixed[_order[start]] = true;
        }

        public static IReadOnlyList<QuickDemoFrame> Demonstrate(IReadOnlyList<int> values)
        {
            var board = new QuickSort(values);
            var frames = new List<QuickDemoFrame>();
            int steps = 0;
            void Add(QuickDemoStep kind, string text, int focus = -1, QuickLane target = QuickLane.Source) =>
                frames.Add(new QuickDemoFrame(new QuickSort(board), kind, text, focus, target, steps));

            Add(QuickDemoStep.Intro, "Xếp dãy tăng dần. Chia thẻ thành nhóm nhỏ hơn, bằng hoặc lớn hơn số chốt.");
            while (!board.Finished)
            {
                if (board.Partitions > 0)
                    Add(QuickDemoStep.Next, "Các nhóm nhỏ hơn và lớn hơn được sắp xếp độc lập.");
                int pivot = board.Order[board.Start + board.Count / 2];
                Add(QuickDemoStep.Pivot, "Chốt là mốc phân nhóm, không nhất thiết là số nằm giữa theo giá trị.", pivot, QuickLane.Equal);
                board.Move(pivot, QuickLane.Equal);
                steps++;
                Add(QuickDemoStep.Place, "Chốt dùng chung để phân nhóm các phần tử trong lượt này.", pivot);
                for (int position = board.Start; position < board.Start + board.Count; position++)
                {
                    int id = board.Order[position];
                    if (id == pivot) continue;
                    var lane = board.Compare(id);
                    steps++;
                    Add(QuickDemoStep.Compare, $"So sánh {board.Items[id].Value} với chốt {board.Items[pivot].Value} để biết nó thuộc nhóm nào.", id);
                    Add(QuickDemoStep.Direct, lane switch
                    {
                        QuickLane.Small => "Nhóm nhỏ hơn sẽ nằm trước chốt.",
                        QuickLane.Large => "Nhóm lớn hơn sẽ nằm sau chốt.",
                        _ => "Các số bằng chốt không cần được chia tiếp."
                    }, id, lane);
                    board.Move(id, lane);
                    steps++;
                    Add(QuickDemoStep.Place, "Phân nhóm chưa đảm bảo các số trong từng nhóm đã có thứ tự.", id);
                }
                Add(QuickDemoStep.Return, "Nhóm nhỏ hơn, bằng, rồi lớn hơn tạo đúng thứ tự giữa các nhóm.");
                steps += board.Count;
                board.CommitPartition();
                Add(QuickDemoStep.Settled, "Nhóm bằng chốt đã đúng chỗ. Chỉ chia tiếp nhóm nhỏ hơn hoặc lớn hơn còn nhiều số.");
            }
            Add(QuickDemoStep.Done, "Dãy đã tăng dần. Nhóm bằng chốt đã đúng chỗ sau mỗi lượt chia.");
            return frames;
        }
    }

    public sealed class QuickDemoFrame
    {
        public QuickSort Board { get; }
        public QuickDemoStep Kind { get; }
        public string Text { get; }
        public int Focus { get; }
        public QuickLane Target { get; }
        public int Steps { get; }

        internal QuickDemoFrame(QuickSort board, QuickDemoStep kind, string text, int focus, QuickLane target, int steps)
        {
            Board = board;
            Kind = kind;
            Text = text;
            Focus = focus;
            Target = target;
            Steps = steps;
        }
    }
}

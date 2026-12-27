using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    internal sealed class BstLessonRound : TreeLessonRound
    {
        private enum Phase { Search, Insert, Remove, Successor, Replace, Done }

        private readonly TreeLessonKind _lesson;
        private readonly bool _demo;
        private readonly int[] _targets, _layout;
        private readonly HashSet<int> _revealedValues = new();
        private int _task, _pathIndex, _hole = -1, _successor, _replacement;
        private bool _replaceWithSuccessor;
        private Phase _phase;

        internal BstLessonRound(TreeLessonKind lesson, int round, bool demo, Random random)
            : this(lesson, demo, Plan(lesson, round, demo, random)) { }

        internal BstLessonRound(TreeLessonKind lesson, TreeChallengeRound plan)
            : this(lesson, false, (new Dictionary<int, int>(plan.Nodes),
                (int[])plan.Tasks.Clone(), (int[])plan.LayoutSlots.Clone())) { }

        internal BstLessonRound(TreeLessonKind lesson, bool demo,
            (Dictionary<int, int> Nodes, int[] Targets, int[] Layout) plan) : base(plan.Nodes)
        {
            _lesson = lesson;
            _demo = demo;
            _targets = plan.Targets;
            _layout = plan.Layout;
        }

        private int Target => _targets[_task];
        public override string Title => _lesson switch
        {
            TreeLessonKind.Search => $"Tìm {Target}",
            TreeLessonKind.Insert => $"Thêm {Target}",
            _ => $"Xóa {Target}"
        };
        public override string Objective => _phase switch
        {
            Phase.Successor => "Tìm nút thay thế.",
            Phase.Replace => "Đặt nút thay thế vào ô trống.",
            Phase.Remove => $"Đưa nút {Target} vào thùng rác.",
            _ when _lesson == TreeLessonKind.Search => $"Tìm nút có giá trị {Target}.",
            _ when _lesson == TreeLessonKind.Insert => $"Chèn thẻ {Target} vào đúng vị trí trong cây.",
            _ => $"Xóa nút {Target} khỏi cây."
        };

        public override bool IsValueRevealed(int slot) =>
            Board.TryGetValue(slot, out int value) && (_demo || _revealedValues.Contains(value));

        public override int? ComparisonValue => _demo && _phase == Phase.Search ? Target : null;

        public override string Instruction => !_demo ? Objective : _phase switch
        {
            Phase.Search => Cursor < 0 ? $"Bắt đầu từ gốc để xét {Target}." :
                $"So sánh {Target} với {Board[Cursor]} để chọn nhánh. Nhỏ đi trái, lớn đi phải.",
            Phase.Insert => $"Đặt thẻ {Target} vào nhánh trống phù hợp.",
            Phase.Remove => $"Đưa nút {Target} vào thùng rác.",
            Phase.Successor => "Tìm số nhỏ nhất ở cây con phải: sang phải, rồi đi trái.",
            Phase.Replace => "Chọn nút thay thế và đưa vào ô trống để nối lại cây.",
            _ => _lesson == TreeLessonKind.Search ? $"Đã tìm thấy {Target}. Tìm kiếm BST tốn O(h)." :
                "Cây giữ đúng thứ tự BST. Chi phí mỗi thao tác là O(h)."
        };

        public override IReadOnlyList<int> Supply => _lesson == TreeLessonKind.Insert && !Finished
            ? _targets.Skip(_task).ToArray() : Array.Empty<int>();
        public override IEnumerable<int> LayoutSlots => _layout.Concat(base.LayoutSlots).Distinct();
        public override IEnumerable<int> OpenSlots => _phase switch
        {
            Phase.Insert when _demo => new[] { Expected.Slot },
            Phase.Search or Phase.Insert when !_demo && _lesson == TreeLessonKind.Insert && Cursor >= 0 =>
                new[] { Left(Cursor), Right(Cursor) }.Where(slot => !Board.ContainsKey(slot)),
            Phase.Successor or Phase.Replace => new[] { _hole },
            _ => Array.Empty<int>()
        };

        public override TreeMove Expected => _phase switch
        {
            Phase.Search => new TreeMove(TreeMoveKind.Visit, Search(Board, Target)[_pathIndex]),
            Phase.Insert => new TreeMove(TreeMoveKind.Place, Search(Board, Target).Last(), Target),
            Phase.Remove => new TreeMove(TreeMoveKind.Remove, Cursor),
            Phase.Successor => new TreeMove(TreeMoveKind.Visit, _successor),
            Phase.Replace => new TreeMove(TreeMoveKind.Replace, _hole, _replacement),
            _ => default
        };

        protected override void Apply(TreeMove move)
        {
            switch (move.Kind)
            {
                case TreeMoveKind.Visit:
                    Visit(move.Slot);
                    break;
                case TreeMoveKind.Place:
                    Board.Add(move.Slot, move.Item);
                    _revealedValues.Add(move.Item);
                    if (_demo) Path.Add(move.Slot);
                    Cursor = move.Slot;
                    if (_task == _targets.Length - 1) Finish();
                    else
                    {
                        _task++;
                        _phase = Phase.Search;
                        _pathIndex = 0;
                        Path.Clear();
                        Cursor = -1;
                    }
                    break;
                case TreeMoveKind.Remove:
                    Remove(move.Slot);
                    break;
                case TreeMoveKind.Replace:
                    Replace(move.Item);
                    break;
            }
        }

        private void Visit(int slot)
        {
            Cursor = slot;
            Path.Add(slot);
            _revealedValues.Add(Board[slot]);
            if (_phase == Phase.Successor)
            {
                if (Board.ContainsKey(Left(slot))) _successor = Left(slot);
                else { _replacement = slot; _phase = Phase.Replace; }
                return;
            }

            _pathIndex++;
            if (_lesson == TreeLessonKind.Insert)
            {
                if (!Board.ContainsKey(Search(Board, Target)[_pathIndex])) _phase = Phase.Insert;
            }
            else if (Board[slot] == Target)
            {
                if (_lesson == TreeLessonKind.Delete) _phase = Phase.Remove;
                else Finish();
            }
        }

        private void Remove(int slot)
        {
            int left = Left(slot), right = Right(slot);
            bool hasLeft = Board.ContainsKey(left), hasRight = Board.ContainsKey(right);
            Board.Remove(slot);
            _hole = slot;
            if (hasLeft && hasRight)
            {
                _phase = Phase.Successor;
                _successor = right;
                _replaceWithSuccessor = true;
            }
            else if (hasLeft || hasRight)
            {
                _phase = Phase.Replace;
                _replacement = hasLeft ? left : right;
            }
            else Finish();
        }

        private void Replace(int source)
        {
            _revealedValues.Add(Board[source]);
            if (!_replaceWithSuccessor)
            {
                Promote(Board, source, _hole);
                Cursor = _hole;
                Finish();
                return;
            }
            Board.Add(_hole, Board[source]);
            Board.Remove(source);
            Cursor = _hole;
            _replaceWithSuccessor = false;
            if (Board.ContainsKey(Right(source)))
            {
                _hole = source;
                _replacement = Right(source);
            }
            else Finish();
        }

        private void Finish()
        {
            Finished = true;
            _phase = Phase.Done;
        }

        private static (Dictionary<int, int>, int[], int[]) Plan(TreeLessonKind lesson, int round, bool demo, Random random)
        {
            if (demo)
            {
                var sample = Reference(50, 25, 75, 10, 35, 60, 90);
                if (lesson == TreeLessonKind.Search) return (sample, new[] { 35 }, sample.Keys.ToArray());
                if (lesson == TreeLessonKind.Insert) return (sample, new[] { 30 }, sample.Keys.Concat(new[] { 9, 10 }).ToArray());
                sample[Right(Left(Right(0)))] = 65;
                return (sample, new[] { 50 }, sample.Keys.ToArray());
            }

            const int maxSlot = 30;
            int count = random.Next(5 + 3 * round, 8 + 3 * round);
            var shape = new List<int> { 0, 1, 2 };
            var open = new List<int> { 3, 4, 5, 6 };

            int Grow()
            {
                int index = random.Next(open.Count);
                int slot = open[index];
                open.RemoveAt(index);
                shape.Add(slot);
                if (Left(slot) <= maxSlot)
                {
                    open.Add(Left(slot));
                    open.Add(Right(slot));
                }
                return slot;
            }

            if (lesson == TreeLessonKind.Delete && round == 1)
            {
                // Để nhánh anh em trống nhằm bảo đảm lượt này luôn có một nút chỉ có một con để xóa.
                int child = Grow();
                open.Remove(child % 2 == 1 ? child + 1 : child - 1);
            }
            while (shape.Count < count) Grow();

            var layout = new HashSet<int>(shape);
            if (lesson == TreeLessonKind.Insert)
            {
                var inserted = new int[round + 1];
                for (int i = 0; i < inserted.Length; i++)
                {
                    int slot = inserted[i] = Grow();
                    int parent = Parent(slot);
                    layout.Add(Left(parent));
                    layout.Add(Right(parent));
                }
                var initial = Randomized(shape, random);
                var tasks = inserted.Select(slot => initial[slot]).ToArray();
                foreach (int slot in inserted) initial.Remove(slot);
                return (initial, tasks, layout.OrderBy(slot => slot).ToArray());
            }

            var values = Randomized(shape, random);
            var candidates = shape.Where(slot => lesson == TreeLessonKind.Delete
                ? (values.ContainsKey(Left(slot)) ? 1 : 0) + (values.ContainsKey(Right(slot)) ? 1 : 0) == round
                : Depth(slot) >= 2).ToArray();
            int targetSlot = candidates[random.Next(candidates.Length)];
            return (values, new[] { values[targetSlot] }, layout.OrderBy(slot => slot).ToArray());
        }
    }
}

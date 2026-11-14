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
        private readonly int _round;
        private readonly int[] _targets, _layout;
        private readonly HashSet<int> _revealedValues;
        private int _task, _pathIndex, _hole = -1, _successor, _replacement;
        private bool _replaceWithSuccessor;
        private Phase _phase;

        internal BstLessonRound(TreeLessonKind lesson, int round, bool demo, Random random)
            : this(lesson, round, demo, Plan(lesson, round, demo, random)) { }

        internal BstLessonRound(TreeLessonKind lesson, int round, TreeChallengeRound plan)
            : this(lesson, round, false, (new Dictionary<int, int>(plan.Nodes),
                (int[])plan.Tasks.Clone(), (int[])plan.LayoutSlots.Clone())) { }

        internal BstLessonRound(TreeLessonKind lesson, int round, bool demo,
            (Dictionary<int, int> Nodes, int[] Targets, int[] Layout) plan) : base(plan.Nodes)
        {
            _lesson = lesson;
            _round = round;
            _demo = demo;
            _targets = plan.Targets;
            _layout = plan.Layout;
            if (!demo && (lesson is TreeLessonKind.Insert or TreeLessonKind.Delete)) _revealedValues = new HashSet<int>();
        }

        private int Target => _targets[_task];
        private int DeletionCase => _demo ? 2 : _round;
        public override bool ConcealValues => !_demo;
        public override bool IsValueRevealed(int slot) => _revealedValues == null ? base.IsValueRevealed(slot) :
            Board.TryGetValue(slot, out int value) && _revealedValues.Contains(value);
        public override string Title => _lesson switch
        {
            TreeLessonKind.Search => "Tìm " + Target,
            TreeLessonKind.Insert => "Thêm " + Target,
            _ => DeletionCase switch { 0 => "Xóa nút lá", 1 => "Xóa nút có một con", _ => "Xóa nút có hai con" }
        };
        public override string Objective => _lesson switch
        {
            TreeLessonKind.Insert => $"Thêm {Target} · {_task + 1}/{_targets.Length}",
            TreeLessonKind.Delete => $"Xóa {Target} · {(DeletionCase == 0 ? "Nút lá" : DeletionCase == 1 ? "Nút có một con" : "Nút có hai con")}",
            _ => Title
        };
        public override int? ComparisonValue => _phase == Phase.Search ? Target : null;

        public override string Instruction => _phase switch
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
            Phase.Insert => new[] { Left(Cursor), Right(Cursor) }.Where(slot => !Board.ContainsKey(slot)),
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
                    _revealedValues?.Add(move.Item);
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
            _revealedValues?.Add(Board[slot]);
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
            // A revealed value stays visible when the node moves to a different slot.
            _revealedValues?.Add(Board[source]);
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
                return (sample, new[] { 50 }, sample.Keys.ToArray());
            }

            int[] shape, extra = Array.Empty<int>();
            int targetSlot = -1;
            if (lesson == TreeLessonKind.Search)
            {
                shape = Enumerable.Range(0, 7).Concat(new[] { 7, 8, 11, 12, 15, 16, 23, 24 }.Take(round * 4)).ToArray();
                var deepest = shape.Where(slot => Depth(slot) == round + 2).ToArray();
                targetSlot = deepest[random.Next(deepest.Length)];
            }
            else if (lesson == TreeLessonKind.Insert)
            {
                shape = Enumerable.Range(0, 3 + round * 4).ToArray();
                extra = round switch { 0 => new[] { 3 }, 1 => new[] { 7, 12 }, _ => new[] { 11, 14, 21 } };
            }
            else
            {
                shape = Enumerable.Range(0, 7).Concat(round switch
                {
                    0 => Array.Empty<int>(),
                    1 => new[] { 9 },
                    _ => new[] { 7, 8, 9, 10, 20 }
                }).ToArray();
                targetSlot = new[] { 3, 4, 1 }[round];
            }

            var values = Randomized(shape.Concat(extra), random);
            var tasks = lesson == TreeLessonKind.Insert ? extra.Select(slot => values[slot]).ToArray() : new[] { values[targetSlot] };
            var layout = shape.Concat(extra.SelectMany(slot => new[] { Left(Parent(slot)), Right(Parent(slot)) })).Distinct().ToArray();
            foreach (int slot in extra) values.Remove(slot);
            return (values, tasks, layout);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum MergePhase { Split, Merge, Done }
    public enum MergeMove { Ignored, Rejected, Placed, Undone }
    public enum MergeFrameKind { Intro, Split, Compare, Direct, Place, Complete, Done }

    public sealed class MergeGroup
    {
        public int Id { get; }
        public int Start { get; }
        public int Count { get; }
        public int Depth { get; }
        public MergeGroup Parent { get; }
        public MergeGroup Left { get; internal set; }
        public MergeGroup Right { get; internal set; }
        public bool Leaf => Count == 1;
        public IReadOnlyList<BubbleItem> Items => Output;
        internal List<BubbleItem> Output { get; }
        internal int Taken { get; set; }

        internal MergeGroup(int id, int start, int count, MergeGroup parent, BubbleItem[] input)
        {
            Id = id;
            Start = start;
            Count = count;
            Parent = parent;
            Depth = parent == null ? 0 : parent.Depth + 1;
            Output = input.Skip(start).Take(count).ToList();
        }
    }

    public sealed class MergeFrame
    {
        public MergeFrameKind Kind { get; internal set; }
        public string Narration { get; internal set; }
        public IReadOnlyList<MergeGroup> Groups { get; internal set; }
        public IReadOnlyList<MergeGroup> PreviousGroups { get; internal set; }
        public IReadOnlyList<BubbleItem> Left { get; internal set; }
        public IReadOnlyList<BubbleItem> Right { get; internal set; }
        public IReadOnlyList<BubbleItem> Output { get; internal set; }
        public int LeftTaken { get; internal set; }
        public int RightTaken { get; internal set; }
        public int Chosen { get; internal set; } = -1;
        public int Steps { get; internal set; }
    }

    public sealed class MergeSort : ILessonBoard
    {
        public string Order { get; }
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        private readonly List<MergeGroup> _groups = new();
        private readonly MergeGroup[] _owners;
        public IReadOnlyList<GameplayAction> Actions => CopyActions();
        public IReadOnlyList<BubbleItem> Input { get; }
        public IReadOnlyList<MergeGroup> Groups => _groups;
        public MergeGroup Root => _groups[0];
        public MergePhase Phase { get; private set; }
        public bool Finished => Phase == MergePhase.Done;
        public int Moves { get; private set; }
        public int Mistakes { get; private set; }
        public int Merged { get; private set; }
        public int Score => Math.Max(0, Moves * 100 - Mistakes * 25);
        public int Depth => Phase switch
        {
            MergePhase.Split => _owners.Where(group => !group.Leaf).Min(group => group.Depth),
            MergePhase.Merge => _groups.Where(group => !group.Leaf && group.Output.Count < group.Count).Max(group => group.Depth),
            _ => 0
        };

        public MergeSort(IReadOnlyList<int> values, string order = SortDirection.Ascending)
        {
            if (values == null || values.Count < 2 || values.Count > 10)
                throw new ArgumentException("Cần từ 2 đến 10 số nguyên.", nameof(values));
            Order = order;
            var items = values.Select((value, id) => new BubbleItem(id, value)).ToArray();
            Input = Array.AsReadOnly(items);
            Build(0, items.Length, null, items);
            _owners = Enumerable.Repeat(Root, items.Length).ToArray();
        }

        private MergeGroup Build(int start, int count, MergeGroup parent, BubbleItem[] input)
        {
            var group = new MergeGroup(_groups.Count, start, count, parent, input);
            _groups.Add(group);
            if (!group.Leaf)
            {
                int leftCount = count / 2;
                group.Left = Build(start, leftCount, group, input);
                group.Right = Build(start + leftCount, count - leftCount, group, input);
            }
            return group;
        }

        public MergeGroup Owner(int id) => _owners[id];

        public bool CanSplit(MergeGroup group) => Phase == MergePhase.Split && !group.Leaf && group.Depth == Depth &&
            group.Output.Any(item => Owner(item.Id) == group) &&
            group.Output.All(item => Owner(item.Id) == group || Owner(item.Id).Parent == group);

        public bool Split(MergeGroup group)
        {
            if (!CanSplit(group)) return false;
            foreach (var item in group.Output.ToArray())
            {
                if (Owner(item.Id) != group) continue;
                var child = item.Id < group.Right.Start ? group.Left : group.Right;
                Place(item.Id, child.Id, item.Id - child.Start);
            }
            return true;
        }

        public bool Ready(MergeGroup group) => Phase == MergePhase.Merge && !group.Leaf && group.Depth == Depth &&
            group.Left.Output.Count == group.Left.Count && group.Right.Output.Count == group.Right.Count;

        public BubbleItem? Expected(MergeGroup group) => Ready(group) ? Smaller(Head(group.Left), Head(group.Right), Order) : null;

        private static BubbleItem? Head(MergeGroup group) => group.Taken < group.Output.Count ? group.Output[group.Taken] : null;
        private static BubbleItem? Smaller(BubbleItem? left, BubbleItem? right, string order = SortDirection.Ascending) =>
            !right.HasValue || (left.HasValue && SortDirection.Compare(left.Value.Value, right.Value.Value, order) <= 0) ? left : right;

        public MergeMove Place(int id, int groupId, int slot, out LessonMoveEvent move)
        {
            string action = Phase == MergePhase.Split ? "split" : "merge";
            int previousOwner = id >= 0 && id < _owners.Length ? Owner(id).Id : -1;
            var outcome = Place(id, groupId, slot);
            move = new LessonMoveEvent(action, id, outcome == MergeMove.Undone ? previousOwner : groupId,
                outcome switch { MergeMove.Undone => "undone", MergeMove.Placed => "accepted",
                    MergeMove.Ignored => "ignored", _ => "rejected" });
            return outcome;
        }

        public MergeMove Place(int id, int groupId, int slot)
        {
            if (Finished || id < 0 || id >= _owners.Length || groupId < 0 || groupId >= _groups.Count) return MergeMove.Ignored;
            var target = _groups[groupId];
            if (slot < 0 || slot >= target.Count) return Reject();
            if (slot < target.Output.Count && Owner(target.Output[slot].Id) == target) return MergeMove.Ignored;
            var source = Owner(id);
            if (TryUndo(id, source, target, slot)) return Commit(id, target, MergeMove.Undone);
            if (Phase == MergePhase.Split)
            {
                if (target.Parent != source || !CanSplit(source))
                    return Reject();
                if (id != target.Start + slot) return Reject();
                Commit(id, target, MergeMove.Placed);
                if (_owners.All(owner => owner.Leaf))
                {
                    Phase = MergePhase.Merge;
                    foreach (var group in _groups)
                        if (!group.Leaf) group.Output.Clear();
                }
            }
            else
            {
                if (source.Parent != target || !Ready(target))
                    return Reject();
                if (slot != target.Output.Count) return Reject();
                var item = Head(source);
                if (item?.Id != id) return Reject();
                if (item.Value.Value != Expected(target)?.Value)
                    return Reject();
                source.Taken++;
                target.Output.Add(item.Value);
                Commit(id, target, MergeMove.Placed);
                if (target.Output.Count == target.Count)
                {
                    Merged++;
                    if (target == Root) Phase = MergePhase.Done;
                }
            }
            return MergeMove.Placed;
        }

        private bool TryUndo(int id, MergeGroup source, MergeGroup target, int slot)
        {
            if (Phase == MergePhase.Split)
                return target.Depth == Depth && source.Parent == target && id == target.Start + slot;
            if (source.Depth != Depth || target.Parent != source || source.Output.Count == 0 ||
                source.Output[source.Output.Count - 1].Id != id || slot != target.Taken - 1 ||
                target.Output[slot].Id != id) return false;
            if (source.Output.Count == source.Count) Merged--;
            source.Output.RemoveAt(source.Output.Count - 1);
            target.Taken--;
            return true;
        }

        private MergeMove Commit(int id, MergeGroup target, MergeMove move)
        {
            if (move == MergeMove.Undone) _trace.UndoLast(id);
            else _trace.Add(Phase == MergePhase.Split ? "split" : "merge", id, target.Id);
            _owners[id] = target;
            Moves += move == MergeMove.Undone ? -1 : 1;
            return move;
        }

        private MergeMove Reject()
        {
            Mistakes++;
            return MergeMove.Rejected;
        }

        public static IReadOnlyList<MergeFrame> Demonstrate(IReadOnlyList<int> values)
        {
            var model = new MergeSort(values);
            var frames = new List<MergeFrame>();
            var groups = new[] { model.Root };
            frames.Add(new MergeFrame
            {
                Kind = MergeFrameKind.Intro, Groups = groups,
                Narration = "Xếp dãy tăng dần. Chia đôi đến khi mỗi nhóm còn một thẻ, rồi ghép lại."
            });
            while (groups.Any(group => !group.Leaf))
            {
                var previous = groups;
                groups = groups.SelectMany(group => group.Leaf ? new[] { group } : new[] { group.Left, group.Right }).ToArray();
                frames.Add(new MergeFrame
                {
                    Kind = MergeFrameKind.Split, Groups = groups, PreviousGroups = previous,
                    Narration = groups.All(group => group.Leaf) ? "Nhóm một số đã có thứ tự. Bắt đầu ghép các nhóm này."
                        : "Chia đôi từng nhóm, giữ nguyên thứ tự các số."
                });
            }
            int steps = 0;
            BubbleItem[] Merge(MergeGroup group)
            {
                if (group.Leaf) return group.Output.ToArray();
                var left = Merge(group.Left);
                var right = Merge(group.Right);
                var output = new List<BubbleItem>(group.Count);
                int a = 0, b = 0;
                void Add(MergeFrameKind kind, string text, int chosen = -1) => frames.Add(new MergeFrame
                {
                    Kind = kind, Narration = text, Left = left, Right = right, Output = output.ToArray(),
                    LeftTaken = a, RightTaken = b, Chosen = chosen, Steps = steps
                });
                while (output.Count < group.Count)
                {
                    BubbleItem? first = a < left.Length ? left[a] : null, second = b < right.Length ? right[b] : null;
                    var chosen = Smaller(first, second).Value;
                    bool pair = first.HasValue && second.HasValue;
                    if (pair)
                    {
                        steps++;
                        Add(MergeFrameKind.Compare, $"Hai nhóm đã tăng dần. Chỉ cần so hai số đầu {first.Value.Value} và {second.Value.Value}.");
                    }
                    string text = !pair ? "Nhóm còn lại đã tăng dần, nên lấy lần lượt từ đầu nhóm."
                        : first.Value.Value == second.Value.Value ? "Hai số bằng nhau. Lấy bên trái trước để giữ thứ tự ban đầu."
                        : $"{chosen.Value} là số nhỏ nhất còn lại, nên đứng tiếp theo trong kết quả.";
                    Add(MergeFrameKind.Direct, text, chosen.Id);
                    if (first?.Id == chosen.Id) a++;
                    else b++;
                    output.Add(chosen);
                    steps++;
                    Add(MergeFrameKind.Place, $"Đã đưa {chosen.Value} vào nhóm kết quả.", chosen.Id);
                }
                Add(MergeFrameKind.Complete, "Nhóm vừa ghép đã tăng dần. Có thể dùng nó cho lượt ghép lớn hơn.");
                return output.ToArray();
            }
            var sorted = Merge(model.Root);
            frames.Add(new MergeFrame { Kind = MergeFrameKind.Done, Output = sorted, Steps = steps,
                Narration = "Dãy đã tăng dần. Khi ghép hai nhóm, luôn lấy số nhỏ hơn ở đầu hai nhóm." });
            return frames.AsReadOnly();
        }
    }
}

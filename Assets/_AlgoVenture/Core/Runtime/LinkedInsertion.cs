using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class LinkedInsertion : ILessonBoard
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public const string LessonId = "linked-insertion";
        public const string DeletionLessonId = "linked-deletion";
        public const int HeadSource = 0;

        private static readonly int[] Original = { 8, 1, 3, 6 };
        private static readonly int[] Additions = { 2, 5, 9 };
        private readonly List<int> _slots;
        private readonly Dictionary<int, int?> _links;
        private readonly int _initialCount;

        public int Stage { get; }
        public int Mistakes { get; private set; }
        public IReadOnlyList<int> Slots { get; }
        public IReadOnlyList<int> Supply { get; }
        public IReadOnlyList<int> RemovalTargets { get; }
        public bool IsDeletion { get; }
        public int? Head { get; private set; }

        public bool Finished
        {
            get
            {
                int expected = IsDeletion ? _initialCount - Stage : _initialCount + Stage;
                if (_slots.Count != expected || Head != _slots[0]) return false;
                for (int i = 0; i < _slots.Count; i++)
                    if (_links[_slots[i]] != Successor(i)) return false;
                return true;
            }
        }

        public LinkedInsertion(int stage, bool deletion = false, IReadOnlyList<int> input = null, IReadOnlyList<int> supply = null)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            IsDeletion = deletion;
            var startingValues = input ?? Original;
            _initialCount = startingValues.Count;
            Supply = deletion ? Array.Empty<int>() : Array.AsReadOnly(supply?.ToArray() ?? Additions[..stage]);
            RemovalTargets = deletion ? Array.AsReadOnly(startingValues.Take(stage).ToArray()) : Array.Empty<int>();
            _slots = new List<int>(startingValues);
            Slots = _slots.AsReadOnly();
            _links = new Dictionary<int, int?>();
            for (int i = 0; i < _slots.Count; i++) _links.Add(_slots[i], Successor(i));
            Head = _slots[0];
        }

        private LinkedInsertion(LinkedInsertion source)
        {
            _trace.Restore(source._trace);
            Stage = source.Stage;
            Mistakes = source.Mistakes;
            IsDeletion = source.IsDeletion;
            _initialCount = source._initialCount;
            Supply = source.Supply;
            RemovalTargets = source.RemovalTargets;
            _slots = new List<int>(source._slots);
            Slots = _slots.AsReadOnly();
            _links = new Dictionary<int, int?>(source._links);
            Head = source.Head;
        }

        public object InputSnapshot() => new
        {
            stage = Stage, values = Slots, head = Head, supply = Supply,
            removalTargets = RemovalTargets, links = Slots.ToDictionary(value => value, Destination)
        };

        public int IndexOf(int value) => _slots.IndexOf(value);
        public int? Destination(int source) => source == HeadSource ? Head : _links[source];
        private int? Successor(int index) => index + 1 < _slots.Count ? _slots[index + 1] : null;

        public int? DeletionPredecessor(int value)
        {
            if (!RemovalTargets.Contains(value)) return null;
            int source = HeadSource;
            foreach (int node in Reachable())
            {
                if (node == value) return source;
                source = node;
            }
            return null;
        }

        public int? DeletionBypassTarget(int source)
        {
            if (!IsDeletion || (source != HeadSource && !_links.ContainsKey(source))) return null;
            int? removed = Destination(source);
            return removed.HasValue && DeletionPredecessor(removed.Value) == source ? _links[removed.Value] : null;
        }

        public bool Place(int value, int slot)
        {
            if (slot < 0 || slot > _slots.Count || !Supply.Contains(value) || _links.ContainsKey(value))
            {
                Mistakes++;
                return false;
            }
            // Placing a node changes the visual order. Existing pointers remain connected.
            _slots.Insert(slot, value);
            _links.Add(value, null);
            _trace.Add("place", value, slot);
            return true;
        }

        private Edit Reject(string error, IReadOnlyList<int> lost = null, IReadOnlyList<int> retained = null)
        {
            Mistakes++;
            return new Edit(false, error, lost, retained);
        }

        public Edit Connect(int source, int? destination)
        {
            if (source != HeadSource && !_links.ContainsKey(source) ||
                destination.HasValue && !_links.ContainsKey(destination.Value)) return default;
            if (source == destination) return Reject("Một nút không thể nối next về chính nó trong bài này.");
            if (Destination(source) == destination) return default;
            if (IsDeletion)
            {
                int? bypass = DeletionBypassTarget(source);
                if (!bypass.HasValue) return Reject("Mũi tên này không trỏ vào nút cần xóa.");
                if (destination != bypass)
                    return Reject("Liên kết này chưa giữ đúng phần phía sau nút cần xóa.");
                if (source == HeadSource) Head = destination;
                else _links[source] = destination;
                _trace.Add("connect", source, destination ?? 0);
                return new Edit(true);
            }

            var proposed = Reachable(source, destination);
            int[] lost = Reachable().Where(value => !proposed.Contains(value)).ToArray();
            if (lost.Length > 0)
            {
                int? successor = destination.HasValue && Supply.Contains(destination.Value)
                    ? Successor(IndexOf(destination.Value)) : null;
                string hint = successor.HasValue ? $" Nối {destination} → {successor} trước." : "";
                return Reject($"Mất đường tới nút {string.Join(", ", lost)}.{hint}", lost, proposed);
            }

            int index = source == HeadSource ? -1 : IndexOf(source);
            if (destination != Successor(index)) return Reject("Nối tới nút kế tiếp trong danh sách.");
            if (destination.HasValue && Supply.Contains(destination.Value) && _links[destination.Value] != Successor(index + 1))
                return Reject("Nút mới chưa nối tới phần danh sách phía sau.");

            if (source == HeadSource) Head = destination;
            else _links[source] = destination;
            _trace.Add("connect", source, destination ?? 0);
            return new Edit(true);
        }

        public Edit Discard(int value)
        {
            if (!IsDeletion || !_links.ContainsKey(value)) return default;
            if (!RemovalTargets.Contains(value)) return Reject("Nút này không phải nút cần xóa theo đề bài.");
            if (Head == value || _links.Values.Contains(value))
                return Reject("Vẫn có mũi tên trỏ vào nút này. Nối qua nút đó trước khi xóa.");
            _slots.Remove(value);
            _links.Remove(value);
            _trace.Add("discard", value);
            return new Edit(true);
        }

        private List<int> Reachable(int replacementSource = -1, int? replacementTarget = null)
        {
            int? current = replacementSource == HeadSource ? replacementTarget : Head;
            var values = new List<int>();
            while (current.HasValue && _links.TryGetValue(current.Value, out var next) && !values.Contains(current.Value))
            {
                values.Add(current.Value);
                current = current.Value == replacementSource ? replacementTarget : next;
            }
            return values;
        }

        public readonly struct Edit
        {
            public readonly bool Changed;
            public readonly string Error;
            public readonly IReadOnlyList<int> Lost, Retained;

            internal Edit(bool changed, string error = null, IReadOnlyList<int> lost = null, IReadOnlyList<int> retained = null)
            {
                Changed = changed;
                Error = error;
                Lost = lost;
                Retained = retained;
            }
        }

        public enum Gesture { PointHead, PointNode, GripNode, DragNode, DropNode, PointLink, GripLink, Detach, DragLink, DropLink, Complete, Explain }
        public enum DemoCue { None, Roles, Incoming, Suffix, EarlyHead, EarlyDiscard }

        public readonly struct DemoFrame
        {
            public readonly LinkedInsertion State;
            public readonly int Value, Source, Operations;
            public readonly int? Target;
            public readonly Gesture Motion;
            public readonly string Note;
            public readonly float Seconds;
            public readonly DemoCue Cue;
            public readonly int? Successor;

            internal DemoFrame(LinkedInsertion state, int value, int source, int operations, int? target,
                Gesture motion, string note, float seconds, DemoCue cue, int? successor)
            {
                State = state;
                Value = value;
                Source = source;
                Operations = operations;
                Target = target;
                Motion = motion;
                Note = note;
                Seconds = seconds;
                Cue = cue;
                Successor = successor;
            }
        }

        public static IReadOnlyList<DemoFrame> Demo(int stage, bool deletion = false)
        {
            if (deletion)
            {
                if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
                return DeletionDemo(stage);
            }
            var round = new LinkedInsertion(stage);
            var frames = new List<DemoFrame>();
            int operations = 0;
            foreach (int value in round.Supply)
            {
                int successor = round.Head.Value;
                bool first = operations == 0;
                var shown = new LinkedInsertion(round);
                void Show(Gesture motion, string note, float seconds = 1.35f, int source = HeadSource,
                    int? target = null, DemoCue cue = DemoCue.None) =>
                    frames.Add(new DemoFrame(shown, value, source, operations, target, motion, note, seconds, cue, successor));

                string place = $"Đặt nút mới {value} trước {successor}. {successor} sẽ đứng ngay sau {value}.";
                if (first)
                {
                    Show(Gesture.Explain, $"Chèn nút {value} trước nút đầu {successor}. HEAD đang giữ điểm bắt đầu của danh sách cũ.", 3.8f, cue: DemoCue.Roles);
                    Show(Gesture.PointNode, place);
                    Show(Gesture.GripNode, place, 1.1f);
                }
                Show(Gesture.DragNode, place, 2.4f);
                round.Place(value, 0);
                shown = new LinkedInsertion(round);
                operations++;
                string linkNext = $"Cho next của {value} trỏ tới {successor} để giữ phần danh sách cũ.";
                if (first)
                {
                    Show(Gesture.Explain, $"Có hai mũi tên cần cập nhật. Nối {value}.next tới {successor} trước, rồi mới đổi HEAD sang {value}.", 4.2f, cue: DemoCue.Roles);
                    Show(Gesture.Explain, $"Nút {successor} dẫn tới toàn bộ danh sách cũ. Ta cần giữ đường đi từ nút này tới NULL.", 3.8f, cue: DemoCue.Suffix);
                    Show(Gesture.Explain, $"Nếu đổi HEAD sang {value} quá sớm, {value}.next vẫn là NULL. Từ HEAD sẽ mất đường tới danh sách cũ.", 4.5f, cue: DemoCue.EarlyHead);
                }

                void MoveLink(int source, int target, string instruction, string result)
                {
                    if (first)
                    {
                        Show(Gesture.GripLink, instruction, 1.1f, source);
                        Show(Gesture.Detach, instruction, 1.15f, source);
                    }
                    Show(Gesture.DragLink, instruction, 2.2f, source, target);
                    round.Connect(source, target);
                    shown = new LinkedInsertion(round);
                    operations++;
                    if (first) Show(Gesture.DropLink, result, 3, source, target, DemoCue.Suffix);
                }

                if (first) Show(Gesture.PointLink, linkNext, source: value);
                MoveLink(value, successor, linkNext, $"Từ {value} đã đi tiếp được tới {successor}. Bây giờ đổi HEAD.");
                string linkHead = $"Cho HEAD trỏ tới {value} để nút mới đứng đầu danh sách.";
                if (first) Show(Gesture.PointHead, linkHead);
                MoveLink(HeadSource, value, linkHead, $"HEAD đã trỏ tới {value}. Nút đầu cũ {successor} đứng ngay sau.");
                Show(Gesture.Complete, $"Kiểm tra từ HEAD. Thứ tự mới là {string.Join(" → ", round.Slots)} → NULL.", 2.6f);
            }
            return frames.AsReadOnly();
        }

        private static IReadOnlyList<DemoFrame> DeletionDemo(int stage)
        {
            var frames = new List<DemoFrame>();
            int operations = 0;
            void Example(LinkedInsertion round, int value)
            {
                int source = round.DeletionPredecessor(value).Value;
                int successor = round.DeletionBypassTarget(source).Value;
                bool atHead = source == HeadSource;
                var shown = new LinkedInsertion(round);
                void Show(Gesture motion, string note, float seconds, DemoCue cue = DemoCue.None, int? target = null) =>
                    frames.Add(new DemoFrame(shown, value, source, operations, target, motion, note, seconds, cue, successor));

                Show(Gesture.Explain, atHead
                    ? $"Xóa nút đầu {value}. Hãy tìm mũi tên đi vào nút này và nút kế tiếp {successor}."
                    : $"Ví dụ mới. Xóa nút giữa {value}, nằm sau nút {source} và trước nút {successor}.", 4, DemoCue.Roles);
                Show(Gesture.Explain, atHead
                    ? $"HEAD là liên kết đi vào nút đầu {value}. Ta sẽ chuyển mũi tên này."
                    : $"Mũi tên đi vào nút {value} là {source}.next. HEAD vẫn giữ nút đầu.", 3.8f, DemoCue.Incoming);
                Show(Gesture.Explain, $"Nút {successor} dẫn tới phần danh sách cần giữ. Hãy nối vòng qua nút {value} tới nút này.", 3.8f, DemoCue.Suffix);
                Show(Gesture.Explain, atHead
                    ? $"Nếu bỏ nút {value} ngay, HEAD vẫn trỏ vào chỗ cũ và mất đường tới phần còn lại."
                    : $"Nếu bỏ nút {value} ngay, {source}.next vẫn trỏ vào chỗ cũ và mất đường tới phần phía sau.", 4.5f, DemoCue.EarlyDiscard);

                string bypass = atHead
                    ? $"Đổi HEAD từ {value} sang {successor} để giữ phần danh sách phía sau."
                    : $"Đổi {source}.next sang {successor} để nối vòng qua nút {value}.";
                Show(Gesture.GripLink, bypass, 1.1f);
                Show(Gesture.Detach, bypass, 1.15f);
                Show(Gesture.DragLink, bypass, 2.2f, target: successor);
                round.Connect(source, successor);
                shown = new LinkedInsertion(round);
                operations++;
                Show(Gesture.DropLink, $"Đã có đường đi tới nút {successor}. Có thể bỏ nút {value}.", 3, DemoCue.Suffix, successor);
                string remove = $"Không còn mũi tên nào trỏ vào nút {value}. Bây giờ có thể bỏ nút này.";
                Show(Gesture.GripNode, remove, 1.6f, DemoCue.Roles);
                Show(Gesture.DragNode, remove, 2.4f);
                round.Discard(value);
                shown = new LinkedInsertion(round);
                operations++;
                Show(Gesture.DropNode, $"Đã xóa {value}. Các nút còn lại vẫn nối liền.", 1.5f);
                Show(Gesture.Complete, $"Kiểm tra từ HEAD. Danh sách còn {string.Join(" → ", round.Slots)} → NULL.", 2.6f);
            }

            Example(new LinkedInsertion(1, deletion: true), Original[0]);
            if (stage > 1) Example(new LinkedInsertion(stage, deletion: true), Original[stage - 1]);
            return frames.AsReadOnly();
        }
    }
}

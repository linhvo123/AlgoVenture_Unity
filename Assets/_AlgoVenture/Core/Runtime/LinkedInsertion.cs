using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class LinkedInsertion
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

        public int Stage { get; }
        public IReadOnlyList<int> Slots { get; }
        public IReadOnlyList<int> Supply { get; }
        public IReadOnlyList<int> RemovalTargets { get; }
        public bool IsDeletion { get; }
        public int? Head { get; private set; }

        public bool Finished
        {
            get
            {
                int expected = IsDeletion ? Original.Length - Stage : Original.Length + Stage;
                if (_slots.Count != expected || Head != _slots[0]) return false;
                for (int i = 0; i < _slots.Count; i++)
                    if (_links[_slots[i]] != Successor(i)) return false;
                return true;
            }
        }

        public LinkedInsertion(int stage, bool deletion = false)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            IsDeletion = deletion;
            Supply = deletion ? Array.Empty<int>() : Array.AsReadOnly(Additions[..stage]);
            RemovalTargets = deletion ? Array.AsReadOnly(Original[..stage]) : Array.Empty<int>();
            _slots = new List<int>(Original);
            Slots = _slots.AsReadOnly();
            _links = new Dictionary<int, int?>();
            for (int i = 0; i < _slots.Count; i++) _links.Add(_slots[i], Successor(i));
            Head = _slots[0];
        }

        private LinkedInsertion(LinkedInsertion source)
        {
            _trace.Restore(source._trace);
            Stage = source.Stage;
            IsDeletion = source.IsDeletion;
            Supply = source.Supply;
            RemovalTargets = source.RemovalTargets;
            _slots = new List<int>(source._slots);
            Slots = _slots.AsReadOnly();
            _links = new Dictionary<int, int?>(source._links);
            Head = source.Head;
        }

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
            if (slot < 0 || slot > _slots.Count || !Supply.Contains(value) || _links.ContainsKey(value)) return false;
            // Placing a node changes the visual order. Existing pointers remain connected.
            _slots.Insert(slot, value);
            _links.Add(value, null);
            _trace.Add("place", value, slot);
            return true;
        }

        public Edit Connect(int source, int? destination)
        {
            if (source != HeadSource && !_links.ContainsKey(source) ||
                destination.HasValue && !_links.ContainsKey(destination.Value)) return default;
            if (source == destination) return new Edit(false, "Một nút không thể nối next về chính nó trong bài này.");
            if (Destination(source) == destination) return default;
            if (IsDeletion)
            {
                int? bypass = DeletionBypassTarget(source);
                if (!bypass.HasValue) return new Edit(false, "Mũi tên này không trỏ vào nút cần xóa.");
                if (destination != bypass)
                    return new Edit(false, "Liên kết này chưa giữ đúng phần phía sau nút cần xóa.");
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
                return new Edit(false, $"Mất đường tới nút {string.Join(", ", lost)}.{hint}", lost, proposed);
            }

            int index = source == HeadSource ? -1 : IndexOf(source);
            if (destination != Successor(index)) return new Edit(false, "Nối tới nút kế tiếp trong danh sách.");
            if (destination.HasValue && Supply.Contains(destination.Value) && _links[destination.Value] != Successor(index + 1))
                return new Edit(false, "Nút mới chưa nối tới phần danh sách phía sau.");

            if (source == HeadSource) Head = destination;
            else _links[source] = destination;
            _trace.Add("connect", source, destination ?? 0);
            return new Edit(true);
        }

        public Edit Discard(int value)
        {
            if (!IsDeletion || !_links.ContainsKey(value)) return default;
            if (!RemovalTargets.Contains(value)) return new Edit(false, "Nút này không phải nút cần xóa theo đề bài.");
            if (Head == value || _links.Values.Contains(value))
                return new Edit(false, "Vẫn có mũi tên trỏ vào nút này. Nối qua nút đó trước khi xóa.");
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

        public enum Gesture { PointHead, PointNode, GripNode, DragNode, DropNode, PointLink, GripLink, Detach, DragLink, DropLink, Complete }

        public readonly struct DemoFrame
        {
            public readonly LinkedInsertion State;
            public readonly int Value, Source, Operations;
            public readonly int? Target;
            public readonly Gesture Motion;
            public readonly string Note;
            public readonly float Seconds;

            internal DemoFrame(LinkedInsertion state, int value, int source, int operations, int? target,
                Gesture motion, string note, float seconds)
            {
                State = state;
                Value = value;
                Source = source;
                Operations = operations;
                Target = target;
                Motion = motion;
                Note = note;
                Seconds = seconds / 1.5f;
            }
        }

        public static IReadOnlyList<DemoFrame> Demo(int stage, bool deletion = false)
        {
            if (deletion)
            {
                if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
                return DeletionDemo();
            }
            var round = new LinkedInsertion(stage);
            var frames = new List<DemoFrame>();
            int operations = 0;
            foreach (int value in round.Supply)
            {
                int successor = round.Head.Value;
                var shown = new LinkedInsertion(round);
                void Show(Gesture motion, string note, float seconds = 2, int source = HeadSource, int? target = null) =>
                    frames.Add(new DemoFrame(shown, value, source, operations, target, motion, note, seconds));

                Show(Gesture.PointHead, $"Chèn {value} trước nút đầu {successor}. Nối next của nút mới trước, rồi cập nhật HEAD.");
                string place = $"Đặt nút mới {value} trước {successor}. {successor} sẽ đứng ngay sau {value}.";
                Show(Gesture.PointNode, place);
                Show(Gesture.GripNode, place, 1.6f);
                Show(Gesture.DragNode, place, 2.4f);
                round.Place(value, 0);
                shown = new LinkedInsertion(round);
                operations++;
                string linkNext = $"Cho next của {value} trỏ tới {successor} để giữ phần danh sách cũ.";
                Show(Gesture.DropNode, linkNext);

                void MoveLink(int source, int target, string instruction, string result)
                {
                    Show(Gesture.GripLink, instruction, 1.6f, source);
                    Show(Gesture.Detach, instruction, 1.7f, source);
                    Show(Gesture.DragLink, instruction, 2.2f, source, target);
                    round.Connect(source, target);
                    shown = new LinkedInsertion(round);
                    operations++;
                    Show(Gesture.DropLink, result, 2, source, target);
                }

                Show(Gesture.PointLink, linkNext, source: value);
                MoveLink(value, successor, linkNext, $"Từ {value} đã đi tiếp được tới {successor}. Bây giờ đổi HEAD.");
                string linkHead = $"Cho HEAD trỏ tới {value} để nút mới đứng đầu danh sách.";
                Show(Gesture.PointHead, linkHead);
                MoveLink(HeadSource, value, linkHead, $"HEAD đã trỏ tới {value}. Nút đầu cũ {successor} đứng ngay sau.");
                Show(Gesture.Complete, $"Kiểm tra từ HEAD. Thứ tự mới là {string.Join(" → ", round.Slots)} → NULL.", 2.6f);
            }
            return frames.AsReadOnly();
        }

        private static IReadOnlyList<DemoFrame> DeletionDemo()
        {
            var round = new LinkedInsertion(1, deletion: true);
            var frames = new List<DemoFrame>();
            int value = round.Head.Value;
            int successor = round.DeletionBypassTarget(HeadSource).Value;
            int operations = 0;
            var shown = new LinkedInsertion(round);
            void Show(Gesture motion, string note, float seconds = 2, int? target = null) =>
                frames.Add(new DemoFrame(shown, value, HeadSource, operations, target, motion, note, seconds));

            Show(Gesture.PointLink, $"Xóa nút đầu {value}. Trước hết, cho HEAD trỏ tới nút kế tiếp {successor}.");
            operations++;
            Show(Gesture.PointNode, $"HEAD đang trỏ tới {value}. Nút liền sau nó là {successor}.");
            string bypass = $"Đổi HEAD từ {value} sang {successor} để giữ phần danh sách phía sau.";
            Show(Gesture.GripLink, bypass, 1.6f);
            Show(Gesture.Detach, bypass, 1.7f);
            Show(Gesture.DragLink, bypass, 2.2f, successor);
            round.Connect(HeadSource, successor);
            shown = new LinkedInsertion(round);
            operations++;
            Show(Gesture.DropLink, $"HEAD đã trỏ tới {successor}. Có thể bỏ nút {value}.", target: successor);
            string remove = $"Bỏ nút {value}. Danh sách đã bắt đầu từ {successor}.";
            Show(Gesture.PointNode, remove);
            Show(Gesture.GripNode, remove, 1.6f);
            Show(Gesture.DragNode, remove, 2.4f);
            round.Discard(value);
            shown = new LinkedInsertion(round);
            operations++;
            Show(Gesture.DropNode, $"Đã xóa {value}. Các nút còn lại vẫn nối liền.");
            Show(Gesture.Complete, $"Kiểm tra từ HEAD. Danh sách còn {string.Join(" → ", round.Slots)} → NULL.", 2.6f);
            return frames.AsReadOnly();
        }
    }
}

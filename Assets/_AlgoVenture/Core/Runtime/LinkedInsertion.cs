using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class LinkedInsertion
    {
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

                Show(Gesture.PointHead, $"Chèn nút {value} trước HEAD hiện tại. Giữ nút để kéo nút. Giữ chấm tím để kéo mũi tên.");
                Show(Gesture.PointNode, $"Nút mới {value} chưa được nối vào danh sách.");
                Show(Gesture.GripNode, $"Nắm nút {value} để kéo vào danh sách.", 1.6f);
                Show(Gesture.DragNode, $"Kéo {value} vào trước nút đầu.", 2.4f);
                round.Place(value, 0);
                shown = new LinkedInsertion(round);
                operations++;
                Show(Gesture.DropNode, $"Thả nút {value}. Nút đã vào chỗ nhưng chưa nối mũi tên.");

                void MoveLink(int source, int target, string pointer)
                {
                    Show(Gesture.GripLink, $"Nắm chấm tím của {pointer} để kéo mũi tên.", 1.6f, source);
                    Show(Gesture.Detach, $"Kéo mũi tên của {pointer} ra khỏi chỗ cũ.", 1.7f, source);
                    Show(Gesture.DragLink, $"Kéo mũi tên tới chấm tím của {target}.", 2.2f, source, target);
                    round.Connect(source, target);
                    shown = new LinkedInsertion(round);
                    operations++;
                    Show(Gesture.DropLink, source == HeadSource
                        ? $"Thả để nối HEAD → {target}. Đã thêm nút mới."
                        : $"Thả để nối {source} → {target}. Đã giữ được phần phía sau.", 2, source, target);
                }

                Show(Gesture.PointLink, $"Tìm chấm tím của {value} để nối tới {successor}.", source: value);
                MoveLink(value, successor, value.ToString());
                Show(Gesture.PointHead, $"Tiếp theo, nối HEAD tới nút mới {value}.");
                MoveLink(HeadSource, value, "HEAD");
                Show(Gesture.Complete, $"Hoàn tất: {string.Join(" → ", round.Slots)} → NULL. Các nút lần lượt chuyển xanh.", 2.6f);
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

            Show(Gesture.PointLink, $"Xóa nút {value} mà vẫn giữ phần còn lại. Nối lại mũi tên trước, rồi kéo nút vào thùng rác.");
            operations++;
            Show(Gesture.PointNode, $"Theo mũi tên tới {value}. Đây là nút cần xóa.");
            Show(Gesture.GripLink, "Nắm chấm tím của HEAD để kéo mũi tên.", 1.6f);
            Show(Gesture.Detach, $"Gỡ mũi tên đang trỏ vào {value}.", 1.7f);
            Show(Gesture.DragLink, $"Kéo mũi tên của HEAD tới chấm tím vừa hiện ở nút {successor}.", 2.2f, successor);
            round.Connect(HeadSource, successor);
            shown = new LinkedInsertion(round);
            operations++;
            Show(Gesture.DropLink, $"Thả để nối HEAD → {successor}, bỏ qua {value}.", target: successor);
            Show(Gesture.PointNode, $"Không còn mũi tên trỏ vào {value}. Có thể xóa nút này.");
            Show(Gesture.GripNode, $"Nắm nút {value} để kéo vào thùng rác.", 1.6f);
            Show(Gesture.DragNode, $"Kéo nút {value} vào thùng rác.", 2.4f);
            round.Discard(value);
            shown = new LinkedInsertion(round);
            operations++;
            Show(Gesture.DropNode, $"Đã xóa {value}. Các nút còn lại vẫn nối liền.");
            Show(Gesture.Complete, $"Hoàn tất: {string.Join(" → ", round.Slots)} → NULL. Các nút lần lượt chuyển xanh.", 2.6f);
            return frames.AsReadOnly();
        }
    }
}

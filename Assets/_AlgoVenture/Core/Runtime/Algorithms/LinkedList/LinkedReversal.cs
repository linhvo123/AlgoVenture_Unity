using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class LinkedReversal : ILessonBoard
    {
        public const string LessonId = "linked-reversal";
        private static readonly int[] Original = { 8, 3, 6, 1, 5 };
        public enum Pointer { Prev, Curr, Next }
        public enum DemoFocus { None, Pointers, Prev, Curr, Next, LostSuffix }

        public readonly struct Move
        {
            public readonly Pointer? Card;
            public readonly int Source;
            public readonly int? Target;

            public string Action => Card.HasValue ? "pointer" : "link";
            public int Index => Card.HasValue ? (int)Card.Value : Source;

            public Move(Pointer card, int target)
            {
                Card = card;
                Target = target;
                Source = 0;
            }

            public Move(int source, int? target)
            {
                Source = source;
                Target = target;
                Card = null;
            }
        }

        public sealed class Attempt
        {
            public LinkedReversal State { get; }
            public string Error { get; }
            public IReadOnlyList<int> Lost { get; }
            public IReadOnlyList<int> Cycle { get; }

            internal Attempt(LinkedReversal state, string error = null, int[] lost = null, int[] cycle = null)
            {
                State = state;
                Error = error;
                Lost = lost ?? Array.Empty<int>();
                Cycle = cycle ?? Array.Empty<int>();
            }
        }

        public readonly struct Frame
        {
            public readonly LinkedReversal State;
            public readonly Move? Operation;
            public readonly string Note;
            public readonly int Steps;
            public readonly DemoFocus Focus;
            public readonly float Seconds;

            internal Frame(LinkedReversal state, Move? operation, string note, int steps, DemoFocus focus, float seconds)
            {
                State = state;
                Operation = operation;
                Note = note;
                Steps = steps;
                Focus = focus;
                Seconds = seconds;
            }
        }

        private readonly Dictionary<int, int?> _links;
        private int _cursor;
        public IReadOnlyList<int> Values { get; }
        public int Stage { get; }
        public int Mistakes { get; private set; }
        public int? Current => At(Pointer.Curr);
        public int Head { get; private set; }
        public bool Finished { get; private set; }

        public LinkedReversal(int stage, IReadOnlyList<int> values = null)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            Values = Array.AsReadOnly(values?.ToArray() ?? Original[..(stage + 2)]);
            _links = new Dictionary<int, int?>(Values.Count);
            for (int i = 0; i < Values.Count; i++)
                _links.Add(Values[i], i + 1 < Values.Count ? Values[i + 1] : null);
            Head = Values[0];
        }

        private LinkedReversal(LinkedReversal before)
        {
            Stage = before.Stage;
            Values = before.Values;
            Mistakes = before.Mistakes;
            Head = before.Head;
            Finished = before.Finished;
            _links = new Dictionary<int, int?>(before._links);
            _cursor = before._cursor;
        }

        public object InputSnapshot() => new { stage = Stage, values = Values, head = Head, links = Values.ToDictionary(value => value, Link) };

        public int? Link(int value) => _links[value];
        public GameplayAction[] CopyActions() => Finished ? Values.Select(value => new GameplayAction
            { Action = "link", Index = value, Target = Link(value) ?? 0 }).Append(new GameplayAction
            { Action = "head", Index = Head }).ToArray() : Array.Empty<GameplayAction>();
        public int? At(Pointer card)
        {
            int index = _cursor + PointerOffset(card);
            return index >= 0 && index < Values.Count ? Values[index] : null;
        }

        public int PointerAnchor(Pointer card) => Values[Math.Clamp(_cursor + PointerOffset(card), 0, Values.Count - 1)];

        private static int PointerOffset(Pointer card) => (int)card - (int)Pointer.Curr;

        public int? Tail
        {
            get
            {
                int value = Head;
                for (int i = 0; i < Values.Count; i++)
                {
                    if (!_links[value].HasValue) return value;
                    value = _links[value].Value;
                }
                return null;
            }
        }

        public Attempt Play(Move move)
        {
            var attempt = Try(move);
            if (attempt.Error != null) Mistakes++;
            return attempt;
        }

        public Attempt Try(Move move)
        {
            if (move.Target.HasValue && !_links.ContainsKey(move.Target.Value) ||
                !move.Card.HasValue && !_links.ContainsKey(move.Source))
                return new Attempt(this, "Vị trí này không phải nút hoặc NULL trong danh sách.");

            if (!move.Card.HasValue && !Current.HasValue)
                return new Attempt(this, "Đặt curr vào một nút trước khi đổi liên kết.");

            var proposed = new LinkedReversal(this);
            if (move.Card is Pointer grabbed)
            {
                int index = 0;
                while (Values[index] != move.Target.Value) index++;
                proposed._cursor = index - PointerOffset(grabbed);
                return new Attempt(proposed);
            }
            proposed._links[move.Source] = move.Target;

            proposed.Finished = proposed.IsReversed();
            if (proposed.Finished) proposed.Head = Values[^1];

            var reached = new HashSet<int>();
            proposed.Follow(proposed.Head, reached);
            proposed.Follow(proposed.At(Pointer.Prev), reached);
            proposed.Follow(proposed.Current, reached);
            proposed.Follow(proposed.At(Pointer.Next), reached);
            var lost = Values.Where(value => !reached.Contains(value)).ToArray();
            var cycle = proposed.FindCycle();
            var reasons = new List<string>(3);
            if (lost.Length > 0)
                reasons.Add($"Mất đường tới {string.Join(", ", lost)}. Hãy giữ liên kết đến phần chưa đảo.");
            if (cycle.Length == 1) reasons.Add($"Nút {cycle[0]} nối về chính nó, nên mũi tên đi lặp mãi.");
            else if (cycle.Length > 1) reasons.Add($"Có vòng lặp {string.Join(" → ", cycle.Append(cycle[0]))}, không tới được NULL.");
            int? previous = At(Pointer.Prev);
            if (move.Target != previous)
                reasons.Add($"prev đang ở {Name(previous)}. Hãy nối {move.Source} → {Name(previous)}.");
            return new Attempt(proposed, reasons.Count == 0 ? null : string.Join(" ", reasons), lost, cycle);
        }

        private void Follow(int? start, HashSet<int> reached)
        {
            for (int? at = start; at.HasValue && reached.Add(at.Value); at = Link(at.Value)) { }
        }

        private int[] FindCycle()
        {
            foreach (int start in Values)
            {
                var path = new List<int>();
                for (int? at = start; at.HasValue; at = Link(at.Value))
                {
                    int repeated = path.IndexOf(at.Value);
                    if (repeated >= 0) return path.Skip(repeated).ToArray();
                    path.Add(at.Value);
                }
            }
            return Array.Empty<int>();
        }

        private bool IsReversed()
        {
            for (int i = 0; i < Values.Count; i++)
                if (Link(Values[i]) != (i == 0 ? (int?)null : Values[i - 1])) return false;
            return true;
        }

        private static string Name(int? value) => value?.ToString() ?? "NULL";

        public string Instruction() => Finished
            ? "Đã đảo hết các liên kết. Nút cuối cũ trở thành HEAD, nút đầu cũ trỏ tới NULL."
            : "Đặt curr ở nút cần đảo và nối next của nút đó về prev.";

        public static IReadOnlyList<Frame> Demo(int stage)
        {
            var state = new LinkedReversal(stage);
            var frames = new List<Frame>();
            int steps = 0;
            void Explain(DemoFocus focus, string note, float seconds = 4)
                => frames.Add(new Frame(state, null, note, steps, focus, seconds));

            Explain(DemoFocus.Pointers, "Để đảo danh sách, ta dùng ba con trỏ: prev, curr và next. Mỗi thẻ giữ vị trí của một nút.");
            Explain(DemoFocus.Prev, "prev giữ nút đầu của phần đã đảo. Ban đầu phần này còn trống, nên prev = NULL.");
            Explain(DemoFocus.Curr, "curr là nút đang xử lý. Bắt đầu tại HEAD, nên curr trỏ vào nút 8.");
            Explain(DemoFocus.Next, "Lưu curr.next vào biến next trước khi tháo mũi tên. next giữ nút 3, nơi bắt đầu phần chưa đảo.", 4.5f);
            Explain(DemoFocus.LostSuffix, "Nếu tháo mũi tên từ nút 8 mà quên lưu next, ta mất đường đi tới nút 3 và các nút phía sau.", 4.5f);

            void Apply(Move move, string note, DemoFocus focus = DemoFocus.None, float seconds = 2.6f)
            {
                var result = state.Try(move);
                if (result.Error != null) throw new InvalidOperationException(result.Error);
                steps += state.Head == result.State.Head ? 1 : 2;
                state = result.State;
                frames.Add(new Frame(state, move, note, steps, focus, seconds));
            }

            foreach (int current in state.Values)
            {
                int? successor = state.At(Pointer.Next), previous = state.At(Pointer.Prev);
                if (previous.HasValue)
                {
                    Explain(DemoFocus.Next, successor.HasValue
                        ? $"Lưu curr.next vào next. Lần này next giữ nút {successor}."
                        : "curr đã tới nút cuối cũ. Lưu curr.next vào next, lúc này next = NULL.", 3.5f);
                }
                string connect = !previous.HasValue
                    ? "Giờ có thể đặt 8.next = prev (NULL). Biến next vẫn giữ nút 3, nên ta còn đường đi tiếp."
                    : successor.HasValue
                        ? $"Đặt {current}.next = prev để nối nút {current} về phần đã đảo."
                        : $"Nối {current}.next về prev. Khi đi tiếp tới NULL, phần đã đảo trở thành danh sách mới và {current} là HEAD.";
                Apply(new Move(current, previous), connect, previous.HasValue ? DemoFocus.None : DemoFocus.Next,
                    !previous.HasValue ? 4.5f : successor.HasValue ? 2.6f : 4.5f);
                if (successor is int next)
                {
                    string advance = $"Đặt prev = curr (nút {current}), rồi đặt curr = next để đi tiếp tới nút {next}.";
                    Apply(new Move(Pointer.Curr, next), advance, seconds: 3.5f);
                }
            }
            return frames.AsReadOnly();
        }
    }
}

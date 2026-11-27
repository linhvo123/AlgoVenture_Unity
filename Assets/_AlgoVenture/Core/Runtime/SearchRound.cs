using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum SearchKind { Linear, Binary }
    public enum SearchAction { Ignored, Reveal, Wrong, Compare, Move, Found, Missed }
    public enum SearchBound { Left, Right }

    public sealed class SearchRound
    {
        private GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        private static readonly int[] LinearCounts = { 5, 8, 10 };
        private static readonly int[] BinaryCounts = { 7, 9, 11 };
        private int _confirmed;
        private float _revealRemaining;

        public SearchKind Kind { get; }
        public IReadOnlyList<int> Values { get; }
        public int Target { get; }
        public int TargetIndex { get; }
        public int Low { get; private set; }
        public int High { get; private set; }
        public int Cursor { get; private set; } = -1;
        public int Revealed { get; private set; } = -1;
        public int Middle { get; private set; } = -1;
        public int Found { get; private set; } = -1;
        public int Missed { get; private set; } = -1;
        public int Comparisons { get; private set; }
        public int Mistakes { get; private set; }
        public bool Won => Found >= 0;
        public bool Finished => Won || Missed >= 0;
        public static bool Accepted(SearchAction outcome) => outcome is SearchAction.Reveal or SearchAction.Compare or SearchAction.Found or SearchAction.Move;
        public bool HasBoundaryMove => Middle >= 0 && !Finished;
        public string LessonId => Kind == SearchKind.Linear ? "linear" : "binary";

        public LessonRoundSession StartSession(float limit) =>
            new LessonRoundSession(limit, () => Won, () => Mistakes, () => Missed >= 0);

        public object InputSnapshot() => new { values = Values, target = Target };

        public static int CardCount(SearchKind kind, int level) =>
            (kind == SearchKind.Linear ? LinearCounts : BinaryCounts)[level];

        public SearchRound(SearchKind kind, IEnumerable<int> values, int target)
        {
            Kind = kind;
            var cards = values.ToArray();
            TargetIndex = Array.IndexOf(cards, target);
            if (TargetIndex < 0 || cards.Length > 30) throw new ArgumentException("Invalid search deck.", nameof(values));
            if (kind == SearchKind.Binary && cards.Where((card, i) => i > 0 && card <= cards[i - 1]).Any())
                throw new ArgumentException("Binary search requires a strictly increasing deck.", nameof(values));
            Values = Array.AsReadOnly(cards);
            Target = target;
            High = cards.Length - 1;
        }

        public static SearchRound FromChallenge(SearchKind kind, int level, LessonChallenge challenge, Func<int, int, int> range) =>
            challenge == null ? Create(kind, level, range) : new SearchRound(kind, challenge.Input, challenge.Target);

        public static SearchRound Create(SearchKind kind, int level, Func<int, int, int> range)
        {
            if (level < 0 || level >= LinearCounts.Length) throw new ArgumentOutOfRangeException(nameof(level));
            if (kind == SearchKind.Linear)
            {
                int count = CardCount(kind, level);
                int target = range(1, 20);
                var cards = new int[count];
                for (int i = 0; i < count; i++)
                {
                    int value = range(1, 19);
                    cards[i] = value < target ? value : value + 1;
                }
                cards[range(0, count)] = target;
                return new SearchRound(kind, cards, target);
            }

            var pool = Enumerable.Range(1, 19).ToArray();
            for (int i = pool.Length - 1; i > 0; i--)
            {
                int j = range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            var sorted = pool.Take(CardCount(kind, level)).OrderBy(value => value).ToArray();
            var candidates = Enumerable.Range(0, sorted.Length)
                .Where(index => MinimumComparisons(index, 0, sorted.Length - 1) >= 3).ToArray();
            return new SearchRound(kind, sorted, sorted[candidates[range(0, candidates.Length)]]);
        }

        private static int MinimumComparisons(int targetIndex, int low, int high)
        {
            int left = (low + high) / 2;
            int right = (low + high + 1) / 2;
            if (targetIndex >= left && targetIndex <= right) return 1;
            int Next(int mid) => targetIndex < mid
                ? MinimumComparisons(targetIndex, low, mid - 1)
                : MinimumComparisons(targetIndex, mid + 1, high);
            return 1 + (left == right ? Next(left) : Math.Min(Next(left), Next(right)));
        }

        public SearchRound Snapshot()
        {
            var copy = (SearchRound)MemberwiseClone();
            copy._trace = new GameplayTrace();
            copy._trace.Restore(_trace);
            return copy;
        }
        public bool InRange(int index) => index >= Low && index <= High;
        public bool IsMiddle(int index) => index == (Low + High) / 2 || index == (Low + High + 1) / 2;
        public bool IsOpen(int index) => index == Revealed || (_confirmed & (1 << index)) != 0;

        private SearchAction Reveal(int index)
        {
            Revealed = index;
            _revealRemaining = 2;
            return SearchAction.Reveal;
        }

        public bool AdvanceReveal(float delta)
        {
            if (_revealRemaining <= 0 || (_revealRemaining -= delta) > 0) return false;
            Cover();
            return true;
        }

        public void Cover()
        {
            _revealRemaining = 0;
            if (!Finished && !HasBoundaryMove) Revealed = -1;
        }

        public SearchAction Tap(int index) => Tap(index, out _);

        public SearchAction Tap(int index, out string action)
        {
            action = Kind == SearchKind.Linear ? "scan" : "choose-middle";
            if (Finished || !InRange(index) || HasBoundaryMove) return SearchAction.Ignored;
            if (Kind == SearchKind.Linear)
            {
                if (index == Cursor + 1)
                {
                    if (Cursor == TargetIndex) return Miss(Cursor);
                    Cursor = index;
                    _trace.Add("scan", index);
                    Comparisons++;
                    return Reveal(index);
                }
                if (index != Cursor) return Wrong();
                if (Revealed != index)
                {
                    action = "reveal";
                    return Reveal(index);
                }
                action = "claim";
                return index == TargetIndex ? Win(index) : Miss(index);
            }

            if (Revealed != index)
            {
                action = "reveal";
                return Reveal(index);
            }
            if (!IsMiddle(index)) return Wrong();
            Comparisons++;
            Middle = index;
            _trace.Add("choose-middle", index);
            _confirmed |= 1 << index;
            return Values[index] == Target ? Win(index) : SearchAction.Compare;
        }

        public SearchAction Move(SearchBound bound, int index) => Move(bound, index, out _);

        public SearchAction Move(SearchBound bound, int index, out string action)
        {
            action = bound == SearchBound.Left ? "move-left" : "move-right";
            if (!HasBoundaryMove || index < 0 || index >= Values.Count) return SearchAction.Ignored;
            bool moveLeft = Values[Middle] < Target;
            if (moveLeft && bound == SearchBound.Left && index == Middle + 1) Low = index;
            else if (!moveLeft && bound == SearchBound.Right && index == Middle - 1) High = index;
            else return Wrong();
            _trace.Add(action, index);
            Revealed = Middle = -1;
            return SearchAction.Move;
        }

        private SearchAction Wrong()
        {
            Mistakes++;
            return SearchAction.Wrong;
        }

        private SearchAction Miss(int index)
        {
            Missed = Revealed = index;
            return SearchAction.Missed;
        }

        private SearchAction Win(int index)
        {
            if (Kind == SearchKind.Linear) _trace.Add("claim", index);
            Found = index;
            return SearchAction.Found;
        }
    }
}

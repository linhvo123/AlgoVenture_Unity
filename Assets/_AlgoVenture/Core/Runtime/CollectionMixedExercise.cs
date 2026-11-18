using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class CollectionMixedExercise
    {
        private const int HardRoundSteps = 4;
        private static readonly string[] Difficulties = { "easy", "medium", "hard" };
        private readonly List<int> _cards = new();
        private readonly GameplayTrace _trace = new();
        private int _incoming;

        public static bool Supports(string lesson) => lesson is "stack-mixed" or "queue-mixed";
        public static string Difficulty(int level) => Difficulties[level];
        public static int InputSize(int level) => 4 + 2 * level;
        public static bool ValidInput(int[] input, int level) => input?.Length == InputSize(level) &&
            input.Distinct().Count() == input.Length && input.All(value => value is >= 1 and <= 19);

        public bool Queue { get; }
        public int Level { get; }
        public IReadOnlyList<int> Values { get; }
        public IReadOnlyList<int> Cards => _cards;
        public CollectionOperation Add => Queue ? CollectionOperation.Enqueue : CollectionOperation.Push;
        public CollectionOperation Remove => Queue ? CollectionOperation.Dequeue : CollectionOperation.Pop;
        public CollectionOperation Peek => Queue ? CollectionOperation.PeekFront : CollectionOperation.Peek;
        public int EndIndex => Queue ? _cards[0] : _cards[^1];
        public int IncomingIndex => _incoming;
        public int? InspectedIndex { get; private set; }
        public int Steps { get; private set; }
        public int Mistakes { get; private set; }
        public int TotalSteps => Level == 2 ? 3 * HardRoundSteps : 3 + Level * 2;
        public bool Finished => Steps == TotalSteps;
        public int Score => Math.Max(0, Steps * 100 - Mistakes * 25);
        public GameplayAction[] CopyActions() => _trace.CopyActions();

        public CollectionMixedExercise(bool queue, int level, int[] input)
        {
            if (level is < 0 or > 2 || !ValidInput(input, level)) throw new ArgumentException("Invalid collection board.");
            Queue = queue;
            Level = level;
            Values = Array.AsReadOnly((int[])input.Clone());
            _incoming = 3 + level;
            for (int i = 0; i < _incoming; i++) _cards.Add(i);
        }

        public CollectionOperation Expected => Level switch
        {
            0 => Steps switch { 0 => Add, 1 => Peek, _ => Remove },
            1 => Steps switch { 0 or 3 => Remove, 2 => Peek, _ => Add },
            _ => (Steps % HardRoundSteps) switch
            {
                0 => Peek,
                1 => Values[InspectedIndex.Value] % 2 == 0 ? Remove : Add,
                2 => Values[InspectedIndex.Value] % 2 == 0 ? Add : Remove,
                _ => Remove
            }
        };

        public int CardIndex(CollectionOperation operation) => operation == Add ? _incoming : EndIndex;

        public bool Apply(CollectionOperation operation)
        {
            if (Finished) return false;
            if (operation != Expected)
            {
                Mistakes++;
                return false;
            }
            int index = CardIndex(operation);
            if (operation == Add) _cards.Add(_incoming++);
            else if (operation == Remove) _cards.RemoveAt(Queue ? 0 : _cards.Count - 1);
            else InspectedIndex = index;
            _trace.Add(CollectionExercise.ActionName(operation), index);
            Steps++;
            if (Level == 2 && Steps % HardRoundSteps == 0) InspectedIndex = null;
            return true;
        }
    }
}

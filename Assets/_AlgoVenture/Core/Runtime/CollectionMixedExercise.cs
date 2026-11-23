using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class CollectionMixedExercise
    {
        private static readonly string[] Difficulties = { "easy", "medium", "hard" };
        private readonly List<int> _cards = new();
        private readonly List<int> _tray = new();
        private readonly HashSet<int> _revealed = new();

        public static bool Supports(string lesson) => lesson is "stack-mixed" or "queue-mixed";
        public static string Difficulty(int level) => Difficulties[level];
        public static int InputSize(int level) => 4 + 2 * level;
        public static bool ValidInput(int[] input, int level) => input?.Length == InputSize(level) &&
            input.Distinct().Count() == input.Length && input.All(value => value is >= 1 and <= 19);

        public static bool InOrder(bool queue, string order, IReadOnlyList<int> values)
        {
            for (int i = 1; i < values.Count; i++)
            {
                int comparison = SortDirection.Compare(values[i - 1], values[i], order);
                if (queue ? comparison >= 0 : comparison <= 0) return false;
            }
            return true;
        }

        public bool Queue { get; }
        public int Level { get; }
        public IReadOnlyList<int> Values { get; }
        public IReadOnlyList<int> Cards => _cards;
        public IReadOnlyList<int> Tray => _tray;
        public string Order { get; }
        public int Capacity => Values.Count;
        public CollectionOperation Add => Queue ? CollectionOperation.Enqueue : CollectionOperation.Push;
        public CollectionOperation Remove => Queue ? CollectionOperation.Dequeue : CollectionOperation.Pop;
        public CollectionOperation Peek => Queue ? CollectionOperation.PeekFront : CollectionOperation.Peek;
        public int EndIndex => _cards.Count == 0 ? Values.Count : Queue ? _cards[0] : _cards[^1];
        public int? InspectedIndex { get; private set; }
        public bool IsRevealed(int index) => _revealed.Contains(index);
        public int Steps { get; private set; }
        public int Mistakes { get; private set; }
        public bool Finished => _cards.Count == Capacity && InOrder(Queue, Order, _cards.Select(id => Values[id]).ToArray());
        public int Score => Math.Max(0, (Level switch { 0 => 300, 1 => 500, _ => 1200 }) - Mistakes * 25);

        public CollectionMixedExercise(bool queue, int level, int[] input, string order)
        {
            if (level is < 0 or > 2 || !ValidInput(input, level) ||
                order is not (SortDirection.Ascending or SortDirection.Descending))
                throw new ArgumentException("Invalid collection board.");
            Queue = queue;
            Level = level;
            Order = order;
            Values = Array.AsReadOnly((int[])input.Clone());
            for (int i = 0; i < Capacity; i++) _cards.Add(i);
        }

        public int CardIndex(CollectionOperation operation, int? selected = null) =>
            operation == Add ? selected ?? Values.Count : EndIndex;

        public bool Apply(CollectionOperation operation, int? selected = null)
        {
            if (Finished) return false;
            int index = CardIndex(operation, selected);
            if (operation == Add ? !_tray.Remove(index) : index >= Values.Count || (operation != Remove && operation != Peek))
            {
                Mistakes++;
                return false;
            }
            if (operation == Add) _cards.Add(index);
            else if (operation == Remove)
            {
                _cards.RemoveAt(Queue ? 0 : _cards.Count - 1);
                _tray.Add(index);
            }
            InspectedIndex = operation == Peek ? index : null;
            if (InspectedIndex.HasValue) _revealed.Add(index);
            Steps++;
            return true;
        }
    }
}

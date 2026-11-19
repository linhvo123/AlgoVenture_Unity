using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class MatrixWalkGraph
    {
        public int[] Slots { get; set; }
        public int[][] Links { get; set; }

        internal static MatrixWalkGraph Demo() => new MatrixWalkGraph
        {
            Slots = new[] { 0, 1, 4, 5, 7, 3, 8, 2, 6 },
            Links = new[] { new[] { 0, 1 }, new[] { 0, 5 }, new[] { 1, 2 }, new[] { 1, 7 },
                new[] { 2, 3 }, new[] { 2, 4 }, new[] { 4, 6 }, new[] { 4, 8 }, new[] { 5, 8 } }
        };

        internal static MatrixWalkGraph Create(int rows, int columns, int stage, Random random)
        {
            int count = rows * columns;
            var slots = Enumerable.Range(0, count).ToArray();
            do Shuffle(slots, random);
            while (AdjacentSlots(slots[0], slots[^1], columns));
            var candidates = new List<int[]>();
            for (int a = 0; a < count; a++)
                for (int b = a + 1; b < count; b++)
                    if (AdjacentSlots(slots[a], slots[b], columns))
                        candidates.Add(new[] { a, b });

            var edges = candidates.ToArray();
            Shuffle(edges, random);
            int leaf = random.Next(1, count - 1);
            var leafLink = edges.First(edge => Array.IndexOf(edge, leaf) >= 0);
            var component = Enumerable.Range(0, count).ToArray();
            var links = new List<int[]>();
            var extras = new List<int[]>();
            foreach (var edge in edges)
            {
                if (Array.IndexOf(edge, leaf) >= 0 && edge != leafLink) continue;
                int from = component[edge[0]], to = component[edge[1]];
                if (from == to) { extras.Add(edge); continue; }
                links.Add(edge);
                for (int cell = 0; cell < count; cell++)
                    if (component[cell] == to) component[cell] = from;
            }
            links.AddRange(extras.Take(1 + stage));
            return new MatrixWalkGraph { Slots = slots, Links = links.ToArray() };
        }

        private static void Shuffle<T>(T[] values, Random random)
        {
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
        }

        private static bool AdjacentSlots(int from, int to, int columns)
        {
            if (from > to) (from, to) = (to, from);
            return to - from == columns || to - from == 1 && to / columns == from / columns;
        }

        internal bool IsValid(int count, int columns)
        {
            if (Slots?.Length != count || Slots.Distinct().Count() != count ||
                Slots.Any(slot => slot < 0 || slot >= count) || Links == null) return false;
            var seen = new HashSet<(int, int)>();
            foreach (var edge in Links)
                if (edge?.Length != 2 || edge[0] < 0 || edge[1] >= count || edge[0] >= edge[1] ||
                    !seen.Add((edge[0], edge[1])) || !AdjacentSlots(Slots[edge[0]], Slots[edge[1]], columns)) return false;
            var reached = new HashSet<int> { 0 };
            var pending = new Queue<int>();
            pending.Enqueue(0);
            while (pending.Count > 0)
                foreach (int neighbor in Neighbors(pending.Dequeue(), columns))
                    if (reached.Add(neighbor)) pending.Enqueue(neighbor);
            return reached.Count == count;
        }

        internal IEnumerable<int> Neighbors(int cell, int columns)
        {
            int slot = Slots[cell];
            int row = slot / columns, col = slot % columns;
            if (row > 0 && LinkedCell(cell, slot - columns) is int up) yield return up;
            if (col + 1 < columns && LinkedCell(cell, slot + 1) is int right) yield return right;
            if (row + 1 < Slots.Length / columns && LinkedCell(cell, slot + columns) is int down) yield return down;
            if (col > 0 && LinkedCell(cell, slot - 1) is int left) yield return left;
        }

        private int? LinkedCell(int cell, int slot)
        {
            int other = Array.IndexOf(Slots, slot);
            int from = Math.Min(cell, other), to = Math.Max(cell, other);
            return Links.Any(edge => edge[0] == from && edge[1] == to) ? other : null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public sealed class SandboxMatrixFrame
    {
        public readonly int Columns, NextCell;
        public readonly IReadOnlyList<bool> Walls;
        public readonly IReadOnlyList<int> Visited, Frontier, Path;
        public readonly IReadOnlyList<int?> Transposed;

        internal SandboxMatrixFrame(int columns, IReadOnlyList<bool> walls, List<int> visited, IEnumerable<int> frontier,
            int nextCell, IReadOnlyList<int> path, int?[] transposed)
        {
            Columns = columns;
            Walls = walls;
            Visited = Array.AsReadOnly(visited.ToArray());
            Frontier = Array.AsReadOnly(frontier.ToArray());
            NextCell = nextCell;
            Path = Array.AsReadOnly(path.ToArray());
            Transposed = transposed == null ? Array.Empty<int?>() : Array.AsReadOnly((int?[])transposed.Clone());
        }
    }

    public static partial class SandboxModel
    {
        private static void MatrixTrace(MatrixAlgorithm algorithm, string text, Trace trace)
        {
            bool grid = algorithm is MatrixAlgorithm.BreadthFirst or MatrixAlgorithm.DepthFirst;
            bool dfs = algorithm == MatrixAlgorithm.DepthFirst;
            var rows = Regex.Split(text.Trim(), @";[ \t]*(?:\r?\n)?|\r\n?|\n");
            if (rows.Length > 4) throw new ArgumentException("Dùng tối đa 4 hàng.");

            bool[] walls = null;
            int columns;
            int[] values;
            if (grid)
            {
                var cells = rows.Select(row => Regex.Replace(row, @"[ \t]", "")).ToArray();
                columns = cells[0].Length;
                ValidateMatrixRows(columns, cells.Select(row => row.Length));
                if (cells.Any(row => row.Any(cell => cell != '.' && cell != '#')))
                    throw new ArgumentException("Dùng . cho ô đi được và # cho ô chắn.");
                walls = cells.SelectMany(row => row).Select(cell => cell == '#').ToArray();
                if (walls[0] || walls[^1]) throw new ArgumentException("Ô xuất phát và ô đích phải đi được.");
                values = Enumerable.Range(0, walls.Length).ToArray();
            }
            else
            {
                var numbers = rows.Select(row => ParseNumbers(row)).ToArray();
                columns = numbers[0].Length;
                ValidateMatrixRows(columns, numbers.Select(row => row.Length));
                values = numbers.SelectMany(row => row).ToArray();
            }

            var round = new MatrixExercise(algorithm, rows.Length, columns, values, walls);
            var wallState = walls == null ? (IReadOnlyList<bool>)Array.Empty<bool>() : Array.AsReadOnly(walls);
            var visited = new List<int>();
            var transposed = round.IsTranspose ? new int?[round.CellCount] : null;
            trace.Context = grid ? $"Xuất phát ở A, đích là {MatrixCellName(round.Goal)}." : $"Ma trận {rows.Length} × {columns}.";
            if (grid) trace.Account(0, slots: 2 * round.CellCount + round.Frontier.Count);

            void Push(string title, int cell = -1)
            {
                trace.Add(title, values, active: cell >= 0 ? new[] { cell } : null);
                var frontier = dfs ? round.Frontier.Reverse() : round.Frontier;
                trace.Frames[^1].Matrix = new SandboxMatrixFrame(columns, wallState, visited, frontier,
                    grid ? round.ExpectedCell : -1, round.Path, transposed);
            }

            Push(trace.Context);
            while (!round.Finished)
            {
                int cell = round.IsTranspose ? round.ExpectedCard : round.ExpectedCell;
                bool backtrack = round.NextReturnsToAncestor;
                round.StepCorrect();
                visited.Add(cell);
                trace.Operations++;

                if (round.IsTranspose)
                {
                    int row = cell / columns, column = cell % columns;
                    transposed[round.CardCell(cell)] = values[cell];
                    trace.Account(1, 1, round.CellCount);
                    Push($"A[{row}][{column}] thành ô [{column}][{row}] của ma trận kết quả.", cell);
                }
                else if (grid)
                {
                    int neighbors = cell == round.Goal ? 0 : round.Neighbors(cell).Count();
                    trace.Account(1 + neighbors, 1, 2 * round.CellCount + round.Frontier.Count);
                    if (round.Finished)
                        trace.Auxiliary = round.Path.Count == 0 ? "Không tới được đích." :
                            $"Đường tìm được · {round.Path.Count - 1} bước";
                    Push(backtrack ? $"Quay lui, duyệt nhánh còn chờ qua {MatrixCellName(cell)}." : $"Duyệt ô {MatrixCellName(cell)}.", cell);
                }
                else
                {
                    trace.Account(1);
                    string region = algorithm == MatrixAlgorithm.Spiral ? SpiralBoundary(round, cell) : $"Hàng {cell / columns}";
                    Push($"{region}. Xét {round.Address(cell)}.", cell);
                }
            }

            trace.Output = round.IsTranspose ? transposed.Select(value => value.Value.ToString()).ToArray() :
                visited.Select(cell => grid ? MatrixCellName(cell) : values[cell].ToString()).ToArray();
        }

        private static void ValidateMatrixRows(int columns, IEnumerable<int> rowLengths)
        {
            if (columns < 1 || columns > 4 || rowLengths.Any(length => length != columns))
                throw new ArgumentException("Các hàng phải cùng số cột, từ 1 đến 4 cột.");
        }

        private static string SpiralBoundary(MatrixExercise round, int cell)
        {
            int row = cell / round.Columns, column = cell % round.Columns;
            int ring = Math.Min(Math.Min(row, round.Rows - 1 - row), Math.Min(column, round.Columns - 1 - column));
            string edge = row == ring ? "trên" : column == round.Columns - 1 - ring ? "phải" :
                row == round.Rows - 1 - ring ? "dưới" : "trái";
            return $"Vòng {ring + 1}, biên {edge}";
        }

        private static string MatrixCellName(int cell) => ((char)('A' + cell)).ToString();
    }
}

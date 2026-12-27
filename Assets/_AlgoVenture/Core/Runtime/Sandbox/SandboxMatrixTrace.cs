using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public sealed class SandboxGridLinks
    {
        public readonly IReadOnlyList<(int From, int To)> Connections;
        public readonly IReadOnlyList<int> Parents, Branch, Backtrack;

        internal SandboxGridLinks(IReadOnlyList<(int From, int To)> connections, MatrixExercise round,
            IReadOnlyList<int> backtrack)
        {
            Connections = connections;
            Parents = Array.AsReadOnly(Enumerable.Range(0, round.CellCount).Select(round.ParentOf).ToArray());
            Branch = Array.AsReadOnly(round.CurrentDepthPath.ToArray());
            Backtrack = Array.AsReadOnly(backtrack.ToArray());
        }
    }

    public sealed class SandboxMatrixFrame
    {
        public readonly int Columns, NextCell;
        public readonly IReadOnlyList<bool> Walls;
        public readonly IReadOnlyList<int> Visited, Frontier, Path;
        public readonly IReadOnlyList<int?> Transposed;
        public readonly SandboxGridLinks GridLinks;

        internal SandboxMatrixFrame(int columns, IReadOnlyList<bool> walls, List<int> visited, IEnumerable<int> frontier,
            int nextCell, IReadOnlyList<int> path, int?[] transposed, SandboxGridLinks gridLinks)
        {
            Columns = columns;
            Walls = walls;
            Visited = Array.AsReadOnly(visited.ToArray());
            Frontier = Array.AsReadOnly(frontier.ToArray());
            NextCell = nextCell;
            Path = Array.AsReadOnly(path.ToArray());
            Transposed = transposed == null ? Array.Empty<int?>() : Array.AsReadOnly((int?[])transposed.Clone());
            GridLinks = gridLinks;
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
            var connections = grid ? Array.AsReadOnly(Enumerable.Range(0, round.CellCount)
                .Where(cell => !round.IsWall(cell))
                .SelectMany(cell => round.Neighbors(cell).Where(neighbor => cell < neighbor)
                    .Select(neighbor => (From: cell, To: neighbor))).ToArray()) : null;
            var visited = new List<int>();
            var transposed = round.IsTranspose ? new int?[round.CellCount] : null;
            trace.Context = grid ? $"Xuất phát ở A, đích là {MatrixCellName(round.Goal)}." : $"Ma trận {rows.Length} × {columns}.";
            if (grid) trace.Account(0, slots: 2 * round.CellCount + round.Frontier.Count);

            void Push(string title, int cell = -1, IReadOnlyList<int> backtrack = null)
            {
                trace.Add(title, values, active: cell >= 0 ? new[] { cell } : null);
                var frontier = dfs ? round.Frontier.Reverse() : round.Frontier;
                trace.Frames[^1].Matrix = new SandboxMatrixFrame(columns, wallState, visited, frontier,
                    grid ? round.ExpectedCell : -1, round.Path, transposed,
                    grid ? new SandboxGridLinks(connections, round, backtrack ?? Array.Empty<int>()) : null);
            }

            Push(algorithm switch
            {
                MatrixAlgorithm.BreadthFirst or MatrixAlgorithm.DepthFirst => $"Bắt đầu ở ô A và tìm đường đến ô {MatrixCellName(round.Goal)}.",
                MatrixAlgorithm.Transpose => "Khi chuyển vị, mỗi hàng của ma trận gốc trở thành một cột.",
                MatrixAlgorithm.Spiral => "Duyệt theo chiều kim đồng hồ, từ vòng ngoài vào trong.",
                _ => "Đọc từng hàng từ trái sang phải, bắt đầu ở hàng trên cùng."
            });
            while (!round.Finished)
            {
                int cell = round.IsTranspose ? round.ExpectedCard : round.ExpectedCell;
                var oldBranch = dfs && round.NextReturnsToAncestor ? round.CurrentDepthPath : Array.Empty<int>();
                round.StepCorrect();
                visited.Add(cell);
                trace.Operations++;

                if (round.IsTranspose)
                {
                    int row = cell / columns, column = cell % columns;
                    transposed[round.CardCell(cell)] = values[cell];
                    trace.Account(1, 1, round.CellCount);
                    Push($"Chép {values[cell]} từ A[{row}][{column}] sang ô [{column}][{row}] của kết quả.", cell);
                }
                else if (grid)
                {
                    int neighbors = cell == round.Goal ? 0 : round.Neighbors(cell).Count();
                    trace.Account(1 + neighbors, 1, 2 * round.CellCount + round.Frontier.Count);
                    if (round.Finished && round.Path.Count == 0)
                        trace.Auxiliary = "Không tới được đích.";
                    string name = MatrixCellName(cell);
                    var backtrack = oldBranch.Count > 0 ? GridBacktrack(oldBranch, round.CurrentDepthPath) : Array.Empty<int>();
                    string title;
                    if (backtrack.Length > 1)
                        title = $"Quay lui từ {MatrixCellName(backtrack[0])} về {MatrixCellName(backtrack[^1])}, rồi sang {name}.";
                    else if (cell == round.Goal) title = $"Đã đến ô đích {name}.";
                    else if (dfs)
                    {
                        int parent = round.ParentOf(cell);
                        title = parent < 0 ? $"Thăm ô {name} để bắt đầu đi sâu theo một nhánh."
                            : $"Đi tiếp từ ô {MatrixCellName(parent)} sang ô {name}.";
                    }
                    else
                    {
                        var children = round.Frontier.Where(next => round.ParentOf(next) == cell).Select(MatrixCellName).ToArray();
                        title = children.Length == 0 ? $"Xét ô {name}. Không có ô kề mới để thêm vào hàng đợi."
                            : $"Từ ô {name}, đưa {string.Join(", ", children)} vào cuối hàng đợi.";
                    }
                    Push(title, cell, backtrack);
                }
                else
                {
                    trace.Account(1);
                    Push(algorithm == MatrixAlgorithm.Spiral ? SpiralCaption(round, cell, values[cell])
                        : cell % columns == 0 ? $"Bắt đầu hàng {cell / columns} bằng giá trị {values[cell]}."
                        : $"Đọc tiếp giá trị {values[cell]} ở {round.Address(cell)}.", cell);
                }
            }

            trace.Output = round.IsTranspose ? transposed.Select(value => value.Value.ToString()).ToArray() :
                visited.Select(cell => grid ? MatrixCellName(cell) : values[cell].ToString()).ToArray();
        }

        private static int[] GridBacktrack(IReadOnlyList<int> previous, IReadOnlyList<int> next)
        {
            int common = 0;
            while (common < previous.Count && common < next.Count && previous[common] == next[common]) common++;
            return common > 0 && common < previous.Count ? previous.Skip(common - 1).Reverse().ToArray() : Array.Empty<int>();
        }

        private static void ValidateMatrixRows(int columns, IEnumerable<int> rowLengths)
        {
            if (columns < 1 || columns > 4 || rowLengths.Any(length => length != columns))
                throw new ArgumentException("Các hàng phải cùng số cột, từ 1 đến 4 cột.");
        }

        private static string SpiralCaption(MatrixExercise round, int cell, int value)
        {
            int row = cell / round.Columns, column = cell % round.Columns;
            int ring = Math.Min(Math.Min(row, round.Rows - 1 - row), Math.Min(column, round.Columns - 1 - column));
            int layer = ring + 1;
            string address = round.Address(cell);
            if (row == ring) return $"Theo cạnh trên của vòng {layer}, đọc {value} ở {address}.";
            if (column == round.Columns - 1 - ring) return $"Theo cạnh phải của vòng {layer}, đọc {value} ở {address}.";
            if (row == round.Rows - 1 - ring) return $"Theo cạnh dưới của vòng {layer}, đọc {value} ở {address}.";
            return $"Theo cạnh trái của vòng {layer}, đọc {value} ở {address}.";
        }

        private static string MatrixCellName(int cell) => ((char)('A' + cell)).ToString();
    }
}

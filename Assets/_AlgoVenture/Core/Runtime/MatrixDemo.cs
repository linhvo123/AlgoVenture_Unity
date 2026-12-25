using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum MatrixDemoFocus
    {
        None, Matrix, Row, Column, Coordinate, RowCell,
        TransposeShape, TransposeCell, SpiralBorder, SpiralTop, SpiralRight, SpiralBottom, SpiralLeft,
        GridNeighbors, WalkStart, BreadthParents, WalkCell, DeadEnd, BreadthTrace
    }

    public readonly struct MatrixDemoFrame
    {
        public readonly int Actions, Cell;
        public readonly MatrixDemoFocus Focus;
        public readonly string Caption;
        public readonly int[] ComparisonPath;
        public readonly bool Teaching;

        public MatrixDemoFrame(int actions, MatrixDemoFocus focus, string caption, int cell = -1,
            int[] comparisonPath = null, bool teaching = false)
        {
            Actions = actions;
            Focus = focus;
            Caption = caption;
            Cell = cell;
            ComparisonPath = comparisonPath;
            Teaching = teaching;
        }
    }

    public static class MatrixDemo
    {
        public const int Seed = 42;

        // Minh họa việc đổi chỉ số bằng một ô ngoài đường chéo trước khi đặt các ô còn lại theo thứ tự hàng.
        public static int Card(MatrixExercise round) => round.CompletedActions switch
        {
            0 => 1,
            1 => 0,
            _ => round.CompletedActions
        };

        // The default 3×3 walk graph has real dead ends and different BFS/DFS path lengths.
        public static MatrixExercise NewRound(MatrixAlgorithm algorithm) => new(Seed, algorithm, demo: true);

        public static MatrixExercise Seek(MatrixAlgorithm algorithm, MatrixWalkGraph graph, int actions)
        {
            var round = new MatrixExercise(Seed, algorithm, demo: true, demoGraph: graph);
            while (round.CompletedActions < actions && !round.PhaseComplete)
            {
                if (round.IsTranspose)
                {
                    int card = Card(round);
                    round.Place(card, round.CardCell(card));
                }
                else round.StepCorrect();
            }
            return round;
        }

        public static MatrixDemoFrame[] Create(MatrixAlgorithm algorithm, MatrixWalkGraph graph)
        {
            var round = new MatrixExercise(Seed, algorithm, demo: true, demoGraph: graph);
            var frames = algorithm switch
            {
                MatrixAlgorithm.RowTraversal => RowTraversal(round),
                MatrixAlgorithm.Transpose => Transpose(round),
                MatrixAlgorithm.Spiral => Spiral(round),
                MatrixAlgorithm.BreadthFirst => BreadthFirst(round),
                _ => DepthFirst(round)
            };
            return frames.Append(new MatrixDemoFrame(frames[^1].Actions, MatrixDemoFocus.None,
                DemoComplexity.Text(round.Id))).ToArray();
        }

        private static MatrixDemoFrame[] RowTraversal(MatrixExercise round)
        {
            var frames = new List<MatrixDemoFrame>
            {
                new(0, MatrixDemoFocus.Matrix,
                    $"Ma trận là bảng các phần tử xếp theo hàng và cột. Bảng này có {round.Rows} hàng, {round.Columns} cột."),
                new(0, MatrixDemoFocus.Row,
                    "<b>Hàng</b> là dãy ô nằm ngang. Chỉ số hàng bắt đầu từ 0 và tăng từ trên xuống."),
                new(0, MatrixDemoFocus.Column,
                    "<b>Cột</b> là dãy ô nằm dọc. Chỉ số cột bắt đầu từ 0 và tăng từ trái sang phải."),
                new(0, MatrixDemoFocus.Coordinate,
                    "A[1][2] nằm ở đâu? Tại giao điểm của hàng 1 và cột 2.", 5, teaching: true)
            };

            while (!round.Finished)
            {
                int cell = round.ExpectedCell;
                int row = cell / round.Columns, column = cell % round.Columns;
                string instruction = cell == 0 ? "Duyệt hàng 0 theo thứ tự cột tăng dần." :
                    column == 0 ? $"Hàng trước đã duyệt hết. Duyệt hàng {row} từ cột 0." :
                    column == round.Columns - 1 ? $"Đây là ô cuối của hàng {row}. Duyệt hết hàng trước khi đổi hàng." :
                    $"Tiếp tục duyệt hàng {row}, giữ chỉ số hàng và tăng chỉ số cột.";
                round.StepCorrect();
                bool firstWrap = row == 1 && column == 0;
                frames.Add(new(round.CompletedActions, MatrixDemoFocus.RowCell, firstWrap
                    ? "Hết hàng 0 thì đi đâu? Đến A[1][0]: xuống hàng 1 và quay về cột 0."
                    : $"{instruction} Xét <b>{round.Address(cell)}</b>.", cell, teaching: firstWrap));
            }

            frames.Add(new(round.CompletedActions, MatrixDemoFocus.None,
                $"Mỗi ô được xét đúng một lần. Với {round.Rows} hàng và {round.Columns} cột, ta duyệt {round.CellCount} ô."));
            return frames.ToArray();
        }

        private static MatrixDemoFrame[] Transpose(MatrixExercise round)
        {
            var frames = new List<MatrixDemoFrame>
            {
                new(0, MatrixDemoFocus.TransposeShape,
                    $"Chuyển vị đổi hàng thành cột. Bảng {round.SourceRows} × {round.SourceColumns} thành bảng {round.Rows} × {round.Columns}.")
            };

            while (!round.Finished)
            {
                int card = Card(round);
                int row = card / round.SourceColumns, column = card % round.SourceColumns;
                int target = round.CardCell(card);
                bool first = round.CompletedActions == 0;
                bool firstDiagonal = round.CompletedActions == 1;
                string pair = $"<b>A[{row}][{column}] → A<sup>T</sup>[{column}][{row}]</b>";
                string note = row == column ? "Hai chỉ số bằng nhau nên vị trí tương ứng giữ nguyên." :
                    $"Hàng {row} của A trở thành cột {row} của A<sup>T</sup>. Giá trị của ô được giữ nguyên.";
                round.Place(card, target);
                frames.Add(new(round.CompletedActions, MatrixDemoFocus.TransposeCell, first
                    ? "A[0][1] chuyển đi đâu? Sang A<sup>T</sup>[1][0]: đổi chỗ hàng và cột, giữ nguyên giá trị."
                    : firstDiagonal ? "A[0][0] có đổi vị trí không? Vẫn là A<sup>T</sup>[0][0] vì hai chỉ số bằng nhau."
                    : $"{pair}. {note}", card, teaching: first || firstDiagonal));
            }

            frames.Add(new(round.CompletedActions, MatrixDemoFocus.None,
                "Mỗi hàng của A đã thành một cột. Chuyển vị lần nữa sẽ đưa các ô về vị trí ban đầu."));
            return frames.ToArray();
        }

        private static MatrixDemoFrame[] Spiral(MatrixExercise round)
        {
            var frames = new List<MatrixDemoFrame>
            {
                new(0, MatrixDemoFocus.SpiralBorder,
                    "Mỗi vòng duyệt bốn biên theo thứ tự trên, phải, dưới, trái. Hết vòng thì thu biên vào trong.")
            };
            int previous = -1, previousRing = -1;
            while (!round.Finished)
            {
                int cell = round.ExpectedCell;
                int row = cell / round.Columns, column = cell % round.Columns;
                int ring = Math.Min(Math.Min(row, round.Rows - 1 - row), Math.Min(column, round.Columns - 1 - column));
                bool newRing = ring > previousRing;
                var focus = previous < 0 || newRing ? MatrixDemoFocus.SpiralTop :
                    row == previous / round.Columns ? (cell > previous ? MatrixDemoFocus.SpiralTop : MatrixDemoFocus.SpiralBottom) :
                    cell > previous ? MatrixDemoFocus.SpiralRight : MatrixDemoFocus.SpiralLeft;
                if (previous >= 0 && newRing)
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.SpiralBorder,
                        $"Hết vòng {ring} thì làm gì? Thu bốn biên vào một ô để bắt đầu vòng {ring + 1}.",
                        cell, teaching: true));
                string boundary = focus switch
                {
                    MatrixDemoFocus.SpiralTop => $"biên trên, hàng {row} cố định, cột tăng dần",
                    MatrixDemoFocus.SpiralRight => $"biên phải, cột {column} cố định, hàng tăng dần",
                    MatrixDemoFocus.SpiralBottom => $"biên dưới, hàng {row} cố định, cột giảm dần",
                    _ => $"biên trái, cột {column} cố định, hàng giảm dần"
                };
                round.StepCorrect();
                bool firstTurn = ring == 0 && row == 1 && column == round.Columns - 1;
                frames.Add(new(round.CompletedActions, focus, firstTurn
                    ? "Đến góc trên phải thì đi đâu? Đi xuống biên phải, bỏ qua ô góc đã thăm."
                    : $"Vòng {ring + 1} duyệt {boundary}. Xét <b>{round.Address(cell)}</b>.", cell, teaching: firstTurn));
                previous = cell;
                previousRing = ring;
            }

            frames.Add(new(round.CompletedActions, MatrixDemoFocus.None,
                $"Hai vòng đã duyệt đủ {round.CellCount} ô. Các góc của mỗi vòng chỉ được xét một lần."));
            return frames.ToArray();
        }

        private static MatrixDemoFrame[] BreadthFirst(MatrixExercise round)
        {
            var frames = new List<MatrixDemoFrame>
            {
                new(0, MatrixDemoFocus.GridNeighbors,
                    "Hai ô là hàng xóm khi có cạnh nối trực tiếp. BFS bắt đầu ở A và mở rộng theo từng lớp."),
                new(0, MatrixDemoFocus.WalkStart,
                    "BFS lấy ô nào trước? A ở đầu <b>hàng đợi (Queue)</b>. Ô mới được thêm vào cuối hàng.",
                    round.Start, teaching: true)
            };

            bool explainedQueue = false;
            while (!round.Finished)
            {
                int cell = round.ExpectedCell;
                int alreadyWaiting = round.Frontier.Count - 1;
                round.StepCorrect();
                int layer = round.DistanceFromStart(cell);
                string visit = $"Duyệt <b>{Name(cell)}</b> ở lớp {layer} theo thứ tự FIFO.";
                if (round.Finished)
                {
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.BreadthTrace,
                        "Đã tới đích. Làm sao dựng lại đường đi? Lần ngược qua từng ô cha.", cell, teaching: true));
                    int[] backward = round.Path.Reverse().ToArray();
                    for (int i = 1; i < backward.Length; i++)
                        frames.Add(new(round.CompletedActions, MatrixDemoFocus.BreadthTrace,
                            $"Cha của {Name(backward[i - 1])} là {Name(backward[i])}. Lần ngược một cạnh.",
                            backward[i], comparisonPath: backward.Take(i + 1).ToArray(), teaching: true));
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.None,
                        $"Đếm cạnh từ A tới đích: đường ngắn nhất có {round.Path.Count - 1} bước."));
                    break;
                }

                var added = round.Frontier.Skip(alreadyWaiting).Select(Name).ToArray();
                string update = added.Length == 0 ? "Các ô kề đã được phát hiện trước đó." :
                    $"Các ô kề mới <b>{string.Join(", ", added)}</b> vào Queue ở lớp {layer + 1}.";
                frames.Add(new(round.CompletedActions, MatrixDemoFocus.None, $"{visit} {update}"));
                if (!explainedQueue && alreadyWaiting > 0 && added.Length > 0)
                {
                    int next = round.Frontier[0];
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.WalkCell,
                        $"Ô mới có đến lượt ngay không? Không. {Name(next)} đã chờ ở đầu Queue nên đi trước.",
                        next, teaching: true));
                    explainedQueue = true;
                }
                if (round.CompletedActions == 4)
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.BreadthParents,
                        "Đường xanh dương nối mỗi ô đã phát hiện với ô cha. Đánh dấu ngay lúc thêm vào Queue giúp tránh thêm trùng."));
            }

            return frames.ToArray();
        }

        private static MatrixDemoFrame[] DepthFirst(MatrixExercise round)
        {
            var frames = new List<MatrixDemoFrame>
            {
                new(0, MatrixDemoFocus.GridNeighbors,
                    "DFS đi sâu theo một nhánh. Từ ô hiện tại, chọn một ô kề chưa duyệt để đi tiếp."),
                new(0, MatrixDemoFocus.WalkStart,
                    "DFS nhớ nhánh đang đi bằng gì? <b>Ngăn xếp (Stack)</b> giữ các ô của nhánh, với ô hiện tại ở đỉnh.",
                    round.Start, teaching: true)
            };

            bool explainedBacktrack = false;
            while (!round.Finished)
            {
                if (round.RequiresBacktrack)
                {
                    int deadEnd = round.DepthCurrent;
                    round.Backtrack();
                    int ancestor = round.DepthCurrent;
                    frames.Add(new(round.CompletedActions, MatrixDemoFocus.WalkCell, !explainedBacktrack
                        ? $"Hết lối thì quay về đâu? Bỏ {Name(deadEnd)} khỏi Stack, về {Name(ancestor)}. {Name(deadEnd)} vẫn đã thăm."
                        : $"Quay lui từ {Name(deadEnd)} về {Name(ancestor)}. Giữ dấu đã thăm.",
                        ancestor, teaching: !explainedBacktrack));
                    explainedBacktrack = true;
                    continue;
                }
                int cell = round.ExpectedCell;
                round.StepCorrect();
                string visit = $"Duyệt <b>{Name(cell)}</b> và đưa ô này lên đỉnh ngăn xếp.";
                var focus = MatrixDemoFocus.None;
                string next;
                if (round.Finished)
                    next = "Đã đến đích. Đường xanh lá đi theo các ô cha.";
                else if (round.RequiresBacktrack)
                {
                    focus = MatrixDemoFocus.DeadEnd;
                    next = $"{Name(cell)} hết ô kề chưa duyệt. Quay lui một bước.";
                }
                else
                    next = $"Đi tiếp qua ô kề chưa duyệt <b>{Name(round.ExpectedCell)}</b>.";

                frames.Add(new(round.CompletedActions, focus, $"{visit} {next}"));
            }

            var shortest = new MatrixExercise(Seed, MatrixAlgorithm.BreadthFirst, demo: true, demoGraph: round.Graph);
            while (!shortest.Finished) shortest.StepCorrect();
            frames.Add(new(round.CompletedActions, MatrixDemoFocus.None,
                $"Đường DFS màu xanh lá dài {round.Path.Count - 1} bước. Đường ngắn nhất BFS màu xanh dương dài {shortest.Path.Count - 1} bước.",
                comparisonPath: shortest.Path.ToArray()));
            return frames.ToArray();
        }

        private static string Name(int cell) => ((char)('A' + cell)).ToString();
    }
}

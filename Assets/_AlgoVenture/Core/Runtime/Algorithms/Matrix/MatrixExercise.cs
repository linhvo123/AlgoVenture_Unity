using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum MatrixPhase { Locate, Place, Traverse }
    public enum MatrixAlgorithm { RowTraversal, Transpose, Spiral, BreadthFirst, DepthFirst }

    public sealed class MatrixChallengeBoard
    {
        public int Stage { get; set; }
        public int Rows { get; set; }
        public int Columns { get; set; }
        public string Phase { get; set; }
        public int[] Values { get; set; }
        public int[] Targets { get; set; }
        public int[] Holes { get; set; }
        public bool[] Walls { get; set; }
        public MatrixWalkGraph Graph { get; set; }
    }

    /// <summary>Các quy tắc dùng chung cho thao tác trong thử thách và bản minh họa có thể phát lại.</summary>
    public sealed class MatrixExercise
    {
        // Giữ ID gốc và trạng thái hoàn thành đi kèm khi mở rộng giáo trình.
        public const string LessonId = "matrix";
        public static readonly string[] LessonIds = { LessonId, "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs" };
        private readonly Random _random;
        private readonly bool _demo;
        private readonly MatrixChallengeBoard[] _boards;
        private readonly bool _singleStage;
        private readonly List<GameplayAction> _proof;
        private readonly int[] _values = new int[16], _targets = new int[3], _holes = new int[16];
        private readonly int[] _distances = new int[16];
        private readonly int[] _parents = new int[16];
        private readonly bool[] _done = new bool[16], _walls = new bool[16];
        private readonly List<int> _order = new List<int>();
        private readonly List<WalkFrame> _frames = new List<WalkFrame>();
        private int[] _depthBranch = Array.Empty<int>();
        private int[] _depthWaiting = Array.Empty<int>();
        private int[] _path = Array.Empty<int>();

        private sealed class WalkFrame
        {
            internal int[] Frontier;
            internal bool[] Seen, Done;
            internal WalkFrame(List<int> frontier, bool[] seen, bool[] done)
            {
                Frontier = frontier.ToArray();
                Seen = (bool[])seen.Clone();
                Done = (bool[])done.Clone();
            }
        }

        public MatrixAlgorithm Algorithm { get; }
        public string Id => LessonIds[(int)Algorithm];
        public string Title => Algorithm switch
        {
            MatrixAlgorithm.RowTraversal => "Row-Major Traversal",
            MatrixAlgorithm.Transpose => "Matrix Transposition",
            MatrixAlgorithm.Spiral => "Spiral Traversal",
            MatrixAlgorithm.BreadthFirst => "Breadth-First Search",
            _ => "Depth-First Search"
        };
        public int Stage { get; private set; }
        public MatrixPhase Phase => PhaseFor(Algorithm, Stage, _demo);

        private static MatrixPhase PhaseFor(MatrixAlgorithm algorithm, int stage, bool demo) =>
            algorithm == MatrixAlgorithm.RowTraversal && !demo ? (MatrixPhase)stage :
            algorithm == MatrixAlgorithm.Transpose ? MatrixPhase.Place : MatrixPhase.Traverse;
        public int Rows { get; private set; }
        public int Columns { get; private set; }
        public int SourceRows => Columns;
        public int SourceColumns => Rows;
        public int CellCount => Rows * Columns;
        public int CardCount => Phase != MatrixPhase.Place ? 0 : IsTranspose ? CellCount : 3;
        public bool IsTranspose => Algorithm == MatrixAlgorithm.Transpose;
        public bool IsWalk => Algorithm == MatrixAlgorithm.BreadthFirst || Algorithm == MatrixAlgorithm.DepthFirst;
        public MatrixWalkGraph Graph { get; private set; }
        public bool UsesBranchStack => IsDepthFirst && Graph != null;
        private bool IsDepthFirst => Algorithm == MatrixAlgorithm.DepthFirst;
        private int DepthTop => _depthWaiting.Length == 0 ? -1 : _depthWaiting[_depthWaiting.Length - 1];
        public int DepthCurrent => UsesBranchStack ? (_depthBranch.Length == 0 ? -1 : _depthBranch[^1]) :
            IsDepthFirst && _order.Count > 0 ? _order[^1] : -1;
        public bool RequiresBacktrack => UsesBranchStack && !PhaseComplete && _depthBranch.Length > 1 && NextBranchCell < 0;
        private int NextBranchCell => DepthCurrent < 0 ? Start : Neighbors(DepthCurrent).Where(next => !_done[next]).DefaultIfEmpty(-1).First();
        public int Start => 0;
        public int Goal => CellCount - 1;
        public int CompletedActions { get; private set; }
        // Số bước DFS phụ thuộc vào những nhánh người học chọn.
        public int? RequiredActions => IsDepthFirst ? (PhaseComplete ? CompletedActions : null) : PlannedActions;
        private int PlannedActions => Phase == MatrixPhase.Locate ? 3 : Phase == MatrixPhase.Place ? CardCount : _order.Count;
        public int Mistakes { get; private set; }
        public int PreviousMistakes { get; private set; }
        public int StageMistakes => Mistakes - PreviousMistakes;
        public bool PhaseComplete => UsesBranchStack ? _done[Goal] :
            IsDepthFirst ? _done[Goal] || _depthWaiting.Length == 0 : CompletedActions == PlannedActions;
        public bool Finished => PhaseComplete && (_demo || _singleStage || Stage == 2);
        public bool NextReturnsToAncestor => UsesBranchStack ? RequiresBacktrack :
            !PhaseComplete && DepthCurrent >= 0 && DepthTop >= 0 && _parents[DepthTop] != DepthCurrent;
        public IReadOnlyList<int> Frontier => UsesBranchStack ? _depthBranch : IsDepthFirst ? _depthWaiting :
            IsWalk ? _frames[CompletedActions].Frontier : Array.Empty<int>();
        public IReadOnlyList<int> Path => PhaseComplete ? _path : Array.Empty<int>();
        public IReadOnlyList<int> CurrentDepthPath => DepthCurrent >= 0 ? BuildPath(DepthCurrent) : Array.Empty<int>();
        public int ExpectedCell => PhaseComplete ? -1 : Phase switch
        {
            MatrixPhase.Locate => _targets[CompletedActions],
            MatrixPhase.Place => _holes[ExpectedCard],
            _ when UsesBranchStack => NextBranchCell,
            _ when IsDepthFirst => DepthTop,
            _ => _order[CompletedActions]
        };
        public int ExpectedCard
        {
            get { for (int i = 0; i < CardCount; i++) if (!IsCardPlaced(i)) return i; return -1; }
        }

        public static bool TryGetAlgorithm(string id, out MatrixAlgorithm algorithm)
        {
            int index = Array.IndexOf(LessonIds, id);
            algorithm = index >= 0 ? (MatrixAlgorithm)index : MatrixAlgorithm.RowTraversal;
            return index >= 0;
        }

        public MatrixExercise(int seed, MatrixAlgorithm algorithm = MatrixAlgorithm.RowTraversal, bool demo = false,
            MatrixWalkGraph demoGraph = null, int previewStage = 0)
        {
            if ((int)algorithm < 0 || (int)algorithm >= LessonIds.Length) throw new ArgumentOutOfRangeException(nameof(algorithm));
            if (previewStage is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(previewStage));
            _singleStage = previewStage > 0;
            Stage = Math.Max(0, previewStage - 1);
            Algorithm = algorithm;
            _demo = demo;
            _random = new Random(seed);
            if (demoGraph != null && (!demo || !IsWalk || !demoGraph.IsValid(9, 3)))
                throw new ArgumentException("A walk demo requires a connected 3×3 board.", nameof(demoGraph));
            SetupStage(demoGraph);
        }

        public MatrixExercise(MatrixAlgorithm algorithm, MatrixChallengeBoard[] boards, int initialStage = 0, bool singleStage = false)
        {
            if ((int)algorithm < 0 || (int)algorithm >= LessonIds.Length) throw new ArgumentOutOfRangeException(nameof(algorithm));
            if (initialStage is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(initialStage));
            ValidateBoards(algorithm, boards, singleStage ? initialStage + 1 : 0);
            _singleStage = singleStage;
            Algorithm = algorithm;
            _boards = boards;
            _proof = new List<GameplayAction>();
            Stage = initialStage;
            SetupStage();
        }

        public static void ValidateBoards(MatrixAlgorithm algorithm, MatrixChallengeBoard[] boards, int classroomStage = 0)
        {
            if (classroomStage is < 0 or > 3 || boards?.Length != (classroomStage > 0 ? 1 : 3))
                throw new GameServiceException("Số chặng Matrix không hợp lệ.");
            for (int i = 0; i < boards.Length; i++)
            {
                int stage = classroomStage > 0 ? classroomStage - 1 : i;
                if (classroomStage > 0 && boards[i]?.Stage != classroomStage ||
                    !ValidBoard(boards[i], PhaseFor(algorithm, stage, false), algorithm))
                    throw new GameServiceException("Dữ liệu chặng Matrix không hợp lệ.");
            }
        }

        private static bool ValidBoard(MatrixChallengeBoard board, MatrixPhase phase, MatrixAlgorithm algorithm)
        {
            if (board == null || board.Rows is < 1 or > 4 || board.Columns is < 1 or > 4 ||
                board.Phase != phase.ToString().ToLowerInvariant()) return false;
            int count = board.Rows * board.Columns;
            if (board.Values?.Length != count || board.Walls?.Length != count || board.Walls[0] || board.Walls[count - 1] ||
                !ValidPositions(board.Targets, 3, count)) return false;
            int holes = phase != MatrixPhase.Place ? 0 : algorithm == MatrixAlgorithm.Transpose ? count : 3;
            if (!ValidPositions(board.Holes, holes, count)) return false;
            if (board.Graph != null && (board.Rows < 3 || board.Rows != board.Columns ||
                algorithm is not (MatrixAlgorithm.BreadthFirst or MatrixAlgorithm.DepthFirst) ||
                board.Walls.Any(wall => wall) || !board.Graph.IsValid(count, board.Columns))) return false;
            return algorithm != MatrixAlgorithm.Transpose || board.Holes.Select((cell, card) =>
                cell == card % board.Rows * board.Columns + card / board.Rows).All(matches => matches);
        }

        private static bool ValidPositions(int[] positions, int length, int limit) =>
            positions?.Length == length && positions.Distinct().Count() == length &&
            positions.All(position => position >= 0 && position < limit);

        internal MatrixExercise(MatrixAlgorithm algorithm, int rows, int columns, int[] values, bool[] walls)
        {
            Algorithm = algorithm;
            _demo = true;
            (Rows, Columns) = IsTranspose ? (columns, rows) : (rows, columns);
            Array.Copy(values, _values, CellCount);
            if (walls != null) Array.Copy(walls, _walls, CellCount);
            InitializeBoard();
        }

        private void SetupStage(MatrixWalkGraph demoGraph = null)
        {
            CompletedActions = 0;
            Array.Clear(_done, 0, _done.Length);
            Array.Clear(_walls, 0, _walls.Length);
            _order.Clear();
            _frames.Clear();
            _depthBranch = _depthWaiting = _path = Array.Empty<int>();
            Graph = null;
            if (_boards != null)
            {
                var board = _boards[_singleStage ? 0 : Stage];
                Rows = board.Rows;
                Columns = board.Columns;
                Array.Copy(board.Values, _values, CellCount);
                Array.Copy(board.Targets, _targets, 3);
                Array.Copy(board.Holes, _holes, board.Holes.Length);
                Array.Copy(board.Walls, _walls, CellCount);
                Graph = board.Graph;
                _proof.Add(new GameplayAction { Action = "round", Index = Stage });
                InitializeBoard();
                return;
            }
            Rows = Algorithm == MatrixAlgorithm.RowTraversal ? (Stage == 2 ? 3 : 2) : Stage == 0 ? 2 : 3;
            Columns = Stage == 2 && Algorithm != MatrixAlgorithm.RowTraversal ? 4 : 3;
            if (IsTranspose) (Rows, Columns) = (Columns, Rows);
            if (IsWalk) Rows = Columns = Stage == 0 ? 3 : 4;
            if (_demo)
                (Rows, Columns) = Algorithm switch
                {
                    MatrixAlgorithm.RowTraversal => (3, 3),
                    MatrixAlgorithm.Transpose => (4, 2),
                    MatrixAlgorithm.BreadthFirst or MatrixAlgorithm.DepthFirst => (3, 3),
                    _ => (4, 4)
                };
            var numbers = new int[99];
            for (int i = 0; i < numbers.Length; i++) numbers[i] = i + 1;
            Shuffle(numbers, _random); Array.Copy(numbers, _values, _values.Length);
            var cells = new int[CellCount];
            for (int i = 0; i < cells.Length; i++) cells[i] = i;
            Shuffle(cells, _random); Array.Copy(cells, _targets, 3);
            Shuffle(cells, _random); Array.Copy(cells, _holes, Math.Min(cells.Length, _holes.Length));
            if (IsWalk) Graph = _demo ? demoGraph ?? MatrixWalkGraph.Demo() : MatrixWalkGraph.Create(Rows, Columns, Stage, _random);
            InitializeBoard();
        }

        private void InitializeBoard()
        {
            if (IsTranspose)
                for (int i = 0; i < CellCount; i++) _holes[i] = i % SourceColumns * Columns + i / SourceColumns;
            if (IsWalk) BuildWalk();
            else if (Algorithm == MatrixAlgorithm.Spiral)
            {
                int top = 0, bottom = Rows - 1, left = 0, right = Columns - 1;
                while (top <= bottom && left <= right)
                {
                    for (int c = left; c <= right; c++) _order.Add(top * Columns + c);
                    top++;
                    for (int r = top; r <= bottom; r++) _order.Add(r * Columns + right);
                    right--;
                    if (top <= bottom) { for (int c = right; c >= left; c--) _order.Add(bottom * Columns + c); bottom--; }
                    if (left <= right) { for (int r = bottom; r >= top; r--) _order.Add(r * Columns + left); left++; }
                }
            }
            else for (int i = 0; i < CellCount; i++) _order.Add(i);
        }

        private void BuildWalk()
        {
            for (int i = 0; i < CellCount; i++) _parents[i] = -1;
            if (IsDepthFirst)
            {
                if (!UsesBranchStack) _depthWaiting = new[] { Start };
                return;
            }

            var seen = new bool[CellCount];
            var done = new bool[CellCount];
            var frontier = new List<int> { Start };
            seen[Start] = true;
            _distances[Start] = 0;
            _frames.Add(new WalkFrame(frontier, seen, done));
            while (frontier.Count > 0)
            {
                int cell = frontier[0];
                frontier.RemoveAt(0);
                done[cell] = true;
                if (cell != Goal)
                    foreach (int neighbor in Neighbors(cell))
                        if (!seen[neighbor])
                        {
                            seen[neighbor] = true;
                            _parents[neighbor] = cell;
                            _distances[neighbor] = _distances[cell] + 1;
                            frontier.Add(neighbor);
                        }
                _order.Add(cell);
                _frames.Add(new WalkFrame(frontier, seen, done));
                if (cell == Goal) break;
            }
            if (seen[Goal]) _path = BuildPath(Goal);
        }

        private int[] BuildPath(int end)
        {
            var path = new Stack<int>();
            for (int cell = end; cell >= 0; cell = _parents[cell]) path.Push(cell);
            return path.ToArray();
        }

        // Trong nhóm mới nhất, người học được chọn thứ tự duyệt các nút anh em.
        // Các nút ứng viên thuộc nhánh nông hơn chờ cho đến khi nhóm đó được duyệt hết.
        public bool CanVisitDepthCell(int cell)
        {
            if (!IsDepthFirst || PhaseComplete || cell < 0 || cell >= CellCount) return false;
            return UsesBranchStack ? DepthCurrent < 0 ? cell == Start : !_done[cell] && Neighbors(DepthCurrent).Contains(cell) :
                DepthTop >= 0 && Array.IndexOf(_depthWaiting, cell) >= 0 && _parents[cell] == _parents[DepthTop];
        }

        private bool SelectDepthCell(int cell)
        {
            if (!CanVisitDepthCell(cell)) return false;
            if (UsesBranchStack)
            {
                _parents[cell] = DepthCurrent;
                _done[cell] = true;
                _order.Add(cell);
                _depthBranch = _depthBranch.Append(cell).ToArray();
                if (cell == Goal) _path = _depthBranch;
                return true;
            }

            _done[cell] = true;
            _order.Add(cell);
            var waiting = new List<int>(_depthWaiting);
            waiting.Remove(cell);
            if (cell == Goal) _path = BuildPath(cell);
            else
            {
                // Đưa nút lân cận đang chờ vào nhóm mới nhất mà không tạo bản trùng.
                // Chèn theo thứ tự ngược để đỉnh stack vẫn cho ra thứ tự trên, phải, dưới, trái của bản minh họa.
                foreach (int neighbor in Neighbors(cell).Reverse())
                {
                    if (_done[neighbor]) continue;
                    waiting.Remove(neighbor);
                    waiting.Add(neighbor);
                    _parents[neighbor] = cell;
                }
            }
            _depthWaiting = waiting.ToArray();
            return true;
        }

        public IEnumerable<int> Neighbors(int cell)
        {
            if (Graph != null)
            {
                foreach (int neighbor in Graph.Neighbors(cell, Columns)) yield return neighbor;
                yield break;
            }
            int r = cell / Columns, c = cell % Columns;
            if (r > 0 && !_walls[cell - Columns]) yield return cell - Columns;
            if (c + 1 < Columns && !_walls[cell + 1]) yield return cell + 1;
            if (r + 1 < Rows && !_walls[cell + Columns]) yield return cell + Columns;
            if (c > 0 && !_walls[cell - 1]) yield return cell - 1;
        }

        public int ValueAt(int cell) => IsTranspose ? _values[cell % Columns * SourceColumns + cell / Columns] : _values[cell];
        public int CardCell(int card) => _holes[card];
        public int CardValue(int card) => IsTranspose ? _values[card] : _values[_holes[card]];
        public bool IsDone(int cell) => Algorithm == MatrixAlgorithm.BreadthFirst ? _frames[CompletedActions].Done[cell] : _done[cell];
        public bool IsDiscovered(int cell) => IsDepthFirst ? cell == Start || _parents[cell] >= 0 :
            IsWalk && _frames[CompletedActions].Seen[cell];
        public int DistanceFromStart(int cell) => Algorithm == MatrixAlgorithm.BreadthFirst && IsDiscovered(cell) ? _distances[cell] : -1;
        public int ParentOf(int cell) => IsDiscovered(cell) ? _parents[cell] : -1;
        public bool IsWall(int cell) => IsWalk && _walls[cell];
        public bool IsPath(int cell) => PhaseComplete && Array.IndexOf(_path, cell) >= 0;
        public bool IsEmpty(int cell) => Phase == MatrixPhase.Place && !_done[cell] && (IsTranspose || Array.IndexOf(_holes, cell, 0, 3) >= 0);
        public bool IsCardPlaced(int card) => _done[_holes[card]];
        public string Address(int cell) => $"A[{cell / Columns}][{cell % Columns}]";
        public string Coordinate(int cell) => $"[{cell / Columns},{cell % Columns}]";
        public IEnumerable<int> VisitedCells()
        {
            if (Phase != MatrixPhase.Traverse) yield break;
            int count = IsDepthFirst ? _order.Count : CompletedActions;
            for (int i = 0; i < count; i++) yield return _order[i];
        }

        public bool Select(int cell)
        {
            if (Phase == MatrixPhase.Place || PhaseComplete || cell < 0 || cell >= CellCount) return false;
            bool correct = IsDepthFirst ? SelectDepthCell(cell) : cell == ExpectedCell;
            if (!correct) { Mistakes++; return false; }
            if (!IsDepthFirst) _done[cell] = true;
            CompletedActions++;
            _proof?.Add(new GameplayAction { Action = "select", Index = cell });
            return true;
        }
        public bool Backtrack()
        {
            if (!RequiresBacktrack) return false;
            int cell = DepthCurrent;
            _depthBranch = _depthBranch[..^1];
            CompletedActions++;
            _proof?.Add(new GameplayAction { Action = "backtrack", Index = cell });
            return true;
        }
        public bool Place(int card, int cell)
        {
            if (Phase != MatrixPhase.Place || PhaseComplete || card < 0 || card >= CardCount ||
                cell < 0 || cell >= CellCount || IsCardPlaced(card)) return false;
            if (cell != _holes[card]) { Mistakes++; return false; }
            _done[cell] = true;
            CompletedActions++;
            _proof?.Add(new GameplayAction { Action = "place", Index = card, Target = cell });
            return true;
        }

        public GameplayAction[] CopyActions() => _proof?.ToArray() ?? Array.Empty<GameplayAction>();

        public object InputSnapshot() => new
        {
            rows = Rows, columns = Columns, stage = Stage + 1, phase = Phase.ToString().ToLowerInvariant(),
            targets = _targets.ToArray(), holes = _holes.Take(CardCount).ToArray(),
            walls = _walls.Take(CellCount).ToArray(), values = _values.Take(CellCount).ToArray(),
            graph = Graph == null ? null : new { slots = Graph.Slots, links = Graph.Links }
        };

        public static MatrixExercise ForLesson(MatrixAlgorithm algorithm, LessonChallenge challenge, bool demo, int previewStage = 0)
        {
            if (challenge != null) return new MatrixExercise(algorithm, challenge.Boards,
                challenge.ClassroomStage > 0 ? challenge.ClassroomStage - 1 : Math.Max(0, challenge.MapStage - 1),
                challenge.ClassroomStage > 0);
            return demo ? MatrixDemo.NewRound(algorithm) :
                new MatrixExercise(new Random().Next(1, int.MaxValue), algorithm, previewStage: previewStage);
        }

        public bool Advance()
        {
            if (!PhaseComplete || Finished) return false;
            PreviousMistakes = Mistakes;
            Stage++; SetupStage(); return true;
        }
        public void StepCorrect()
        {
            if (PhaseComplete) Advance();
            else if (RequiresBacktrack) Backtrack();
            else if (Phase == MatrixPhase.Place) Place(ExpectedCard, ExpectedCell);
            else Select(ExpectedCell);
        }
        public static int DemoSteps(MatrixAlgorithm algorithm)
        {
            var round = new MatrixExercise(42, algorithm, demo: true);
            if (round.RequiredActions is int actions) return actions;
            while (!round.Finished) round.StepCorrect();
            return round.CompletedActions;
        }
        private static void Shuffle(int[] values, Random random)
        {
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1); (values[i], values[j]) = (values[j], values[i]);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.GraphLessonData;

namespace AlgoVenture.Core
{
    public enum GraphBeat { None, Travel, Compare, Land }

    public sealed class GraphFrame
    {
        public GraphBoard Board;
        public string Narration = "";
        public char[] Focus = Array.Empty<char>(), Waiting = Array.Empty<char>(), Visited = Array.Empty<char>();
        public char[] Path = Array.Empty<char>();
        public string[] Highlight = Array.Empty<string>();
        public IReadOnlyDictionary<char, int> Distance;
        public GraphRelaxation? Relaxation;
        public GraphBeat Beat;
        public char From, To, Rejected;
        public string Comparison = "";
        public float Seconds = 2.2f;
    }

    public static class GraphDemo
    {
        public static IReadOnlyList<GraphFrame> Create(GraphLessonKind lesson) => lesson switch
        {
            GraphLessonKind.Basics => Basics(),
            GraphLessonKind.Dijkstra => Dijkstra(),
            _ => Traversal(lesson)
        };

        private static GraphFrame[] Basics()
        {
            var roads = Edges("AB2 AC6 BC2 BD3 CD1 DE4");
            var plain = BasicsBoard(roads.Take(5).ToArray(), GraphStyle.Undirected);
            var connected = BasicsBoard(roads, GraphStyle.Undirected);
            var directed = BasicsBoard(roads.Where(edge => edge.Id != "BC").ToArray(), GraphStyle.Directed);
            var weighted = BasicsBoard(roads);
            GraphFrame Frame(GraphBoard board, string focus, string highlight, string narration) =>
                new GraphFrame { Board = board, Focus = focus.ToCharArray(), Highlight = highlight.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                    Narration = narration, Seconds = 2.6f };
            return new[]
            {
                Frame(BasicsBoard(Array.Empty<GraphEdge>(), GraphStyle.Undirected), "A", "", "A, B, C, D và E là năm đỉnh."),
                Frame(BasicsBoard(roads.Take(1).ToArray(), GraphStyle.Undirected), "AB", "AB", "Đường nối A với B là một cạnh."),
                Frame(plain, "ABCD", "AB BC BD", "A, C và D kề với B vì có cạnh nối trực tiếp."),
                Frame(plain, "C", "AC BC CD", "Có ba cạnh nối với C, nên C có bậc 3."),
                Frame(plain, "E", "", "E là đỉnh cô lập vì chưa có cạnh nối."),
                Frame(connected, "DE", "DE", "Cạnh D–E không có mũi tên nên đi được theo cả hai chiều."),
                Frame(connected, "ABDE", "AB BD DE", "A → B → D → E là một đường đi qua ba cạnh."),
                Frame(directed, "AB", "AB", "Trong đồ thị có hướng, cạnh A → B chỉ cho đi từ A tới B."),
                Frame(directed, "DE", "DE", "Từ D đi được tới E. Các cạnh B → D và C → D đều đi vào D."),
                Frame(weighted, "", "BD", "Số 3 trên cạnh B–D là trọng số của cạnh."),
                Frame(weighted, "ABDE", "AB BD DE", "Đường A → B → D → E có tổng trọng số 2 + 3 + 4 = 9."),
                Frame(weighted, "", "", "Tự mình thử nối mạng từ A tới mọi đỉnh trong ngân sách 10 xu.")
            };
        }

        private static IReadOnlyList<GraphFrame> Traversal(GraphLessonKind lesson)
        {
            bool depthFirst = lesson == GraphLessonKind.Dfs;
            var board = Challenge(lesson, 2);
            var exercise = new GraphTraversalExercise(board, depthFirst);
            var frames = new List<GraphFrame>();
            void Add(string text, char from = '\0', char to = '\0')
            {
                frames.Add(new GraphFrame { Board = board, Narration = text, Focus = new[] { exercise.Current == '\0' ? 'A' : exercise.Current },
                    Waiting = exercise.Waiting.ToArray(), Visited = exercise.Visited.ToArray(), From = from, To = to });
            }
            Add(depthFirst ? "A nằm trong Stack. DFS lấy đỉnh vào sau ra trước và đi sâu theo từng nhánh." :
                "A ở đầu hàng đợi. BFS khám phá các đỉnh gần trước, rồi đi xa hơn.");
            while (!exercise.Finished)
            {
                char id = exercise.Next;
                char parent = exercise.ParentOf(id);
                exercise.BeginVisit(id);
                string text = exercise.Finished ? "Thứ tự duyệt: " + string.Join(" → ", exercise.Visited) + "." :
                    depthFirst ? $"Duyệt {id}; đưa đỉnh kề vào Stack theo thứ tự ngược. Đỉnh trên cùng tiếp theo là {exercise.Next}." :
                    $"Lấy {id} ở đầu Queue, ghi vào kết quả rồi xét các cạnh kề.";
                Add(text, parent, id);
                while (exercise.HasDiscovery)
                {
                    char next = exercise.DiscoverNext();
                    Add($"Phát hiện {next} từ {id}; thêm vào cuối Queue. Mỗi đỉnh chỉ thêm một lần.", id, next);
                }
            }
            return frames;
        }

        private static IReadOnlyList<GraphFrame> Dijkstra()
        {
            var board = Challenge(GraphLessonKind.Dijkstra, 0);
            var run = new DijkstraExercise(board);
            var frames = new List<GraphFrame>();
            void Add(string narration, float seconds, char focus = '\0', GraphRelaxation? relaxation = null,
                GraphBeat beat = GraphBeat.None, char wrong = '\0', string comparison = "", char[] path = null)
            {
                frames.Add(new GraphFrame { Board = board, Narration = narration, Seconds = seconds, Distance = new Dictionary<char, int>(run.Distance),
                    Visited = run.Settled.ToArray(), Focus = new[] { focus }, Relaxation = relaxation, Beat = beat,
                    Rejected = wrong, Comparison = comparison, Path = path ?? Array.Empty<char>(),
                    From = relaxation?.From ?? '\0', To = relaxation?.To ?? '\0' });
            }
            Add("Tìm đường ít tốn nhất từ A đến G. Số trên cạnh là chi phí đi qua cạnh đó.", 3.6f, 'A');
            while (!run.Finished)
            {
                int best = run.Minimum.Value;
                char id = board.Vertices.First(vertex => !run.Settled.Contains(vertex.Id) &&
                    run.Distance.TryGetValue(vertex.Id, out int value) && value == best).Id;
                char other = run.Current switch { 'A' => 'B', 'C' => 'E', 'B' => 'G', _ => '\0' };
                if (other != '\0')
                {
                    int value = run.Distance[other];
                    Add($"Chọn nhỏ nhất trên toàn đồ thị: {id} có {best}, còn {other} có {value}. Gặp đích vẫn chưa đủ để dừng.",
                        3.2f, id, wrong: other, comparison: $"{value} > {best}");
                }
                run.TrySettle(id);
                if (run.Finished)
                {
                    Add($"Chốt G ở khoảng cách {best}. Lần theo các đỉnh đứng trước để tìm đường.", 1, id, path: run.FinalPath());
                    break;
                }
                Add($"Chốt {id} ở khoảng cách {best}; từ đây giá trị này không đổi.", 2.2f, id);
                while (run.Pending is GraphRelaxation update)
                {
                    string narration = $"Qua {update.From} đến {update.To}: {update.Base} + {update.Weight} = {update.Candidate}. " +
                        (update.Improves ? "Ghi lại đường ngắn hơn." : $"Giữ khoảng cách {update.Old}.");
                    Add(narration, 1.3f, relaxation: update, beat: GraphBeat.Travel);
                    Add(narration, 1.8f, relaxation: update, beat: GraphBeat.Compare);
                    run.ApplyRelaxation();
                    Add(narration, 1.1f, relaxation: update, beat: GraphBeat.Land);
                }
            }
            Add("Đường ngắn nhất: A → C → E → G, giá 6.", 2, path: run.FinalPath());
            return frames;
        }
    }
}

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
        public string[] Flow = Array.Empty<string>();
        public IReadOnlyDictionary<char, int> Distance;
        public GraphRelaxation? Relaxation;
        public GraphBeat Beat;
        public char From, To, Rejected;
        public string Comparison = "";
        public bool Wave;
        public float Seconds = 2.2f;
        public int Operations { get; internal set; }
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
            int operations = 0;
            GraphFrame Frame(GraphBoard board, string focus, string highlight, string narration, bool flow = false, bool done = false)
            {
                var edges = highlight.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (flow) operations += edges.Length;
                return new GraphFrame { Board = board, Focus = focus.ToCharArray(), Highlight = edges,
                    Flow = flow || board.Style == GraphStyle.Directed ? edges : Array.Empty<string>(),
                    Visited = done ? board.Vertices.Select(vertex => vertex.Id).ToArray() : Array.Empty<char>(),
                    Wave = done, Narration = narration, Seconds = 4.5f, Operations = operations };
            }
            return new[]
            {
                Frame(BasicsBoard(Array.Empty<GraphEdge>(), GraphStyle.Undirected), "A", "", "Đồ thị gồm các điểm và đường nối. Cùng nối sao cho từ A đi được tới mọi điểm nhé!"),
                Frame(BasicsBoard(roads.Take(1).ToArray(), GraphStyle.Undirected), "AB", "AB", "Mỗi nút là một đỉnh. Khi nối A với B, ta vừa thêm một cạnh."),
                Frame(plain, "ABCD", "AB BC BD", "Từ B, ta đi thẳng tới A, C hoặc D. Ba đỉnh này là các đỉnh kề của B."),
                Frame(plain, "C", "AC BC CD", "Thử đếm các cạnh nối với C. Có ba cạnh, vậy C có bậc 3."),
                Frame(plain, "E", "", "E đứng riêng vì chưa có đường nào nối tới. Ta gọi E là đỉnh cô lập."),
                Frame(connected, "DE", "DE", "Nối D với E bằng một cạnh vô hướng. Giờ ta đi qua cạnh này theo cả hai chiều."),
                Frame(connected, "ABDE", "AB BD DE", "Từ A, đi qua B rồi D là tới E. Ta vừa đi qua ba cạnh.", flow: true),
                Frame(directed, "AB", "AB", "Hãy nhìn mũi tên A → B. Đây là cạnh có hướng, chỉ đi được từ A sang B."),
                Frame(directed, "DE", "DE", "Lần theo mũi tên nhé. B và C đều đi được tới D, rồi từ D đi tiếp tới E."),
                Frame(weighted, "", "BD", "Số 3 trên cạnh B–D gọi là trọng số. Ở đây, nó là chi phí nối B với D."),
                Frame(weighted, "ABDE", "AB BD DE", "Cùng cộng chi phí ba cạnh trên đường A → B → D → E. Ta được 2 + 3 + 4 = 9 xu.", flow: true),
                Frame(weighted, "", "", "Kéo giữa hai đỉnh để nối. Hãy dùng số xu được cấp để từ A đi được tới mọi đỉnh.", done: true)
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
                char active = exercise.Finished ? '\0' : depthFirst || exercise.Current == '\0' ? exercise.Next : exercise.Current;
                frames.Add(new GraphFrame { Board = board, Narration = text, Focus = new[] { active },
                    Waiting = exercise.Waiting.ToArray(), Visited = exercise.Visited.ToArray(), From = from, To = to,
                    Highlight = exercise.DiscoveryEdges(), Seconds = 4.5f, Operations = exercise.Operations });
            }
            Add(depthFirst ? "DFS đi sâu từng nhánh từ A. Khi hết đường, ta quay lui để thăm các đỉnh còn lại." :
                "BFS duyệt từng lớp từ A. Ta sẽ thăm hết đồ thị, ưu tiên đỉnh cách A ít cạnh hơn.");
            while (!exercise.Finished)
            {
                char id = exercise.Next;
                char parent = exercise.ParentOf(id);
                exercise.BeginVisit(id);
                char next = exercise.Next;
                string text = depthFirst switch
                {
                    _ when exercise.Finished => $"Đã duyệt hết! Thứ tự là {string.Join(" → ", exercise.Visited)}.",
                    true when exercise.ParentOf(next) == id =>
                        $"Xếp các đỉnh kề chưa duyệt của {id} vào ngăn xếp. Đi tiếp tới {next} ở trên cùng.",
                    true => $"Từ {id} đã hết đường đi tiếp. Quay lui rồi chọn {next} trên cùng ngăn xếp.",
                    false when exercise.HasDiscovery => $"Lấy {id} ở đầu hàng đợi rồi tìm các đỉnh kề chưa được phát hiện.",
                    _ => $"Duyệt {id}. Các đỉnh kề đều đã được phát hiện. Đến lượt {next} ở đầu hàng đợi."
                };
                Add(text, depthFirst ? parent : '\0', id);
                while (exercise.HasDiscovery)
                {
                    char discovered = exercise.DiscoverNext();
                    Add($"Từ {id}, ta thấy {discovered} lần đầu. Đưa {discovered} vào cuối hàng đợi để chờ đến lượt.", id, discovered);
                }
            }
            return frames;
        }

        private static IReadOnlyList<GraphFrame> Dijkstra()
        {
            var board = Challenge(GraphLessonKind.Dijkstra, 0);
            var run = new DijkstraExercise(board);
            var frames = new List<GraphFrame>();
            int operations = 0;
            void Add(string narration, float seconds, char focus = '\0', GraphRelaxation? relaxation = null,
                GraphBeat beat = GraphBeat.None, char wrong = '\0', string comparison = "", char[] path = null, bool wave = false)
            {
                frames.Add(new GraphFrame { Board = board, Narration = narration, Seconds = seconds, Distance = new Dictionary<char, int>(run.Distance),
                    Visited = run.Settled.ToArray(), Focus = new[] { focus }, Relaxation = relaxation, Beat = beat,
                    Rejected = wrong, Comparison = comparison, Path = path ?? Array.Empty<char>(), Wave = wave,
                    From = relaxation?.From ?? '\0', To = relaxation?.To ?? '\0', Operations = operations });
            }
            Add("Dijkstra tìm đường có tổng chi phí thấp nhất. Từ A đến G, đi đường nào ít tốn nhất?", 5.5f, 'A');
            while (!run.Finished)
            {
                int best = run.Minimum.Value;
                char id = board.Vertices.First(vertex => !run.Settled.Contains(vertex.Id) &&
                    run.Distance.TryGetValue(vertex.Id, out int value) && value == best).Id;
                char other = run.Current switch { 'A' => 'B', 'C' => 'E', 'B' => 'G', _ => '\0' };
                if (other != '\0')
                {
                    int value = run.Distance[other];
                    string reason = other == 'G'
                        ? $"Ta đã biết một đường đến G tốn {value}. {id} mới tốn {best}, nên ta xét {id} trước."
                        : $"Trong các đỉnh chưa chốt, {id} có chi phí thấp nhất ({best}). Ta chọn {id} trước {other} ({value}).";
                    Add(reason, 4.5f, id, wrong: other, comparison: $"{value} > {best}");
                }
                run.TrySettle(id);
                operations++;
                if (run.Finished)
                {
                    Add($"G có chi phí thấp nhất còn lại, nên ta chốt G ở mức {best}. Giờ lần ngược từ G về A để tìm đường.", 5, id, path: run.FinalPath(), wave: true);
                    break;
                }
                string settled = id == 'A'
                    ? "Bắt đầu ở A với chi phí 0. Ta chốt A trước, rồi xem đi từ A đến từng đỉnh kề tốn bao nhiêu."
                    : $"Chi phí thấp nhất từ A đến {id} là {best}. Ta chốt {id} và thử đi tiếp đến các đỉnh kề chưa chốt.";
                Add(settled, 4.5f, id);
                while (run.Pending is GraphRelaxation update)
                {
                    Add($"Thử đi qua {update.From} để tới {update.To}. Lấy {update.Base} cộng chi phí cạnh là {update.Weight}.",
                        3.2f, relaxation: update, beat: GraphBeat.Travel);
                    operations++;
                    string compare = update.Old is int old
                        ? $"Đi đường này tới {update.To} tốn {update.Candidate}. Chi phí tốt nhất ta đã ghi là {old}."
                        : $"Đây là đường đầu tiên ta tìm được tới {update.To}. Tổng chi phí là {update.Candidate}.";
                    Add(compare, 3.2f, relaxation: update, beat: GraphBeat.Compare);
                    string result = update.Improves ? $"Ta ghi {update.Candidate} cho {update.To} và nhớ đã đến từ {update.From}."
                        : $"Đường mới chẳng rẻ hơn, nên ta giữ chi phí {update.Old} cho {update.To}.";
                    Add(result, 2.8f, relaxation: update, beat: GraphBeat.Land);
                    run.ApplyRelaxation();
                }
            }
            Add("Tìm ra rồi! Đường ít tốn nhất là A → C → E → G. Cộng chi phí ba cạnh lại, ta được 2 + 2 + 2 = 6.", 5, path: run.FinalPath());
            return frames;
        }
    }
}

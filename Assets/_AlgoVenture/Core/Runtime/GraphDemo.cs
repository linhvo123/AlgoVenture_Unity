using System;
using System.Collections.Generic;
using System.Linq;
using static AlgoVenture.Core.GraphLessonData;

namespace AlgoVenture.Core
{
    public enum GraphBeat { None, Travel, Compare, Land }
    public enum GraphTeachingCue { None, Explain, Question, Answer }

    public sealed class GraphFrame
    {
        public GraphBoard Board;
        public string Narration = "";
        public char[] Focus = Array.Empty<char>(), Waiting = Array.Empty<char>(), Visited = Array.Empty<char>();
        public char[] Path = Array.Empty<char>();
        public char[] Route = Array.Empty<char>();
        public string[] Highlight = Array.Empty<string>();
        public string[] Flow = Array.Empty<string>();
        public IReadOnlyDictionary<char, int> Distance;
        public GraphRelaxation? Relaxation;
        public GraphBeat Beat;
        public GraphTeachingCue Teaching;
        public string TeachingEdge = "";
        public bool ShowUnknownDistance;
        public bool DfsStack;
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
            GraphLessonKind.Dfs => DepthFirst(),
            _ => BreadthFirst()
        };

        private static IReadOnlyList<GraphFrame> DepthFirst()
        {
            var board = Challenge(GraphLessonKind.Dfs, 1);
            var run = new GraphTraversalExercise(board, depthFirst: true, manualDiscovery: true);
            var frames = new List<GraphFrame>();
            void Add(string text, GraphTeachingCue teaching = GraphTeachingCue.None, char focus = '\0', char[] route = null)
            {
                frames.Add(new GraphFrame
                {
                    Board = board, DfsStack = true, Waiting = run.Waiting.ToArray(), Visited = run.Visited.ToArray(),
                    Narration = text, From = run.Current, Route = route ?? Array.Empty<char>(),
                    Focus = focus == '\0' ? Array.Empty<char>() : new[] { focus },
                    Highlight = run.DiscoveryEdges(), Teaching = teaching,
                    Seconds = teaching == GraphTeachingCue.Question ? 5 : 3.6f, Operations = run.Operations
                });
            }

            Add("DFS đi sâu từng nhánh. Stack giữ đường đang đi và Top chỉ đỉnh hiện tại.");
            run.BeginVisit('A');
            Add("Thăm A. Đưa A lên Stack và ghi A vào Visited. Mỗi đỉnh chỉ được ghi một lần.");
            Add("A nối với B và C. Nút Đi tiếp ở mức dễ sẽ chọn đỉnh nào?", GraphTeachingCue.Question);
            Add("Mức dễ ưu tiên chữ cái nhỏ nhất nên chọn B. Mức thường và khó cho bạn chọn B hoặc C.",
                GraphTeachingCue.Answer, focus: run.SuggestedDfsVisit ?? '\0');

            bool explainedBacktrack = false;
            while (!run.Finished)
            {
                char from = run.Current;
                if (run.SuggestedDfsVisit is char next)
                {
                    run.BeginVisit(next);
                    Add($"Từ {from}, thăm đỉnh kề {next}. Đưa {next} lên Top và ghi vào Visited.");
                    continue;
                }

                if (!explainedBacktrack)
                    Add($"{from} hết đỉnh kề chưa thăm. Bấm Quay lui sẽ đổi Top và Visited thế nào?", GraphTeachingCue.Question);
                run.TryBacktrack();
                Add($"Bấm Quay lui. Lấy {from} khỏi Stack để về {run.Current}. Visited giữ nguyên.",
                    explainedBacktrack ? GraphTeachingCue.None : GraphTeachingCue.Answer,
                    route: new[] { from, run.Current });
                explainedBacktrack = true;
            }
            Add("Visited ghi thứ tự thăm lần đầu. Đổi thứ tự chọn đỉnh kề có thể cho một kết quả DFS hợp lệ khác.");
            return frames;
        }

        private static GraphFrame[] Basics()
        {
            var roads = Edges("AB2 AC6 BC2 BD3 CD1 DE4");
            var plain = BasicsBoard(roads.Take(5).ToArray(), GraphStyle.Undirected);
            var connected = BasicsBoard(roads, GraphStyle.Undirected);
            var directed = BasicsBoard(roads.Where(edge => edge.Id != "BC").ToArray(), GraphStyle.Directed);
            var weighted = BasicsBoard(roads);
            int operations = 0;
            GraphFrame Frame(GraphBoard board, string focus, string highlight, string narration, bool flow = false,
                bool done = false, GraphTeachingCue teaching = GraphTeachingCue.Explain, string edge = "")
            {
                var edges = highlight.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (flow) operations += edges.Length;
                return new GraphFrame { Board = board, Focus = focus.ToCharArray(), Highlight = edges,
                    Flow = flow || board.Style == GraphStyle.Directed && teaching != GraphTeachingCue.Question ? edges : Array.Empty<string>(),
                    Visited = done ? board.Vertices.Select(vertex => vertex.Id).ToArray() : Array.Empty<char>(),
                    Wave = done, Narration = narration, Seconds = teaching == GraphTeachingCue.Question ? 5 : 3.8f,
                    Operations = operations, Teaching = teaching, TeachingEdge = edge };
            }
            return new[]
            {
                Frame(BasicsBoard(Array.Empty<GraphEdge>(), GraphStyle.Undirected), "A", "", "Đồ thị gồm các điểm và đường nối. Cùng nối sao cho từ A đi được tới mọi điểm nhé!"),
                Frame(BasicsBoard(roads.Take(1).ToArray(), GraphStyle.Undirected), "AB", "AB", "Mỗi nút là một đỉnh. Khi nối A với B, ta vừa thêm một cạnh."),
                Frame(plain, "ABCD", "AB BC BD", "Từ B, ta đi thẳng tới A, C hoặc D. Ba đỉnh này là các đỉnh kề của B."),
                Frame(plain, "C", "", "Tự đoán: Có bao nhiêu cạnh nối trực tiếp với C?", teaching: GraphTeachingCue.Question),
                Frame(plain, "C", "AC", "Cạnh A–C là cạnh thứ nhất.", edge: "AC"),
                Frame(plain, "C", "AC BC", "Thêm B–C: đã có hai cạnh.", edge: "BC"),
                Frame(plain, "C", "AC BC CD", "Thêm C–D: có ba cạnh, nên C có bậc 3.", teaching: GraphTeachingCue.Answer, edge: "CD"),
                Frame(plain, "E", "", "E đứng riêng vì chưa có đường nào nối tới. Ta gọi E là đỉnh cô lập."),
                Frame(connected, "DE", "DE", "Nối D với E bằng một cạnh vô hướng. Giờ ta đi qua cạnh này theo cả hai chiều."),
                Frame(connected, "ABDE", "AB BD DE", "Từ A, đi qua B rồi D là tới E. Ta vừa đi qua ba cạnh.", flow: true),
                Frame(directed, "AB", "AB", "Tự đoán: Có thể đi ngược từ B về A trên cạnh này không?", teaching: GraphTeachingCue.Question),
                Frame(directed, "AB", "AB", "Hãy nhìn mũi tên A → B. Đây là cạnh có hướng, chỉ đi được từ A sang B.", teaching: GraphTeachingCue.Answer),
                Frame(directed, "DE", "DE", "Lần theo mũi tên nhé. B và C đều đi được tới D, rồi từ D đi tiếp tới E."),
                Frame(weighted, "", "BD", "Số 3 trên cạnh B–D gọi là trọng số. Ở đây, nó là chi phí nối B với D."),
                Frame(weighted, "AC", "", "Tự đoán: A → C tốn 6 xu. A → B → C tốn 2 + 2 xu. Đường nào rẻ hơn?", teaching: GraphTeachingCue.Question),
                Frame(weighted, "ABC", "AB BC", "Qua B chỉ tốn 4 xu. Nhiều cạnh hơn vẫn có thể rẻ hơn.", teaching: GraphTeachingCue.Answer),
                Frame(weighted, "ABDE", "AB BD DE", "Cùng cộng chi phí ba cạnh trên đường A → B → D → E. Ta được 2 + 3 + 4 = 9 xu.", flow: true),
                Frame(weighted, "", "", "Kéo giữa hai đỉnh để nối. Hãy dùng số xu được cấp để từ A đi được tới mọi đỉnh.", done: true)
            };
        }

        private static IReadOnlyList<GraphFrame> BreadthFirst()
        {
            var sample = Challenge(GraphLessonKind.Bfs, 2);
            var board = new GraphBoard(sample.Vertices, sample.Edges.Where(edge => edge.Id != "FG").ToArray(), sample.Style);
            var exercise = new GraphTraversalExercise(board, depthFirst: false);
            var frames = new List<GraphFrame>();
            void Add(string text, char from = '\0', char to = '\0', GraphTeachingCue teaching = GraphTeachingCue.None,
                char[] focus = null, string edge = "")
            {
                char active = exercise.Finished ? '\0' : exercise.Current == '\0' ? exercise.Next : exercise.Current;
                frames.Add(new GraphFrame { Board = board, Narration = text, Focus = focus ?? new[] { active },
                    Waiting = exercise.Waiting.ToArray(), Visited = exercise.Visited.ToArray(), From = from, To = to,
                    Highlight = exercise.DiscoveryEdges(), Seconds = teaching == GraphTeachingCue.Question ? 5 :
                        teaching == GraphTeachingCue.None ? 2.9f : 3.8f, Operations = exercise.Operations,
                    Teaching = teaching, TeachingEdge = edge });
            }
            Add("BFS duyệt từng lớp từ A. Queue giữ các đỉnh còn chờ.", teaching: GraphTeachingCue.Explain);
            Add("Lấy đỉnh ở đầu Queue. Đỉnh mới vào cuối hàng, sau các đỉnh đã chờ.",
                teaching: GraphTeachingCue.Explain, focus: new[] { 'A' });
            bool explainedCycle = false;
            while (!exercise.Finished)
            {
                char id = exercise.Next;
                char parent = exercise.ParentOf(id);
                if (exercise.Visited.Count == 1 && exercise.Waiting.Count > 1)
                {
                    Add("Tự đoán: Trong hàng đang chờ, đỉnh nào sẽ được thăm tiếp theo?",
                        teaching: GraphTeachingCue.Question, focus: exercise.Waiting.ToArray());
                    Add($"Chọn {id} vì nó đứng ở đầu Queue; các đỉnh phía sau chưa đến lượt.",
                        teaching: GraphTeachingCue.Answer, focus: new[] { id });
                }
                if (!explainedCycle && exercise.Visited.Count > 0)
                {
                    var already = board.From(id).FirstOrDefault(e =>
                    {
                        char neighbor = e.Other(id);
                        return neighbor != parent && (exercise.Visited.Contains(neighbor) || exercise.Waiting.Contains(neighbor));
                    });
                    if (already.From != '\0')
                    {
                        char neighbor = already.Other(id);
                        Add("Tự đoán: Gặp một đỉnh đã phát hiện qua cạnh khác, có cần đưa vào Queue lần nữa không?",
                            teaching: GraphTeachingCue.Question, focus: new[] { id, neighbor }, edge: already.Id);
                        Add("Bỏ qua đỉnh đã phát hiện: mỗi đỉnh chỉ vào Queue một lần.",
                            teaching: GraphTeachingCue.Answer, focus: new[] { id, neighbor }, edge: already.Id);
                        explainedCycle = true;
                    }
                }
                exercise.BeginVisit(id);
                char next = exercise.Next;
                string text = exercise.Finished ? "Đã duyệt hết. BFS thăm trước các đỉnh cách A ít cạnh hơn." :
                    exercise.HasDiscovery ? $"Lấy {id} ở đầu hàng đợi rồi tìm các đỉnh kề chưa được phát hiện." :
                    $"Duyệt {id}. Các đỉnh kề đều đã được phát hiện. Đến lượt {next} ở đầu hàng đợi.";
                Add(text, to: id);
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
            bool askedImprovement = false, askedEqualOrWorse = false;
            void Add(string narration, float seconds, char focus = '\0', GraphRelaxation? relaxation = null,
                GraphBeat beat = GraphBeat.None, char wrong = '\0', string comparison = "", char[] path = null, bool wave = false,
                GraphTeachingCue teaching = GraphTeachingCue.None, char[] attention = null, string edge = "", char[] route = null,
                bool showUnknown = false)
            {
                frames.Add(new GraphFrame { Board = board, Narration = narration, Seconds = seconds, Distance = new Dictionary<char, int>(run.Distance),
                    Visited = run.Settled.ToArray(), Focus = attention ?? new[] { focus }, Relaxation = relaxation, Beat = beat,
                    Rejected = wrong, Comparison = comparison, Path = path ?? Array.Empty<char>(), Wave = wave,
                    From = relaxation?.From ?? '\0', To = relaxation?.To ?? '\0', Operations = operations,
                    Teaching = teaching, TeachingEdge = edge, Route = route ?? Array.Empty<char>(), ShowUnknownDistance = showUnknown });
            }
            Add("Dijkstra tìm đường ít tốn nhất. A có chi phí 0; ∞ nghĩa là chưa biết đường tới đỉnh đó.", 4.5f, 'A',
                teaching: GraphTeachingCue.Explain, showUnknown: true);
            Add("Chi phí tạm thời có thể giảm. Với trọng số không âm, chi phí nhỏ nhất khi được chốt sẽ không đổi.", 4.5f, 'A',
                teaching: GraphTeachingCue.Explain);
            while (!run.Finished)
            {
                int best = run.Minimum.Value;
                char id = board.Vertices.First(vertex => !run.Settled.Contains(vertex.Id) &&
                    run.Distance.TryGetValue(vertex.Id, out int value) && value == best).Id;
                char other = run.Current switch { 'A' => 'B', 'C' => 'E', 'B' => 'G', _ => '\0' };
                if (other != '\0')
                {
                    int value = run.Distance[other];
                    if (run.Current == 'A')
                        Add($"Tự đoán: {other} tốn {value}, {id} tốn {best}. Đỉnh nào nên được chốt trước?",
                            5, teaching: GraphTeachingCue.Question, attention: new[] { other, id });
                    string reason = other == 'G'
                        ? $"Ta đã biết một đường đến G tốn {value}. {id} mới tốn {best}, nên ta xét {id} trước."
                        : $"Trong các đỉnh chưa chốt, {id} có chi phí thấp nhất ({best}). Ta chọn {id} trước {other} ({value}).";
                    Add(reason, 4, id, wrong: other, comparison: $"{value} > {best}", teaching: GraphTeachingCue.Answer);
                }
                run.TrySettle(id);
                operations++;
                if (run.Finished)
                {
                    Add($"Chốt G ở mức {best}. Bây giờ lần ngược qua các đỉnh đã ghi nhớ để dựng lại đường đi.", 4, id,
                        teaching: GraphTeachingCue.Explain);
                    var path = run.FinalPath();
                    for (int i = path.Length - 1; i > 0; i--)
                        Add($"Trước {path[i]} là {path[i - 1]}. Lùi một cạnh về {path[i - 1]}.", 3.2f, path[i - 1],
                            teaching: GraphTeachingCue.Explain, route: new[] { path[i], path[i - 1] });
                    Add("Đọc đường vừa lần ngược theo chiều từ A tới G.", 3.4f, id, path: path, wave: true);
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
                    bool predict = update.Old.HasValue && (update.Improves ? !askedImprovement : !askedEqualOrWorse);
                    if (predict)
                    {
                        Add($"Tự đoán: Đường mới tới {update.To} tốn {update.Base} + {update.Weight}. Đang ghi {update.Old}. Có nên đổi không?",
                            5, teaching: GraphTeachingCue.Question, attention: new[] { update.From, update.To },
                            edge: board.From(update.From).First(link => link.Other(update.From) == update.To).Id);
                        if (update.Improves) askedImprovement = true;
                        else askedEqualOrWorse = true;
                    }
                    operations++;
                    string compare = update.Old is int old
                        ? predict
                            ? update.Improves
                                ? $"{update.Candidate} nhỏ hơn {old}, nên cập nhật chi phí đến {update.To}."
                                : $"{update.Candidate} không nhỏ hơn {old}, nên giữ chi phí đến {update.To}."
                            : $"Đi đường này tới {update.To} tốn {update.Candidate}. Chi phí tốt nhất ta đã ghi là {old}."
                        : $"Đây là đường đầu tiên ta tìm được tới {update.To}. Tổng chi phí là {update.Candidate}.";
                    Add(compare, 3.2f, relaxation: update, beat: GraphBeat.Compare,
                        teaching: predict ? GraphTeachingCue.Answer : GraphTeachingCue.None);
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

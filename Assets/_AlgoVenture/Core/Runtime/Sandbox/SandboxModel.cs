using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public sealed class SandboxAlgorithm
    {
        public readonly string Id, Name, Group, Complexity, InputKey, ComparisonGroup;
        public SandboxAlgorithm(string id, string name, string group, string complexity, string inputKey = null, string comparisonGroup = null)
        {
            Id = id; Name = name; Group = group; Complexity = complexity;
            InputKey = inputKey ?? group; ComparisonGroup = comparisonGroup;
        }
    }

    public sealed class SandboxInput
    {
        public readonly string Data;
        public readonly IReadOnlyDictionary<string, string> Options;

        public SandboxInput(string data, IReadOnlyDictionary<string, string> options = null)
        {
            Data = data;
            Options = options ?? new Dictionary<string, string>();
        }
    }

    public sealed class SandboxNode
    {
        public string Id, Label, Annotation;
        public float X, Y;
        public bool Active, Visited;
        public SandboxNode Copy() => (SandboxNode)MemberwiseClone();
    }

    public sealed class SandboxEdge
    {
        public string From, To, Weight;
        public bool Directed;
        public SandboxEdge(string from, string to, bool directed = false, string weight = null)
        { From = from; To = to; Directed = directed; Weight = weight; }
    }

    // Mỗi khung hình sở hữu dữ liệu riêng, nên tua đến một vị trí không đổi trạng thái hoặc bộ đếm của khung trước.
    public sealed class SandboxFrame
    {
        public string Title, Context, Auxiliary, Kind, PeekValue;
        public string CollectionAction, EdgeOrigin, EdgeDestination;
        public int[] Values, Ids;
        public int[] Active = Array.Empty<int>();
        public SandboxNode[] Nodes = Array.Empty<SandboxNode>();
        public SandboxEdge[] Edges = Array.Empty<SandboxEdge>();
        public SandboxMatrixFrame Matrix;
        public SandboxSortFrame Sort;
        public IReadOnlyList<string> SupplyCards = Array.Empty<string>();
        public string[] RemovedCards = Array.Empty<string>();
        public int SupplyStart;
        public string[] Output = Array.Empty<string>();
        public int Comparisons, DataAccesses, PeakAuxiliarySlots, Operations, Capacity;
        public int NodeVisits, LinkUpdates, CommandsProcessed, PeakWaiting, DistanceUpdates;
        public int? SearchIndex;
        public string LastCollectionValue;
        public bool Done;
    }

    public static partial class SandboxModel
    {
        public static readonly string[] Groups = { "array", "matrix", "linked", "stack", "queue", "tree", "graph" };
        public static readonly string[] GroupNames = { "Array", "Matrix", "Linked List", "Stack", "Queue", "Tree / BST", "Graph" };
        public static readonly IReadOnlyList<SandboxAlgorithm> Algorithms = Array.AsReadOnly(new[] {
            DefineAlgorithm("bubble", "Bubble Sort", "array", "O(n²)", comparison: "sort"),
            DefineAlgorithm("selection", "Selection Sort", "array", "O(n²)", comparison: "sort"),
            DefineAlgorithm("insertion", "Insertion Sort", "array", "O(n²)", comparison: "sort"),
            DefineAlgorithm("merge", "Merge Sort", "array", "O(n log n)", comparison: "sort"),
            DefineAlgorithm("quick", "Quick Sort", "array", "O(n²)", comparison: "sort"),
            DefineAlgorithm("linear", "Linear Search", "array", "O(n)", "array-search", "array-search"),
            DefineAlgorithm("binary", "Binary Search", "array", "O(log n)", "array-search", "array-search"),
            DefineAlgorithm("matrix", "Row-by-row Traversal", "matrix", "O(m × n)", comparison: "matrix-traversal"),
            DefineAlgorithm("matrix-transpose", "Transpose", "matrix", "O(m × n)"),
            DefineAlgorithm("matrix-spiral", "Spiral Traversal", "matrix", "O(m × n)", comparison: "matrix-traversal"),
            DefineAlgorithm("matrix-bfs", "Grid BFS", "matrix", "O(m × n)", "matrix-grid", "matrix-grid"),
            DefineAlgorithm("matrix-dfs", "Grid DFS", "matrix", "O(m × n)", "matrix-grid", "matrix-grid"),
            DefineAlgorithm("linked-traversal", "Linked List Traversal", "linked", "O(n)"),
            DefineAlgorithm("linked-reversal", "Linked List Reversal", "linked", "O(n)"),
            DefineAlgorithm("linked-search", "Linked List Search", "linked", "O(n)", "linked-target"),
            DefineAlgorithm("linked-insertion", "Linked List Insertion", "linked", "O(n)", "linked-insert"),
            DefineAlgorithm("linked-deletion", "Linked List Deletion", "linked", "O(n)", "linked-target"),
            DefineAlgorithm("stack-push", "Stack Push", "stack", "O(1)"),
            DefineAlgorithm("stack-pop", "Stack Pop", "stack", "O(1)"),
            DefineAlgorithm("stack-peek", "Stack Peek", "stack", "O(1)"),
            DefineAlgorithm("stack", "Stack (command sequence)", "stack", "O(n)", "stack-commands"),
            DefineAlgorithm("queue-enqueue", "Queue Enqueue", "queue", "O(1)"),
            DefineAlgorithm("queue-dequeue", "Queue Dequeue", "queue", "O(1)"),
            DefineAlgorithm("queue-peek", "Queue Peek", "queue", "O(1)"),
            DefineAlgorithm("queue", "Queue (command sequence)", "queue", "O(n)", "queue-commands"),
            DefineAlgorithm("tree-dfs", "Tree DFS", "tree", "O(n)", comparison: "tree-traversal"),
            DefineAlgorithm("tree-bfs", "Tree BFS", "tree", "O(n)", comparison: "tree-traversal"),
            DefineAlgorithm("bst-search", "BST Search", "tree", "O(n)", "bst-target"),
            DefineAlgorithm("bst-insert", "BST Insertion", "tree", "O(n)", "bst-insert"),
            DefineAlgorithm("bst-delete", "BST Deletion", "tree", "O(n)", "bst-target"),
            DefineAlgorithm("bfs", "BFS", "graph", "O(V + E)", comparison: "graph-traversal"),
            DefineAlgorithm("dfs", "DFS", "graph", "O(V + E)", comparison: "graph-traversal"),
            DefineAlgorithm("dijkstra", "Dijkstra", "graph", "O(V²)", "graph-path") });
        private static SandboxAlgorithm DefineAlgorithm(string id, string name, string group, string complexity,
            string inputKey = null, string comparison = null) =>
            new SandboxAlgorithm(id, name, group, complexity, inputKey, comparison);
        public static SandboxAlgorithm Info(string id) => Algorithms.FirstOrDefault(a => a.Id == id) ?? throw new ArgumentException("Thuật toán không hợp lệ.");
        public static bool CanCompare(SandboxAlgorithm a, SandboxAlgorithm b) =>
            a != null && b != null && a.Id != b.Id && a.ComparisonGroup != null && a.ComparisonGroup == b.ComparisonGroup;

        public static Dictionary<string, SandboxInput> DefaultInputs()
        {
            const string linked = "8, 3, 6", collection = "10, 20, 30, 40, 50", tree = "40, 20, 60, 10, 30, 50, 70";
            const string graph = "A-B:4, A-C:2, B-D:3, B-E:1, C-E:5, C-F:4, D-E:2, E-G:5, F-G:1";
            return new Dictionary<string, SandboxInput> {
                ["array"] = new SandboxInput("8, 3, 6, 2, 5"),
                ["array-search"] = new SandboxInput("2, 3, 5, 6, 8", new Dictionary<string, string> { ["target"] = "5" }),
                ["matrix"] = new SandboxInput("8, 3, 6; 2, 5, 9"),
                ["matrix-grid"] = new SandboxInput("..#.; .#..; ....; ...."),
                ["linked"] = new SandboxInput(linked),
                ["linked-target"] = new SandboxInput(linked, new Dictionary<string, string> { ["target"] = "3" }),
                ["linked-insert"] = new SandboxInput(linked, new Dictionary<string, string> { ["value"] = "5", ["index"] = "1" }),
                ["stack"] = new SandboxInput(collection),
                ["queue"] = new SandboxInput(collection),
                ["stack-commands"] = new SandboxInput("PUSH 10, PUSH 20, PUSH 30, PUSH 40, PUSH 50, POP, POP, POP, POP, POP"),
                ["queue-commands"] = new SandboxInput("ENQUEUE 10, ENQUEUE 20, ENQUEUE 30, ENQUEUE 40, ENQUEUE 50, DEQUEUE, DEQUEUE, DEQUEUE, DEQUEUE, DEQUEUE"),
                ["tree"] = new SandboxInput(tree),
                ["bst-target"] = new SandboxInput(tree, new Dictionary<string, string> { ["target"] = "20" }),
                ["bst-insert"] = new SandboxInput(tree, new Dictionary<string, string> { ["value"] = "25" }),
                ["graph"] = new SandboxInput(graph, new Dictionary<string, string> { ["start"] = "A" }),
                ["graph-path"] = new SandboxInput(graph, new Dictionary<string, string> { ["start"] = "A", ["end"] = "G" })
            };
        }
        public static string Question(string id)
        {
            var group = Info(id).Group;
            if (MatrixExercise.TryGetAlgorithm(id, out var matrix))
                return matrix switch
                {
                    MatrixAlgorithm.Transpose => "Dự đoán các giá trị sau chuyển vị, đọc kết quả lần lượt theo hàng.",
                    MatrixAlgorithm.BreadthFirst or MatrixAlgorithm.DepthFirst => "Ghi thứ tự duyệt từ A đến đích hoặc hết ô chờ. Xét ô kề theo thứ tự trên, phải, dưới, trái.",
                    _ => "Dự đoán dãy giá trị theo thứ tự duyệt của thuật toán."
                };
            if (group == "array") return id == "linear" || id == "binary"
                ? "Dự đoán chỉ số đầu tiên tìm thấy (từ 0); không thấy nhập -1."
                : "Dự đoán mảng đầu ra sau khi sắp xếp tăng dần.";
            if (group == "stack" || group == "queue") return id switch {
                "stack-push" => "Dự đoán dãy thẻ từ đáy lên đỉnh Stack sau khi thêm hết.",
                "queue-enqueue" => "Dự đoán dãy thẻ từ Front đến Rear sau khi thêm hết.",
                "stack-peek" => "Dự đoán giá trị ở đỉnh Stack.",
                "queue-peek" => "Dự đoán giá trị ở Front của Queue.",
                _ => "Dự đoán các giá trị được lấy ra thành công theo thứ tự. Nếu không lấy được giá trị nào, nhập rỗng."
            };
            switch (id) {
                case "linked-search": return "Dự đoán chỉ số đầu tiên tìm thấy (từ 0); không thấy nhập -1.";
                case "bst-search": return "Dự đoán dãy giá trị các nút đi qua khi tìm kiếm.";
                case "tree-dfs": return "Dự đoán kết quả preorder: gốc, trái, phải.";
                case "tree-bfs": return "Dự đoán kết quả duyệt từng tầng, từ trái sang phải.";
                case "dijkstra": return "Dự đoán độ dài đường ngắn nhất đến đích; không đến được nhập ∞.";
                case "bfs": case "dfs": return "Dự đoán thứ tự thăm các đỉnh, xét đỉnh kề theo chữ cái.";
                default: return group == "tree" ? "Dự đoán inorder (trái, gốc, phải) của cây sau thao tác. Nếu cây rỗng, nhập rỗng."
                    : "Dự đoán dãy giá trị từ HEAD đến NULL sau thao tác. Nếu danh sách rỗng, nhập rỗng.";
            }
        }
        public static bool Grade(string answer, IReadOnlyList<string> expected)
        {
            if (string.IsNullOrWhiteSpace(answer)) return false;
            string normalized = answer.Trim();
            if (expected.Count == 1 && expected[0] == "rỗng")
                return normalized.Equals("rỗng", StringComparison.OrdinalIgnoreCase) ||
                    normalized.Equals("empty", StringComparison.OrdinalIgnoreCase) || normalized == "[]";
            if (expected.Count == 1 && expected[0] == "∞")
                return normalized == "∞" || normalized.Equals("infinity", StringComparison.OrdinalIgnoreCase);
            var tokens = Regex.Split(normalized.Trim('[', ']').Replace('−', '-').ToUpperInvariant(),
                @"(?:->|[\s,;→>])+").Where(s => s.Length > 0).ToArray();
            return tokens.Length == expected.Count && tokens.Select((t, i) => int.TryParse(expected[i], out int n)
                ? int.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) && n == v
                : t == expected[i].ToUpperInvariant()).All(b => b);
        }
        public static int[] ParseNumbers(string text, int minimum = 1)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Hãy nhập dữ liệu đầu vào.");
            if (!Regex.IsMatch(text.Trim(), @"^-?\d+(?:(?:\s*,\s*|\s+)-?\d+)*$")) throw new ArgumentException("Nhập các số nguyên, cách nhau bằng dấu phẩy hoặc khoảng trắng.");
            var result = Regex.Split(text.Trim(), @"[\s,]+").Select(Integer).ToArray();
            if (result.Length < minimum || result.Length > 8) throw new ArgumentException($"Dùng từ {minimum} đến 8 phần tử.");
            return result;
        }
        private static int Integer(string value)
        {
            if (!Regex.IsMatch(value.Trim(), @"^-?\d+$") || !int.TryParse(value, out int n) || n < -99 || n > 99)
                throw new ArgumentException("Mỗi số phải là số nguyên từ -99 đến 99.");
            return n;
        }
        private static SandboxInput ParseInput(string text, params string[] allowed)
        {
            var parts = text.Split(';'); var options = new Dictionary<string, string>();
            foreach (var field in parts.Skip(1)) {
                var match = Regex.Match(field.Trim(), @"^(\w+)\s*=\s*(.+)$");
                if (!match.Success || !allowed.Contains(match.Groups[1].Value) || options.ContainsKey(match.Groups[1].Value))
                    throw new ArgumentException("Tham số hợp lệ: " + string.Join(", ", allowed) + "; mỗi tham số một lần.");
                options.Add(match.Groups[1].Value, match.Groups[2].Value.Trim());
            }
            return new SandboxInput(parts[0].Trim(), options);
        }
        private static int Option(IReadOnlyDictionary<string, string> options, string key, int fallback) => options.TryGetValue(key, out var s) ? Integer(s) : fallback;
        public static IReadOnlyList<SandboxFrame> Create(string id, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Hãy nhập dữ liệu đầu vào.");
            var info = Info(id);
            var input = info.InputKey == "array-search" ? ParseInput(text, "target") : info.Group switch {
                "linked" => ParseInput(text, "target", "value", "index"),
                "tree" => ParseInput(text, "target", "value"),
                "graph" => ParseInput(text, "nodes", "start", "end"),
                _ => new SandboxInput(text)
            };
            return Create(info, input);
        }

        public static IReadOnlyList<SandboxFrame> Create(string id, SandboxInput input) => Create(Info(id), input);

        public static (IReadOnlyList<SandboxFrame> Left, IReadOnlyList<SandboxFrame> Right) CreateComparison(string leftId, string rightId, SandboxInput input)
        {
            var left = Info(leftId);
            var right = Info(rightId);
            if (!CanCompare(left, right)) throw new ArgumentException("Hãy chọn hai thuật toán khác nhau giải cùng bài toán.");
            if (left.InputKey == "array-search" && !IsAscending(ParseNumbers(input.Data, 2)))
                throw new ArgumentException("Hãy nhập mảng đã sắp xếp tăng dần để so sánh tìm kiếm.");
            return (Create(left, input), Create(right, input));
        }

        private static bool IsAscending(int[] values)
        {
            for (int i = 1; i < values.Length; i++)
                if (values[i - 1] > values[i]) return false;
            return true;
        }

        private static IReadOnlyList<SandboxFrame> Create(SandboxAlgorithm info, SandboxInput input)
        {
            if (info.Group != "graph" && string.IsNullOrWhiteSpace(input.Data)) throw new ArgumentException("Hãy nhập dữ liệu đầu vào.");
            bool matrix = MatrixExercise.TryGetAlgorithm(info.Id, out var algorithm);
            var trace = new Trace(matrix ? "matrix" : info.Group);
            switch (trace.Kind) {
                case "array":
                    var values = ParseNumbers(input.Data, 2);
                    if (info.InputKey == "array-search")
                    {
                        if (!input.Options.TryGetValue("target", out var target) || string.IsNullOrWhiteSpace(target))
                            throw new ArgumentException("Hãy nhập giá trị cần tìm.");
                        SearchTrace(info.Id, values, Integer(target), trace);
                    }
                    else SortTrace(info.Id, values, trace);
                    break;
                case "matrix": MatrixTrace(algorithm, input.Data, trace); break;
                case "linked": LinkedTrace(info.Id, input, trace); break;
                case "stack": case "queue": CollectionTrace(info.Id, input.Data, trace); break;
                case "tree": TreeTrace(info.Id, input, trace); break;
                case "graph": GraphTrace(info.Id, input, trace); break;
            }
            var last = trace.Frames[^1];
            trace.Finish(info.Id switch
            {
                "bubble" or "selection" or "insertion" or "merge" or "quick" => "Dãy đã được xếp từ bé đến lớn.",
                "matrix" or "matrix-spiral" => "Đã đọc hết các ô trong ma trận.",
                "matrix-transpose" => "Đã chuyển vị xong. Hàng và cột đã đổi vai trò.",
                "matrix-bfs" or "matrix-dfs" => last.Matrix.Path.Count > 0
                    ? "Đường xanh đậm nối ô xuất phát với ô đích."
                    : "Đã duyệt hết các ô đi được từ A.",
                "linked-traversal" => "Đã đi hết danh sách, từ HEAD đến NULL.",
                "tree-bfs" or "tree-dfs" => "Đã thăm hết các nút trong cây.",
                "bfs" => "Hàng đợi đã trống. Đã thăm hết các đỉnh có thể đến.",
                "stack" or "queue" => "Đã thực hiện hết các lệnh.",
                _ => last.Title
            });
            return trace.Frames.AsReadOnly();
        }
        private sealed class Trace
        {
            internal readonly string Kind;
            internal readonly List<SandboxFrame> Frames = new List<SandboxFrame>();
            internal int Comparisons, Accesses, Peak, Operations;
            internal int NodeVisits, LinkUpdates, CommandsProcessed, PeakWaiting, DistanceUpdates;
            internal int? SearchIndex;
            internal string LastCollectionValue;
            internal string Context = "", Auxiliary = "";
            internal string[] Output = Array.Empty<string>();
            internal Trace(string kind) { Kind = kind; }
            internal void Account(int reads, int writes = 0, int slots = 0) { Accesses += reads + writes; Peak = Math.Max(Peak, slots); }
            internal void Add(string title, int[] values, int[] ids = null, int[] active = null, SandboxNode[] nodes = null, SandboxEdge[] edges = null)
            {
                Frames.Add(new SandboxFrame { Title = title, Kind = Kind, Context = Context, Auxiliary = Auxiliary,
                    Values = (int[])values.Clone(), Ids = ids == null ? Enumerable.Range(0, values.Length).ToArray() : (int[])ids.Clone(),
                    Active = active == null ? Array.Empty<int>() : (int[])active.Clone(), Nodes = nodes ?? Array.Empty<SandboxNode>(),
                    Edges = edges ?? Array.Empty<SandboxEdge>(), Comparisons = Comparisons, Operations = Operations,
                    DataAccesses = Accesses, PeakAuxiliarySlots = Peak, NodeVisits = NodeVisits,
                    LinkUpdates = LinkUpdates, CommandsProcessed = CommandsProcessed, PeakWaiting = PeakWaiting,
                    DistanceUpdates = DistanceUpdates, SearchIndex = SearchIndex, LastCollectionValue = LastCollectionValue });
            }
            internal void Finish(string title) {
                if (Output.Length == 0) Output = new[] { "rỗng" };
                var last = Frames[Frames.Count - 1];
                Add(title, last.Values, last.Ids, nodes: last.Nodes.Select(n => n.Copy()).ToArray(), edges: last.Edges);
                var final = Frames[Frames.Count - 1]; final.Done = true; final.Output = (string[])Output.Clone();
                final.Matrix = last.Matrix;
                final.Sort = last.Sort?.Finish();
                final.Capacity = last.Capacity;
                final.SupplyCards = last.SupplyCards;
                final.SupplyStart = last.SupplyStart;
                final.RemovedCards = (string[])last.RemovedCards.Clone();
                final.PeekValue = last.PeekValue;
            }
        }
    }
}

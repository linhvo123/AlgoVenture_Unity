using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public sealed class SandboxAlgorithm
    {
        public readonly string Id, Name, Group, Complexity, InputKey;
        public SandboxAlgorithm(string id, string name, string group, string complexity, string inputKey = null)
        { Id = id; Name = name; Group = group; Complexity = complexity; InputKey = inputKey ?? group; }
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

    // Each frame owns its data, so seeking never mutates a previous state or its counters.
    public sealed class SandboxFrame
    {
        public string Title, Context, Auxiliary, Kind, PeekValue;
        public string CollectionAction, EdgeOrigin, EdgeDestination;
        public int[] Values, Ids;
        public int[] Active = Array.Empty<int>();
        public SandboxNode[] Nodes = Array.Empty<SandboxNode>();
        public SandboxEdge[] Edges = Array.Empty<SandboxEdge>();
        public SandboxMatrixFrame Matrix;
        public IReadOnlyList<string> SupplyCards = Array.Empty<string>();
        public string[] RemovedCards = Array.Empty<string>();
        public int SupplyStart;
        public string[] Output = Array.Empty<string>();
        public int Comparisons, DataAccesses, PeakAuxiliarySlots, Operations, Capacity;
        public bool Done;
    }

    public static partial class SandboxModel
    {
        public static readonly string[] Groups = { "array", "linked", "stack", "queue", "tree", "graph" };
        public static readonly string[] GroupNames = { "Array", "Linked List", "Stack", "Queue", "Tree / BST", "Graph" };
        public static readonly IReadOnlyList<SandboxAlgorithm> Algorithms = Array.AsReadOnly(new[] {
            A("bubble", "Bubble Sort", "array", "O(n²)"), A("selection", "Selection Sort", "array", "O(n²)"),
            A("insertion", "Insertion Sort", "array", "O(n²)"), A("merge", "Merge Sort", "array", "O(n log n)"),
            A("quick", "Quick Sort", "array", "O(n²)"), A("linear", "Linear Search", "array", "O(n)"), A("binary", "Binary Search", "array", "O(log n)"),
            A("matrix", "Matrix · Row-by-row Traversal", "array", "O(m × n)", "matrix"),
            A("matrix-transpose", "Matrix · Transpose", "array", "O(m × n)", "matrix"),
            A("matrix-spiral", "Matrix · Spiral Traversal", "array", "O(m × n)", "matrix"),
            A("matrix-bfs", "Matrix · Grid BFS", "array", "O(m × n)", "matrix-grid"),
            A("matrix-dfs", "Matrix · Grid DFS", "array", "O(m × n)", "matrix-grid"),
            A("linked-list", "Linked List Construction", "linked", "O(n)"), A("linked-traversal", "Linked List Traversal", "linked", "O(n)"),
            A("linked-search", "Linked List Search", "linked", "O(n)"), A("linked-insertion", "Linked List Insertion", "linked", "O(n)"),
            A("linked-deletion", "Linked List Deletion", "linked", "O(n)"), A("linked-reversal", "Linked List Reversal", "linked", "O(n)"),
            A("stack-push", "Stack Push", "stack", "O(1)"), A("stack-pop", "Stack Pop", "stack", "O(1)"), A("stack-peek", "Stack Peek", "stack", "O(1)"),
            A("stack", "Stack (command sequence)", "stack", "O(1)"),
            A("queue-enqueue", "Queue Enqueue", "queue", "O(1)"), A("queue-dequeue", "Queue Dequeue", "queue", "O(1)"), A("queue-peek", "Queue Peek", "queue", "O(1)"),
            A("queue", "Queue (command sequence)", "queue", "O(1)"),
            A("tree-basics", "Tree Basics", "tree", "O(n)"), A("tree-dfs", "Tree DFS", "tree", "O(n)"), A("tree-bfs", "Tree BFS", "tree", "O(n)"),
            A("bst-search", "BST Search", "tree", "O(n)"), A("bst-insert", "BST Insertion", "tree", "O(n)"), A("bst-delete", "BST Deletion", "tree", "O(n)"),
            A("graph-basics", "Graph Basics", "graph", "O(V + E)"), A("bfs", "BFS", "graph", "O(V + E)"),
            A("dfs", "DFS", "graph", "O(V + E)"), A("dijkstra", "Dijkstra", "graph", "O(V²)") });
        private static SandboxAlgorithm A(string id, string name, string group, string complexity, string inputKey = null) =>
            new SandboxAlgorithm(id, name, group, complexity, inputKey);
        public static SandboxAlgorithm Info(string id) => Algorithms.FirstOrDefault(a => a.Id == id) ?? throw new ArgumentException("Thuật toán không hợp lệ.");
        public static Dictionary<string, string> DefaultInputs() => new Dictionary<string, string> {
            ["array"] = "8, 3, 6, 2, 5", ["matrix"] = "8, 3, 6; 2, 5, 9", ["matrix-grid"] = "..#.; .#..; ....; ....",
            ["linked"] = "8, 3, 6; target=3; value=5; index=1",
            ["stack"] = "10, 20, 30, 40, 50", ["queue"] = "10, 20, 30, 40, 50",
            ["tree"] = "40, 20, 60, 10, 30, 50, 70; target=20; value=25",
            ["graph"] = "A-B:4, A-C:2, B-D:3, B-E:1, C-E:5, C-F:4, D-E:2, E-G:5, F-G:1; start=A; end=G" };
        public static string Help(string group)
        {
            switch (group) {
                case "array": return "2–8 số nguyên từ -99 đến 99, cách nhau bằng dấu phẩy. Search tìm giá trị cuối đầu vào; Binary Search xếp tăng trước khi tìm.";
                case "matrix": return "Tối đa 4 hàng và 4 cột. Các hàng phải cùng số cột. Nhập số nguyên từ -99 đến 99, ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng.";
                case "matrix-grid": return "Tối đa 4 hàng và 4 cột. Dùng . cho ô đi được và # cho ô chắn. Ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng. Góc đầu và góc cuối phải đi được.";
                case "linked": return "1–8 số; target=số tìm/xóa; value=số chèn; index=vị trí chèn từ 0. Chèn cần tối đa 7 nút.";
                case "stack": return "Nhập 1–8 số. Chọn Stack (command sequence) để nhập PUSH số, POP, PEEK (tối đa 16 lệnh).";
                case "queue": return "Nhập 1–8 số. Chọn Queue (command sequence) để nhập ENQUEUE số, DEQUEUE, FRONT (tối đa 16 lệnh).";
                case "tree": return "1–8 số khác nhau; target=số tìm/xóa; value=số thêm. Cây thường theo tầng; BST theo thứ tự chèn.";
                default: return "A-B:4 vô hướng hoặc A>B:4 có hướng; nodes=A,B,C; start=A; end=C. 2–8 đỉnh, ≤16 cạnh, trọng số 0–99.";
            }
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
            if (group == "array") return id == "linear" || id == "binary" ? "Dự đoán chỉ số tìm thấy (từ 0). Binary Search dùng mảng đã xếp tăng." : "Dự đoán mảng đầu ra sau khi sắp xếp tăng dần.";
            if (group == "stack" || group == "queue") return id switch {
                "stack-push" => "Dự đoán dãy thẻ từ đáy lên đỉnh Stack sau khi thêm hết.",
                "queue-enqueue" => "Dự đoán dãy thẻ từ Front đến Rear sau khi thêm hết.",
                "stack-peek" => "Dự đoán giá trị ở đỉnh Stack.",
                "queue-peek" => "Dự đoán giá trị ở Front của Queue.",
                _ => "Dự đoán các giá trị được lấy ra thành công theo thứ tự. Nếu khay rỗng, nhập rỗng."
            };
            switch (id) {
                case "linked-search": return "Dự đoán chỉ số đầu tiên tìm thấy (từ 0); không thấy nhập -1.";
                case "bst-search": return "Dự đoán dãy giá trị các nút đi qua khi tìm kiếm.";
                case "tree-dfs": return "Dự đoán kết quả preorder: gốc, trái, phải.";
                case "tree-bfs": return "Dự đoán kết quả duyệt từng tầng, từ trái sang phải.";
                case "dijkstra": return "Dự đoán độ dài đường ngắn nhất đến đích; không đến được nhập ∞.";
                case "graph-basics": return "Dự đoán các đỉnh kề đi ra từ đỉnh bắt đầu, theo thứ tự chữ cái.";
                case "bfs": case "dfs": return "Dự đoán thứ tự thăm các đỉnh, xét đỉnh kề theo chữ cái.";
                default: return group == "tree" ? "Dự đoán inorder (trái, gốc, phải) của cây sau thao tác." : "Dự đoán dãy giá trị từ HEAD đến NULL sau thao tác; rỗng thì nhập rỗng.";
            }
        }
        public static bool Grade(string answer, IReadOnlyList<string> expected)
        {
            if (string.IsNullOrWhiteSpace(answer)) return false;
            var tokens = Regex.Split(answer.Trim().ToUpperInvariant(), @"[\s,;→>]+").Where(s => s.Length > 0).ToArray();
            return tokens.Length == expected.Count && tokens.Select((t, i) => int.TryParse(expected[i], out int n)
                ? int.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) && n == v
                : t == expected[i].ToUpperInvariant()).All(b => b);
        }
        public static int[] ParseNumbers(string text, int minimum = 1)
        {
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
        private static (string Data, Dictionary<string, string> Options) Parts(string text, params string[] allowed)
        {
            var parts = text.Split(';'); var options = new Dictionary<string, string>();
            foreach (var field in parts.Skip(1)) {
                var match = Regex.Match(field.Trim(), @"^(\w+)\s*=\s*(.+)$");
                if (!match.Success || !allowed.Contains(match.Groups[1].Value) || options.ContainsKey(match.Groups[1].Value))
                    throw new ArgumentException("Tham số hợp lệ: " + string.Join(", ", allowed) + "; mỗi tham số một lần.");
                options.Add(match.Groups[1].Value, match.Groups[2].Value.Trim());
            }
            return (parts[0].Trim(), options);
        }
        private static int Option(Dictionary<string, string> options, string key, int fallback) => options.TryGetValue(key, out var s) ? Integer(s) : fallback;
        public static IReadOnlyList<SandboxFrame> Create(string id, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Hãy nhập dữ liệu đầu vào.");
            var info = Info(id);
            bool matrix = MatrixExercise.TryGetAlgorithm(id, out var algorithm);
            var trace = new Trace(matrix ? "matrix" : info.Group);
            switch (trace.Kind) {
                case "array": SortTrace(id, ParseNumbers(text, 2), trace); break;
                case "matrix": MatrixTrace(algorithm, text, trace); break;
                case "linked": LinkedTrace(id, text, trace); break;
                case "stack": case "queue": CollectionTrace(id, text, trace); break;
                case "tree": TreeTrace(id, text, trace); break;
                case "graph": GraphTrace(id, text, trace); break;
            }
            trace.Finish(); return trace.Frames.AsReadOnly();
        }
        private sealed class Trace
        {
            internal readonly string Kind;
            internal readonly List<SandboxFrame> Frames = new List<SandboxFrame>();
            internal int Comparisons, Accesses, Peak, Operations;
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
                    DataAccesses = Accesses, PeakAuxiliarySlots = Peak });
            }
            internal void Finish() {
                if (Output.Length == 0) Output = new[] { "rỗng" };
                var last = Frames[Frames.Count - 1];
                Add("Hoàn tất", last.Values, last.Ids, nodes: last.Nodes.Select(n => n.Copy()).ToArray(), edges: last.Edges);
                var final = Frames[Frames.Count - 1]; final.Done = true; final.Output = (string[])Output.Clone();
                final.Matrix = last.Matrix;
                final.Capacity = last.Capacity;
                final.SupplyCards = last.SupplyCards;
                final.SupplyStart = last.SupplyStart;
                final.RemovedCards = (string[])last.RemovedCards.Clone();
                final.PeekValue = last.PeekValue;
            }
        }
    }
}

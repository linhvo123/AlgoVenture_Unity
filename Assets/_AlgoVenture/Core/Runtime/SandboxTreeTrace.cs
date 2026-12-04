using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public static partial class SandboxModel
    {
        private sealed class TreeNode
        {
            internal int Id, Value;
            internal TreeNode Left, Right;
            internal TreeNode(int id, int value) { Id = id; Value = value; }
        }
        private static void TreeTrace(string id, SandboxInput source, Trace t)
        {
            var input = ParseNumbers(source.Data);
            if (input.Distinct().Count() != input.Length) throw new ArgumentException("Các giá trị trong cây phải khác nhau.");
            int target = id is "bst-search" or "bst-delete" ? Option(source.Options, "target", input.Last()) : 0;
            int value = id == "bst-insert" ? Option(source.Options, "value", 0) : 0;
            if (id == "bst-insert" && (input.Length == 8 || input.Contains(value))) throw new ArgumentException("Thêm BST cần tối đa 7 nút và value chưa có trong cây.");
            bool ordinary = !id.StartsWith("bst-", StringComparison.Ordinal);
            TreeNode root = null; int next = 0;
            TreeNode Insert(TreeNode node, int v) {
                if (node == null) return new TreeNode(next++, v);
                if (v < node.Value) node.Left = Insert(node.Left, v); else node.Right = Insert(node.Right, v);
                return node;
            }
            if (ordinary) {
                var nodes = input.Select(v => new TreeNode(next++, v)).ToArray(); root = nodes[0];
                for (int i = 0; i < nodes.Length; i++) { if (i * 2 + 1 < nodes.Length) nodes[i].Left = nodes[i * 2 + 1]; if (i * 2 + 2 < nodes.Length) nodes[i].Right = nodes[i * 2 + 2]; }
            } else foreach (int v in input) root = Insert(root, v);
            t.Context = (ordinary ? "Cây theo thứ tự tầng: " : "BST theo thứ tự chèn: ") + string.Join(", ", input) + ". " +
                (id == "bst-insert" ? $"Thêm {value}." : id == "bst-search" || id == "bst-delete" ? $"{(id == "bst-search" ? "Tìm" : "Xóa")} {target}." : "");
            var visited = new HashSet<int>();
            int levelDepth = 0;
            for (int size = input.Length; size > 1; size /= 2) levelDepth++;
            void Push(string title, TreeNode active = null) {
                var inorder = new List<TreeNode>();
                void Collect(TreeNode n) { if (n == null) return; Collect(n.Left); inorder.Add(n); Collect(n.Right); }
                Collect(root); int depthMax = 0;
                void Depth(TreeNode n, int d) { if (n == null) return; depthMax = Math.Max(depthMax, d); Depth(n.Left, d + 1); Depth(n.Right, d + 1); }
                Depth(root, 0); var nodes = new List<SandboxNode>(); var edges = new List<SandboxEdge>();
                void Layout(TreeNode n, int d, int slot) {
                    if (n == null) return;
                    nodes.Add(new SandboxNode { Id = n.Id.ToString(), Label = n.Value.ToString(),
                        X = ordinary ? (slot + .5f) / (1 << d) : (inorder.IndexOf(n) + .5f) / Math.Max(1, inorder.Count),
                        Y = .14f + .72f * d / Math.Max(1, ordinary ? levelDepth : depthMax), Active = n == active, Visited = visited.Contains(n.Id) });
                    if (n.Left != null) {
                        edges.Add(new SandboxEdge(n.Id.ToString(), n.Left.Id.ToString()));
                        Layout(n.Left, d + 1, slot * 2);
                    }
                    if (n.Right != null) {
                        edges.Add(new SandboxEdge(n.Id.ToString(), n.Right.Id.ToString()));
                        Layout(n.Right, d + 1, slot * 2 + 1);
                    }
                }
                Layout(root, 0, 0); t.Add(title, inorder.Select(n => n.Value).ToArray(), nodes: nodes.ToArray(), edges: edges.ToArray());
            }
            Push(id switch
            {
                "tree-dfs" => "Bắt đầu ở gốc. Thăm nút trước, rồi duyệt nhánh trái và nhánh phải.",
                "tree-bfs" => "Bắt đầu ở gốc, rồi duyệt từng tầng từ trái sang phải.",
                "bst-search" => $"Bắt đầu từ gốc để tìm {target}.",
                "bst-insert" => $"Từ gốc, tìm một nhánh trống để chèn {value}.",
                _ => $"Tìm nút chứa {target} trước khi xóa."
            });
            if (!ordinary) {
                var n = root; var path = new List<string>(); int sought = id == "bst-insert" ? value : target;
                while (n != null) {
                    visited.Add(n.Id); path.Add(n.Value.ToString()); t.Comparisons++; t.Operations++; t.Account(n.Value == sought ? 1 : 2, 0, 2);
                    Push(sought == n.Value ? $"Nút này chứa đúng giá trị đang tìm là {sought}."
                        : sought < n.Value ? $"{sought} nhỏ hơn {n.Value}, nên rẽ trái."
                        : $"{sought} lớn hơn {n.Value}, nên rẽ phải.", n);
                    if (n.Value == sought) break;
                    n = sought < n.Value ? n.Left : n.Right;
                }
                if (id == "bst-search") { t.Output = path.ToArray(); Push(n == null ? $"Gặp nhánh trống mà chưa thấy {sought}." : $"Đã tìm thấy {sought} trong cây."); }
                if (id == "bst-insert") { root = Insert(root, value); t.Operations++; t.Account(0, 2, 2); Push($"Nút {value} được gắn vào nhánh trống vừa tìm được."); }
                if (id == "bst-delete") {
                    TreeNode Delete(TreeNode node, int v) {
                        if (node == null) return null;
                        if (v < node.Value) node.Left = Delete(node.Left, v);
                        else if (v > node.Value) node.Right = Delete(node.Right, v);
                        else {
                            if (node.Left == null) return node.Right;
                            if (node.Right == null) return node.Left;
                            var successor = node.Right; t.Account(1, 0, 3);
                            while (successor.Left != null) { successor = successor.Left; t.Account(1, 0, 3); }
                            Push($"Số nhỏ nhất ở nhánh phải là {successor.Value}. Dùng nó để thay {v}.", successor);
                            node.Value = successor.Value; node.Right = Delete(node.Right, successor.Value); t.Account(1, 2, 3);
                        }
                        return node;
                    }
                    string title = $"Không có {target} để xóa. Cây giữ nguyên.";
                    if (n != null)
                    {
                        title = (n.Left, n.Right) switch
                        {
                            (null, null) => $"Bỏ nút lá {target} khỏi cây.",
                            (null, var child) => $"Xóa {target} và đưa nút con {child.Value} lên thay.",
                            (var child, null) => $"Xóa {target} và đưa nút con {child.Value} lên thay.",
                            _ => $"Đã thay {target} bằng giá trị kế tiếp rồi xóa nút bị trùng."
                        };
                        t.Operations++;
                        if (n.Left == null || n.Right == null) t.Account(1, 1, 2);
                        root = Delete(root, target);
                    }
                    Push(title);
                }
            } else {
                var order = new List<string>();
                void Visit(TreeNode n, int depth) {
                    if (n == null) return;
                    t.PeakWaiting = Math.Max(t.PeakWaiting, depth);
                    visited.Add(n.Id); order.Add(n.Value.ToString()); t.Operations++; t.Account(3, 0, depth);
                    t.Auxiliary = "Đã thăm: " + string.Join(" → ", order);
                    Push(n.Left == null && n.Right == null ? $"Thăm nút lá {n.Value} rồi quay lui."
                        : $"Thăm {n.Value} trước khi đi xuống các nút con.", n);
                    Visit(n.Left, depth + 1); Visit(n.Right, depth + 1);
                }
                if (id == "tree-dfs") Visit(root, 1);
                else {
                    var queue = new Queue<TreeNode>(); queue.Enqueue(root);
                    t.PeakWaiting = queue.Count;
                    while (queue.Count > 0) {
                        var n = queue.Dequeue(); if (n.Left != null) queue.Enqueue(n.Left); if (n.Right != null) queue.Enqueue(n.Right);
                        t.PeakWaiting = Math.Max(t.PeakWaiting, queue.Count);
                        visited.Add(n.Id); order.Add(n.Value.ToString()); t.Operations++; t.Account(4, (n.Left != null ? 1 : 0) + (n.Right != null ? 1 : 0), queue.Count + 1);
                        t.Auxiliary = "Hàng đợi: " + string.Join(" → ", queue.Select(q => q.Value));
                        Push(n.Left == null && n.Right == null ? $"Lấy nút lá {n.Value} ra thăm."
                            : $"Thăm {n.Value}, rồi đưa các nút con vào cuối hàng đợi.", n);
                    }
                }
                t.Output = order.ToArray();
            }
            if (id != "bst-search" && id != "tree-dfs" && id != "tree-bfs") {
                var result = new List<string>(); void Inorder(TreeNode n) { if (n == null) return; Inorder(n.Left); result.Add(n.Value.ToString()); Inorder(n.Right); }
                Inorder(root); t.Output = result.ToArray();
            }
        }
    }
}

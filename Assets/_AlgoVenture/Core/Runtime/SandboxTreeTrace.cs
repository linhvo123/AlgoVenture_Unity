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
        private static void TreeTrace(string id, string text, Trace t)
        {
            var (data, options) = Parts(text, "target", "value"); var input = ParseNumbers(data);
            if (input.Distinct().Count() != input.Length) throw new ArgumentException("Các giá trị trong cây phải khác nhau.");
            int target = Option(options, "target", input.Last()), value = Option(options, "value", 0);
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
            if (id == "tree-basics") {
                root = null; var nodes = new List<TreeNode>();
                Push("Bắt đầu cây rỗng.");
                foreach (int v in input) {
                    var n = new TreeNode(nodes.Count, v); int index = nodes.Count; nodes.Add(n);
                    if (index == 0) root = n; else if (index % 2 == 1) nodes[(index - 1) / 2].Left = n; else nodes[(index - 1) / 2].Right = n;
                    t.Operations++; t.Account(0, 1); Push($"Đặt {v} " + (index == 0 ? "ở gốc." : "vào cây."), n);
                }
            } else {
                Push("Cây đầu vào.");
                if (!ordinary) {
                    var n = root; var path = new List<string>(); int sought = id == "bst-insert" ? value : target;
                    while (n != null) {
                        visited.Add(n.Id); path.Add(n.Value.ToString()); t.Comparisons++; t.Operations++; t.Account(n.Value == sought ? 1 : 2, 0, 2);
                        Push($"So sánh {sought} với {n.Value}.", n);
                        if (n.Value == sought) break;
                        n = sought < n.Value ? n.Left : n.Right;
                    }
                    if (id == "bst-search") { t.Output = path.ToArray(); Push(n == null ? "Gặp nhánh rỗng: không tìm thấy." : $"Tìm thấy {sought}."); }
                    if (id == "bst-insert") { root = Insert(root, value); t.Operations++; t.Account(0, 2, 2); Push($"Thêm {value} vào nhánh trống."); }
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
                                Push($"Successor là {successor.Value}.", successor);
                                node.Value = successor.Value; node.Right = Delete(node.Right, successor.Value); t.Account(1, 2, 3);
                            }
                            return node;
                        }
                        if (n != null) { t.Operations++; if (n.Left == null || n.Right == null) t.Account(1, 1, 2); root = Delete(root, target); }
                        Push(n == null ? "Không có giá trị cần xóa; giữ nguyên cây." : $"Đã xóa {target} và nối lại cây.");
                    }
                } else {
                    var order = new List<string>();
                    void Visit(TreeNode n, int depth) {
                        if (n == null) return;
                        visited.Add(n.Id); order.Add(n.Value.ToString()); t.Operations++; t.Account(3, 0, depth);
                        t.Auxiliary = "Đã thăm: " + string.Join(" → ", order); Push($"Thăm {n.Value}.", n); Visit(n.Left, depth + 1); Visit(n.Right, depth + 1);
                    }
                    if (id == "tree-dfs") Visit(root, 1);
                    else {
                        var queue = new Queue<TreeNode>(); queue.Enqueue(root);
                        while (queue.Count > 0) {
                            var n = queue.Dequeue(); if (n.Left != null) queue.Enqueue(n.Left); if (n.Right != null) queue.Enqueue(n.Right);
                            visited.Add(n.Id); order.Add(n.Value.ToString()); t.Operations++; t.Account(4, (n.Left != null ? 1 : 0) + (n.Right != null ? 1 : 0), queue.Count + 1);
                            t.Auxiliary = "Hàng đợi: " + string.Join(" → ", queue.Select(q => q.Value)); Push($"Thăm {n.Value}.", n);
                        }
                    }
                    t.Output = order.ToArray();
                }
            }
            if (id != "bst-search" && id != "tree-dfs" && id != "tree-bfs") {
                var result = new List<string>(); void Inorder(TreeNode n) { if (n == null) return; Inorder(n.Left); result.Add(n.Value.ToString()); Inorder(n.Right); }
                Inorder(root); t.Output = result.ToArray();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public static partial class SandboxModel
    {
        private static void GraphTrace(string id, string text, Trace t)
        {
            var (data, options) = Parts(text, "nodes", "start", "end");
            var names = options.TryGetValue("nodes", out var list) ? Regex.Split(list.Trim().ToUpperInvariant(), @"[,\s]+").ToList() : new List<string>();
            if (names.Any(n => !Regex.IsMatch(n, "^[A-Z]$")) || names.Distinct().Count() != names.Count) throw new ArgumentException("Tên đỉnh là một chữ cái A–Z, không trùng nhau.");
            var edges = new List<(string From, string To, int Weight)>(); bool? directed = null;
            foreach (var raw in data.Length == 0 ? Array.Empty<string>() : data.Split(',')) {
                var m = Regex.Match(raw.Trim().ToUpperInvariant(), @"^([A-Z])\s*(->|>|-)\s*([A-Z])(?:\s*:\s*(\d+))?$");
                if (!m.Success) throw new ArgumentException("Cạnh có dạng A-B:4 hoặc A>B:4, ngăn cách bằng dấu phẩy.");
                string from = m.Groups[1].Value, to = m.Groups[3].Value; bool d = m.Groups[2].Value != "-";
                if (directed.HasValue && directed != d) throw new ArgumentException("Dùng cùng một kiểu cạnh: vô hướng (-) hoặc có hướng (>).");
                directed = d;
                if (from == to || m.Groups[4].Success && (!int.TryParse(m.Groups[4].Value, out int w) || w > 99)) throw new ArgumentException("Không dùng self-loop; trọng số từ 0 đến 99.");
                if (edges.Any(e => e.From == from && e.To == to || !d && e.From == to && e.To == from)) throw new ArgumentException("Không nhập cạnh trùng.");
                edges.Add((from, to, m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 1));
                if (!names.Contains(from)) names.Add(from); if (!names.Contains(to)) names.Add(to);
            }
            if (names.Count < 2 || names.Count > 8 || edges.Count > 16) throw new ArgumentException("Dùng 2–8 đỉnh và tối đa 16 cạnh.");
            string start = options.TryGetValue("start", out var s) ? s.ToUpperInvariant() : names[0], end = options.TryGetValue("end", out var e1) ? e1.ToUpperInvariant() : names.Last();
            if (!names.Contains(start) || !names.Contains(end)) throw new ArgumentException("Điểm đầu/cuối phải nằm trong các đỉnh đã nhập.");
            var adjacent = names.ToDictionary(n => n, n => edges.Where(e => e.From == n || directed != true && e.To == n)
                .Select(e => (Name: e.From == n ? e.To : e.From, e.Weight)).OrderBy(e => e.Name, StringComparer.Ordinal).ToList());
            var visited = new List<string>(); var distance = names.ToDictionary(n => n, n => n == start ? 0 : int.MaxValue);
            var sceneEdges = edges.Select(e => new SandboxEdge(e.From, e.To, directed == true, e.Weight.ToString())).ToArray();
            t.Context = (directed == true ? "Có hướng" : "Vô hướng") + $"; bắt đầu {start}" + (id == "dijkstra" ? $", đích {end}." : ". Xét đỉnh kề theo chữ cái.");
            void Push(string title, string active = null, string from = null) {
                var nodes = names.Select((n, i) => new SandboxNode { Id = n, Label = n, Active = n == active, Visited = visited.Contains(n),
                    X = .5f + .4f * (float)Math.Cos(-Math.PI / 2 + 2 * Math.PI * i / names.Count),
                    Y = .5f + .38f * (float)Math.Sin(-Math.PI / 2 + 2 * Math.PI * i / names.Count),
                    Annotation = id == "dijkstra" ? distance[n] == int.MaxValue ? "∞" : distance[n].ToString() : null }).ToArray();
                t.Add(title, Array.Empty<int>(), nodes: nodes, edges: sceneEdges);
                if (from != null) {
                    t.Frames.Last().EdgeOrigin = from;
                    t.Frames.Last().EdgeDestination = active;
                }
            }
            if (id == "dijkstra") t.Account(0, 3 * names.Count, 3 * names.Count);
            if (id == "bfs") t.Account(0, names.Count + 2, names.Count + 1);
            if (id == "dfs") t.Account(0, names.Count, names.Count);
            Push("Đồ thị đầu vào.");
            if (id == "graph-basics") {
                foreach (string n in names) { t.Operations++; t.Account(1 + adjacent[n].Count); Push($"Đỉnh {n}: đỉnh kề " + string.Join(", ", adjacent[n].Select(v => v.Name)), n); }
                t.Output = adjacent[start].Select(v => v.Name).ToArray();
            } else if (id == "dijkstra") {
                var remaining = new HashSet<string>(names);
                while (remaining.Count > 0) {
                    string current = null; int best = int.MaxValue;
                    foreach (string candidateNode in remaining) {
                        int value = distance[candidateNode];
                        if (current == null || value < best || value == best && string.CompareOrdinal(candidateNode, current) < 0) {
                            current = candidateNode; best = value;
                        }
                    }
                    t.Account(remaining.Count); t.Comparisons += Math.Max(0, remaining.Count - 1);
                    if (distance[current] == int.MaxValue) break;
                    remaining.Remove(current); visited.Add(current); t.Operations++; t.Account(0, 1); Push($"Chốt {current} với khoảng cách {distance[current]}.", current);
                    if (current == end) break;
                    foreach (var neighbor in adjacent[current]) {
                        t.Account(1); if (!remaining.Contains(neighbor.Name)) continue;
                        int candidate = distance[current] + neighbor.Weight; bool improve = candidate < distance[neighbor.Name];
                        t.Account(3, improve ? 2 : 0); t.Comparisons++; t.Operations++;
                        if (improve) distance[neighbor.Name] = candidate;
                        Push($"{current} → {neighbor.Name}: " + (improve ? $"cập nhật thành {candidate}." : "giữ khoảng cách cũ."), neighbor.Name, current);
                    }
                }
                t.Output = new[] { distance[end] == int.MaxValue ? "∞" : distance[end].ToString() }; Push($"Khoảng cách đến {end}: {t.Output[0]}.");
            } else if (id == "bfs") {
                var queue = new Queue<string>(); queue.Enqueue(start); var discovered = new HashSet<string> { start };
                while (queue.Count > 0) {
                    string current = queue.Dequeue(); visited.Add(current); t.Operations++; t.Account(1, 0, names.Count + queue.Count + 1);
                    t.Auxiliary = "Hàng đợi: " + string.Join(" → ", queue); Push($"Lấy {current} ra xét.", current);
                    foreach (var neighbor in adjacent[current]) {
                        t.Account(2); if (!discovered.Add(neighbor.Name)) continue;
                        queue.Enqueue(neighbor.Name); t.Operations++; t.Account(0, 2, names.Count + queue.Count + 1);
                        t.Auxiliary = "Hàng đợi: " + string.Join(" → ", queue); Push($"Đưa {neighbor.Name} vào hàng đợi.", neighbor.Name, current);
                    }
                    t.Frames.Last().DataAccesses = t.Accesses; t.Frames.Last().PeakAuxiliarySlots = t.Peak;
                }
                t.Output = visited.ToArray();
            } else {
                var stack = new List<string>();
                void Walk(string n, string parent = null) {
                    visited.Add(n); stack.Add(n); t.Operations++; t.Account(0, 2, names.Count + stack.Count);
                    t.Auxiliary = "Ngăn xếp: " + string.Join(" → ", stack); Push($"Thăm {n}.", n, parent);
                    foreach (var neighbor in adjacent[n]) { t.Account(2); if (!visited.Contains(neighbor.Name)) Walk(neighbor.Name, n); }
                    stack.RemoveAt(stack.Count - 1); t.Operations++; t.Account(1);
                    t.Auxiliary = "Ngăn xếp: " + string.Join(" → ", stack); Push($"Quay lui khỏi {n}.", stack.LastOrDefault());
                }
                Walk(start); t.Output = visited.ToArray();
            }
        }
    }
}

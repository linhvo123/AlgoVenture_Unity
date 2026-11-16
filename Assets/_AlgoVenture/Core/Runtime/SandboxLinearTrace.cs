using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public static partial class SandboxModel
    {
        private static void Chain(Trace t, string title, List<int> values, List<int> ids, int active = -1, bool reverse = false, int reversedTo = -1)
        {
            var nodes = values.Select((v, i) => new SandboxNode { Id = ids[i].ToString(), Label = v.ToString(),
                X = (i + .5f) / Math.Max(1, values.Count), Y = .5f, Active = i == active }).ToArray();
            var edges = new List<SandboxEdge>();
            if (t.Kind == "linked") for (int i = 0; i < nodes.Length; i++) {
                if (reverse && i <= reversedTo) { if (i > 0) edges.Add(new SandboxEdge(nodes[i].Id, nodes[i - 1].Id, true)); }
                else if (i + 1 < nodes.Length) edges.Add(new SandboxEdge(nodes[i].Id, nodes[i + 1].Id, true));
            }
            t.Add(title, values.ToArray(), ids.ToArray(), nodes: nodes, edges: edges.ToArray());
        }
        private static void LinkedTrace(string id, string text, Trace t)
        {
            var (data, options) = Parts(text, "target", "value", "index");
            var input = ParseNumbers(data); var values = input.ToList(); var ids = Enumerable.Range(0, input.Length).ToList();
            int target = Option(options, "target", input.Last()), value = Option(options, "value", 0), index = Option(options, "index", Math.Min(1, input.Length));
            if (index < 0 || index > input.Length) throw new ArgumentException($"Vị trí chèn phải từ 0 đến {input.Length}.");
            if (id == "linked-insertion" && input.Length == 8) throw new ArgumentException("Chèn cần tối đa 7 nút đầu vào.");
            t.Context = "HEAD → " + string.Join(" → ", input) + " → NULL. " +
                (id == "linked-insertion" ? $"Chèn {value} tại chỉ số {index}." : id == "linked-search" || id == "linked-deletion" ? $"Tìm {target}" + (id == "linked-deletion" ? " và xóa lần xuất hiện đầu tiên." : ".") : "");
            void Push(string title, int at = -1, bool reversal = false) => Chain(t, title, values, ids, at, reversal, at);
            if (id == "linked-list") {
                values.Clear(); ids.Clear(); Push("Bắt đầu danh sách rỗng.");
                foreach (int v in input) { values.Add(v); ids.Add(ids.Count); t.Operations++; t.Account(0, values.Count > 1 ? 2 : 1, 1); Push($"Thêm {v}, nối next đến NULL.", values.Count - 1); }
            } else {
                Push("Bắt đầu tại HEAD.");
                if (id == "linked-reversal") {
                    for (int i = 0; i < values.Count; i++) { t.Operations++; t.Account(1, 1, 3); Push($"Lưu next của {values[i]}, đổi next về nút trước.", i, true); }
                    values.Reverse(); ids.Reverse(); t.Account(0, 1, 3); Push("Cập nhật HEAD về nút cuối cũ.", 0);
                } else if (id == "linked-insertion") {
                    for (int i = 0; i < index; i++) { t.Operations++; t.Account(1, 0, 1); Push($"Theo next đến vị trí {i}.", i); }
                    values.Insert(index, value); ids.Insert(index, input.Length); t.Operations += 2; t.Account(0, 3, 2); Push($"Nối nút mới {value} tại chỉ số {index}.", index);
                } else {
                    int found = -1;
                    for (int i = 0; i < values.Count; i++) {
                        t.Account(1, 0, id == "linked-deletion" ? 2 : 1);
                        if (id != "linked-traversal") t.Comparisons++;
                        Push(id == "linked-traversal" ? $"Thăm {values[i]}." : $"So sánh {values[i]} với {target}.", i);
                        if (id != "linked-traversal" && values[i] == target) { found = i; break; }
                        if (i + 1 < values.Count) { t.Operations++; t.Account(1); }
                    }
                    if (id == "linked-search") { t.Output = new[] { found.ToString() }; Push(found < 0 ? "Đến NULL: trả -1." : $"Tìm thấy ở chỉ số {found}.", found); }
                    if (id == "linked-deletion") {
                        if (found >= 0) { values.RemoveAt(found); ids.RemoveAt(found); t.Operations++; t.Account(1, 1, 2); }
                        Push(found < 0 ? "Không tìm thấy; giữ nguyên danh sách." : "Nối bỏ qua nút đã xóa.");
                    }
                }
            }
            if (id != "linked-search") t.Output = values.Select(v => v.ToString()).ToArray();
        }
        public static string[] CollectionSequenceCommands(string id, string text)
        {
            var (add, remove, peek) = id switch
            {
                "stack" => ("PUSH", "POP", "PEEK"),
                "queue" => ("ENQUEUE", "DEQUEUE", "FRONT"),
                _ => throw new ArgumentException("Mô phỏng không hỗ trợ chuỗi lệnh.", nameof(id))
            };
            return ParseCollectionSequence(text, add, remove, peek)
                .Select(command => command.Op == add
                    ? add + " " + command.Value.ToString(CultureInfo.InvariantCulture)
                    : command.Op)
                .ToArray();
        }

        private static IEnumerable<(string Op, int Value)> ParseCollectionSequence(string text, string add, string remove, string peek)
        {
            if (Regex.IsMatch(text, @"^[-\d\s,]+$")) {
                var numbers = ParseNumbers(text);
                return numbers.Select(n => (add, n)).Concat(numbers.Select(_ => (remove, 0)));
            }

            var commands = new List<(string, int)>();
            foreach (string raw in Regex.Split(text, @"[,;\n]+")) {
                var tokens = Regex.Split(raw.Trim().ToUpperInvariant(), @"\s+");
                if (tokens.Length == 2 && tokens[0] == add) commands.Add((add, Integer(tokens[1])));
                else if (tokens.Length == 1 && (tokens[0] == remove || tokens[0] == peek)) commands.Add((tokens[0], 0));
                else throw new ArgumentException($"Dùng {add} số, {remove} hoặc {peek}, cách nhau bằng dấu phẩy.");
            }
            return commands;
        }

        private static void CollectionTrace(string id, string text, Trace t)
        {
            bool stack = t.Kind == "stack";
            string add = stack ? "PUSH" : "ENQUEUE", remove = stack ? "POP" : "DEQUEUE", peek = stack ? "PEEK" : "FRONT";
            var commands = new List<(string Op, int Value)>();
            var values = new List<int>();
            bool addOnly = id is "stack-push" or "queue-enqueue";
            bool peekOnly = id is "stack-peek" or "queue-peek";
            bool sequence = id == t.Kind;
            if (sequence) commands.AddRange(ParseCollectionSequence(text, add, remove, peek));
            else {
                var nums = ParseNumbers(text);
                if (addOnly) commands.AddRange(nums.Select(n => (add, n)));
                else values.AddRange(nums);

                if (peekOnly) commands.Add((peek, 0));
                else if (!addOnly) commands.AddRange(nums.Select(_ => (remove, 0)));
            }
            if (commands.Count > 16) throw new ArgumentException("Tối đa 16 thao tác.");
            int size = values.Count, capacity = Math.Max(3, size);
            foreach (var c in commands) {
                if (c.Op == add && ++size > 8) throw new ArgumentException("Tối đa 8 phần tử cùng lúc.");
                capacity = Math.Max(capacity, size);
                if (c.Op == remove) size = Math.Max(0, size - 1);
            }
            var ids = Enumerable.Range(0, values.Count).ToList();
            int nextId = ids.Count, supplyStart = 0;
            var supply = Array.AsReadOnly(commands.Where(c => c.Op == add).Select(c => c.Value.ToString()).ToArray());
            var removed = new List<string>();
            string initial = values.Count == 0 ? "Bắt đầu rỗng." : "Ban đầu có: " + string.Join(", ", values) + ".";
            t.Context = initial + " " + string.Join(", ", commands.Select(c => c.Op + (c.Op == add ? " " + c.Value : ""))) + ".";
            void ConfigureFrame(string operation = null, string read = null) {
                var f = t.Frames.Last();
                f.Capacity = capacity;
                f.SupplyCards = supply;
                f.SupplyStart = supplyStart;
                f.RemovedCards = removed.ToArray();
                f.CollectionAction = operation;
                f.PeekValue = read;
            }
            Chain(t, initial, values, ids);
            ConfigureFrame();
            foreach (var c in commands) {
                string title, read = null;
                if (c.Op == add) {
                    values.Add(c.Value); ids.Add(nextId++); supplyStart++;
                    t.Operations++; t.Account(0, 1); title = $"{add} {c.Value}: thêm " + (stack ? "ở đỉnh." : "vào cuối.");
                } else if (values.Count == 0) title = c.Op + ": cấu trúc rỗng (underflow), giữ nguyên.";
                else {
                    int index = stack ? values.Count - 1 : 0, v = values[index]; t.Account(1);
                    title = c.Op + ": " + v + (c.Op == peek ? ", giữ nguyên dữ liệu." : ", lấy ra.");
                    if (c.Op == peek) read = v.ToString();
                    else { values.RemoveAt(index); ids.RemoveAt(index); removed.Add(v.ToString()); t.Operations++; }
                }
                int focus = c.Op == add ? values.Count - 1 : c.Op == peek && values.Count > 0 ? (stack ? values.Count - 1 : 0) : -1;
                Chain(t, title, values, ids, focus);
                ConfigureFrame(c.Op, read);
            }
            t.Output = addOnly ? values.Select(v => v.ToString()).ToArray()
                : peekOnly ? new[] { t.Frames.Last().PeekValue } : removed.ToArray();
        }
    }
}

using System;
using System.Collections.Generic;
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
        private static void LinkedTrace(string id, SandboxInput source, Trace t)
        {
            var input = ParseNumbers(source.Data); var values = input.ToList(); var ids = Enumerable.Range(0, input.Length).ToList();
            bool insert = id == "linked-insertion", find = id is "linked-search" or "linked-deletion";
            int target = find ? Option(source.Options, "target", input.Last()) : 0;
            int value = insert ? Option(source.Options, "value", 0) : 0;
            int index = insert ? Option(source.Options, "index", 1) : 0;
            if (index < 0 || index > input.Length) throw new ArgumentException($"Vị trí chèn phải từ 0 đến {input.Length}.");
            if (insert && input.Length == 8) throw new ArgumentException("Chèn cần tối đa 7 nút đầu vào.");
            t.Context = "HEAD → " + string.Join(" → ", input) + " → NULL. " +
                (id == "linked-insertion" ? $"Chèn {value} tại chỉ số {index}." : id == "linked-search" || id == "linked-deletion" ? $"Tìm {target}" + (id == "linked-deletion" ? " và xóa lần xuất hiện đầu tiên." : ".") : "");
            void Push(string title, int at = -1, bool reversal = false) => Chain(t, title, values, ids, at, reversal, at);
            Push(id switch
            {
                "linked-reversal" => "Bắt đầu từ HEAD và lần lượt đảo chiều các liên kết.",
                "linked-insertion" => $"Từ HEAD, tìm chỗ để chèn {value} ở chỉ số {index}.",
                "linked-deletion" => $"Tìm nút đầu tiên chứa {target} để xóa.",
                "linked-search" => $"Đi từ HEAD để tìm nút đầu tiên chứa {target}.",
                _ => "Đi từ HEAD và lần theo liên kết next của từng nút."
            });
            if (id == "linked-reversal") {
                for (int i = 0; i < values.Count; i++) {
                    t.NodeVisits++;
                    t.LinkUpdates++;
                    t.Operations++; t.Account(1, 1, 3);
                    Push(i == 0
                        ? $"Cho nút {values[i]} trỏ về NULL để nó thành nút cuối."
                        : $"Lưu đường đi tiếp, rồi cho nút {values[i]} trỏ về nút {values[i - 1]}.", i, true);
                }
                t.LinkUpdates++;
                values.Reverse(); ids.Reverse(); t.Account(0, 1, 3); Push($"HEAD giờ trỏ đến {values[0]}, nút cuối của danh sách cũ.", 0);
            } else if (insert) {
                for (int i = 0; i < index; i++) {
                    t.NodeVisits++;
                    t.Operations++; t.Account(1, 0, 1); Push($"Đi qua nút {values[i]} ở chỉ số {i} để đến chỗ chèn.", i);
                }
                t.LinkUpdates += 2;
                values.Insert(index, value); ids.Insert(index, input.Length); t.Operations += 2; t.Account(0, 3, 2);
                Push(index == 0 ? $"Đặt {value} lên đầu danh sách và cho HEAD trỏ đến nút mới."
                    : index == input.Length ? $"Nối nút {value} vào cuối danh sách."
                    : $"Nối nút {value} vào giữa hai nút ở chỗ chèn, tại chỉ số {index}.", index);
            } else {
                int found = -1;
                for (int i = 0; i < values.Count; i++) {
                    t.NodeVisits++;
                    t.Account(1, 0, id == "linked-deletion" ? 2 : 1);
                    if (find) t.Comparisons++;
                    Push(find
                        ? values[i] == target ? $"Nút ở chỉ số {i} chứa đúng giá trị cần tìm là {target}."
                            : $"Nút ở chỉ số {i} chứa {values[i]}, khác {target}."
                        : $"Đọc giá trị {values[i]} ở nút có chỉ số {i}.", i);
                    if (find && values[i] == target) { found = i; break; }
                    if (i + 1 < values.Count) { t.Operations++; t.Account(1); }
                }
                if (id == "linked-search") {
                    t.SearchIndex = found;
                    t.Output = new[] { found.ToString() };
                    Push(found < 0 ? $"Đã đến NULL mà chưa gặp {target}. Kết quả là -1."
                        : $"{target} xuất hiện lần đầu ở chỉ số {found}.", found);
                }
                if (id == "linked-deletion") {
                    if (found >= 0) {
                        t.LinkUpdates++;
                        values.RemoveAt(found); ids.RemoveAt(found); t.Operations++; t.Account(1, 1, 2);
                    }
                    Push(found < 0 ? $"Không có {target} để xóa. Danh sách giữ nguyên."
                        : found == 0 ? $"Bỏ nút {target} ở đầu và cập nhật HEAD."
                        : found == values.Count ? $"Bỏ nút cuối {target}. Nút trước đó giờ trỏ về NULL."
                        : $"Bỏ nút {target} ở chỉ số {found}. Cho nút trước trỏ tới nút sau.");
                }
            }
            if (id != "linked-search") t.Output = values.Select(v => v.ToString()).ToArray();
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
            if (!sequence || Regex.IsMatch(text, @"^[-\d\s,]+$")) {
                var nums = ParseNumbers(text);
                if (sequence || addOnly) commands.AddRange(nums.Select(n => (add, n)));
                else values.AddRange(nums);

                if (peekOnly) commands.Add((peek, 0));
                else if (!addOnly) commands.AddRange(nums.Select(_ => (remove, 0)));
            } else foreach (string raw in Regex.Split(text, @"[,;\n]+")) {
                var tokens = Regex.Split(raw.Trim().ToUpperInvariant(), @"\s+");
                if (tokens.Length == 2 && tokens[0] == add) commands.Add((add, Integer(tokens[1])));
                else if (tokens.Length == 1 && (tokens[0] == remove || tokens[0] == peek)) commands.Add((tokens[0], 0));
                else throw new ArgumentException($"Dùng {add} số, {remove} hoặc {peek}, cách nhau bằng dấu phẩy.");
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
            Chain(t, values.Count == 0
                ? stack ? "Ngăn xếp đang trống." : "Hàng đợi đang trống."
                : stack ? $"Bắt đầu với {values.Count} phần tử. Trên đỉnh là {values[^1]}."
                    : $"Bắt đầu với {values.Count} phần tử. Đứng đầu hàng là {values[0]}.", values, ids);
            ConfigureFrame();
            foreach (var c in commands) {
                t.CommandsProcessed++;
                string title, read = null;
                if (c.Op == add) {
                    values.Add(c.Value); ids.Add(nextId++); supplyStart++;
                    t.Operations++; t.Account(0, 1);
                    title = stack ? $"Đặt {c.Value} lên đỉnh ngăn xếp." : $"Thêm {c.Value} vào cuối hàng đợi.";
                } else if (values.Count == 0)
                    title = stack ? $"Ngăn xếp trống nên không thực hiện được {c.Op}."
                        : $"Hàng đợi trống nên không thực hiện được {c.Op}.";
                else {
                    int index = stack ? values.Count - 1 : 0, v = values[index]; t.Account(1);
                    t.LastCollectionValue = v.ToString();
                    if (c.Op == peek) {
                        title = stack ? $"Chỉ xem giá trị {v} trên đỉnh. Thẻ vẫn ở đó."
                            : $"Chỉ xem giá trị {v} ở đầu hàng. Thẻ vẫn ở đó.";
                        read = v.ToString();
                    } else {
                        title = stack ? $"Lấy {v} ra khỏi đỉnh ngăn xếp." : $"Lấy {v} ra khỏi đầu hàng đợi.";
                        values.RemoveAt(index); ids.RemoveAt(index); removed.Add(v.ToString()); t.Operations++;
                    }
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

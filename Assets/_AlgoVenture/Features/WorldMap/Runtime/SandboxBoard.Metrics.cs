using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxBoard
    {
        private static string Local(string vietnamese, string english) => GameLanguage.IsEnglish ? english : vietnamese;

        private static List<(string Label, string Value)> Metrics(SandboxFrame frame, SandboxAlgorithm info)
        {
            var metrics = new List<(string Label, string Value)>(4);
            void Add(string vi, string en, object value) => metrics.Add((Local(vi, en), value?.ToString() ?? "—"));
            void Comparisons() => Add("So sánh", "Comparisons", frame.Comparisons);
            void SearchResult() => Add("Kết quả tìm", "Search result", frame.SearchIndex switch
            {
                -1 => Local("Không thấy", "Not found"),
                int index => index.ToString(),
                _ => "—"
            });
            void Visited(string vi, string en) => Add(vi, en, frame.Nodes.Count(node => node.Visited));
            void Waiting() => Add("Hàng đợi đạt đỉnh", "Peak queue", frame.PeakWaiting);
            void Depth() => Add("Độ sâu đạt đỉnh", "Peak depth", frame.PeakWaiting);

            switch (info.Id)
            {
                case "bubble": case "selection": case "insertion": case "merge": case "quick":
                    Comparisons();
                    Add("Di chuyển", "Moves", frame.Operations);
                    break;
                case "linear": case "binary": case "linked-search":
                    Comparisons();
                    SearchResult();
                    break;
                case "matrix": case "matrix-spiral":
                    Add("Ô đã duyệt", "Cells traversed", frame.Matrix.Visited.Count);
                    break;
                case "matrix-transpose":
                    Add("Ô kết quả đã ghi", "Output cells written", frame.Matrix.Transposed.Count(cell => cell.HasValue));
                    break;
                case "matrix-bfs": case "matrix-dfs":
                    Add("Ô đã thăm", "Cells visited", frame.Matrix.Visited.Count);
                    string path = frame.Matrix.Path.Count > 0 ? (frame.Matrix.Path.Count - 1).ToString()
                        : frame.Done ? Local("Không có", "None") : "—";
                    Add("Đường đi (bước)", "Path (steps)", path);
                    break;
                case "linked-traversal": case "linked-reversal": case "linked-insertion":
                    Add("Nút đã thăm", "Nodes visited", frame.NodeVisits);
                    if (info.Id != "linked-traversal") Add("Cập nhật liên kết", "Link updates", frame.LinkUpdates);
                    break;
                case "linked-deletion":
                    Comparisons();
                    Add("Cập nhật liên kết", "Link updates", frame.LinkUpdates);
                    break;
                case "stack-push": case "stack-pop": case "stack-peek": case "stack":
                case "queue-enqueue": case "queue-dequeue": case "queue-peek": case "queue":
                    Add("Lệnh đã xử lý", "Commands processed", frame.CommandsProcessed);
                    Add("Phần tử hiện có", "Items in structure", frame.Values.Length);
                    if (info.Id is not ("stack-push" or "queue-enqueue"))
                        Add("Giá trị đọc gần nhất", "Last value read", frame.LastCollectionValue);
                    break;
                case "tree-bfs": case "bfs":
                    Visited(info.Id == "bfs" ? "Đỉnh đã thăm" : "Nút đã thăm",
                        info.Id == "bfs" ? "Vertices visited" : "Nodes visited");
                    Waiting();
                    break;
                case "tree-dfs": case "dfs":
                    Visited(info.Id == "dfs" ? "Đỉnh đã thăm" : "Nút đã thăm",
                        info.Id == "dfs" ? "Vertices visited" : "Nodes visited");
                    Depth();
                    break;
                case "bst-search": case "bst-insert": case "bst-delete":
                    Add("So sánh khóa", "Key comparisons", frame.Comparisons);
                    break;
                case "dijkstra":
                    Visited("Đỉnh đã chốt", "Settled vertices");
                    Add("Lượt cập nhật", "Distance updates", frame.DistanceUpdates);
                    Add("Khoảng cách tới đích", "Distance to goal", frame.Output.FirstOrDefault());
                    break;
            }
            string time = info.Id is "stack-push" or "stack-pop" or "stack-peek" or "queue-enqueue" or "queue-dequeue" or "queue-peek"
                ? Local("Độ phức tạp mỗi lệnh", "Big O / command") : Local("Độ phức tạp", "Big O");
            metrics.Add((time, info.Complexity));
            return metrics;
        }

        private float LayoutMetrics(List<(string Label, string Value)> values, bool compact, bool condensed,
            bool singleRow, float width, float height)
        {
            int columns = singleRow ? values.Count : Mathf.Min(values.Count, width < 500 ? 2 : 4);
            int rows = (values.Count + columns - 1) / columns;
            bool shortSummary = compact && height < 215;
            float rowHeight = condensed ? 27 : shortSummary ? 32 : compact ? 37 : rows > 1 ? 44 : 62;
            float total = rows * rowHeight;
            float cell = Mathf.Min(width / columns, 190);
            for (int i = 0; i < _metrics.Length; i++)
            {
                var label = _metrics[i];
                label.gameObject.SetActive(i < values.Count);
                if (i >= values.Count) continue;
                int row = i / columns, column = i % columns;
                int countInRow = Mathf.Min(columns, values.Count - row * columns);
                bool narrowCell = singleRow && cell < 120;
                int valueSize = condensed ? 13 : shortSummary ? 15 : compact ? 16 : narrowCell ? 19 : rows > 1 ? 20 : 25;
                int titleSize = condensed ? 9 : shortSummary ? 10 : compact || narrowCell ? 11 : 13;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.text = $"<size={valueSize}><b>{values[i].Value}</b></size>\n<size={titleSize}>{values[i].Label}</size>";
                Box(label.rectTransform, (width - countInRow * cell) / 2 + column * cell, height - total + row * rowHeight, cell, rowHeight);
            }
            return total;
        }

    }
}

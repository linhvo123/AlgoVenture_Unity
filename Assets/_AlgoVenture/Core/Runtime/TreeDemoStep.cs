using System;
using System.Collections.Generic;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    public enum TreeDemoCue { Follow, Pick, Inspect, Record, Edit }

    public readonly struct TreeDemoStep
    {
        private readonly int _operationCost;
        public TreeDemoCue Cue { get; }
        public TreeMove Move { get; }
        public string Caption { get; }
        public int From { get; }
        public int To { get; }
        public string Card { get; }
        public bool Commits => Cue is TreeDemoCue.Record or TreeDemoCue.Edit ||
            Cue == TreeDemoCue.Inspect && Move.Kind == TreeMoveKind.Visit;
        public int Operations => Commits ? _operationCost : 0;

        private TreeDemoStep(TreeDemoCue cue, TreeMove move, string caption, int from, int to, string card, int operationCost)
        {
            Cue = cue;
            Move = move;
            Caption = caption;
            From = from;
            To = to;
            Card = card;
            _operationCost = operationCost;
        }

        public static IReadOnlyList<TreeDemoStep> Build(TreeLessonKind kind, TreeLessonRound sample)
        {
            var steps = new List<TreeDemoStep>();
            while (!sample.Finished)
            {
                TreeMove move = sample.Expected;
                int slot = move.Slot;
                // Tree Basics skips showing the full search for each insertion.
                int operationCost = kind == TreeLessonKind.Basics && move.Kind == TreeMoveKind.Place ? Depth(slot) + 1 : 1;
                void Add(TreeDemoCue cue, string caption, int from = -1, int to = -1, string card = null) =>
                    steps.Add(new TreeDemoStep(cue, move, caption, from, to, card, operationCost));

                switch (move.Kind)
                {
                    case TreeMoveKind.Visit:
                        int cursor = sample.Cursor;
                        int value = sample.Nodes[slot];
                        if (kind == TreeLessonKind.Dfs)
                        {
                            var route = Route(cursor, slot);
                            for (int i = 1; i < route.Length; i++)
                            {
                                int from = route[i - 1], to = route[i];
                                Add(TreeDemoCue.Follow, to == Parent(from) ? "Quay lên nút cha" : "Xuống nhánh " + Side(to), from, to);
                            }
                        }
                        else if (cursor >= 0 && cursor != slot)
                        {
                            string caption = kind == TreeLessonKind.Bfs
                                ? (Depth(slot) == Depth(cursor) ? "Sang phải trong cùng tầng" : "Xuống tầng tiếp theo")
                                : "Theo nhánh " + Side(slot);
                            Add(TreeDemoCue.Follow, caption, cursor, slot);
                        }

                        if (kind is TreeLessonKind.Dfs or TreeLessonKind.Bfs)
                            Add(TreeDemoCue.Record, $"Ghi {value} vào kết quả", to: slot);
                        else if (sample.ComparisonValue is int target)
                        {
                            string sign = target < value ? "<" : target > value ? ">" : "=";
                            string decision = target < value ? "Đi trái" : target > value ? "Đi phải" :
                                kind == TreeLessonKind.Search ? "Tìm thấy" : "Đúng nút cần xóa";
                            Add(TreeDemoCue.Inspect, decision, to: slot, card: $"{target} {sign} {value}");
                        }
                        else
                        {
                            bool hasLeft = sample.Nodes.ContainsKey(Left(slot));
                            Add(TreeDemoCue.Inspect, hasLeft ? "Còn nút bên trái" : "Nhỏ nhất ở cây con phải",
                                to: slot, card: hasLeft ? "← Trái" : $"Min = {value}");
                        }
                        break;
                    case TreeMoveKind.Place:
                        Add(TreeDemoCue.Pick, $"Chọn thẻ {move.Item}");
                        if (slot > 0)
                            Add(TreeDemoCue.Follow, "Nhánh " + Side(slot) + " còn trống", Parent(slot), slot);
                        Add(TreeDemoCue.Edit, slot == 0 ? "Đặt vào gốc" : "Thả vào ô trống");
                        break;
                    case TreeMoveKind.Label:
                        string label = sample.ItemText(move.Item);
                        string concept = label switch
                        {
                            "Gốc" => "Gốc · Không có nút cha",
                            "Lá" => "Lá · Không có nút con",
                            "Cha" => "Cha · Có nút con",
                            "Độ sâu 0" => "Từ gốc đến gốc · 0 cạnh",
                            _ => null
                        };
                        if (concept != null) Add(TreeDemoCue.Inspect, concept, to: slot);
                        Add(TreeDemoCue.Pick, $"Chọn thẻ {label}");
                        if (label.StartsWith("Độ sâu", StringComparison.Ordinal))
                        {
                            var route = Route(0, slot);
                            for (int i = 1; i < route.Length; i++)
                                Add(TreeDemoCue.Follow, $"Đếm cạnh {i}", route[i - 1], route[i]);
                        }
                        Add(TreeDemoCue.Edit, $"Gắn thẻ {label}");
                        break;
                    case TreeMoveKind.Remove:
                        Add(TreeDemoCue.Pick, "Nút cần xóa có hai con", to: slot, card: "2 con");
                        Add(TreeDemoCue.Edit, "Kéo vào thùng rác");
                        break;
                    case TreeMoveKind.Replace:
                        Add(TreeDemoCue.Pick, "Chọn nút thế chỗ", to: move.Item);
                        Add(TreeDemoCue.Edit, "Kéo vào chỗ trống");
                        break;
                }

                if (!sample.TryApply(move)) throw new InvalidOperationException("Invalid Tree demo move.");
            }
            return steps;
        }

        private static string Side(int slot) => slot % 2 == 1 ? "trái" : "phải";
    }
}

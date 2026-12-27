using System;
using System.Collections.Generic;
using static AlgoVenture.Core.BinaryTreeSlots;

namespace AlgoVenture.Core
{
    public enum TreeDemoCue { Follow, Pick, Inspect, Record, Edit, Explain, Frontier }

    public readonly struct TreeDemoStep
    {
        private readonly int _operationCost;
        public TreeDemoCue Cue { get; }
        public TreeMove Move { get; }
        public string Caption { get; }
        public int From { get; }
        public int To { get; }
        public string Card { get; }
        public bool Teaching => Cue is TreeDemoCue.Explain or TreeDemoCue.Frontier;
        public bool Commits => Cue is TreeDemoCue.Record or TreeDemoCue.Edit ||
            Cue == TreeDemoCue.Inspect && Move.Kind == TreeMoveKind.Visit;
        public int Operations => Commits ? _operationCost : 0;

        private TreeDemoStep(TreeDemoCue cue, TreeMove move, string caption, int from, int to, string card,
            int operationCost)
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
            int visits = 0;
            bool explainedRoot = false, explainedSuccessor = false;
            while (!sample.Finished)
            {
                TreeMove move = sample.Expected;
                int slot = move.Slot;
                // Tree Basics bỏ qua phần minh họa quá trình tìm vị trí đầy đủ ở mỗi lần chèn.
                int operationCost = kind == TreeLessonKind.Basics && move.Kind == TreeMoveKind.Place ? Depth(slot) + 1 : 1;
                void Add(TreeDemoCue cue, string caption, int from = -1, int to = -1, string card = null) =>
                    steps.Add(new TreeDemoStep(cue, move, caption, from, to, card, operationCost));

                switch (move.Kind)
                {
                    case TreeMoveKind.Visit:
                        int cursor = sample.Cursor;
                        int value = sample.Nodes[slot];
                        if (kind is TreeLessonKind.Dfs or TreeLessonKind.Bfs)
                        {
                            bool dfs = kind == TreeLessonKind.Dfs;
                            if (visits == 0)
                                Add(TreeDemoCue.Frontier, dfs
                                    ? "Preorder: thăm gốc trước. Stack giữ các nút chờ; vào sau thì ra trước."
                                    : "Nút gốc ở tầng 0. Queue giữ các nút chờ theo thứ tự vào trước, ra trước.",
                                    to: slot);
                            else if (visits == 1)
                            {
                                Add(TreeDemoCue.Frontier, dfs
                                    ? "Đưa 60 vào Stack trước để giữ chỗ cho nhánh phải."
                                    : "Đưa 20 vào cuối Queue trước vì đó là con trái.",
                                    to: sample.VisitFrontier[0]);
                                Add(TreeDemoCue.Frontier, dfs
                                    ? "Đưa 20 vào sau. 20 nằm trên đỉnh Stack nên được lấy ra trước."
                                    : "Đưa 60 vào cuối Queue. 20 vẫn ở đầu hàng nên được lấy ra trước.",
                                    to: slot);
                            }
                            else if (!dfs && visits == 2)
                            {
                                Add(TreeDemoCue.Frontier, "Sau khi thăm 20, đưa con trái 10 vào cuối Queue. 60 vẫn đứng đầu.",
                                    to: sample.VisitFrontier[1]);
                                Add(TreeDemoCue.Frontier, "Đưa tiếp 30 vào cuối Queue. Lấy 60 ra trước khi xuống tầng dưới.",
                                    to: slot);
                            }
                            else if (dfs && sample.VisitFrontier.Count == 1 && slot == Right(0))
                                Add(TreeDemoCue.Frontier, "Nhánh trái đã xong. Stack vẫn giữ 60 để tiếp tục ở nhánh phải.",
                                    to: slot);
                            visits++;
                        }
                        else if (visits++ == 0)
                        {
                            Add(TreeDemoCue.Explain, kind switch
                            {
                                TreeLessonKind.Insert => "Giữ thẻ cần chèn trong khay. So sánh từ gốc để tìm một nhánh trống.",
                                TreeLessonKind.Delete => "Trước khi xóa, tìm đúng nút từ gốc bằng quy tắc nhỏ đi trái, lớn đi phải.",
                                _ => "Bắt đầu ở gốc. So sánh số cần tìm để loại hẳn một nhánh mỗi lần."
                            }, to: kind == TreeLessonKind.Insert ? -1 : slot);
                        }
                        if (kind == TreeLessonKind.Dfs)
                        {
                            var route = Route(cursor, slot);
                            for (int i = 1; i < route.Length; i++)
                            {
                                int from = route[i - 1], to = route[i];
                                Add(TreeDemoCue.Follow, to == Parent(from) ? "Nhánh này đã duyệt hết. Quay lên nút cha."
                                    : "Đi sâu tiếp theo nhánh " + Side(to) + ".", from, to);
                            }
                        }
                        else if (cursor >= 0 && cursor != slot)
                        {
                            string caption = kind == TreeLessonKind.Bfs
                                ? (Depth(slot) == Depth(cursor) ? "Còn nút cùng tầng. Duyệt tiếp từ trái sang phải." : "Tầng này đã xong. Xuống tầng kế tiếp.")
                                : "Theo nhánh " + Side(slot);
                            Add(TreeDemoCue.Follow, caption, cursor, slot);
                        }

                        if (kind is TreeLessonKind.Dfs or TreeLessonKind.Bfs)
                        {
                            if (visits <= 2)
                                Add(TreeDemoCue.Explain, "Thăm nút đang sáng. Sau đó mới ghi giá trị vào kết quả.", to: slot);
                            Add(TreeDemoCue.Record, $"Ghi {value} vào kết quả", to: slot);
                        }
                        else if (sample.ComparisonValue is int target)
                        {
                            if (kind == TreeLessonKind.Search && target == value)
                                Add(TreeDemoCue.Explain,
                                    "Ví dụ nếu tìm 34, từ 35 sẽ đi trái. Nhánh trái trống nghĩa là không tìm thấy.",
                                    to: slot, card: "34 < 35");
                            string sign = target < value ? "<" : target > value ? ">" : "=";
                            string decision = target < value ? $"{target} nhỏ hơn {value} nên ta đi sang trái." :
                                target > value ? $"{target} lớn hơn {value} nên ta đi sang phải." :
                                kind == TreeLessonKind.Search ? "Tìm thấy" : "Đúng nút cần xóa";
                            Add(TreeDemoCue.Inspect, decision, to: slot, card: $"{target} {sign} {value}");
                        }
                        else
                        {
                            if (!explainedSuccessor)
                            {
                                Add(TreeDemoCue.Explain, "Sang cây con phải một lần, rồi đi trái hết mức để tìm nút thế chỗ.", to: slot);
                                explainedSuccessor = true;
                            }
                            bool hasLeft = sample.Nodes.ContainsKey(Left(slot));
                            Add(TreeDemoCue.Inspect, hasLeft ? "Còn nút bên trái, nên vẫn có số nhỏ hơn." : "Hết nhánh trái. Đây là số nhỏ nhất ở cây con phải.",
                                to: slot, card: hasLeft ? "← Trái" : $"Min = {value}");
                        }
                        break;
                    case TreeMoveKind.Place:
                        if (kind == TreeLessonKind.Basics && slot > 0 && !explainedRoot)
                        {
                            Add(TreeDemoCue.Explain, "Nút trên cùng là gốc. Gốc không có nút cha.", to: 0);
                            explainedRoot = true;
                        }
                        Add(TreeDemoCue.Pick, $"Chọn thẻ {move.Item}");
                        if (slot > 0)
                        {
                            int parent = Parent(slot);
                            string side = Side(slot);
                            string caption = kind == TreeLessonKind.Basics
                                ? $"{move.Item} {(slot == Left(parent) ? "nhỏ" : "lớn")} hơn {sample.Nodes[parent]}. Chọn nhánh {side}."
                                : $"Nhánh {side} còn trống";
                            Add(TreeDemoCue.Follow, caption, parent, slot);
                        }
                        Add(TreeDemoCue.Edit, slot == 0 ? $"Dùng {move.Item} làm nút gốc." : $"Đặt {move.Item} vào nhánh {Side(slot)}.");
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
                        if (label == "Cha" && sample.Nodes.ContainsKey(Left(slot)))
                            Add(TreeDemoCue.Follow, "Cạnh này nối nút cha với nút con bên trái.", slot, Left(slot));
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
                        Add(TreeDemoCue.Explain, "Nút lá không có con: xóa nút và bỏ cạnh nối với cha.", to: Left(Left(slot)));
                        Add(TreeDemoCue.Explain, "Nếu nút có đúng một con, nối cây con đó vào vị trí của nút bị xóa.", to: Left(Right(slot)));
                        Add(TreeDemoCue.Explain, "Nút này có hai con. Giữ cả hai cây con và tìm một nút thế chỗ.", to: slot);
                        Add(TreeDemoCue.Pick, "Nút cần xóa có hai con", to: slot, card: "2 con");
                        Add(TreeDemoCue.Edit, $"Bỏ nút {sample.Nodes[slot]}, giữ lại hai cây con.");
                        break;
                    case TreeMoveKind.Replace:
                        if (sample.Nodes.ContainsKey(Right(move.Item)))
                            Add(TreeDemoCue.Explain, "Nút thế chỗ có con phải. Giữ liên kết này để nối lại sau khi di chuyển.",
                                to: Right(move.Item));
                        else if (Parent(move.Item) == move.Slot)
                            Add(TreeDemoCue.Explain, "Nối cây con còn lại vào chỗ trống mà nút thế chỗ vừa rời đi.", to: move.Item);
                        Add(TreeDemoCue.Pick, $"Chọn {sample.Nodes[move.Item]} làm nút thế chỗ.", to: move.Item);
                        Add(TreeDemoCue.Edit, $"Đặt {sample.Nodes[move.Item]} vào vị trí vừa xóa.");
                        break;
                }

                if (!sample.TryApply(move)) throw new InvalidOperationException("Invalid Tree demo move.");
            }
            return steps;
        }

        private static string Side(int slot) => slot % 2 == 1 ? "trái" : "phải";
    }
}

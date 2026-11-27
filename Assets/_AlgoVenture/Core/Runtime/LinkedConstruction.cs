using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum LinkedConcept { Node, Data, Next, Head, Tail, Null }

    public enum ConstructionDemoStep
    {
        Overview, Node, Data, Next, Head, Tail, Null, Storage,
        AccessHead, AccessNext, AccessTarget, BeforeRemoval, Bypass, Removed,
        PrepareInsert, Inserted, MemoryCost, Summary
    }

    public sealed class LinkedConstruction : ILessonBoard
    {
        public static IReadOnlyList<(ConstructionDemoStep Step, string Caption)> DemoFrames { get; } =
            Array.AsReadOnly(new (ConstructionDemoStep, string)[]
            {
                (ConstructionDemoStep.Overview, "Danh sách liên kết đơn gồm các nút nối qua next. Các liên kết xác định thứ tự của danh sách."),
                (ConstructionDemoStep.Node, "Mỗi nút chứa data và next. next lưu địa chỉ của nút kế tiếp."),
                (ConstructionDemoStep.Data, "Data lưu giá trị của nút. Nút đầu trong ví dụ này có data bằng 8."),
                (ConstructionDemoStep.Next, "next của nút 8 trỏ tới nút 3. Vì vậy, nút 3 đứng sau nút 8 trong danh sách."),
                (ConstructionDemoStep.Head, "HEAD trỏ tới nút đầu. Ta bắt đầu tại HEAD rồi duyệt lần lượt theo next."),
                (ConstructionDemoStep.Tail, "Ở đây, TAIL trỏ tới nút cuối. Giữ TAIL giúp xác định ngay nơi nối thêm nút ở cuối danh sách."),
                (ConstructionDemoStep.Null, "next của nút cuối bằng NULL, cho biết danh sách đã kết thúc."),
                (ConstructionDemoStep.Storage, "Các nút có thể nằm ở những vùng nhớ khác nhau. Thứ tự 8, 3, 6, 1 vẫn do các liên kết next xác định."),
                (ConstructionDemoStep.AccessHead, "Muốn tìm nút có giá trị 6, bắt đầu tại HEAD. Danh sách liên kết đơn cần duyệt lần lượt qua next."),
                (ConstructionDemoStep.AccessNext, "Sau nút 8, duyệt nút 3 theo liên kết next. Mỗi lần duyệt chỉ biết nút kế tiếp qua liên kết này."),
                (ConstructionDemoStep.AccessTarget, "Theo 3.next để đến nút 6. Tìm một vị trí có thể cần duyệt tối đa n nút, tức O(n)."),
                (ConstructionDemoStep.BeforeRemoval, "Để xóa nút 3, cần biết nút đứng trước là 8. Nút kế tiếp của 3 là 6."),
                (ConstructionDemoStep.Bypass, "Cập nhật 8.next = 6 để danh sách bỏ qua nút 3. Các giá trị data được giữ nguyên."),
                (ConstructionDemoStep.Removed, "Sau khi tháo nút 3, các nút 6 và 1 giữ nguyên vị trí. Mảng lưu liền thường phải dồn phần tử để lấp chỗ trống."),
                (ConstructionDemoStep.PrepareInsert, "Chèn lại nút 3 giữa 8 và 6. Trước hết gán 3.next = 6 để giữ liên kết với phần sau."),
                (ConstructionDemoStep.Inserted, "Gán 8.next = 3 để nối lại nút 3. Khi đã biết nút đứng trước, cập nhật liên kết để chèn hoặc xóa tốn O(1)."),
                (ConstructionDemoStep.MemoryCost, "Mỗi nút cần thêm bộ nhớ cho next. Khi chèn nút mới, ta cấp phát thêm một nút và cập nhật liên kết."),
                (ConstructionDemoStep.Summary, DemoComplexity.Text("linked-list"))
            });

        private readonly int[] _placements = { -1, -1, -1, -1, -1, -1 };
        private readonly HashSet<LinkedConcept> _discovered = new();
        private readonly List<GameplayAction> _actions = new();
        public int Stage { get; }
        public IReadOnlyList<int> Values { get; }
        public bool Explore => Stage == 1;
        public int Found => Explore ? _discovered.Count : Placed;
        public int Mistakes { get; private set; }
        public bool Finished => Found == (Explore ? 6 : 5);
        private int Placed { get; set; }

        public LinkedConstruction(int stage, IReadOnlyList<int> values = null)
        {
            Stage = stage;
            Values = Array.AsReadOnly(values?.ToArray() ?? (stage switch
            {
                1 => new[] { 8, 3, 6, 1 },
                2 => new[] { 5, 9, 2, 7, 4 },
                3 => new[] { 5, 9, 2, 7, 4, 8 },
                _ => throw new ArgumentOutOfRangeException(nameof(stage))
            }));
        }

        public object InputSnapshot() => new { stage = Stage, values = Values };

        public int Placement(LinkedConcept tag) => _placements[(int)tag];

        public bool Discover(LinkedConcept concept)
        {
            if (!Explore || Finished || concept is < LinkedConcept.Node or > LinkedConcept.Null || !_discovered.Add(concept))
                return false;
            _actions.Add(new GameplayAction { Action = "discover", Index = (int)concept });
            return true;
        }

        public GameplayAction[] CopyActions() => _actions.Select(action => new GameplayAction
        {
            Action = action.Action, Index = action.Index, Target = action.Target
        }).ToArray();

        public bool Place(LinkedConcept tag, LinkedConcept target, int index)
        {
            if (Explore || Finished || tag is < LinkedConcept.Data or > LinkedConcept.Null || Placement(tag) >= 0) return false;
            int targetCount = target is LinkedConcept.Data or LinkedConcept.Next ? Values.Count : 1;
            if (tag != target || index < 0 || index >= targetCount)
            {
                Mistakes++;
                return false;
            }
            _placements[(int)tag] = index;
            _actions.Add(new GameplayAction { Action = "label", Index = (int)tag, Target = index });
            Placed++;
            return true;
        }
    }
}

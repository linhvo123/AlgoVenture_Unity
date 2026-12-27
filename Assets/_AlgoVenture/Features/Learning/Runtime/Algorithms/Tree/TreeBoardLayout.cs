using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class TreeBoardLayout
    {
        internal const float EmptyBranchWidth = .72f;

        internal static (float Pending, float Result, float Width) MeasureTraversalCards(float width, float height, int pendingSlots = 5)
        {
            const int resultSlots = 7;
            // Khoảng cách khi đo thẻ mẫu khác với khoảng cách 4 giữa các thẻ khi vẽ.
            const float referenceGap = 5;
            bool shortScreen = height <= 500;
            if (shortScreen && width >= 600)
            {
                const float groupGap = 18, pendingExtra = 6, inlineLabelWidth = 64;
                float cardWidth = width - 24 - 2 * inlineLabelWidth - groupGap - pendingSlots * pendingExtra;
                float result = Mathf.Min(38, cardWidth / (pendingSlots + resultSlots) - referenceGap);
                return (result + pendingExtra, result, width);
            }
            float labelWidth = width <= 650 ? 65 : shortScreen ? 76 : 104;
            float resultLimit = shortScreen ? 32 : 62;
            float pendingLimit = shortScreen ? 40 : 72;
            float layoutWidth = Mathf.Min(width - 24, labelWidth + resultSlots * (resultLimit + referenceGap) + 12);
            return (Mathf.Min((layoutWidth - labelWidth - (pendingSlots - 1) * referenceGap) / pendingSlots, pendingLimit),
                Mathf.Clamp((layoutWidth - labelWidth - 30) / resultSlots, 15, resultLimit), layoutWidth);
        }

        internal static float FitNodeDiameter(int depth, float widthLimit, float height,
            float padding, float radiusScale, float rowGap, float labelSpace)
        {
            float vertical = (height - 2 * padding - depth * rowGap - labelSpace) / (depth + 2 * radiusScale);
            return Mathf.Min(widthLimit, vertical);
        }

        internal static Dictionary<int, float> MeasureBranches(HashSet<int> slots, bool includeSiblings)
        {
            // Giữ đường so sánh kể cả khi nút vừa xóa để lại chỗ trống tạm thời.
            foreach (int slot in slots.ToArray())
                for (int parent = BinaryTreeSlots.Parent(slot); parent >= 0; parent = BinaryTreeSlots.Parent(parent)) slots.Add(parent);
            if (includeSiblings)
                foreach (int slot in slots.ToArray())
                    if (slot > 0) slots.Add(slot % 2 == 1 ? slot + 1 : slot - 1);
            // Nút chỉ có một con vẫn cần chừa chỗ ở phía trống để cạnh thể hiện đúng bên trái hoặc phải.
            var weights = new Dictionary<int, float>();
            float Weight(int slot)
            {
                if (!slots.Contains(slot)) return 0;
                float left = Weight(BinaryTreeSlots.Left(slot)), right = Weight(BinaryTreeSlots.Right(slot));
                return weights[slot] = left + right == 0 ? 1
                    : (left > 0 ? left : EmptyBranchWidth) + (right > 0 ? right : EmptyBranchWidth);
            }
            Weight(0);
            return weights;
        }

        internal static Dictionary<int, float> CompactTreeColumns(HashSet<int> slots)
        {
            const float branchOffset = .42f, nodeSpacing = 1.12f;
            var ordered = new List<int>();
            void VisitInOrder(int slot)
            {
                if (!slots.Contains(slot)) return;
                VisitInOrder(BinaryTreeSlots.Left(slot));
                ordered.Add(slot);
                VisitInOrder(BinaryTreeSlots.Right(slot));
            }
            VisitInOrder(0);

            // Ở mỗi phía, xếp các nút từ mép vào trong, giữ khoảng cách giữa các nút kề nhau
            // và giữ mỗi nút con ở đúng phía so với nút cha.
            Dictionary<int, float> Pack(IEnumerable<int> order, bool fromLeft)
            {
                var packed = new Dictionary<int, float>();
                var lastInRow = new Dictionary<int, float>();
                foreach (int slot in order)
                {
                    int depth = BinaryTreeSlots.Depth(slot);
                    float x = lastInRow.TryGetValue(depth, out float neighbor) ? neighbor + nodeSpacing : 0;
                    int child = fromLeft ? BinaryTreeSlots.Left(slot) : BinaryTreeSlots.Right(slot);
                    if (packed.TryGetValue(child, out float childColumn))
                        x = Mathf.Max(x, childColumn + branchOffset);
                    if (packed.TryGetValue(BinaryTreeSlots.Parent(slot), out float parentColumn))
                        x = Mathf.Max(x, parentColumn + branchOffset);
                    packed[slot] = lastInRow[depth] = x;
                }
                return packed;
            }

            var left = Pack(ordered, true);
            ordered.Reverse();
            var right = Pack(ordered, false);
            float end = left.Values.Max();
            return ordered.ToDictionary(slot => slot, slot => (left[slot] + end - right[slot]) / 2);
        }
    }
}

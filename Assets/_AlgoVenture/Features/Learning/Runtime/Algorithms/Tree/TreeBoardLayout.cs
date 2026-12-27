using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class TreeBoardLayout
    {
        // Các kích thước được đo trong hệ tọa độ của bàn, gốc ở góc trên bên trái.
        internal struct Area
        {
            internal TreeLessonKind Kind;
            internal bool Demo, TouchPortrait, ShortScreen;
            internal float CenterX, Span, Diameter;
            internal float Top, Bottom, SafeTop, SafeBottom;
            internal float ConceptWidth, DemoDiameter, DfsRoleHeight;

            internal bool Bst => Kind is TreeLessonKind.Search or TreeLessonKind.Insert or TreeLessonKind.Delete;
            internal bool InsertionDemo => Demo && Kind == TreeLessonKind.Insert;
            internal bool DfsDemo => Demo && Kind == TreeLessonKind.Dfs;
            internal bool BfsDemo => Demo && Kind == TreeLessonKind.Bfs;
        }

        internal const float BfsLevelGuideOffset = 4;
        internal const float BfsLevelGuideHeight = 2;
        internal const float BfsDemoRowGap = BfsLevelGuideOffset + BfsLevelGuideHeight + 2;
        private const float EmptyBranchWidth = .72f;
        private const float CompactColumnSpacing = 1.12f;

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

        // Giữ ô trống dùng cho bố cục tách biệt với các nút nhận thao tác của view.
        internal static float? PlaceNodes(Area area, IEnumerable<int> layout, IReadOnlyDictionary<int, float> conceptHeights,
            Dictionary<int, Vector2> points)
        {
            points.Clear();
            var slots = new HashSet<int>(layout);
            if (slots.Count == 0) return null;
            var weights = MeasureBranches(slots, area.Kind != TreeLessonKind.Basics && !area.TouchPortrait);
            int depth = slots.Max(BinaryTreeSlots.Depth);
            bool insertion = area.Kind == TreeLessonKind.Insert;
            int layers = insertion && !area.Demo ? Mathf.Max(2, depth) : depth;
            float leaves = weights[0];
            float leftLeaves = weights.GetValueOrDefault(BinaryTreeSlots.Left(0));
            float rightLeaves = weights.GetValueOrDefault(BinaryTreeSlots.Right(0));
            bool splitRoot = (insertion || area.Kind == TreeLessonKind.Delete) && leftLeaves > 0 && rightLeaves > 0;
            float centerX = area.CenterX, span = area.Span;
            if (area.Bst)
                span = Mathf.Min(span, area.Demo ? 880 : Mathf.Lerp(928, 1080, Mathf.InverseLerp(2, 4, depth)));
            var columns = area.TouchPortrait ? CompactTreeColumns(slots) : null;
            float firstColumn = area.TouchPortrait ? columns.Values.Min() : 0;
            float lastColumn = area.TouchPortrait ? columns.Values.Max() : 0;
            float columnPitch = area.TouchPortrait ? span / (lastColumn - firstColumn + CompactColumnSpacing) : 0;
            // Dành thêm chỗ cho nhánh có nhiều nút hơn và vẫn giữ chỗ cho nhánh còn lại.
            float leftShare = splitRoot && insertion && !area.Demo
                ? Mathf.Clamp(leftLeaves / leaves, .28f, .72f) : .5f;
            float leftSpan = span * leftShare;
            float leftLane = splitRoot ? leftSpan / leftLeaves : 0;
            float rightLane = splitRoot ? (span - leftSpan) / rightLeaves : 0;
            float lane = area.TouchPortrait ? columnPitch : area.InsertionDemo ? span / 4 :
                splitRoot ? Mathf.Min(leftLane, rightLane) : span / leaves;

            float pitch = area.TouchPortrait ? columnPitch : span / leaves;
            var labelSpace = MeasureLabels(ref area, layers, pitch, conceptHeights);
            var rowY = FitRows(area, layers, lane, labelSpace, out float nodeSize);
            void Assign(int slot, float startX, float laneWidth)
            {
                if (!weights.TryGetValue(slot, out float length)) return;
                int left = BinaryTreeSlots.Left(slot);
                points[slot] = new Vector2(startX + length * laneWidth / 2, rowY[BinaryTreeSlots.Depth(slot)]);
                Assign(left, startX, laneWidth);
                Assign(BinaryTreeSlots.Right(slot), startX + weights.GetValueOrDefault(left, EmptyBranchWidth) * laneWidth, laneWidth);
            }
            if (area.TouchPortrait)
            {
                float step = Mathf.Min(columnPitch, nodeSize * 1.65f);
                float origin = centerX - (firstColumn + lastColumn) / 2 * step;
                foreach (var (slot, column) in columns)
                    points[slot] = new Vector2(origin + column * step, rowY[BinaryTreeSlots.Depth(slot)]);
            }
            else if (area.InsertionDemo)
            {
                // Chừa chỗ cho hàng cuối ngay từ đầu để việc hiện hoặc lấp vị trí này không làm cây dịch chuyển.
                foreach (int slot in slots)
                {
                    int row = BinaryTreeSlots.Depth(slot), count = 1 << row;
                    float x = centerX + span * ((slot - count + 1.5f) / count - .5f);
                    points[slot] = new Vector2(x, rowY[row]);
                }
            }
            else if (splitRoot)
            {
                float leftEdge = centerX - span / 2;
                points[0] = new Vector2(centerX, rowY[0]);
                Assign(BinaryTreeSlots.Left(0), leftEdge, leftLane);
                Assign(BinaryTreeSlots.Right(0), leftEdge + leftSpan, rightLane);
            }
            else Assign(0, centerX - span / 2, lane);
            return nodeSize;
        }

        private static float[] MeasureLabels(ref Area area, int layers, float pitch, IReadOnlyDictionary<int, float> conceptHeights)
        {
            var labelSpace = new float[layers + 1];
            if (area.DfsDemo)
                for (int row = 0; row <= Mathf.Min(1, layers); row++) labelSpace[row] = area.DfsRoleHeight;
            if (area.BfsDemo)
                labelSpace[layers] = BfsLevelGuideOffset + BfsLevelGuideHeight;

            // Trên bàn Tree Basics hoàn chỉnh, các hàng kề nhau lệch ít nhất nửa khoảng dành cho một nút lá.
            float diameterBetweenLabels = pitch - area.ConceptWidth - 8;
            bool cardsFitBetweenNodes = area.Kind == TreeLessonKind.Basics &&
                diameterBetweenLabels >= (area.Demo ? area.DemoDiameter : area.Diameter);
            if (cardsFitBetweenNodes) area.Diameter = Mathf.Min(area.Diameter, diameterBetweenLabels);
            foreach (var (slot, height) in conceptHeights)
            {
                int row = BinaryTreeSlots.Depth(slot);
                float room = height + 9;
                if (cardsFitBetweenNodes)
                    labelSpace[layers] = Mathf.Max(labelSpace[layers], room - (layers - row) * 16);
                else labelSpace[row] = Mathf.Max(labelSpace[row], room);
            }
            return labelSpace;
        }

        private static float[] FitRows(Area area, int layers, float lane, float[] labelSpace, out float nodeSize)
        {
            float top = area.Top, bottom = layers == 0 && area.Kind == TreeLessonKind.Basics ? area.Top : area.Bottom;
            float gapSpace = labelSpace.Take(layers).Sum();
            float edgePadding = area.BfsDemo ? 4 : area.Bst ? (area.Demo ? 5 : 8) : 11;
            float rowGap = area.BfsDemo ? BfsDemoRowGap : 4;
            float radiusScale = area.BfsDemo ? .50f : .55f;
            float nodeLaneShare = area.TouchPortrait ? .96f : area.Bst ? .92f : .87f;
            nodeSize = area.BfsDemo || area.DfsDemo ? area.Diameter : Mathf.Max(16, Mathf.Min(area.Diameter,
                FitNodeDiameter(layers, lane * nodeLaneShare, area.SafeBottom - area.SafeTop, edgePadding, radiusScale,
                    rowGap, labelSpace[layers] + gapSpace)));
            float radius = nodeSize * radiusScale + edgePadding;
            float firstY = area.SafeTop + radius;
            float lastY = Mathf.Max(firstY, area.SafeBottom - radius - labelSpace[layers]);
            if (area.DfsDemo)
            {
                // Giữ hàng cuối cùng phía trên stack và dùng khoảng trống phía trên để dàn cây rộng hơn.
                bottom = lastY;
                top = Mathf.Max(firstY, bottom - layers * nodeSize * 1.35f - gapSpace);
            }
            else if (area.Bst)
            {
                float middle = Mathf.Lerp(firstY, lastY, area.Demo ? .5f : .42f);
                float preferredPitch = area.InsertionDemo ? nodeSize * 1.45f + 10 :
                    Mathf.Max(nodeSize + 14, Mathf.Min(area.Demo ? 140 : 175, lane * .72f + 16));
                float height = Mathf.Min(lastY - firstY, layers * preferredPitch);
                top = Mathf.Clamp(middle - height / 2, firstY, lastY - height);
                bottom = top + height;
            }
            else if (area.Kind == TreeLessonKind.Basics && !area.Demo)
            {
                float middle = (firstY + lastY) / 2;
                float halfTree = Mathf.Min((area.ShortScreen ? 82 : 115) * Mathf.Max(1, layers) / 2f, (lastY - firstY) / 2);
                top = middle - halfTree;
                bottom = layers == 0 ? top : middle + halfTree;
            }
            float pitch = layers == 0 ? 0 : Mathf.Max(0, Mathf.Min((lastY - firstY - gapSpace) / layers,
                Mathf.Max(nodeSize + rowGap, (bottom - top - gapSpace) / layers)));
            var rowY = new float[layers + 1];
            rowY[0] = layers == 0 ? Mathf.Clamp((top + bottom) / 2, firstY, lastY)
                : Mathf.Clamp(top, firstY, Mathf.Max(firstY, lastY - layers * pitch - gapSpace));
            for (int row = 1; row <= layers; row++) rowY[row] = rowY[row - 1] + pitch + labelSpace[row - 1];
            return rowY;
        }

        private static Dictionary<int, float> MeasureBranches(HashSet<int> slots, bool includeSiblings)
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

        private static Dictionary<int, float> CompactTreeColumns(HashSet<int> slots)
        {
            const float branchOffset = .42f;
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
                    float x = lastInRow.TryGetValue(depth, out float neighbor) ? neighbor + CompactColumnSpacing : 0;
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

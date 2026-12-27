using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    // Các phép đo dùng tọa độ từ góc trên trái của content, trước khi cuộn và chạy hiệu ứng.
    internal static class MapJourneyGeometry
    {
        internal const int ArrayTopic = 0;
        private const int LinkedListTopic = 1;
        internal const float TopicHeight = 72;
        internal const float PortraitBlockPadding = 34;
        internal const float PortraitSideGap = 42;
        private const float PortraitBranchWidth = 130;
        private const float ArraySideOffset = 312;
        private const float SideMargin = 8;

        internal static float BranchWidth(bool portrait) => portrait ? PortraitBranchWidth : 215;
        internal static bool IsPortraitLeft(bool upper, bool sideBranch) => upper || sideBranch;

        // Trên màn dọc, ghép các hàng Matrix và Sort, rồi đặt Search bên dưới.
        internal static bool BelowPortraitPair(int topic, bool upper) => topic == ArrayTopic && upper;

        internal static (float Left, Vector2 CaptionBounds) BranchLane(
            float width, bool portrait, int topic, bool upper, bool sideBranch)
        {
            float left = portrait
                ? IsPortraitLeft(upper, sideBranch) ? SideMargin : width - PortraitBranchWidth - SideMargin
                : 26.5f + 230 * topic + (sideBranch ? ArraySideOffset : 0f);
            float min = SideMargin;
            float max = width - SideMargin;
            if (!portrait && topic == ArrayTopic && !upper)
            {
                // Chừa khoảng trống giữa các nhãn của Sort và Matrix đang quay mặt vào nhau.
                const float divider = 134 + ArraySideOffset / 2;
                if (sideBranch) min = divider + SideMargin;
                else max = divider - SideMargin;
            }
            if (!portrait && topic == LinkedListTopic) min = 195; // Chừa chỗ cho điểm Start.
            return (left, new Vector2(min - left, max - left));
        }

        internal static float PortraitBranchTop(int topic, bool upper, float cursor, float mainHeight,
            float center, float branchHeight) =>
            BelowPortraitPair(topic, upper) ? cursor + PortraitBlockPadding + mainHeight + PortraitSideGap
                : topic == ArrayTopic ? cursor + PortraitBlockPadding : center - branchHeight / 2;

        // Cấp mỗi tuyến một điểm nối dọc mép thẻ theo đúng thứ tự các bài học.
        internal static (Vector2 Start, float Spacing) PortraitPorts(float topicLeft, float topicWidth,
            float center, bool left, int routesOnSide, int firstPort)
        {
            float spacing = Mathf.Min(10f, (TopicHeight - 28f) / Mathf.Max(1, routesOnSide - 1));
            float edge = topicLeft + (left ? 4f : topicWidth - 4f);
            return (new Vector2(edge, center + (firstPort - (routesOnSide - 1) / 2f) * spacing), spacing);
        }

        internal static float UpperJoinGap(bool compact) => compact ? 12f : 24f;
        internal static float SideBranchDrop(bool compact) => compact ? 14f : 28f;
        private static float LowerBranchGap(bool compact) => compact ? 12f : 30f;

        internal static (float Top, Vector2? Start) LandscapeBranch(Rect topic, float branchHeight,
            bool upper, bool sideBranch, bool compact)
        {
            if (upper) return (topic.y - UpperJoinGap(compact) - branchHeight, null);
            float top = topic.yMax + LowerBranchGap(compact) + (sideBranch ? SideBranchDrop(compact) : 0);
            float edge = topic.x + topic.width * (sideBranch ? .8f : .5f);
            return (top, new Vector2(edge, topic.yMax - 3f));
        }

        internal static (float TopicY, float ContentHeight, float ArrayStartY) FitLandscape(
            int visibleTopic, float stageHeight, float viewportHeight, float header, bool compact,
            float upperHeight, float lowerHeight)
        {
            float aboveTopic = upperHeight + UpperJoinGap(compact);
            float startOffset = compact ? 4f : 18f;
            float topMargin = compact ? 8f : 10f;
            float minimumY = visibleTopic == ArrayTopic ? aboveTopic + startOffset + topMargin : Mathf.Max(140, aboveTopic + topMargin);
            float belowTopic = 100; // Nhãn Finish kéo xuống dưới trục chính kể cả khi không có nhánh.
            if (lowerHeight > 0)
                belowTopic = TopicHeight + LowerBranchGap(compact) + lowerHeight + (compact ? 10 : 18);

            float maximumY = Mathf.Max(minimumY, viewportHeight - belowTopic);
            float preferredY = stageHeight / 2 - header - TopicHeight / 2;
            float topicY = Mathf.Clamp(preferredY, minimumY, maximumY);
            return (topicY, Mathf.Max(viewportHeight, topicY + belowTopic), topicY - aboveTopic - startOffset);
        }
    }
}

using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class ArraySwapPath
    {
        private const float WrappedFlightScale = .62f;
        private const float MinimumFlightScale = .46f;
        private const float LanePadding = 3;
        internal const float LabelSpace = 19;

        internal static bool LayoutTouchBoard(int count, float width, float availableHeight,
            out float tile, out float gap, out float singleRowFlightHeight)
        {
            const float tileAspect = 104f / 96f;
            const float minimumTile = 48;
            const float padding = 3 * LanePadding + LabelSpace;
            bool wantsTwoRows = count == 8 || count * 56 + 16 > width;
            // Hai hàng đứng yên chia sẻ chiều cao với hai làn di chuyển và dải chỉ số của hàng dưới.
            float maxWrappedTileHeight = (availableHeight - padding) / (2 + 2 * MinimumFlightScale);
            bool shortBoard = maxWrappedTileHeight < minimumTile * tileAspect;
            bool wrapped = wantsTwoRows && !shortBoard;
            singleRowFlightHeight = shortBoard ? Mathf.Max(1, availableHeight) : 0;
            int columns = wrapped ? 4 : Mathf.Max(1, count);
            gap = singleRowFlightHeight > 0
                ? Mathf.Clamp((width - 24 - columns * minimumTile) / Mathf.Max(1, columns - 1), 2, 8) : 8;
            float tileByWidth = (width - 24 - (columns - 1) * gap) / columns;
            float tileHeight = wrapped ? maxWrappedTileHeight : availableHeight + 20;
            if (singleRowFlightHeight > 0)
                // Một hàng nhỏ gọn chừa một làn ở mỗi phía của các ô. Dải chỉ số nằm phía trên.
                tileHeight = (singleRowFlightHeight - 4 * LanePadding) / (1 + 2 * MinimumFlightScale);
            tile = Mathf.Clamp(Mathf.Min(tileByWidth, tileHeight / tileAspect), 1, 68);
            return wrapped;
        }

        internal static float WrappedRowPitch(float tileHeight, float availableHeight)
        {
            // Chừa chỗ cho hai ô di chuyển giữa các hàng và cho dải chỉ số nằm trên hàng dưới.
            float preferredGap = 2 * tileHeight * WrappedFlightScale + 3 * LanePadding + LabelSpace;
            float gap = Mathf.Clamp(availableHeight - 2 * tileHeight, 22, preferredGap);
            return tileHeight + gap;
        }

        internal static void SampleWrapped(float progress, int from, int to, float pitch, float rowPitch,
            float tileWidth, float tileHeight, out Vector2 a, out Vector2 b, out float scale)
        {
            Vector2 start = BubbleLessonView.ArraySlotPoint(from, 4, pitch, rowPitch);
            Vector2 end = BubbleLessonView.ArraySlotPoint(to, 4, pitch, rowPitch);
            // Tách hai ô ra trước khi chúng đi qua nhau. Khi tua ngược, chúng đi lại đúng đường hoán đổi này.
            const float liftTime = .22f;
            float lift = Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1 - progress) / liftTime);
            float travel = Mathf.SmoothStep(0, 1, (progress - liftTime) / (1 - 2 * liftTime));
            a = Vector2.Lerp(start, end, travel);
            b = Vector2.Lerp(end, start, travel);
            if (start.x == end.x)
            {
                // Chuyển động hoán đổi theo chiều dọc nằm gọn trong hai nửa của cùng cột.
                scale = Mathf.Lerp(1, MinimumFlightScale, lift);
                a.x -= tileWidth * .25f * lift;
                b.x += tileWidth * .25f * lift;
                return;
            }

            float gap = rowPitch - tileHeight;
            float flyingHeight = Mathf.Min(tileHeight * WrappedFlightScale, (gap - 3 * LanePadding - LabelSpace) / 2);
            scale = Mathf.Lerp(1, flyingHeight / tileHeight, lift);
            // PlaceTile co giãn quanh tâm. Đây là tọa độ góc trên trái trước khi co giãn.
            float nearLane = tileHeight / 2 + LanePadding + flyingHeight / 2;
            float farLane = nearLane + flyingHeight + LanePadding;
            a.y = Mathf.Lerp(a.y, nearLane, lift);
            b.y = Mathf.Lerp(b.y, farLane, lift);
        }

        internal static void Sample(float progress, int distance, float tileWidth, float tileHeight, float stageHeight,
            out float horizontal, out float arc, out float scale, float singleRowFlightHeight = 0)
        {
            horizontal = Mathf.SmoothStep(0, 1, progress);
            arc = Mathf.Sin(horizontal * Mathf.PI) * Mathf.Clamp(tileWidth * .55f, 18, 78);
            scale = 1;
            if (distance <= 1 && singleRowFlightHeight <= 0) return;

            float clearance = singleRowFlightHeight > 0 ? LanePadding : 8;
            float headroom = singleRowFlightHeight > 0 ? singleRowFlightHeight : stageHeight;
            if (singleRowFlightHeight > 0)
                clearance = Mathf.Min(clearance, Mathf.Max(0, (headroom - tileHeight) / 8));
            float flyingHeight = Mathf.Min(tileHeight, headroom / 2 - tileHeight / 2 - 2 * clearance);
            if (singleRowFlightHeight > 0) flyingHeight = Mathf.Max(.01f, flyingHeight);
            float lift = Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1 - progress) / .2f);
            arc = ((tileHeight + flyingHeight) / 2 + clearance) * lift;
            scale = Mathf.Lerp(1, flyingHeight / tileHeight, lift);
            // Nâng ô lên hết trước khi cho nó đi qua các ô nằm giữa.
            horizontal = Mathf.SmoothStep(0, 1, (progress - .17f) / .66f);
        }
    }
}

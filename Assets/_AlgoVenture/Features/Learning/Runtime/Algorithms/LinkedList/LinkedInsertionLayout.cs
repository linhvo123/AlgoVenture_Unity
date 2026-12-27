using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    // Dùng cùng vị trí cổng để vẽ dây và nhận đích thả trong bài chèn và xóa.
    internal readonly struct LinkedInsertionLayout
    {
        private readonly bool _portrait;
        internal LinkedInsertionLayout(bool portrait) => _portrait = portrait;

        internal float CardWidth => _portrait ? 144 : 160;
        internal Vector2 OutputOffset => _portrait ? new Vector2(0, 40) : new Vector2(51, -2);
        internal Vector2 InputOffset => _portrait ? new Vector2(0, -58) : new Vector2(-77, -2);
        internal Vector2 HeadInputOffset => _portrait ? new Vector2(-42, -58) : new Vector2(-23, -64);
        internal Vector2 NullInput(Vector2 center) => center - (_portrait ? new Vector2(0, 35) : new Vector2(52, 0));
        internal Vector2 BypassOffset(int offset) =>
            _portrait ? new Vector2(72, -26 + offset * 28) : new Vector2(-42 + offset * 28, 64);

        internal static bool InBox(Vector2 delta, float x, float y) => Mathf.Abs(delta.x) <= x && Mathf.Abs(delta.y) <= y;

        internal static bool HitsNull(Vector2 delta) => InBox(delta, 65, 41);
        internal static bool HitsBypass(Vector2 delta) => InBox(delta, 31, 30);

        internal bool HitsNode(Vector2 delta, bool hasHeadSocket) =>
            InBox(delta, CardWidth / 2 + 9, _portrait ? 63 : 66) ||
            InBox(delta - InputOffset, 32, 31) ||
            hasHeadSocket && InBox(delta - HeadInputOffset, 32, 31);

        internal Vector2[] DirectLink(Vector2 start, Vector2 end)
        {
            var points = new Vector2[7];
            var slack = (_portrait ? Vector2.right : Vector2.up) * Mathf.Min(14, Vector2.Distance(start, end) * .075f);
            for (int i = 0; i < points.Length; i++)
            {
                float t = i / (float)(points.Length - 1);
                points[i] = Vector2.Lerp(start, end, t) + slack * Mathf.Sin(t * Mathf.PI);
            }
            return points;
        }

        internal Vector2[] BypassLink(int index, Vector2 start, Vector2 socket, float inset, Vector2 boardSize)
        {
            if (_portrait)
            {
                float lane = Mathf.Min(boardSize.x - 18, 292 + index * 10);
                var exit = start + new Vector2(0, 48);
                return new[] { start, exit, new Vector2(lane, exit.y), new Vector2(lane, socket.y), socket + new Vector2(inset, 0) };
            }
            else
            {
                float lane = Mathf.Min(boardSize.y - 10, Mathf.Max(292 + index * 18, start.y + 134));
                var exit = start + new Vector2(61, 0);
                return new[] { start, exit, new Vector2(exit.x, lane), new Vector2(socket.x, lane), socket + new Vector2(0, inset) };
            }
        }
    }
}

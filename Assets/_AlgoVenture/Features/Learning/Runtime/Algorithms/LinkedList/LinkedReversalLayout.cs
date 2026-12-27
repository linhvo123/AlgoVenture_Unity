using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;
using static AlgoVenture.Core.LinkedReversal;

namespace AlgoVenture.Features.Learning
{
    // Một bố cục cho cả trạng thái trước và sau khi di chuyển con trỏ trong cùng khung hình.
    internal readonly struct LinkedReversalLayout
    {
        internal const int LeftNull = -1, RightNull = -2;
        private readonly bool _portrait;
        private readonly IReadOnlyList<int> _lost;
        private readonly float _compact, _lift;
        private readonly DemoFocus _focus;

        internal LinkedReversalLayout(bool portrait, IReadOnlyList<int> lost = null, float compact = 0,
            DemoFocus focus = DemoFocus.None, float lift = 0)
        {
            _portrait = portrait;
            _lost = lost;
            _compact = compact;
            _focus = focus;
            _lift = lift;
        }

        internal Vector2 Point(int key, LinkedReversal shown)
        {
            int count = shown.Values.Count;
            int index = key < 0 ? -1 : Index(shown, key);
            float x = key == LeftNull ? 70 : key == RightNull ? count * 300 + 250 : 280 + index * 300;
            var lost = _lost;
            if (_compact > 0 && lost != null && lost.Count > 0 && !lost.Contains(key))
            {
                int removedBefore = key == RightNull ? lost.Count : lost.Count(value => Index(shown, value) < index);
                x += (lost.Count * 150 - removedBefore * 300) * _compact;
            }
            var point = _portrait ? new Vector2(190, 85 + (x - 70) * .56f) : new Vector2(x + 35, 280);
            return point + Vector2.down * Lift(key, shown);
        }

        private float Lift(int key, LinkedReversal state) => _focus switch
        {
            DemoFocus.Prev when key == LeftNull => _lift,
            DemoFocus.Curr when key == state.Current => _lift,
            DemoFocus.Next when key == (state.At(Pointer.Next) ?? RightNull) => _lift,
            _ => 0
        };

        internal static int Index(LinkedReversal state, int value)
        {
            for (int i = 0; i < state.Values.Count; i++)
                if (state.Values[i] == value) return i;
            return -1;
        }

        internal static bool Backwards(LinkedReversal state, int value)
        {
            int? next = state.Link(value);
            return next.HasValue ? Index(state, next.Value) < Index(state, value) : state.Values[^1] != value;
        }

        internal Vector2 Port(int value, LinkedReversal state, bool output)
        {
            var p = Point(value, state);
            int sign = Backwards(state, value) ? -1 : 1;
            if (_portrait) return p + (output ? new Vector2(0, sign > 0 ? 45 : -43) : new Vector2(0, -62 * sign));
            return p + new Vector2((output ? 51 : -77) * sign, -2);
        }

        internal Vector2[] Path(LinkedReversal state, int value)
        {
            int index = Index(state, value);
            int? to = state.Link(value);
            bool backward = Backwards(state, value);
            bool otherBack = to.HasValue ? Backwards(state, to.Value) : backward;
            float exit = backward ? -1 : 1, enter = otherBack ? 1 : -1;
            Vector2 from = Port(value, state, true);
            Vector2 end;
            if (to.HasValue) end = Port(to.Value, state, false);
            else
            {
                end = Point(backward ? LeftNull : RightNull, state);
                end += _portrait ? new Vector2(0, enter * 31) : new Vector2(enter * 47, -2);
            }
            if (to.HasValue) end += _portrait ? new Vector2(0, enter * 12) : new Vector2(enter * 12, 0);
            int targetIndex = to.HasValue ? Index(state, to.Value) : backward ? -1 : state.Values.Count;
            if (Mathf.Abs(index - targetIndex) == 1 && backward == otherBack) return new[] { from, end };
            if (_portrait)
            {
                float lane = 92 - index * 7;
                float startY = from.y + 19 * exit, endY = end.y + 18 * enter;
                return new[] { from, new Vector2(from.x, startY), new Vector2(lane, startY), new Vector2(lane, endY), new Vector2(end.x, endY), end };
            }
            float x0 = from.x + exit * 43, x1 = end.x + enter * 28, y = 388 + index * 15;
            return new[] { from, new Vector2(x0, from.y), new Vector2(x0, y), new Vector2(x1, y), new Vector2(x1, end.y), end };
        }

        internal Vector2 PointerPoint(LinkedReversal state, int card)
        {
            var pointer = (Pointer)card;
            int key = _focus switch
            {
                DemoFocus.Prev when pointer == Pointer.Prev => LeftNull,
                DemoFocus.Next when pointer == Pointer.Next && !state.At(pointer).HasValue => RightNull,
                _ => state.PointerAnchor(pointer)
            };
            var p = Point(key, state);
            p.y += Lift(key, state);
            Vector2 anchor = _portrait ? new Vector2(355, p.y + 44) : new Vector2(p.x, 168);
            if (!state.At(pointer).HasValue && key >= 0)
            {
                // Xếp các thẻ ngoài phạm vi sau thẻ ở ranh giới và để lộ nhãn của từng thẻ.
                int depth = state.Current.HasValue || pointer == Pointer.Curr ? 1 : 2;
                anchor.y -= depth * (_portrait ? 50 : 42);
            }
            return anchor;
        }

        internal Rect PointerSlot(LinkedReversal state, int key)
        {
            var p = Point(key, state);
            float x = _portrait ? 355 : p.x, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            for (int i = 0; i <= (int)Pointer.Next; i++)
            {
                if (state.PointerAnchor((Pointer)i) != key) continue;
                float y = PointerPoint(state, i).y;
                minY = Mathf.Min(y, minY);
                maxY = Mathf.Max(y, maxY);
            }
            if (float.IsPositiveInfinity(minY)) minY = maxY = _portrait ? p.y + 44 : 168;
            float width = _portrait ? 170 : 133, pad = _portrait ? 35 : 30;
            return new Rect(x - width / 2, minY - pad, width, maxY - minY + 2 * pad + 5);
        }

        internal static int? TargetAt(Vector2 point, Dictionary<int, Rect> boxes)
        {
            int? key = null;
            float nearest = float.PositiveInfinity;
            foreach (var entry in boxes)
            {
                if (!entry.Value.Contains(point)) continue;
                float distance = (point - entry.Value.center).sqrMagnitude;
                if (distance >= nearest) continue;
                key = entry.Key;
                nearest = distance;
            }
            return key;
        }
    }
}

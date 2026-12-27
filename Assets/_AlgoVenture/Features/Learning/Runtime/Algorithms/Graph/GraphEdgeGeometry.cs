using System.Collections.Generic;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class GraphEdgeGeometry
    {
        // Dùng cùng số đoạn với GraphLinkGraphic khi kiểm tra va chạm trên đường cong.
        internal const int Segments = 32;

        internal static Vector2 CurvePoint(Vector2 start, Vector2 bend, Vector2 end, float t) =>
            Vector2.Lerp(Vector2.Lerp(start, bend, t), Vector2.Lerp(bend, end, t), t);

        internal static (Rect Bounds, Vector2[] Points) SampleEdge(Vector2 from, Vector2 control, Vector2 to, float trim)
        {
            from = GraphLinkGraphic.Trim(from, control, trim);
            to = GraphLinkGraphic.Trim(to, control, trim);
            var points = new Vector2[Segments + 1];
            Vector2 min = from, max = from;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 point = points[i] = CurvePoint(from, control, to, (float)i / Segments);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return (UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y), points);
        }

        internal static bool AvoidsCenteredWeights(Vector2 from, Vector2 control, Vector2 to, List<Vector2> centeredWeights, float radius)
        {
            float radiusSquared = radius * radius;
            Vector2 previous = from;
            for (int i = 1; i <= Segments; i++)
            {
                Vector2 next = CurvePoint(from, control, to, (float)i / Segments);
                foreach (var weight in centeredWeights)
                    if (SegmentNearWeight(previous, next, weight, radiusSquared)) return false;
                previous = next;
            }
            return true;
        }

        internal static bool SegmentNearWeight(Vector2 from, Vector2 to, Vector2 weight, float radiusSquared)
        {
            Vector2 segment = to - from;
            float fraction = Mathf.Clamp01(Vector2.Dot(weight - from, segment) / Mathf.Max(.001f, segment.sqrMagnitude));
            return (weight - (from + fraction * segment)).sqrMagnitude < radiusSquared;
        }

        internal static bool SegmentTouchesBounds(Vector2 from, Vector2 to, Rect bounds)
        {
            if (Mathf.Max(from.x, to.x) < bounds.xMin || Mathf.Min(from.x, to.x) > bounds.xMax ||
                Mathf.Max(from.y, to.y) < bounds.yMin || Mathf.Min(from.y, to.y) > bounds.yMax) return false;
            float start = 0, end = 1;
            Vector2 delta = to - from;
            return ClipAxis(from.x, delta.x, bounds.xMin, bounds.xMax, ref start, ref end) &&
                ClipAxis(from.y, delta.y, bounds.yMin, bounds.yMax, ref start, ref end);
        }

        private static bool ClipAxis(float origin, float delta, float min, float max, ref float start, ref float end)
        {
            if (Mathf.Abs(delta) < .001f) return origin >= min && origin <= max;
            float a = (min - origin) / delta, b = (max - origin) / delta;
            start = Mathf.Max(start, Mathf.Min(a, b));
            end = Mathf.Min(end, Mathf.Max(a, b));
            return start <= end;
        }
    }
}

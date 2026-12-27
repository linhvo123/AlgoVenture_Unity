using System.Collections.Generic;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class LinkedWireGeometry
    {
        private static readonly (float Advance, float Width)[] CableHead =
        {
            (.08f, .45f), (.14f, .49f), (.20f, .71f), (.27f, .96f), (.33f, 1),
            (.43f, .93f), (.61f, .70f), (.79f, .45f), (.93f, .26f), (.98f, .14f), (1, 0)
        };

        internal static Vector2[] RoundCorners(Vector2[] points, bool cableStyle, float scale)
        {
            if (points.Length <= 2) return points;
            var path = new List<Vector2>(points.Length * 4) { points[0] };
            for (int i = 1; i < points.Length - 1; i++)
            {
                Vector2 corner = points[i];
                Vector2 before = points[i - 1] - corner;
                Vector2 after = points[i + 1] - corner;
                float radius = Mathf.Min(cableStyle ? 21 * scale : 8, Mathf.Min(before.magnitude, after.magnitude) / 3);
                if (radius < .5f) continue;
                Vector2 start = corner + before.normalized * radius;
                Vector2 end = corner + after.normalized * radius;
                for (int j = 0; j <= 4; j++)
                {
                    float t = j / 4f;
                    path.Add(Vector2.Lerp(Vector2.Lerp(start, corner, t), Vector2.Lerp(corner, end, t), t));
                }
            }
            path.Add(points[points.Length - 1]);
            return path.ToArray();
        }

        // Chuyển từ tọa độ góc trái trên của bảng sang hệ tọa độ mesh.
        internal static List<(Vector2 Point, float Half)> CableProfile(Vector2 origin, Vector2[] points, bool arrow, float scale)
        {
            float shaftHalf = 6 * scale;
            var path = new List<(Vector2 Point, float Half)>(points.Length + CableHead.Length);
            float length = 0;
            foreach (Vector2 point in points)
            {
                Vector2 next = origin + new Vector2(point.x, -point.y);
                if (path.Count > 0)
                {
                    float step = Vector2.Distance(path[^1].Point, next);
                    if (step < .2f) continue;
                    length += step;
                }
                path.Add((next, shaftHalf));
            }
            if (path.Count < 2) return path;

            if (arrow && length >= 6 * scale)
            {
                Vector2 tip = path[^1].Point;
                Vector2 axis = (tip - path[^2].Point).normalized;
                float run = 0;
                for (int i = path.Count - 1; i > 0; i--)
                {
                    Vector2 segment = path[i].Point - path[i - 1].Point;
                    if (Vector2.Dot(axis, segment.normalized) < .83f) break;
                    run += segment.magnitude;
                }
                // Giữ đầu mũi tên trên đoạn cuối của khúc cua gấp để nó vẫn hướng vào điểm nối.
                float arrowLength = Mathf.Min(28 * scale, length * .55f, run);
                float trim = arrowLength;
                while (Vector2.Distance(path[^1].Point, path[^2].Point) < trim && path.Count > 2)
                {
                    trim -= Vector2.Distance(path[^1].Point, path[^2].Point);
                    path.RemoveAt(path.Count - 1);
                }
                Vector2 head = Vector2.MoveTowards(path[^1].Point, path[^2].Point, trim);
                path[^1] = (head, shaftHalf);
                float arrowHalf = Mathf.Clamp(arrowLength * .50f, shaftHalf, 14 * scale);
                foreach (var sample in CableHead)
                {
                    float half = Mathf.Lerp(shaftHalf, arrowHalf * sample.Width, Mathf.InverseLerp(.08f, .33f, sample.Advance));
                    path.Add((Vector2.Lerp(head, tip, sample.Advance), half));
                }
            }
            return path;
        }

        internal static bool HitTest(Vector2[] path, Vector2 point, float radius)
        {
            for (int i = 1; i < path.Length; i++)
            {
                Vector2 start = path[i - 1], segment = path[i] - start;
                float t = Vector2.Dot(point - start, segment) / Mathf.Max(.01f, segment.sqrMagnitude);
                if ((point - start - segment * Mathf.Clamp01(t)).sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        internal static Vector2 PointAlong(Vector2[] path, float t)
        {
            float distance = 0;
            for (int i = 1; i < path.Length; i++) distance += Vector2.Distance(path[i - 1], path[i]);
            float remaining = distance * t;
            for (int i = 1; i < path.Length; i++)
            {
                float length = Vector2.Distance(path[i - 1], path[i]);
                if (remaining <= length && length > 0) return Vector2.Lerp(path[i - 1], path[i], remaining / length);
                remaining -= length;
            }
            return path[^1];
        }
    }
}

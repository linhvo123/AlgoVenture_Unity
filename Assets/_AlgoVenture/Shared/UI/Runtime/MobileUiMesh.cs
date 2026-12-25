using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    /// <summary>Hình học giao diện có dải chuyển độ trong suốt ở rìa, đo theo pixel sau khi hiển thị trên màn hình.</summary>
    public static class MobileUiMesh
    {
        public static float PixelSize(RectTransform rect, Canvas canvas)
        {
            var root = canvas ? canvas.rootCanvas : null;
            if (root && root.renderMode != RenderMode.WorldSpace)
            {
                var canvasUnits = root.transform.InverseTransformVector(rect.TransformVector(Vector3.right));
                return 1 / Mathf.Max(.01f, canvasUnits.magnitude * root.scaleFactor);
            }
            var camera = root ? root.worldCamera : null;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, rect.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(Vector3.right));
            return 1 / Mathf.Max(.01f, Vector2.Distance(origin, right));
        }

        private static Color32 Clear(Color32 color) => new(color.r, color.g, color.b, 0);

        public static void Stroke(VertexHelper mesh, IReadOnlyList<Vector2> points, float width,
            Color32 color, float feather, bool closed = false)
        {
            int count = points.Count;
            if (count < 2 || width <= 0) return;
            int first = mesh.currentVertCount;
            float inner = Mathf.Max(0, width / 2 - feather), outer = width / 2 + feather;
            for (int i = 0; i < count; i++)
            {
                var incoming = (points[i] - points[(i + count - 1) % count]).normalized;
                var outgoing = (points[(i + 1) % count] - points[i]).normalized;
                if (!closed && i == 0) incoming = outgoing;
                if (!closed && i == count - 1) outgoing = incoming;
                var normal = new Vector2(-incoming.y - outgoing.y, incoming.x + outgoing.x).normalized;
                float projection = Vector2.Dot(normal, new Vector2(-outgoing.y, outgoing.x));
                normal /= Mathf.Max(.45f, projection);
                mesh.AddVert(points[i] - normal * outer, Clear(color), Vector2.zero);
                mesh.AddVert(points[i] - normal * inner, color, Vector2.zero);
                mesh.AddVert(points[i] + normal * inner, color, Vector2.zero);
                mesh.AddVert(points[i] + normal * outer, Clear(color), Vector2.zero);
            }
            for (int i = 0; i < (closed ? count : count - 1); i++)
                Join(mesh, first + i * 4, first + ((i + 1) % count) * 4, 4);
            if (!closed)
            {
                Cap(mesh, points[0], points[0] - points[1], width / 2, color, feather);
                Cap(mesh, points[count - 1], points[count - 1] - points[count - 2], width / 2, color, feather);
            }
        }

        private static void Cap(VertexHelper mesh, Vector2 center, Vector2 direction, float radius, Color32 color, float feather)
        {
            float angle = Mathf.Atan2(direction.y, direction.x) - Mathf.PI / 2;
            int segments = Mathf.Clamp(Mathf.CeilToInt(Mathf.PI * radius / Mathf.Max(feather * 3, .1f)), 6, 32);
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float a = angle + Mathf.PI * i / segments;
                Vector2 normal = new(Mathf.Cos(a), Mathf.Sin(a));
                mesh.AddVert(center + normal * Mathf.Max(0, radius - feather), color, Vector2.zero);
                mesh.AddVert(center + normal * (radius + feather), Clear(color), Vector2.zero);
                if (i == 0) continue;
                int previous = first + 2 * i - 1;
                mesh.AddTriangle(first, previous, previous + 2);
                Join(mesh, previous, previous + 2, 2);
            }
        }

        public static void Fill(VertexHelper mesh, IReadOnlyList<Vector2> points, Vector2 center, Color32 color)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            foreach (var point in points) mesh.AddVert(point, color, Vector2.zero);
            for (int i = 0; i < points.Count; i++)
                mesh.AddTriangle(first, first + i + 1, first + (i + 1) % points.Count + 1);
        }

        public static void RoundedRect(VertexHelper mesh, Rect rect, float radius, Color32 color, float feather)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            radius = Mathf.Clamp(radius, 0, Mathf.Min(rect.width, rect.height) / 2);
            int segments = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(radius / Mathf.Max(feather, .01f)) * 2), 4, 32);
            int count = 4 * (segments + 1), first = mesh.currentVertCount;
            mesh.AddVert(rect.center, color, Vector2.zero);
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 center = new(corner is 0 or 3 ? rect.xMax - radius : rect.xMin + radius,
                    corner < 2 ? rect.yMax - radius : rect.yMin + radius);
                for (int step = 0; step <= segments; step++)
                {
                    float a = (corner + step / (float)segments) * Mathf.PI / 2;
                    var normal = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    mesh.AddVert(center + normal * Mathf.Max(0, radius - feather), color, Vector2.zero);
                    mesh.AddVert(center + normal * (radius + feather), Clear(color), Vector2.zero);
                }
            }
            for (int i = 0; i < count; i++)
            {
                int a = first + 1 + 2 * i, b = first + 1 + 2 * ((i + 1) % count);
                mesh.AddTriangle(first, a, b);
                Join(mesh, a, b, 2);
            }
        }

        private static void Join(VertexHelper mesh, int a, int b, int count)
        {
            for (int i = 0; i < count - 1; i++)
            {
                mesh.AddTriangle(a + i, b + i, a + i + 1);
                mesh.AddTriangle(a + i + 1, b + i, b + i + 1);
            }
        }
    }
}

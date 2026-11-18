using System.Collections.Generic;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LinkedConstructionWire : MaskableGraphic
    {
        internal static readonly Color32 IdleCable = new Color32(149, 103, 217, 255);
        internal static readonly Color32 HeldCable = new Color32(175, 130, 245, 255);
        private static readonly (float Advance, float Width)[] CableHead =
        {
            (.08f, .45f), (.14f, .49f), (.20f, .71f), (.27f, .96f), (.33f, 1),
            (.43f, .93f), (.61f, .70f), (.79f, .45f), (.93f, .26f), (.98f, .14f), (1, 0)
        };

        private readonly List<(Vector2[] Points, bool Highlight, bool Arrow)> _paths = new();
        private readonly List<Vector2> _strokePoints = new();
        internal Color32 StrokeColor = IdleCable;
        internal Color32 HighlightColor = new Color32(79, 206, 147, 255);
        internal float CableScale = 1;
        internal bool CableStyle = true;

        internal void Clear() => _paths.Clear();
        internal void Add(bool highlight, params Vector2[] points) => Add(highlight, true, points);

        internal void Add(bool highlight, bool arrow, params Vector2[] points)
        {
            if (points.Length <= 2)
            {
                _paths.Add((points, highlight, arrow));
                return;
            }
            var path = new List<Vector2>(points.Length * 4) { points[0] };
            for (int i = 1; i < points.Length - 1; i++)
            {
                Vector2 corner = points[i];
                Vector2 before = points[i - 1] - corner;
                Vector2 after = points[i + 1] - corner;
                float radius = Mathf.Min(CableStyle ? 21 * CableScale : 8, Mathf.Min(before.magnitude, after.magnitude) / 3);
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
            _paths.Add((path.ToArray(), highlight, arrow));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Vector2 origin = new Vector2(rectTransform.rect.xMin, rectTransform.rect.yMax);
            float feather = UnityEngine.Device.Application.isMobilePlatform ? .65f * MobileUiMesh.PixelSize(rectTransform, canvas) : 0;
            foreach (var path in _paths)
            {
                var points = path.Points;
                var ink = path.Highlight ? HighlightColor : StrokeColor;
                if (CableStyle)
                {
                    DrawCable(mesh, origin, points, ink, path.Arrow, CableScale, feather);
                    continue;
                }
                const float halfWidth = 1.25f;
                if (feather > 0)
                {
                    _strokePoints.Clear();
                    foreach (Vector2 point in points)
                    {
                        Vector2 next = origin + new Vector2(point.x, -point.y);
                        if (_strokePoints.Count == 0 || (next - _strokePoints[^1]).sqrMagnitude >= .04f)
                            _strokePoints.Add(next);
                    }
                    MobileUiMesh.Stroke(mesh, _strokePoints, 2 * halfWidth, ink, feather);
                    continue;
                }
                for (int i = 1; i < points.Length; i++)
                {
                    Vector2 start = origin + new Vector2(points[i - 1].x, -points[i - 1].y);
                    Vector2 end = origin + new Vector2(points[i].x, -points[i].y);
                    if ((end - start).sqrMagnitude < .04f) continue;
                    Vector2 direction = (end - start).normalized;
                    Vector2 half = new Vector2(-direction.y, direction.x) * halfWidth;
                    Vector2 lineEnd = end + direction * halfWidth;
                    int vertex = mesh.currentVertCount;
                    Add(mesh, start - half, ink);
                    Add(mesh, start + half, ink);
                    Add(mesh, lineEnd + half, ink);
                    Add(mesh, lineEnd - half, ink);
                    mesh.AddTriangle(vertex, vertex + 2, vertex + 1);
                    mesh.AddTriangle(vertex, vertex + 3, vertex + 2);
                }
            }
        }

        private static void DrawCable(VertexHelper mesh, Vector2 origin, Vector2[] points, Color32 fill, bool arrow, float scale,
            float pixelFeather)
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
            if (path.Count < 2) return;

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
                // Keep the head on the final leg of tight bends so it still points into its socket.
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

            var shadow = new Color32(44, 29, 72, 100);
            var border = new Color32(54, 34, 82, 255);
            Color32 light = Color32.Lerp(fill, new Color32(255, 244, 255, 255), .43f);
            Color32 shade = Color32.Lerp(fill, border, .23f);
            float feather = pixelFeather > 0 ? pixelFeather : 1.35f * scale;
            AddRibbon(mesh, path, 0, feather, new Vector2(0, -2.8f * scale), shadow, shadow);
            AddRibbon(mesh, path, 0, feather, Vector2.zero, border, border);
            AddRibbon(mesh, path, 2.15f * scale, feather, Vector2.zero, shade, light);
        }

        private static void AddRibbon(VertexHelper mesh, List<(Vector2 Point, float Half)> path, float inset, float feather, Vector2 shift,
            Color32 shade, Color32 light)
        {
            var clearShade = new Color32(shade.r, shade.g, shade.b, 0);
            var clearLight = new Color32(light.r, light.g, light.b, 0);
            int first = mesh.currentVertCount;
            for (int i = 0; i < path.Count; i++)
            {
                Vector2 point = path[i].Point;
                Vector2 before = (point - path[Mathf.Max(0, i - 1)].Point).normalized;
                Vector2 after = (path[Mathf.Min(i + 1, path.Count - 1)].Point - point).normalized;
                Vector2 tangent = (before + after).normalized;
                if (tangent == Vector2.zero) tangent = after;
                Vector2 normal = new Vector2(-tangent.y, tangent.x);
                Vector2 center = point + shift;
                float half = Mathf.Max(0, path[i].Half - inset);
                bool visible = half > 0;
                Add(mesh, center - normal * (half + feather), clearShade);
                Add(mesh, center - normal * half, visible ? shade : clearShade);
                Add(mesh, center + normal * half, visible ? light : clearLight);
                Add(mesh, center + normal * (half + feather), clearLight);
                if (i == 0) continue;
                int edge = first + i * 4;
                for (int j = 0; j < 3; j++)
                {
                    int prior = edge - 4 + j;
                    mesh.AddTriangle(prior, edge + j, prior + 1);
                    mesh.AddTriangle(prior + 1, edge + j, edge + j + 1);
                }
            }
        }

        private static void Add(VertexHelper mesh, Vector2 point, Color32 color) => mesh.AddVert(point, color, Vector2.zero);
    }
}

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
            _paths.Add((LinkedWireGeometry.RoundCorners(points, CableStyle, CableScale), highlight, arrow));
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
            var path = LinkedWireGeometry.CableProfile(origin, points, arrow, scale);
            if (path.Count < 2) return;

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

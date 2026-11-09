using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SortGuideArrow : MaskableGraphic
    {
        private const float ShaftHalfWidth = 4.5f;
        private const float HeadHalfWidth = 10f;
        internal const float HeadLength = 13f;
        private const float OutlineHalfWidth = 1f;
        private static readonly Color32 Fill = new Color32(255, 223, 83, 255);
        private static readonly Color32 Ink = new Color32(48, 39, 71, 255);
        private static readonly Color32 TransparentInk = new Color32(48, 39, 71, 0);
        private readonly List<Vector2> _route = new List<Vector2>(97);
        private readonly List<Vector2> _contour = new List<Vector2>(208);
        private Vector2[] _points;
        private bool _doubleHead;

        internal bool IsSwap { private get; set; }

        internal void SetRoute(bool doubleHead, params Vector2[] points)
        {
            _doubleHead = doubleHead;
            _points = points;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = rectTransform.rect;
            if (bounds.width <= 0 || bounds.height <= 0) return;

            if (_points == null) BuildRoute(bounds.width, bounds.height);
            else BuildRoundedRoute(_points);
            _contour.Clear();
            int last = _route.Count - 1;
            for (int i = 0; i <= last; i++)
            {
                Vector2 normal = Perpendicular(Tangent(i));
                Vector2 outer = _route[i] + normal * ShaftHalfWidth;
                Vector2 inner = _route[i] - normal * ShaftHalfWidth;
                _contour.Add(outer);
                AddVertex(mesh, bounds, outer, Fill);
                AddVertex(mesh, bounds, inner, Fill);
                if (i > 0) AddQuad(mesh, i * 2 - 2, i * 2 - 1, i * 2 + 1, i * 2);
            }

            AddHead(mesh, bounds, _route[last], Tangent(last), last * 2, last * 2 + 1);
            for (int i = last; i >= 0; i--)
                _contour.Add(_route[i] - Perpendicular(Tangent(i)) * ShaftHalfWidth);

            Vector2 start = _route[0], forward = Tangent(0);
            if (_points == null ? !IsSwap : _doubleHead) AddHead(mesh, bounds, start, -forward, 1, 0);
            else AddTail(mesh, bounds, start, forward);

            AddOutline(mesh, bounds);
        }

        private void BuildRoundedRoute(Vector2[] points)
        {
            _route.Clear();
            _route.Add(points[0]);
            for (int i = 1; i < points.Length - 1; i++)
            {
                var corner = points[i];
                var incoming = corner - points[i - 1];
                var outgoing = points[i + 1] - corner;
                float radius = Mathf.Min(12, Mathf.Min(incoming.magnitude, outgoing.magnitude) / 3);
                var start = corner - incoming.normalized * radius;
                var end = corner + outgoing.normalized * radius;
                for (int j = 0; j <= 12; j++)
                {
                    float t = j / 12f, u = 1 - t;
                    _route.Add(u * u * start + 2 * u * t * corner + t * t * end);
                }
            }
            _route.Add(points[points.Length - 1]);
        }

        // The web guide draws its centerline in layout units before adding the shaft and heads.
        private void BuildRoute(float width, float height)
        {
            _route.Clear();
            float left = width / 30f, right = width * 29f / 30f;
            if (IsSwap)
            {
                var start = new Vector2(left, height * 5f / 6f);
                var end = new Vector2(right, start.y);
                var control1 = new Vector2(width * 46f / 240f, height * 2f / 72f);
                var control2 = new Vector2(width * 186f / 240f, control1.y);
                const int steps = 96;
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps, u = 1 - t;
                    _route.Add(u * u * u * start + 3 * u * u * t * control1 +
                        3 * u * t * t * control2 + t * t * t * end);
                }
                return;
            }

            float top = height * .15f, bottom = height * .8f;
            float radius = Mathf.Min(14, (right - left) / 4);
            _route.Add(new Vector2(left, bottom));
            AddBend(new Vector2(left + radius, top + radius), radius, Mathf.PI);
            AddBend(new Vector2(right - radius, top + radius), radius, Mathf.PI * 1.5f);
            _route.Add(new Vector2(right, bottom));
        }

        private void AddBend(Vector2 center, float radius, float startAngle)
        {
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                float angle = startAngle + i * Mathf.PI / (2 * steps);
                _route.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }

        private void AddHead(VertexHelper mesh, Rect bounds, Vector2 center, Vector2 forward, int outer, int inner)
        {
            Vector2 wing = Perpendicular(forward) * HeadHalfWidth;
            int first = mesh.currentVertCount;
            _contour.Add(center + wing);
            _contour.Add(center + forward * HeadLength);
            _contour.Add(center - wing);
            for (int i = _contour.Count - 3; i < _contour.Count; i++)
                AddVertex(mesh, bounds, _contour[i], Fill);
            // Use the shaft's edge vertices so the head and shaft share the same boundary.
            mesh.AddTriangle(first, first + 1, outer);
            mesh.AddTriangle(outer, first + 1, inner);
            mesh.AddTriangle(inner, first + 1, first + 2);
        }

        private void AddTail(VertexHelper mesh, Rect bounds, Vector2 center, Vector2 forward)
        {
            const int steps = 16;
            Vector2 normal = Perpendicular(forward);
            int hub = mesh.currentVertCount;
            AddVertex(mesh, bounds, center, Fill);
            int previous = 1;
            for (int i = 1; i < steps; i++)
            {
                float angle = i * Mathf.PI / steps;
                Vector2 point = center - (normal * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * ShaftHalfWidth;
                _contour.Add(point);
                int next = mesh.currentVertCount;
                AddVertex(mesh, bounds, point, Fill);
                mesh.AddTriangle(hub, previous, next);
                previous = next;
            }
            mesh.AddTriangle(hub, previous, 0);
        }

        private void AddOutline(VertexHelper mesh, Rect bounds)
        {
            float feather = Mathf.Min(.9f, .65f / Mathf.Max(.01f, Mathf.Abs(transform.lossyScale.x)));
            int first = mesh.currentVertCount;
            int count = _contour.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 point = _contour[i];
                Vector2 before = Perpendicular((point - _contour[(i + count - 1) % count]).normalized);
                Vector2 after = Perpendicular((_contour[(i + 1) % count] - point).normalized);
                Vector2 join = (before + after).normalized;
                join /= Mathf.Max(.35f, Vector2.Dot(join, after));
                if (Vector2.Dot(before, after) > .96f)
                {
                    AddStrokeSection(mesh, bounds, point, join, join, feather, first);
                    continue;
                }

                // Round the exposed edge at the arrowhead corners.
                bool convex = before.x * after.y - before.y * after.x < 0;
                const int steps = 8;
                for (int step = 0; step <= steps; step++)
                {
                    Vector2 round = Vector2.Lerp(before, after, step / (float)steps).normalized;
                    AddStrokeSection(mesh, bounds, point, convex ? join : round, convex ? round : join, feather, first);
                }
            }
            ConnectStroke(mesh, mesh.currentVertCount - 4, first);
        }

        private static void AddStrokeSection(VertexHelper mesh, Rect bounds, Vector2 point,
            Vector2 inner, Vector2 outer, float feather, int first)
        {
            int current = mesh.currentVertCount;
            float solid = OutlineHalfWidth - feather;
            float clear = OutlineHalfWidth + feather;
            AddVertex(mesh, bounds, point - inner * clear, TransparentInk);
            AddVertex(mesh, bounds, point - inner * solid, Ink);
            AddVertex(mesh, bounds, point + outer * solid, Ink);
            AddVertex(mesh, bounds, point + outer * clear, TransparentInk);
            if (current > first) ConnectStroke(mesh, current - 4, current);
        }

        private static void ConnectStroke(VertexHelper mesh, int previous, int next)
        {
            for (int edge = 0; edge < 3; edge++)
                AddQuad(mesh, previous + edge, previous + edge + 1, next + edge + 1, next + edge);
        }

        private Vector2 Tangent(int i) =>
            (_route[Mathf.Min(i + 1, _route.Count - 1)] - _route[Mathf.Max(i - 1, 0)]).normalized;

        private static Vector2 Perpendicular(Vector2 direction) => new Vector2(-direction.y, direction.x);

        private static void AddVertex(VertexHelper mesh, Rect bounds, Vector2 point, Color32 tint) =>
            mesh.AddVert(new Vector2(bounds.xMin + point.x, bounds.yMax - point.y), tint, Vector2.zero);

        private static void AddQuad(VertexHelper mesh, int a, int b, int c, int d)
        {
            mesh.AddTriangle(a, b, c);
            mesh.AddTriangle(a, c, d);
        }
    }
}

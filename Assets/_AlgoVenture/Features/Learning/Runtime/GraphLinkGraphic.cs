using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class GraphLinkGraphic : MaskableGraphic
    {
        private const int Segments = 32;
        private Vector2 _from, _control, _to;
        private bool _arrow, _dashed;
        private Color32 _ink;
        private Color32? _rim;
        private Vector2? _dashPattern;
        private float _width, _arrowScale;

        internal void Draw(Vector2 from, Vector2 to, Vector2 control, float trim, Color32 ink, float width, bool arrow,
            Color32? rim = null, bool dashed = false, float arrowScale = 1, Vector2? dashPattern = null)
        {
            _from = Trim(from, control, trim);
            _to = Trim(to, control, trim);
            _control = control;
            _ink = ink;
            _width = width;
            _arrow = arrow;
            _arrowScale = arrowScale;
            _rim = rim;
            _dashed = dashed || dashPattern.HasValue;
            _dashPattern = dashPattern;
            SetVerticesDirty();
        }

        internal static Vector2 Trim(Vector2 end, Vector2 control, float trim)
        {
            Vector2 offset = control - end;
            return end + Vector2.ClampMagnitude(offset * .98f, trim);
        }

        internal Vector2 PointAt(float t)
        {
            float u = 1 - t;
            return u * u * _from + 2 * u * t * _control + t * t * _to;
        }

        public override bool Raycast(Vector2 screen, Camera camera)
        {
            if (!base.Raycast(screen, camera) || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, camera, out var local))
                return false;
            Vector2 point = new(local.x - rectTransform.rect.xMin, rectTransform.rect.yMax - local.y);
            Vector2 start = PointAt(0);
            for (int i = 1; i <= Segments; i++)
            {
                Vector2 end = PointAt((float)i / Segments);
                Vector2 edge = end - start;
                float part = Mathf.Clamp01(Vector2.Dot(point - start, edge) / Mathf.Max(.001f, edge.sqrMagnitude));
                if ((point - (start + part * edge)).sqrMagnitude <= 121) return true;
                start = end;
            }
            return false;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if ((_to - _from).sqrMagnitude < .01f) return;
            if (_dashed)
            {
                DrawDashes(mesh);
                return;
            }
            if (_arrow)
            {
                DrawArrow(mesh);
                return;
            }
            if (_rim is Color32 rim) DrawStroke(mesh, _width, rim, 1);
            DrawStroke(mesh, _rim.HasValue ? _width * .62f : _width, _ink, 1);
        }

        private void DrawStroke(VertexHelper mesh, float width, Color32 color, float end)
        {
            int first = mesh.currentVertCount;
            for (int i = 0; i <= Segments; i++)
            {
                float t = end * i / Segments;
                Vector2 tangent = Vector2.Lerp(_control - _from, _to - _control, t).normalized;
                CourseMesh.StrokeSection(mesh, Local(PointAt(t)), new Vector2(-tangent.y, -tangent.x), width, color);
                if (i > 0) CourseMesh.Join(mesh, first + (i - 1) * 4, 4);
            }
            CourseMesh.Disc(mesh, Local(_from), width / 2, color);
            if (!_arrow) CourseMesh.Disc(mesh, Local(_to), width / 2, color);
        }

        private void DrawDashes(VertexHelper mesh)
        {
            Vector2 delta = _to - _from;
            float length = delta.magnitude;
            Vector2 direction = delta / length;
            var normal = new Vector2(-direction.y, -direction.x);
            Vector2 pattern = _dashPattern ?? new Vector2(6, 5);
            for (float start = 0; start < length; start += pattern.x + pattern.y)
            {
                Vector2 a = Local(_from + direction * start);
                Vector2 b = Local(_from + direction * Mathf.Min(length, start + pattern.x));
                int index = mesh.currentVertCount;
                CourseMesh.StrokeSection(mesh, a, normal, _width, _ink);
                CourseMesh.StrokeSection(mesh, b, normal, _width, _ink);
                CourseMesh.Join(mesh, index, 4);
                if (!_dashPattern.HasValue)
                {
                    CourseMesh.Disc(mesh, a, _width / 2, _ink);
                    CourseMesh.Disc(mesh, b, _width / 2, _ink);
                }
            }
        }

        private void DrawArrow(VertexHelper mesh)
        {
            Vector2 forward = (_to - _control).normalized;
            Vector2 side = new(-forward.y, forward.x);
            float length = Mathf.Min(11 * _arrowScale, Vector2.Distance(_from, _to) / 2);
            float halfWidth = length * (4.5f / 11);
            float strokeWidth = Mathf.Min(_width, halfWidth);
            var tip = Local(_to);
            var left = Local(_to - forward * length + side * halfWidth);
            var right = Local(_to - forward * length - side * halfWidth);
            var center = (tip + left + right) / 3;

            // Kết thúc thân mũi tên bên trong chân đầu mũi tên để thân không nhô ra cạnh mũi.
            float start = 0, end = 1;
            for (int i = 0; i < 8; i++)
            {
                float t = (start + end) / 2;
                if (Vector2.Dot(_to - PointAt(t), forward) > length * .72f) start = t;
                else end = t;
            }

            if (_rim is Color32 rim)
            {
                DrawStroke(mesh, strokeWidth, rim, end);
                DrawArrowHead(mesh, tip, left, right, center, rim);
                DrawStroke(mesh, strokeWidth * .62f, _ink, end);
                const float inset = .27f;
                tip = Vector2.Lerp(tip, center, inset);
                left = Vector2.Lerp(left, center, inset);
                right = Vector2.Lerp(right, center, inset);
            }
            else DrawStroke(mesh, strokeWidth, _ink, end);
            DrawArrowHead(mesh, tip, left, right, center, _ink);
        }

        private static void DrawArrowHead(VertexHelper mesh, Vector2 tip, Vector2 left, Vector2 right, Vector2 center, Color32 color)
        {
            int first = mesh.currentVertCount;
            AddArrowCorner(mesh, tip, center, color);
            AddArrowCorner(mesh, left, center, color);
            AddArrowCorner(mesh, right, center, color);
            AddArrowCorner(mesh, tip, center, color);
            mesh.AddTriangle(first, first + 2, first + 4);
            for (int i = 0; i < 3; i++) CourseMesh.Join(mesh, first + i * 2, 2);
        }

        private static void AddArrowCorner(VertexHelper mesh, Vector2 corner, Vector2 center, Color32 color)
        {
            mesh.AddVert(corner, color, Vector2.zero);
            mesh.AddVert(corner + (corner - center).normalized * CourseMesh.Feather, CourseMesh.Clear(color), Vector2.zero);
        }

        private Vector2 Local(Vector2 point)
        {
            Rect rect = rectTransform.rect;
            return new Vector2(rect.xMin + point.x, rect.yMax - point.y);
        }
    }
}

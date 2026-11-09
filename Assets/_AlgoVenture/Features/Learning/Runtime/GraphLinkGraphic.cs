using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class GraphLinkGraphic : MaskableGraphic
    {
        private const int Segments = 20;
        private Vector2 _from, _control, _to;
        private bool _arrow;
        private Color32 _ink;
        private float _width;

        internal void Draw(Vector2 from, Vector2 to, Vector2 control, float trim, Color32 ink, float width, bool arrow)
        {
            _from = from + (control - from).normalized * trim;
            _to = to + (control - to).normalized * trim;
            _control = control;
            _ink = ink;
            _width = width;
            _arrow = arrow;
            SetVerticesDirty();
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
            for (int i = 0; i <= Segments; i++)
            {
                float t = (float)i / Segments;
                Vector2 tangent = Vector2.Lerp(_control - _from, _to - _control, t).normalized;
                Vector2 normal = new(-tangent.y, tangent.x);
                Vector2 point = PointAt(t);
                Vertex(mesh, point + normal * _width / 2);
                Vertex(mesh, point - normal * _width / 2);
                if (i == 0) continue;
                int index = (i - 1) * 2;
                mesh.AddTriangle(index, index + 2, index + 1);
                mesh.AddTriangle(index + 1, index + 2, index + 3);
            }
            if (!_arrow) return;
            Vector2 forward = (_to - _control).normalized;
            Vector2 side = new(-forward.y, forward.x);
            int tip = mesh.currentVertCount;
            Vertex(mesh, _to);
            Vertex(mesh, _to - forward * 11 + side * 4.5f);
            Vertex(mesh, _to - forward * 11 - side * 4.5f);
            mesh.AddTriangle(tip, tip + 1, tip + 2);
        }

        private void Vertex(VertexHelper mesh, Vector2 point)
        {
            Rect rect = rectTransform.rect;
            mesh.AddVert(new Vector2(rect.xMin + point.x, rect.yMax - point.y), _ink, Vector2.zero);
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ProfileDashedFrame : MaskableGraphic
    {
        private const float Dash = 3, Gap = 2, HalfStroke = .8f;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = GetPixelAdjustedRect();
            float radius = Mathf.Min(18, Mathf.Min(bounds.width, bounds.height) / 2 - HalfStroke);
            if (radius <= 0) return;
            bounds.min += Vector2.one * HalfStroke;
            bounds.max -= Vector2.one * HalfStroke;
            Vector2 first = new Vector2(bounds.xMax, bounds.yMax - radius);
            Vector2 previous = first;
            float phase = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                var center = new Vector2(corner == 0 || corner == 3 ? bounds.xMax - radius : bounds.xMin + radius,
                    corner < 2 ? bounds.yMax - radius : bounds.yMin + radius);
                for (int step = 0; step <= 8; step++)
                {
                    float angle = (corner + step / 8f) * (Mathf.PI / 2);
                    var current = center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    AddSegment(mesh, previous, current, ref phase);
                    previous = current;
                }
            }
            AddSegment(mesh, previous, first, ref phase);
        }

        private void AddSegment(VertexHelper mesh, Vector2 from, Vector2 to, ref float phase)
        {
            Vector2 delta = to - from;
            float length = delta.magnitude;
            if (length < .001f) return;
            Vector2 direction = delta / length;
            Vector2 normal = new Vector2(-direction.y, direction.x) * HalfStroke;
            float cursor = 0;
            while (cursor < length - .001f)
            {
                bool drawing = phase < Dash;
                float boundary = drawing ? Dash : Dash + Gap;
                float segment = Mathf.Min(boundary - phase, length - cursor);
                if (drawing && segment > .001f)
                {
                    Vector2 a = from + direction * cursor;
                    Vector2 b = a + direction * segment;
                    int index = mesh.currentVertCount;
                    mesh.AddVert(a - normal, color, Vector2.zero);
                    mesh.AddVert(b - normal, color, Vector2.zero);
                    mesh.AddVert(b + normal, color, Vector2.zero);
                    mesh.AddVert(a + normal, color, Vector2.zero);
                    mesh.AddTriangle(index, index + 1, index + 2);
                    mesh.AddTriangle(index, index + 2, index + 3);
                }
                cursor += segment;
                phase = phase + segment >= boundary - .001f ? (drawing ? Dash : 0) : phase + segment;
            }
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class TreeNodeDisc : MaskableGraphic
    {
        internal static readonly Color32 Ink = new(41, 36, 60, 255);
        internal static readonly Color32 Gold = new(255, 213, 42, 255);
        internal static readonly Color32 Mint = new(60, 207, 133, 255);
        internal static readonly Color32 Red = new(247, 125, 139, 255);
        internal static readonly Color32 Empty = new(198, 189, 252, 255);
        private Color32 _fill = Gold;
        private bool _ring;
        internal bool GraphVertex { get; set; }

        internal void Paint(Color32 fill, bool ring = false)
        {
            if (_fill.Equals(fill) && _ring == ring) return;
            _fill = fill;
            _ring = ring;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = rectTransform.rect;
            float radius = Mathf.Min(bounds.width, bounds.height) / 2;
            if (radius <= 3) return;
            if (_ring)
            {
                Arc(mesh, bounds.center, radius - 1.2f, 2.4f, 0, 360, _fill, 96);
                return;
            }
            if (!GraphVertex && _fill.Equals(Empty))
            {
                for (int i = 0; i < 20; i++)
                    Arc(mesh, bounds.center, radius * .92f, Mathf.Clamp(radius * .055f, 1, 2), i * 18, i * 18 + 10,
                        new Color32(85, 72, 135, 255), 3);
                return;
            }

            var (face, shade, shine) = Palette();
            float stroke = Mathf.Clamp(radius * .064f, 1, 2.7f);
            float edgeRadius = radius * .89f;
            Vector2 top = bounds.center + new Vector2(0, radius * .078f);
            Vector2 baseCenter = top - new Vector2(0, radius * .145f);
            CourseMesh.Disc(mesh, baseCenter, edgeRadius, Ink);
            CourseMesh.Disc(mesh, baseCenter, edgeRadius - stroke, shade);
            CourseMesh.Disc(mesh, top, edgeRadius, Ink);
            CourseMesh.Disc(mesh, top, edgeRadius - stroke, face);
            Arc(mesh, top, radius * .73f, stroke * 1.3f, 48, 143, shine, 24);
        }

        private (Color32 Face, Color32 Shadow, Color32 Shine) Palette()
        {
            if (_fill.Equals(Gold)) return GraphVertex
                ? (new(255, 219, 59, 255), new(216, 161, 23, 255), new(255, 243, 165, 255))
                : (new(255, 225, 59, 255), new(213, 164, 24, 255), new(255, 243, 166, 255));
            if (_fill.Equals(Mint)) return (new(72, 209, 139, 255), new(35, 151, 92, 255), new(176, 245, 208, 255));
            if (_fill.Equals(Red)) return (new(255, 168, 188, 255), new(191, 91, 120, 255), new(255, 212, 223, 255));
            if (_fill.b > _fill.r) return (_fill, new(139, 116, 198, 255), new(228, 218, 255, 255));
            return (_fill, new(191, 122, 34, 255), new(255, 238, 177, 255));
        }

        private static void Arc(VertexHelper mesh, Vector2 center, float radius, float width, float from, float to,
            Color32 color, int segments)
        {
            int first = mesh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                Vector2 direction = Direction(Mathf.Lerp(from, to, (float)i / segments));
                CourseMesh.StrokeSection(mesh, center + direction * radius, direction, width, color);
                if (i > 0) CourseMesh.Join(mesh, first + (i - 1) * 4, 4);
            }
            if (to - from >= 360) return;
            CourseMesh.Disc(mesh, center + Direction(from) * radius, width / 2, color);
            CourseMesh.Disc(mesh, center + Direction(to) * radius, width / 2, color);
        }

        private static Vector2 Direction(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
    }

    // Tree và Graph dùng tọa độ Canvas theo kích thước pixel. Viền bán trong suốt làm mịn mép mesh trên Canvas dạng Overlay.
    internal static class CourseMesh
    {
        internal const float Feather = .6f;

        internal static Color32 Clear(Color32 color) => new(color.r, color.g, color.b, 0);

        internal static void StrokeSection(VertexHelper mesh, Vector2 center, Vector2 normal, float width, Color32 color)
        {
            float outer = width / 2 + Feather;
            float inner = Mathf.Max(0, width / 2 - Feather);
            var clear = Clear(color);
            mesh.AddVert(center - normal * outer, clear, Vector2.zero);
            mesh.AddVert(center - normal * inner, color, Vector2.zero);
            mesh.AddVert(center + normal * inner, color, Vector2.zero);
            mesh.AddVert(center + normal * outer, clear, Vector2.zero);
        }

        internal static void Join(VertexHelper mesh, int previous, int count)
        {
            for (int i = previous; i < previous + count - 1; i++)
            {
                mesh.AddTriangle(i, i + count, i + 1);
                mesh.AddTriangle(i + 1, i + count, i + count + 1);
            }
        }

        internal static void Disc(VertexHelper mesh, Vector2 center, float radius, Color32 color, float halfStraight = 0)
        {
            if (radius <= 0) return;
            int arc = Mathf.Clamp(Mathf.CeilToInt(radius * 1.3f), 6, 56);
            int sides = 2 * (arc + 1);
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            var clear = Clear(color);
            float inner = Mathf.Max(0, radius - Feather);
            for (int i = 0; i <= sides; i++)
            {
                int corner = i % sides;
                bool left = corner > arc;
                float angle = (corner % (arc + 1) / (float)arc - .5f + (left ? 1 : 0)) * Mathf.PI;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var origin = center + Vector2.right * (left ? -halfStraight : halfStraight);
                mesh.AddVert(origin + direction * inner, color, Vector2.zero);
                mesh.AddVert(origin + direction * (radius + Feather), clear, Vector2.zero);
                if (i == 0) continue;
                int previous = first + 2 * i - 1;
                mesh.AddTriangle(first, previous + 2, previous);
                Join(mesh, previous, 2);
            }
        }
    }
}

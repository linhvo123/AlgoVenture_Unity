using AlgoVenture.UI;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    // Draw at the current canvas scale so circles and rounded corners keep a soft,
    // one-pixel edge even when the Game View changes size.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class SandboxShape : Image
    {
        private readonly List<Vector2> _outline = new List<Vector2>(100);
        private float _radius;
        private bool _circle;

        internal static SandboxShape Surface(Transform parent, string name, Color color, bool circle = false, float radius = 14)
        {
            var shape = ProfileUi.Rect(parent, name).gameObject.AddComponent<SandboxShape>();
            shape._circle = circle;
            shape._radius = radius;
            shape.color = color;
            shape.raycastTarget = false;
            return shape;
        }

        internal static SandboxShape Outline(Transform parent, string name, Color fill, Color border, float inset,
            float radius = 14, bool circle = false, float highlight = 0)
        {
            var outline = Surface(parent, name, border, circle, radius);
            float innerRadius = Mathf.Max(1, radius - inset);
            if (highlight > 0)
            {
                var shine = Surface(outline.transform, "Top highlight", Color.Lerp(fill, Color.white, .6f), circle, innerRadius);
                Fill(shine.rectTransform, inset);
            }
            var face = Surface(outline.transform, "Fill", fill, circle, innerRadius);
            Fill(face.rectTransform, inset);
            face.rectTransform.offsetMax += Vector2.down * highlight;
            return outline;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (sprite)
            {
                base.OnPopulateMesh(mesh);
                return;
            }

            mesh.Clear();
            var bounds = rectTransform.rect;
            if (bounds.width <= 0 || bounds.height <= 0) return;

            float feather = Mathf.Min(SandboxMesh.Feather(this), Mathf.Min(bounds.width, bounds.height) * .24f);
            float radius = _circle ? Mathf.Min(bounds.width, bounds.height) * .5f :
                Mathf.Min(_radius, bounds.width * .5f, bounds.height * .5f);
            int segments = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(radius / feather) * 2), 6, 28);
            _outline.Clear();
            for (int corner = 0; corner < 4; corner++)
            {
                bool right = corner == 0 || corner == 3;
                bool top = corner < 2;
                var origin = new Vector2(right ? bounds.xMax - radius : bounds.xMin + radius,
                    top ? bounds.yMax - radius : bounds.yMin + radius);
                for (int step = 0; step <= segments; step++)
                {
                    float angle = (corner + step / (float)segments) * Mathf.PI * .5f;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Vector2 point = _circle
                        ? bounds.center + Vector2.Scale(direction, bounds.size * .5f)
                        : origin + direction * radius;
                    if (_outline.Count == 0 || (point - _outline[_outline.Count - 1]).sqrMagnitude > .00001f)
                        _outline.Add(point);
                }
            }
            if ((_outline[0] - _outline[_outline.Count - 1]).sqrMagnitude <= .00001f)
                _outline.RemoveAt(_outline.Count - 1);
            SandboxMesh.Convex(mesh, _outline, color, feather);
        }
    }

    internal static class SandboxMesh
    {
        internal static float Feather(Graphic graphic)
        {
            var canvas = graphic.canvas;
            var camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            var transform = graphic.rectTransform;
            var origin = RectTransformUtility.WorldToScreenPoint(camera, transform.position);
            var right = RectTransformUtility.WorldToScreenPoint(camera, transform.TransformPoint(Vector3.right));
            return .6f / Mathf.Max(.05f, Vector2.Distance(origin, right));
        }

        // The perimeter is counter-clockwise. Interpolate coverage across the fringe
        // instead of relying on MSAA, which the overlay canvas does not use.
        internal static void Convex(VertexHelper mesh, IReadOnlyList<Vector2> perimeter, Color32 tint, float feather)
        {
            int count = perimeter.Count;
            int first = mesh.currentVertCount;
            Color32 clear = new Color32(tint.r, tint.g, tint.b, 0);
            for (int i = 0; i < count; i++)
            {
                Vector2 point = perimeter[i];
                Vector2 previous = perimeter[(i + count - 1) % count];
                Vector2 next = perimeter[(i + 1) % count];
                Vector2 a = Outward(point - previous);
                Vector2 b = Outward(next - point);
                Vector2 bisector = (a + b).normalized;
                Vector2 offset = bisector * (feather / Mathf.Max(.45f, Vector2.Dot(bisector, b)));
                mesh.AddVert(point - offset, tint, Vector2.zero);
                mesh.AddVert(point + offset, clear, Vector2.zero);
            }

            for (int i = 1; i < count - 1; i++)
                mesh.AddTriangle(first, first + (i + 1) * 2, first + i * 2);
            for (int i = 0; i < count; i++)
            {
                int a = first + i * 2;
                int b = first + (i + 1) % count * 2;
                mesh.AddTriangle(a, b, a + 1);
                mesh.AddTriangle(a + 1, b, b + 1);
            }
        }

        private static Vector2 Outward(Vector2 edge) => new Vector2(edge.y, -edge.x).normalized;
    }
}

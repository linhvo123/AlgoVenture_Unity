using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Web SVG cubic paths rendered at constant UI stroke width, without raster padding.</summary>
    [ExecuteAlways, RequireComponent(typeof(CanvasRenderer))]
    public sealed class MapRouteGraphic : MaskableGraphic
    {
        public Vector2 referenceSize = new Vector2(200, 98);
        public Vector2 start, control1, control2, end;
        public bool drawJoint;
        public Vector2 joint;
        public float outlineWidth = 8;
        public Sprite sourceReference;
        private static readonly Color32 Outline = new Color32(88,64,120,255);
        private static readonly Color32 Core = new Color32(199,175,234,255);
        private static readonly Color32 ForkCore = new Color32(244,202,72,255);
        private static readonly Color32 JointFill = new Color32(255,218,64,255);
        private float _visibleFrom;
        private float _visibleTo = 1f;
        internal bool SmoothMobileEdges { get; set; }

        internal void SetVisibleRange(float from, float to)
        {
            if (_visibleFrom == from && _visibleTo == to) return;
            _visibleFrom = from;
            _visibleTo = to;
            SetVerticesDirty();
        }

        // The branch trunks are monotonic in Y. Find when the drawn line reaches a fork.
        internal float ParameterAtY(float y)
        {
            if (start.y == end.y) return .5f;

            float low = 0f, high = 1f;
            bool increasing = end.y > start.y;
            for (int i = 0; i < 12; i++)
            {
                float mid = (low + high) * .5f;
                if ((PointAt(mid).y < y) == increasing) low = mid;
                else high = mid;
            }
            return (low + high) * .5f;
        }

        private float EdgeFeather()
        {
            if (!SmoothMobileEdges || !canvas)
                return .5f / Mathf.Max(.01f, (canvas ? canvas.scaleFactor : 1f) * Mathf.Abs(transform.lossyScale.x));

            // Measure the final projection, including the scaled map stage.
            Canvas root = canvas.rootCanvas;
            Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, transform.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, transform.TransformPoint(Vector3.right));
            return .5f / Mathf.Max(.01f, Vector2.Distance(origin, right));
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_visibleTo <= _visibleFrom) return;
            float feather = EdgeFeather();
            Stroke(mesh, outlineWidth, Outline, feather);
            Stroke(mesh, outlineWidth * .5f, drawJoint ? ForkCore : Core, feather);
            if (drawJoint)
            {
                Disk(mesh, Convert(joint), 5, Outline, feather);
                Disk(mesh, Convert(joint), 3, JointFill, feather);
            }
        }
        private Vector2 Convert(Vector2 p)
        {
            Rect r=rectTransform.rect;
            return new Vector2(r.xMin+p.x/referenceSize.x*r.width,r.yMax-p.y/referenceSize.y*r.height);
        }
        private Vector2 PointAt(float t)
        {
            float a=1-t;
            return a*a*a*start+3*a*a*t*control1+3*a*t*t*control2+t*t*t*end;
        }

        private Vector2 At(float t) => Convert(PointAt(t));

        private void Stroke(VertexHelper mesh,float width,Color32 tint,float feather)
        {
            int steps = Mathf.CeilToInt(48 * (_visibleTo - _visibleFrom));
            float radius = width * .5f;
            float inner = SmoothMobileEdges ? Mathf.Max(0, radius - feather) : radius;
            Color32 clear = tint;
            clear.a = 0;
            int firstVertex = mesh.currentVertCount;
            Vector2 previous = At(_visibleFrom);
            Vector2 current = previous;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 next = i < steps ? At(Mathf.Lerp(_visibleFrom, _visibleTo, (i + 1f) / steps)) : current;
                Vector2 tangent = next - previous;
                Vector2 normal = new Vector2(-tangent.y, tangent.x).normalized;
                mesh.AddVert(current - normal * (radius + feather), clear, Vector2.zero);
                mesh.AddVert(current - normal * inner, tint, Vector2.zero);
                mesh.AddVert(current + normal * inner, tint, Vector2.zero);
                mesh.AddVert(current + normal * (radius + feather), clear, Vector2.zero);
                if (i > 0)
                {
                    int index = firstVertex + (i - 1) * 4;
                    for (int edge = 0; edge < 3; edge++)
                        Quad(mesh, index + edge, index + edge + 1, index + edge + 5, index + edge + 4);
                }
                previous = current;
                current = next;
            }
            Disk(mesh, At(_visibleFrom), radius, tint, feather);
            Disk(mesh, current, radius, tint, feather);
        }
        private void Disk(VertexHelper mesh, Vector2 center, float radius, Color32 tint, float feather)
        {
            const int steps = 32;
            float innerRadius = SmoothMobileEdges ? Mathf.Max(0, radius - feather) : radius;
            Color32 clear = tint;
            clear.a = 0;
            int centerIndex = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);
            for (int i = 0; i <= steps; i++)
            {
                float angle = i * Mathf.PI * 2 / steps;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(center + direction * innerRadius, tint, Vector2.zero);
                mesh.AddVert(center + direction * (radius + feather), clear, Vector2.zero);
                if (i == 0) continue;
                int inner = centerIndex + 1 + (i - 1) * 2;
                mesh.AddTriangle(centerIndex, inner, inner + 2);
                Quad(mesh, inner, inner + 1, inner + 3, inner + 2);
            }
        }

        private static void Quad(VertexHelper mesh, int a, int b, int c, int d)
        {
            mesh.AddTriangle(a, b, c);
            mesh.AddTriangle(a, c, d);
        }
    }
}

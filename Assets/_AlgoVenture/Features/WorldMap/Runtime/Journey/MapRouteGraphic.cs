using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.WorldMap
{
    /// <summary>Vẽ các tuyến bản đồ bằng đường cong bậc ba với độ dày nét không đổi trong giao diện.</summary>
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
        private Cubic? _continuation;
        private float _split;
        internal Cubic? Continuation
        {
            set
            {
                _continuation = value;
                if (value is Cubic last)
                {
                    float length = First.ControlPolygonLength;
                    _split = Mathf.Clamp(length / Mathf.Max(.01f, length + last.ControlPolygonLength), .05f, .95f);
                }
            }
        }
        internal bool JoinedStart { get; set; }
        internal bool JoinedEnd { get; set; }
        internal bool SmoothMobileEdges { get; set; }
        internal float? StrokeWidthOverride { get; set; }

        private Cubic First => new Cubic(start, control1, control2, end);

        internal readonly struct Cubic
        {
            private readonly Vector2 _start, _control1, _control2, _end;

            internal Cubic(Vector2 start, Vector2 control1, Vector2 control2, Vector2 end)
            {
                _start = start;
                _control1 = control1;
                _control2 = control2;
                _end = end;
            }

            internal float ControlPolygonLength => Vector2.Distance(_start, _control1) +
                Vector2.Distance(_control1, _control2) + Vector2.Distance(_control2, _end);

            internal Vector2 PointAt(float t)
            {
                float a = 1f - t;
                return a * a * a * _start + 3f * a * a * t * _control1 + 3f * a * t * t * _control2 + t * t * t * _end;
            }

            internal Vector2 TangentAt(float t)
            {
                float a = 1f - t;
                return a * a * (_control1 - _start) + 2f * a * t * (_control2 - _control1) + t * t * (_end - _control2);
            }
        }

        internal void SetVisibleRange(float from, float to)
        {
            if (_visibleFrom == from && _visibleTo == to) return;
            _visibleFrom = from;
            _visibleTo = to;
            SetVerticesDirty();
        }

        // Các đoạn thân nhánh đi đơn điệu theo trục Y. Tìm lúc đường đang vẽ chạm điểm rẽ.
        internal float ParameterAtY(float y)
        {
            float finalY = PointAt(1f).y;
            if (start.y == finalY) return .5f;

            float low = 0f, high = 1f;
            bool increasing = finalY > start.y;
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

            // Đo trên hình chiếu cuối cùng, tính cả tỉ lệ co giãn của stage bản đồ.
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
            float width = StrokeWidthOverride ?? outlineWidth;
            Stroke(mesh, width, Outline, feather);
            Stroke(mesh, width * .5f, drawJoint ? ForkCore : Core, feather);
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
        internal Vector2 PointAt(float t)
        {
            if (!(_continuation is Cubic last)) return First.PointAt(t);
            return t <= _split ? First.PointAt(t / _split) : last.PointAt(Mathf.InverseLerp(_split, 1f, t));
        }

        private void Stroke(VertexHelper mesh,float width,Color32 tint,float feather)
        {
            float radius = width * .5f;
            int previousRing = -1;
            if (_continuation is Cubic last)
            {
                AppendStroke(mesh, First, Mathf.InverseLerp(0f, _split, _visibleFrom), Mathf.InverseLerp(0f, _split, _visibleTo),
                    radius, tint, feather, ref previousRing);
                AppendStroke(mesh, last, Mathf.InverseLerp(_split, 1f, _visibleFrom), Mathf.InverseLerp(_split, 1f, _visibleTo),
                    radius, tint, feather, ref previousRing);
            }
            else
            {
                AppendStroke(mesh, First, _visibleFrom, _visibleTo, radius, tint, feather, ref previousRing);
            }

            if (!JoinedStart || _visibleFrom > 0f) Disk(mesh, Convert(PointAt(_visibleFrom)), radius, tint, feather);
            if (!JoinedEnd || _visibleTo < 1f) Disk(mesh, Convert(PointAt(_visibleTo)), radius, tint, feather);
        }

        private void AppendStroke(VertexHelper mesh, Cubic curve, float from, float to,
            float radius, Color32 tint, float feather, ref int previousRing)
        {
            if (to <= from) return;
            int samples = Mathf.Clamp(Mathf.CeilToInt(curve.ControlPolygonLength / 8f), 18, 128);
            int steps = Mathf.CeilToInt(samples * (to - from));
            float inner = SmoothMobileEdges ? Mathf.Max(0, radius - feather) : radius;
            Color32 clear = tint;
            clear.a = 0;
            Rect rect = rectTransform.rect;
            var scale = new Vector2(rect.width / referenceSize.x, rect.height / referenceSize.y);
            // Các đường cong bậc ba nối nhau dùng chung một vòng đỉnh tại điểm nối.
            for (int i = previousRing < 0 ? 0 : 1; i <= steps; i++)
            {
                float t = Mathf.Lerp(from, to, (float)i / steps);
                Vector2 current = Convert(curve.PointAt(t));
                Vector2 tangent = curve.TangentAt(t);
                if (tangent.sqrMagnitude < .0001f)
                    tangent = curve.PointAt(Mathf.Min(1f, t + .01f)) - curve.PointAt(Mathf.Max(0f, t - .01f));
                Vector2 normal = new Vector2(tangent.y * scale.y, tangent.x * scale.x).normalized;
                int ring = mesh.currentVertCount;
                mesh.AddVert(current - normal * (radius + feather), clear, Vector2.zero);
                mesh.AddVert(current - normal * inner, tint, Vector2.zero);
                mesh.AddVert(current + normal * inner, tint, Vector2.zero);
                mesh.AddVert(current + normal * (radius + feather), clear, Vector2.zero);
                if (previousRing >= 0)
                {
                    for (int edge = 0; edge < 3; edge++)
                        Quad(mesh, previousRing + edge, previousRing + edge + 1, ring + edge + 1, ring + edge);
                }
                previousRing = ring;
            }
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

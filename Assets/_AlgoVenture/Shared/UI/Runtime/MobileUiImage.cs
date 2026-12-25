using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    /// <summary>Hiển thị giao diện và nút điều khiển dùng chung trên di động. Sprite ngoài phạm vi này tiếp tục dùng Image.</summary>
    public sealed class MobileUiImage : Image
    {
        private Sprite _surface;
        private bool _circle;
        private bool _smoothSurface;
        private float _radius;
        private Sprite _namedSprite;
        private string _control = "";
        private (Color32 Face, Color32 Border, Color32 Depth, Color32 Shine)? _buttonPalette;

        public static Image Add(GameObject target) => target.AddComponent<MobileUiImage>();

#if UNITY_EDITOR
        private bool _mobilePreview;
        private void LateUpdate()
        {
            // Chuyển Game View sang Simulator hoặc ngược lại có thể giữ nguyên scene và các component Image.
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            if (_mobilePreview == mobile) return;
            _mobilePreview = mobile;
            SetAllDirty();
        }
#endif

        public void Surface(bool circle, float radius)
        {
            _surface = sprite;
            _circle = circle;
            _radius = radius;
            SetVerticesDirty();
        }

        public void Radius(float radius)
        {
            _radius = radius;
            SetVerticesDirty();
        }

        public void EnableSmoothSurface()
        {
            _smoothSurface = true;
            SetAllDirty();
        }

        internal void RaisedButton(Color32 face, Color32 border, Color32 depth, Color32 shine)
        {
            _buttonPalette = (face, border, depth, shine);
            SetAllDirty();
        }

        private string Control
        {
            get
            {
                if (_namedSprite != sprite)
                {
                    _namedSprite = sprite;
                    _control = sprite ? sprite.name.Replace("_0", "") : "";
                }
                return _control;
            }
        }
        private bool IsSurface => _surface && sprite == _surface;
        private bool Smooth => _buttonPalette.HasValue || (_smoothSurface && IsSurface) ||
            UnityEngine.Device.Application.isMobilePlatform &&
            (IsSurface || Control is "button" or "button-primary" or "button-hint" or "button-secondary" or
                "icon-back" or "icon-settings" or "icon-replay" or "icon-previous" or "icon-next" or "icon-play" or "icon-pause");

        public override Texture mainTexture => Smooth ? Texture2D.whiteTexture : base.mainTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (!Smooth) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear();
            float feather = .65f * MobileUiMesh.PixelSize(rectTransform, canvas);
            Rect rect = GetPixelAdjustedRect();
            if (_buttonPalette is { } palette)
            {
                DrawButton(mesh, rect, feather, palette.Face, palette.Border, palette.Depth, palette.Shine);
                return;
            }
            if (IsSurface)
            {
                MobileUiMesh.RoundedRect(mesh, rect, _circle ? Mathf.Min(rect.width, rect.height) / 2 : _radius, color, feather);
                return;
            }
            if (Control.StartsWith("button", StringComparison.Ordinal))
            {
                bool secondary = Control == "button-secondary";
                DrawButton(mesh, rect, feather,
                    secondary ? new Color32(226, 214, 255, 255) : new Color32(255, 226, 59, 255),
                    new Color32(33, 35, 35, 255),
                    secondary ? new Color32(173, 141, 206, 255) : new Color32(239, 169, 16, 255),
                    secondary ? default : new Color32(255, 249, 180, 255));
                return;
            }
            DrawIcon(mesh, rect, feather);
        }

        private Color32 Tint(Color32 value) => (Color)value * color;

        private void DrawButton(VertexHelper mesh, Rect rect, float feather, Color32 face, Color32 border,
            Color32 shadow, Color32 highlight)
        {
            float unit = Mathf.Min(rect.width, rect.height) / 56;
            float radius = 12 * unit, stroke = 2 * unit, depth = 4 * unit;
            var ink = Tint(border);
            MobileUiMesh.RoundedRect(mesh, rect, radius, ink, feather);
            Rect inset = Rect.MinMaxRect(rect.xMin + stroke, rect.yMin + stroke, rect.xMax - stroke, rect.yMax - stroke);
            MobileUiMesh.RoundedRect(mesh, inset, radius - stroke, Tint(shadow), feather);
            Rect top = rect;
            top.yMin += depth;
            MobileUiMesh.RoundedRect(mesh, top, radius, ink, feather);
            top = Rect.MinMaxRect(top.xMin + stroke, top.yMin + stroke, top.xMax - stroke, top.yMax - stroke);
            MobileUiMesh.RoundedRect(mesh, top, radius - stroke, Tint(face), feather);
            if (highlight.a == 0) return;
            float shineWidth = Mathf.Min(33 * unit, top.width - 8 * unit);
            var shine = new Rect(top.center.x - shineWidth / 2, top.yMax - 3.5f * unit, shineWidth, 2 * unit);
            MobileUiMesh.RoundedRect(mesh, shine, unit, Tint(highlight), feather);
        }

        private void DrawIcon(VertexHelper mesh, Rect rect, float feather)
        {
            float unit = Mathf.Min(rect.width, rect.height) / 36;
            Vector2 P(float x, float y) => rect.center + new Vector2(x - 18, 18 - y) * unit;
            var ink = Tint(new Color32(33, 35, 35, 255));
            var white = Tint(new Color32(255, 255, 255, 255));
            void Shape(float[] xy, Vector2 center, Color32 fill)
            {
                var points = new Vector2[xy.Length / 2];
                for (int i = 0; i < points.Length; i++) points[i] = P(xy[2 * i], xy[2 * i + 1]);
                MobileUiMesh.Fill(mesh, points, center, fill);
                MobileUiMesh.Stroke(mesh, points, 1.6f * unit, ink, feather, true);
            }
            void Line(Vector2[] points, float width)
            {
                MobileUiMesh.Stroke(mesh, points, (width + 2.8f) * unit, ink, feather);
                MobileUiMesh.Stroke(mesh, points, width * unit, white, feather);
            }

            switch (Control)
            {
                case "icon-back":
                    Shape(new float[] { 6, 18, 20, 6, 20, 13, 30, 13, 30, 23, 20, 23, 20, 30 }, P(20, 18), white);
                    break;
                case "icon-play":
                    Shape(new float[] { 10, 5, 30, 18, 10, 31 }, P(17, 18), white);
                    break;
                case "icon-pause":
                    Shape(new float[] { 8, 6, 14, 6, 14, 30, 8, 30 }, P(11, 18), white);
                    Shape(new float[] { 22, 6, 28, 6, 28, 30, 22, 30 }, P(25, 18), white);
                    break;
                case "icon-previous":
                    Shape(new float[] { 27, 6, 11, 18, 27, 30 }, P(21, 18), white);
                    Line(new[] { P(7, 6), P(7, 30) }, 2);
                    break;
                case "icon-next":
                    Shape(new float[] { 9, 6, 25, 18, 9, 30 }, P(15, 18), white);
                    Line(new[] { P(29, 6), P(29, 30) }, 2);
                    break;
                case "icon-replay":
                    var arc = new List<Vector2>();
                    for (int i = 0; i <= 64; i++)
                    {
                        float angle = Mathf.Lerp(-125, 145, i / 64f) * Mathf.Deg2Rad;
                        arc.Add(P(18 + 11 * Mathf.Cos(angle), 19 + 11 * Mathf.Sin(angle)));
                    }
                    Line(arc.ToArray(), 5);
                    Shape(new float[] { 4, 11, 13, 3, 13, 19 }, P(10, 11), white);
                    break;
                case "icon-settings":
                    var gear = new float[64];
                    for (int i = 0; i < 32; i++)
                    {
                        float angle = (i * 11.25f - 5.625f) * Mathf.Deg2Rad;
                        float radius = i % 4 is 1 or 2 ? 14 : 10.8f;
                        gear[i * 2] = 18 + Mathf.Cos(angle) * radius;
                        gear[i * 2 + 1] = 18 + Mathf.Sin(angle) * radius;
                    }
                    Shape(gear, P(18, 18), white);
                    var ring = new Rect(rect.center - Vector2.one * 5.6f * unit, Vector2.one * 11.2f * unit);
                    MobileUiMesh.RoundedRect(mesh, ring, ring.width / 2, ink, feather);
                    ring = Rect.MinMaxRect(ring.xMin + 1.7f * unit, ring.yMin + 1.7f * unit,
                        ring.xMax - 1.7f * unit, ring.yMax - 1.7f * unit);
                    MobileUiMesh.RoundedRect(mesh, ring, ring.width / 2, Tint(new Color32(75, 157, 251, 255)), feather);
                    break;
            }
        }
    }
}

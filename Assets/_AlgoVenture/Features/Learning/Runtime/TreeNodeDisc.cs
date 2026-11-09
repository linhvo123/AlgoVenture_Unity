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
            const int sides = 48;
            Color32 edge = _ring ? _fill : Ink;
            Color32 center = _ring ? new Color32(_fill.r, _fill.g, _fill.b, 0) : _fill;
            mesh.AddVert(bounds.center, center, Vector2.zero);
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2 / sides;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                mesh.AddVert(bounds.center + direction * radius, edge, Vector2.zero);
                mesh.AddVert(bounds.center + direction * (radius - 2.4f), edge, Vector2.zero);
                mesh.AddVert(bounds.center + direction * (radius - 2.4f), center, Vector2.zero);
                if (i == 0) continue;
                int previous = 1 + (i - 1) * 3;
                mesh.AddTriangle(previous, previous + 1, previous + 4);
                mesh.AddTriangle(previous, previous + 4, previous + 3);
                if (!_ring) mesh.AddTriangle(0, previous + 5, previous + 2);
            }
        }
    }
}

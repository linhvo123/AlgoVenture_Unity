using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class AchievementBurst : MaskableGraphic
    {
        private static readonly Color32[] ConfettiColors =
        {
            new(255, 222, 95, 255), new(255, 160, 190, 255), new(195, 172, 255, 255),
            new(138, 230, 198, 255), new(255, 245, 207, 255)
        };

        private const float TextBoundary = 23f;
        private float _time;
        private Vector2 _center;

        internal void Draw(float time, Vector2 center)
        {
            _time = time;
            _center = center;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_time < .08f) return;
            DrawRays(mesh);
            DrawConfetti(mesh);
        }

        private void DrawRays(VertexHelper mesh)
        {
            const int count = 14;
            float fadeIn = Mathf.Clamp01((_time - .08f) * 4.5f);
            float travel = Mathf.SmoothStep(.52f, 1, fadeIn);
            var gold = new Color32(255, 222, 95, (byte)(104 * fadeIn));
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2 * Mathf.PI / count) + .13f + .14f * _time;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var perpendicular = new Vector2(-direction.y, direction.x);
                float length = i % 2 == 0 ? 126 : 103;
                var inner = _center + direction * 53;
                var outer = _center + direction * length * travel;
                if (inner.y < TextBoundary) continue;
                if (outer.y < TextBoundary)
                    outer = Vector2.Lerp(outer, inner, Mathf.InverseLerp(outer.y, inner.y, TextBoundary));
                Quad(mesh, inner - perpendicular * 5, inner + perpendicular * 5,
                    outer + perpendicular * 2, outer - perpendicular * 2, gold);
            }

            for (int i = 0; i < 6; i++)
            {
                float angle = (i + .4f) * Mathf.PI / 3 + .12f * _time;
                var position = _center + new Vector2(Mathf.Cos(angle) * 128, Mathf.Sin(angle) * 88) * travel;
                float pulse = .82f + Mathf.Sin(i * 1.7f + _time * 5) * .18f;
                var glow = new Color32(255, 242, 176, (byte)(220 * fadeIn * pulse * OutsideText(position)));
                Diamond(mesh, position, 5 * pulse, 10 * pulse, glow);
            }
        }

        private void DrawConfetti(VertexHelper mesh)
        {
            const int count = 38;
            for (int i = 0; i < count; i++)
            {
                float elapsed = _time - .115f - (i % 7) * .022f;
                if (elapsed <= 0) continue;
                float travel = 1 - Mathf.Exp(-elapsed * 3.05f);
                float fade = Mathf.Clamp01(elapsed * 8) * (1 - Mathf.SmoothStep(0, 1, (elapsed - 1.02f) / 1.06f));
                if (fade <= 0) continue;

                float angle = i * 2.399963f;
                float reach = 118 + (i * 37 % 122);
                var position = _center + new Vector2(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach * .73f) * travel;
                position.x += Mathf.Sin(elapsed * 4 + i) * 11 * travel;
                position.y -= 39 * elapsed * elapsed;
                var tint = ConfettiColors[i % ConfettiColors.Length];
                tint.a = (byte)(255 * fade * OutsideText(position));
                if (i % 5 == 0)
                {
                    Diamond(mesh, position, 4, 8, tint);
                    continue;
                }

                float spin = angle + elapsed * (i % 2 == 0 ? 3.8f : -4.4f);
                Vector2 width = new Vector2(Mathf.Cos(spin), Mathf.Sin(spin)) * (2.5f + i % 3);
                Vector2 length = new Vector2(-width.y, width.x).normalized * (4 + i % 5);
                width *= .4f + .6f * Mathf.Abs(Mathf.Cos(elapsed * 6 + i));
                Quad(mesh, position - width - length, position + width - length,
                    position + width + length, position - width + length, tint);
            }
        }

        private static float OutsideText(Vector2 position) =>
            Mathf.Clamp01(Mathf.Max(position.y - TextBoundary, Mathf.Abs(position.x) - 170) / 20);

        private static void Diamond(VertexHelper mesh, Vector2 center, float halfWidth, float halfHeight, Color32 color)
        {
            Quad(mesh, center + Vector2.left * halfWidth, center + Vector2.up * halfHeight,
                center + Vector2.right * halfWidth, center + Vector2.down * halfHeight, color);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero);
            mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero);
            mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}

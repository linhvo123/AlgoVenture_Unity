using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    // Ống màu tím nhạt hở hai đầu theo bản thiết kế. Viền có độ rộng cố định để hai miệng ống không bị kéo giãn khi đổi kích thước.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class QueueTubeGraphic : MaskableGraphic
    {
        private static readonly Color32 Rim = new Color32(41, 36, 60, 255);
        private static readonly Color32 Body = new Color32(238, 233, 255, 166);
        private static readonly Color32 Lip = new Color32(244, 239, 255, 255);
        private static readonly Color32 Opening = new Color32(196, 186, 250, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            float rx = Mathf.Clamp(rect.height * .14f, 5, 12);
            float ry = rect.height * .5f;
            float left = rect.xMin + rx;
            float right = rect.xMax - rx;
            float mid = rect.center.y;
            float halfBody = ry * .87f;
            Vector2 feather = EdgeFeather();
            Strip(mesh, left, right, mid - halfBody, mid + halfBody, Body);
            Strip(mesh, left, right, mid + halfBody - 2, mid + halfBody, Rim);
            Strip(mesh, left, right, mid - halfBody, mid - halfBody + 2, Rim);
            Strip(mesh, left + rx, right - rx, mid + halfBody - 7, mid + halfBody - 5, new Color32(255, 253, 254, 255));
            Strip(mesh, left + rx, right - rx, mid - halfBody + 4, mid - halfBody + 6, new Color32(174, 160, 229, 255));
            Mouth(mesh, new Vector2(left, mid), rx, ry, feather);
            Mouth(mesh, new Vector2(right, mid), rx, ry, feather);
        }

        private Vector2 EdgeFeather()
        {
            var root = canvas ? canvas.rootCanvas : null;
            var camera = root && root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
            var rect = rectTransform;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(camera, rect.position);
            Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(Vector3.right));
            Vector2 up = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(Vector3.up));
            const float halfFeatherPixels = .75f;
            return new Vector2(halfFeatherPixels / Mathf.Max(.01f, Vector2.Distance(origin, right)),
                halfFeatherPixels / Mathf.Max(.01f, Vector2.Distance(origin, up)));
        }

        private static void Mouth(VertexHelper mesh, Vector2 center, float rx, float ry, Vector2 feather)
        {
            Oval(mesh, center, rx, ry, Rim, feather);
            Oval(mesh, center, rx - 1.5f, ry - 1.5f, Lip, feather);
            Oval(mesh, center, rx * .48f, ry * .8f, Rim, feather);
            Oval(mesh, center, rx * .48f - 1f, ry * .8f - 1f, Opening, feather);
        }

        private static void Strip(VertexHelper mesh, float left, float right, float bottom, float top, Color32 color)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, bottom), color, Vector2.zero);
            mesh.AddVert(new Vector2(left, top), color, Vector2.zero);
            mesh.AddVert(new Vector2(right, top), color, Vector2.zero);
            mesh.AddVert(new Vector2(right, bottom), color, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }

        private static void Oval(VertexHelper mesh, Vector2 center, float rx, float ry, Color32 color, Vector2 feather)
        {
            if (rx <= 0 || ry <= 0) return;
            const int segments = 80;
            var radii = new Vector2(rx, ry);
            // Làm mờ dần mép elip theo pixel màn hình để hai vành ống vẫn mịn ở các tỉ lệ giao diện khác nhau.
            feather = Vector2.Min(feather, radii * .5f);
            var innerRadii = radii - feather;
            var outerRadii = radii + feather;
            var clear = new Color32(color.r, color.g, color.b, 0);
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = (i % segments) * Mathf.PI * 2 / segments;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                int inner = mesh.currentVertCount;
                mesh.AddVert(center + Vector2.Scale(innerRadii, direction), color, Vector2.zero);
                mesh.AddVert(center + Vector2.Scale(outerRadii, direction), clear, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(first, inner, inner - 2);
                mesh.AddTriangle(inner - 2, inner, inner + 1);
                mesh.AddTriangle(inner - 2, inner + 1, inner - 1);
            }
        }
    }
}

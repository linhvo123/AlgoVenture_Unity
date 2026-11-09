using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    // The draft's open lavender tube, with fixed-width rims so resizing does not stretch either mouth.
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
            Strip(mesh, left, right, mid - halfBody, mid + halfBody, Body);
            Strip(mesh, left, right, mid + halfBody - 2, mid + halfBody, Rim);
            Strip(mesh, left, right, mid - halfBody, mid - halfBody + 2, Rim);
            Strip(mesh, left + rx, right - rx, mid + halfBody - 7, mid + halfBody - 5, new Color32(255, 253, 254, 255));
            Strip(mesh, left + rx, right - rx, mid - halfBody + 4, mid - halfBody + 6, new Color32(174, 160, 229, 255));
            Mouth(mesh, new Vector2(left, mid), rx, ry);
            Mouth(mesh, new Vector2(right, mid), rx, ry);
        }

        private static void Mouth(VertexHelper mesh, Vector2 center, float rx, float ry)
        {
            Oval(mesh, center, rx, ry, Rim);
            Oval(mesh, center, rx - 1.5f, ry - 1.5f, Lip);
            Oval(mesh, center, rx * .48f, ry * .8f, Rim);
            Oval(mesh, center, rx * .48f - 1f, ry * .8f - 1f, Opening);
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

        private static void Oval(VertexHelper mesh, Vector2 center, float rx, float ry, Color32 color)
        {
            const int segments = 40;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                mesh.AddVert(center + new Vector2(rx * Mathf.Cos(angle), ry * Mathf.Sin(angle)), color, Vector2.zero);
                if (i > 0) mesh.AddTriangle(first, first + i + 1, first + i);
            }
        }
    }
}

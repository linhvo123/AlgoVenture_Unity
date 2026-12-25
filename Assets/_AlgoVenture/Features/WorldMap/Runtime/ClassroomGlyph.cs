using UnityEngine;

namespace AlgoVenture.Features.WorldMap
{
    internal enum ClassroomSymbol
    {
        None, Back, Next, Refresh, School, People, Key, Layers, Quiz, Clock,
        Play, Check, Lock, Trophy, History, Exit, Info, Spark, Send, Book, Plus, Bell, Map, Flask, Sliders, Settings, Robot
    }

    // Các biểu tượng vector nhỏ, không phụ thuộc vào phông chữ và vẫn sắc nét ở mọi tỉ lệ Canvas.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class ClassroomGlyph : UnityEngine.UI.MaskableGraphic
    {
        private ClassroomSymbol _symbol;

        internal static RectTransform Add(Transform parent, ClassroomSymbol symbol, Color color)
        {
            var rect = AlgoVenture.UI.ProfileUi.Rect(parent, symbol.ToString());
            var icon = rect.gameObject.AddComponent<ClassroomGlyph>();
            icon._symbol = symbol;
            icon.color = color;
            icon.raycastTarget = false;
            return rect;
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            float unit = Mathf.Min(rect.width, rect.height) / 24f;
            if (unit <= 0) return;
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            float feather = mobile ? .65f * AlgoVenture.UI.MobileUiMesh.PixelSize(rectTransform, canvas) : 0;
            Vector2 Point(float x, float y) => rect.center + new Vector2(x - 12, 12 - y) * unit;

            void Line(float x1, float y1, float x2, float y2)
            {
                Vector2 start = Point(x1, y1), end = Point(x2, y2);
                if (mobile)
                {
                    AlgoVenture.UI.MobileUiMesh.Stroke(mesh, new[] { start, end }, 1.86f * unit, color, feather);
                    return;
                }
                Vector2 delta = (end - start).normalized * (.93f * unit);
                var side = new Vector2(-delta.y, delta.x);
                start -= delta * .35f;
                end += delta * .35f;
                int index = mesh.currentVertCount;
                mesh.AddVert(start + side, color, Vector2.zero);
                mesh.AddVert(start - side, color, Vector2.zero);
                mesh.AddVert(end - side, color, Vector2.zero);
                mesh.AddVert(end + side, color, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }

            void Path(params float[] xy)
            {
                if (mobile)
                {
                    bool closed = xy[0] == xy[xy.Length - 2] && xy[1] == xy[xy.Length - 1];
                    var points = new Vector2[xy.Length / 2 - (closed ? 1 : 0)];
                    for (int i = 0; i < points.Length; i++) points[i] = Point(xy[2 * i], xy[2 * i + 1]);
                    AlgoVenture.UI.MobileUiMesh.Stroke(mesh, points, 1.86f * unit, color, feather, closed);
                    return;
                }
                for (int i = 2; i < xy.Length; i += 2) Line(xy[i - 2], xy[i - 1], xy[i], xy[i + 1]);
            }

            void Arc(float x, float y, float radius, float from = 0, float to = 360)
            {
                if (mobile)
                {
                    float pixels = radius * unit / (feather / .65f);
                    float step = 2 * Mathf.Acos(Mathf.Clamp(1 - .2f / Mathf.Max(1, pixels), -1, 1)) * Mathf.Rad2Deg;
                    int count = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(to - from) / Mathf.Max(3, step)), 4, 128);
                    bool closed = Mathf.Abs(to - from) >= 359.9f;
                    var points = new Vector2[count + (closed ? 0 : 1)];
                    for (int i = 0; i < points.Length; i++)
                    {
                        float angle = Mathf.Lerp(from, to, i / (float)count) * Mathf.Deg2Rad;
                        points[i] = Point(x + Mathf.Cos(angle) * radius, y + Mathf.Sin(angle) * radius);
                    }
                    AlgoVenture.UI.MobileUiMesh.Stroke(mesh, points, 1.86f * unit, color, feather, closed);
                    return;
                }
                int segments = Mathf.CeilToInt((to - from) / 30);
                for (int i = 0; i < segments; i++)
                {
                    float a = Mathf.Lerp(from, to, (float)i / segments) * Mathf.Deg2Rad;
                    float b = Mathf.Lerp(from, to, (i + 1f) / segments) * Mathf.Deg2Rad;
                    Line(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius,
                        x + Mathf.Cos(b) * radius, y + Mathf.Sin(b) * radius);
                }
            }

            switch (_symbol)
            {
                case ClassroomSymbol.Back: Path(14, 5, 7, 12, 14, 19); break;
                case ClassroomSymbol.Next: Path(10, 5, 17, 12, 10, 19); break;
                case ClassroomSymbol.Refresh:
                    Arc(12, 12, 7, 20, 318); Path(18, 3, 18, 8, 13, 8); break;
                case ClassroomSymbol.School:
                    Path(2, 9, 12, 4, 22, 9, 12, 14, 2, 9);
                    Path(6, 11, 6, 17, 12, 20, 18, 17, 18, 11); Line(22, 9, 22, 15); break;
                case ClassroomSymbol.Book:
                    Path(12, 7, 8, 5, 3, 5, 3, 18, 8, 18, 12, 20, 16, 18, 21, 18, 21, 5, 16, 5, 12, 7, 12, 20);
                    break;
                case ClassroomSymbol.Map:
                    Path(2, 5, 8, 3, 16, 6, 22, 4, 22, 19, 16, 21, 8, 18, 2, 20, 2, 5);
                    Line(8, 3, 8, 18); Line(16, 6, 16, 21); break;
                case ClassroomSymbol.Flask:
                    Path(9, 3, 15, 3); Path(10, 3, 10, 10, 4, 19, 5, 21, 19, 21, 20, 19, 14, 10, 14, 3);
                    Line(7, 15, 17, 15); break;
                case ClassroomSymbol.Sliders:
                    Line(4, 6, 20, 6); Line(9, 3, 9, 9);
                    Line(4, 12, 20, 12); Line(15, 9, 15, 15);
                    Line(4, 18, 20, 18); Line(8, 15, 8, 21); break;
                case ClassroomSymbol.Bell:
                    Path(4, 17, 6, 14, 6, 9, 7, 6, 9, 4, 15, 4, 17, 6, 18, 9, 18, 14, 20, 17, 4, 17);
                    Line(12, 2, 12, 4);
                    Path(10, 20, 12, 21, 14, 20);
                    break;
                case ClassroomSymbol.Plus:
                    Line(12, 5, 12, 19);
                    Line(5, 12, 19, 12);
                    break;
                case ClassroomSymbol.People:
                    Arc(10, 7, 3); Path(3, 20, 3, 17, 6, 14, 14, 14, 17, 17, 17, 20);
                    Arc(17, 7, 3, -90, 90); Path(18, 14, 21, 17, 21, 20); break;
                case ClassroomSymbol.Key:
                    Arc(8, 9, 4.5f); Path(11.5f, 12.5f, 21, 22); Line(18, 19, 21, 16); Line(15.5f, 16.5f, 18, 14); break;
                case ClassroomSymbol.Layers:
                    Path(2, 7, 12, 2, 22, 7, 12, 12, 2, 7);
                    Path(2, 12, 12, 17, 22, 12); Path(2, 17, 12, 22, 22, 17); break;
                case ClassroomSymbol.Quiz:
                    Path(8, 4, 5, 4, 4, 5, 4, 20, 5, 21, 19, 21, 20, 20, 20, 5, 19, 4, 16, 4);
                    Path(8, 2, 16, 2, 16, 6, 8, 6, 8, 2);
                    Path(8, 13, 11, 16, 16, 11); break;
                case ClassroomSymbol.Clock:
                    Arc(12, 12, 9); Path(12, 6, 12, 12, 16, 14); break;
                case ClassroomSymbol.Play: Path(8, 4, 20, 12, 8, 20, 8, 4); break;
                case ClassroomSymbol.Check: Path(4, 12, 9, 17, 20, 6); break;
                case ClassroomSymbol.Lock:
                    Path(5, 11, 19, 11, 19, 21, 5, 21, 5, 11);
                    Arc(12, 8, 4, 180, 360); Line(8, 8, 8, 11); Line(16, 8, 16, 11); Line(12, 15, 12, 17); break;
                case ClassroomSymbol.Trophy:
                    Path(7, 3, 17, 3, 17, 10, 15, 14, 9, 14, 7, 10, 7, 3);
                    Path(7, 5, 3, 5, 3, 10, 7, 12); Path(17, 5, 21, 5, 21, 10, 17, 12);
                    Line(12, 14, 12, 21); Line(7, 21, 17, 21); break;
                case ClassroomSymbol.History:
                    Arc(12, 12, 8, 205, 520); Path(3, 6, 3, 12, 8, 12);
                    Path(12, 7, 12, 12, 15, 14); break;
                case ClassroomSymbol.Exit:
                    Path(11, 3, 4, 3, 4, 21, 11, 21); Line(9, 12, 21, 12);
                    Path(16, 7, 21, 12, 16, 17); break;
                case ClassroomSymbol.Info:
                    Arc(12, 12, 9); Line(12, 11, 12, 16); Line(12, 7, 12, 7.5f); break;
                case ClassroomSymbol.Spark:
                    Path(12, 2, 14.5f, 9.5f, 22, 12, 14.5f, 14.5f, 12, 22, 9.5f, 14.5f, 2, 12, 9.5f, 9.5f, 12, 2); break;
                case ClassroomSymbol.Settings:
                    Path(10, 2, 14, 2, 15, 5, 17, 6, 20, 5, 22, 9, 20, 11, 20, 13, 22, 15, 20, 19, 17, 18, 15, 19,
                        14, 22, 10, 22, 9, 19, 7, 18, 4, 19, 2, 15, 4, 13, 4, 11, 2, 9, 4, 5, 7, 6, 9, 5, 10, 2);
                    Arc(12, 12, 3.5f);
                    break;
                case ClassroomSymbol.Robot:
                    Path(5, 7, 19, 7, 21, 9, 21, 18, 19, 20, 5, 20, 3, 18, 3, 9, 5, 7);
                    Line(1, 12, 1, 16); Line(23, 12, 23, 16);
                    Line(12, 4, 12, 7); Arc(12, 2.5f, 1);
                    Line(8, 12, 8, 13.5f); Line(16, 12, 16, 13.5f); Line(10, 17, 14, 17);
                    break;
                case ClassroomSymbol.Send:
                    Path(2, 10, 22, 2, 14, 22, 11, 13, 2, 10); Line(11, 13, 22, 2); break;
            }
        }
    }
}

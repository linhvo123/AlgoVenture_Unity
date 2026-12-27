using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using UnityEngine;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class SandboxConnections : MonoBehaviour
    {
        private readonly List<GraphLinkGraphic> _network = new();
        private RectTransform _root;
        private LinkedConstructionWire _cable;
        private SandboxFrame _frame;
        private IReadOnlyDictionary<string, RectTransform> _nodes;
        private readonly List<SandboxMotion> _moving = new();

        internal void Render(SandboxFrame frame, IReadOnlyDictionary<string, RectTransform> nodes)
        {
            _root = (RectTransform)transform;
            _frame = frame;
            _nodes = nodes;
            _moving.Clear();
            if (frame.Edges.Length > 0)
                foreach (var node in frame.Nodes)
                {
                    var motion = nodes[node.Id].GetComponent<SandboxMotion>();
                    if (motion.IsMoving) _moving.Add(motion);
                }
            enabled = _moving.Count > 0;
            Draw();
        }

        private void LateUpdate()
        {
            // Vẽ cả khung cuối nếu chuyển động đã kết thúc ngay trong Update đầu tiên.
            Draw();
            enabled = _moving.Exists(motion => motion.IsMoving);
        }

        private void Draw()
        {
            bool linked = _frame.Kind == "linked";
            int count = linked ? 0 : _frame.Edges.Length;
            for (int i = 0; i < _network.Count; i++) _network[i].gameObject.SetActive(i < count);
            if (_cable) _cable.gameObject.SetActive(linked);
            if (linked)
            {
                DrawLinked();
                return;
            }

            for (int i = 0; i < count; i++)
            {
                if (i == _network.Count)
                {
                    var edgeGraphic = Rect(_root, "Lesson edge").gameObject.AddComponent<GraphLinkGraphic>();
                    Fill(edgeGraphic.rectTransform);
                    edgeGraphic.raycastTarget = false;
                    _network.Add(edgeGraphic);
                }
                var edge = _frame.Edges[i];
                var a = _nodes[edge.From];
                var b = _nodes[edge.To];
                Vector2 from = Point(a, .5f, .5f), to = Point(b, .5f, .5f);
                if ((to - from).sqrMagnitude < .01f)
                {
                    _network[i].gameObject.SetActive(false);
                    continue;
                }

                bool tree = _frame.Kind == "tree";
                bool focus = IsActive(_frame, edge);
                Color32 tint = tree
                    ? focus ? TreeNodeDisc.Mint : new Color32(107, 114, 128, 255)
                    : focus ? TreeNodeDisc.Mint : new Color32(112, 98, 159, 255);
                float width = tree ? Mathf.Clamp(a.rect.width * .13f, 4, 9) : focus ? 4 : 3;
                Color32? rim = tree ? new Color32(48, 52, 59, 255) : null;
                _network[i].Draw(from, to, GraphControl(_frame, edge, from, to), a.rect.width * .43f,
                    tint, width, edge.Directed, rim);
            }
        }

        private void DrawLinked()
        {
            if (!_cable)
            {
                _cable = Rect(_root, "Linked Construction cable").gameObject.AddComponent<LinkedConstructionWire>();
                Fill(_cable.rectTransform);
                _cable.raycastTarget = false;
            }
            _cable.Clear();
            foreach (var edge in _frame.Edges)
            {
                var a = _nodes[edge.From];
                var b = _nodes[edge.To];
                _cable.CableScale = Mathf.Clamp(a.rect.width / 165, .36f, .93f);
                bool left = a.Find("Fill").localScale.x < 0;
                float sign = left ? -1 : 1;
                Vector2 from = Point(a, left ? .13f : .87f, .55f);
                Vector2 to = Point(b, left ? .99f : .01f, .55f);
                if (Mathf.Abs(from.y - to.y) > a.rect.height * .45f)
                {
                    to = Point(b, left ? .01f : .99f, .55f);
                    float gutter = Mathf.Lerp(from.x, to.x, .5f) + sign * (a.rect.width * .19f);
                    _cable.Add(IsActive(_frame, edge), from, new Vector2(gutter, from.y), new Vector2(gutter, to.y), to);
                }
                else _cable.Add(IsActive(_frame, edge), from, to);
            }
            _cable.SetVerticesDirty();
        }

        private Vector2 Point(RectTransform node, float x, float y)
        {
            var bounds = node.rect;
            var local = new Vector2(bounds.xMin + x * bounds.width, bounds.yMin + y * bounds.height);
            Vector2 point = _root.InverseTransformPoint(node.TransformPoint(local));
            return new Vector2(point.x - _root.rect.xMin, _root.rect.yMax - point.y);
        }

        internal static bool IsActive(SandboxFrame frame, SandboxEdge edge)
        {
            if (frame.Done) return false;
            if (frame.EdgeOrigin != null)
                return edge.From == frame.EdgeOrigin && edge.To == frame.EdgeDestination ||
                    !edge.Directed && edge.To == frame.EdgeOrigin && edge.From == frame.EdgeDestination;
            foreach (var node in frame.Nodes)
                if (node.Active && (node.Id == edge.From || node.Id == edge.To)) return true;
            return false;
        }

        internal static Vector2 GraphControl(SandboxFrame frame, SandboxEdge edge, Vector2 from, Vector2 to)
        {
            Vector2 center = (from + to) / 2;
            if (edge.Directed)
                foreach (var other in frame.Edges)
                    if (other.From == edge.To && other.To == edge.From)
                    {
                        Vector2 direction = (to - from).normalized;
                        return center + new Vector2(direction.y, -direction.x) * 32;
                    }
            return center;
        }
    }
}

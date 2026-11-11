using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using UnityEngine;
using static AlgoVenture.Features.WorldMap.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class SandboxConnections : MonoBehaviour
    {
        private readonly List<GraphLinkGraphic> _network = new();
        private RectTransform _root;
        private LinkedConstructionWire _cable;
        private SandboxFrame _frame;
        private IReadOnlyDictionary<string, RectTransform> _nodes;
        private bool _wasMoving;

        internal void Render(SandboxFrame frame, IReadOnlyDictionary<string, RectTransform> nodes)
        {
            _root = (RectTransform)transform;
            _frame = frame;
            _nodes = nodes;
            Draw();
        }

        private void LateUpdate()
        {
            if (_frame == null || _frame.Edges.Length == 0) return;
            bool moving = _frame.Nodes.Any(node => _nodes[node.Id].GetComponent<SandboxMotion>().IsMoving);
            if (moving || _wasMoving) Draw();
            _wasMoving = moving;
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
            return frame.Nodes.Any(node => node.Active && (node.Id == edge.From || node.Id == edge.To));
        }

        internal static Vector2 GraphControl(SandboxFrame frame, SandboxEdge edge, Vector2 from, Vector2 to)
        {
            Vector2 center = (from + to) / 2;
            if (!edge.Directed || !frame.Edges.Any(other => other.From == edge.To && other.To == edge.From)) return center;
            Vector2 direction = (to - from).normalized;
            return center + new Vector2(direction.y, -direction.x) * 32;
        }
    }
}

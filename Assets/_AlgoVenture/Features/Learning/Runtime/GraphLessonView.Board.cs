using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;
using static AlgoVenture.Features.Learning.TreeNodeDisc;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class GraphLessonView
    {
        private static readonly Color32 Dormant = new(197, 181, 255, 255);
        private static readonly Color32 Bright = new(255, 229, 111, 255);
        private static readonly Color32 Muted = new(117, 102, 190, 150);
        private sealed class VertexControl
        {
            public TreeNodeDisc Face, Ring;
            public UnityEngine.UI.Button Button;
            public TextMeshProUGUI Number, Distance;
        }
        private sealed class LinkControl
        {
            public GraphLinkGraphic Art;
            public UnityEngine.UI.Button Button;
            public TextMeshProUGUI Weight;
        }

        private RectTransform _graph, _edges, _vertices, _rails;
        private TextMeshProUGUI _mode, _wallet, _pendingName, _outputName, _endMarker, _destination, _callout, _flight;
        private UnityEngine.UI.Image _pendingLine, _outputLine;
        private TreeNodeDisc _signal;
        private GraphLinkGraphic _wire;
        private readonly Dictionary<char, VertexControl> _nodeControls = new();
        private readonly Dictionary<string, LinkControl> _linkControls = new();
        private readonly Dictionary<char, Vector2> _points = new();
        private readonly List<TextMeshProUGUI> _waiting = new(), _output = new();
        private readonly List<Vector2> _weightPoints = new();
        private float _graphHeight, _diameter, _railTop, _cell;

        private void BuildBoard(RectTransform stage)
        {
            _graph = Rect(stage, "Graph board");
            _edges = Rect(_graph, "Edges");
            _vertices = Rect(_graph, "Vertices");
            Stretch(_edges);
            Stretch(_vertices);
            _wire = Rect(_graph, "Draft road").gameObject.AddComponent<GraphLinkGraphic>();
            Stretch(_wire.rectTransform);
            _wire.raycastTarget = false;
            _wire.gameObject.SetActive(false);
            _signal = Rect(_graph, "Edge signal").gameObject.AddComponent<TreeNodeDisc>();
            _signal.raycastTarget = false;
            _signal.Paint(Bright);
            _destination = _ui.Text(_graph, "Destination", "ĐÍCH", 11, true);
            _destination.color = new Color32(59, 40, 104, 255);
            _callout = Badge(_graph, "Calculation", "panel");
            _rails = Rect(stage, "Traversal rails");
            Stretch(_rails);
            _pendingName = _ui.Text(_rails, "Memory label", "", 13, true);
            _outputName = _ui.Text(_rails, "Output label", "Đã duyệt", 13, true);
            _endMarker = _ui.Text(_rails, "Memory end", "", 10, true);
            _pendingLine = Line(_rails, "Memory baseline");
            _outputLine = Line(_rails, "Output baseline");
            _flight = Badge(_rails, "Moving card", "tile-correct");
            _mode = _ui.Text(stage, "Graph mode", "", 12, true);
            _wallet = Badge(stage, "Road budget", "badge");
        }

        private TextMeshProUGUI Badge(Transform parent, string name, string sprite)
        {
            var art = _ui.Art(parent, name, sprite, true);
            var text = _ui.Text(art.transform, "Text", "", 15, true);
            Stretch(text.rectTransform);
            return text;
        }

        private static UnityEngine.UI.Image Line(Transform parent, string name)
        {
            var line = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            line.raycastTarget = false;
            line.color = Ink;
            return line;
        }

        private void LayoutBoard(bool demo, bool portrait)
        {
            float top = demo ? 110 : 147;
            float footer = _height - (demo ? DemoFooterInset + 7 : 12);
            float rails = _lesson.IsTraversal ? 96 : !demo && _lesson.IsBasics ? 46 : 5;
            _graphHeight = footer - top - rails;
            Box(_graph, 0, top, _width, _graphHeight);
            _diameter = Mathf.Clamp(_graphHeight * .25f, 34, portrait ? 53 : 72);
            _railTop = footer - 63;
            _cell = Mathf.Min(42, (_width - 108) / 7 - 3);
            Box(_mode.rectTransform, 14, top - 6, 105, 25);
            Box((RectTransform)_wallet.transform.parent, _width / 2 - 82, footer - 39, 164, 35);
        }

        internal void Board(GraphFrame frame, bool interactive, bool roads)
        {
            _points.Clear();
            _weightPoints.Clear();
            int minX = frame.Board.Vertices.Min(vertex => vertex.X), maxX = frame.Board.Vertices.Max(vertex => vertex.X);
            int minY = frame.Board.Vertices.Min(vertex => vertex.Y), maxY = frame.Board.Vertices.Max(vertex => vertex.Y);
            float xPadding = Mathf.Max(_diameter * .72f, _width * .105f);
            float topPadding = _diameter * .68f + (_lesson.IsDijkstra ? 7 : 0);
            float bottomPadding = _diameter * .68f + (_lesson.IsDijkstra ? 20 : 0);
            float maxSpan = Mathf.Min(_width - 2 * xPadding, _graphHeight * 2.7f);
            foreach (var vertex in frame.Board.Vertices)
            {
                _points[vertex.Id] = new Vector2((_width - maxSpan) / 2 + maxSpan * Mathf.InverseLerp(minX, maxX, vertex.X),
                    Mathf.Lerp(topPadding, _graphHeight - bottomPadding, Mathf.InverseLerp(minY, maxY, vertex.Y)));
            }

            foreach (var control in _nodeControls.Values) control.Face.gameObject.SetActive(false);
            foreach (var control in _linkControls.Values) control.Art.gameObject.SetActive(false);
            foreach (var edge in frame.Board.Edges)
            {
                var link = Link(edge.Id);
                link.Art.gameObject.SetActive(true);
                link.Button.interactable = link.Art.raycastTarget = interactive && roads;
                Vector2 from = _points[edge.From], to = _points[edge.To];
                bool path = OnPath(frame.Path, edge);
                bool focus = frame.Highlight.Contains(edge.Id) || (frame.From != '\0' && edge.Other(frame.From) == frame.To);
                link.Art.Draw(from, to, Control(edge.Id, from, to), _diameter * .47f, path ? Mint : focus ? Bright :
                    frame.Path.Length > 0 ? Muted : Ink, path || focus ? 3.6f : 2.2f, frame.Board.Style == GraphStyle.Directed);
                link.Weight.transform.parent.gameObject.SetActive(frame.Board.Style == GraphStyle.Weighted);
                if (frame.Board.Style == GraphStyle.Weighted)
                {
                    Vector2 weight = WeightPoint(link.Art, from, to);
                    _weightPoints.Add(weight);
                    link.Weight.text = edge.Weight.ToString();
                    At((RectTransform)link.Weight.transform.parent, weight, 24, 20);
                }
            }

            foreach (var vertex in frame.Board.Vertices)
            {
                char id = vertex.Id;
                var control = Node(id);
                control.Face.gameObject.SetActive(true);
                control.Button.interactable = interactive;
                Vector2 point = _points[id];
                At(control.Face.rectTransform, point, _diameter, _diameter);
                control.Face.rectTransform.localScale = Vector3.one;
                bool highlight = frame.Focus.Contains(id), distance = frame.Distance?.ContainsKey(id) == true;
                Color32 fill = id == frame.Rejected ? Red : frame.Path.Length > 0 ? frame.Path.Contains(id) ? Mint : Dormant :
                    frame.Visited.Contains(id) ? Mint : _lesson.IsBasics || frame.Waiting.Contains(id) || distance ? Gold : Dormant;
                control.Face.Paint(fill);
                control.Ring.gameObject.SetActive(highlight);
                Center(control.Ring.rectTransform, 0, 0, _diameter + 9, _diameter + 9);
                control.Number.fontSize = _diameter * .44f;
                control.Distance.transform.parent.gameObject.SetActive(distance);
                if (distance)
                {
                    control.Distance.text = frame.Distance[id].ToString();
                    At((RectTransform)control.Distance.transform.parent, new Vector2(_diameter / 2, _diameter + 10), 31, 21);
                }
            }

            _mode.text = frame.Board.Style == GraphStyle.Directed ? "Có hướng" : frame.Board.Style == GraphStyle.Weighted ? "Có trọng số" : "Vô hướng";
            _mode.gameObject.SetActive(_lesson.IsBasics && !roads);
            _destination.gameObject.SetActive(_lesson.IsDijkstra && _points.ContainsKey('G'));
            if (_destination.gameObject.activeSelf)
            {
                var point = _points['G'];
                At(_destination.rectTransform, point + Vector2.up * -(_diameter * .5f + 10), 48, 16);
            }
            _signal.gameObject.SetActive(false);
            _callout.transform.parent.gameObject.SetActive(false);
            _flight.transform.parent.gameObject.SetActive(false);
            _rails.gameObject.SetActive(_lesson.IsTraversal);
            if (_lesson.IsTraversal)
            {
                Rail(_waiting, _pendingName, _pendingLine, _lesson.DepthFirst ? "Stack" : "Queue", frame.Waiting, _railTop, "Waiting");
                Rail(_output, _outputName, _outputLine, "Đã duyệt", frame.Visited, _railTop + 44, "Visited");
                _endMarker.gameObject.SetActive(frame.Waiting.Length > 0);
                _endMarker.text = _lesson.DepthFirst ? "Đỉnh" : "Đầu";
                int end = _lesson.DepthFirst ? frame.Waiting.Length - 1 : 0;
                At(_endMarker.rectTransform, RailPoint(end, _railTop) + new Vector2(0, -_cell * .46f - 7), 32, 14);
            }
        }

        private VertexControl Node(char id)
        {
            if (_nodeControls.TryGetValue(id, out var existing)) return existing;
            var face = Rect(_vertices, "Vertex " + id).gameObject.AddComponent<TreeNodeDisc>();
            var button = face.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = face;
            button.transition = UnityEngine.UI.Selectable.Transition.None;
            button.onClick.AddListener(() => _lesson.Vertex(id));
            if (_lesson.IsBasics)
            {
                var drag = face.gameObject.AddComponent<GraphVertexDrag>();
                drag.Id = id;
                drag.Lesson = _lesson;
            }
            var ring = Rect(face.transform, "Focus").gameObject.AddComponent<TreeNodeDisc>();
            ring.raycastTarget = false;
            ring.Paint(Bright, ring: true);
            var number = _ui.Text(face.transform, "Name", id.ToString(), 22, true);
            Stretch(number.rectTransform);
            var distance = Badge(face.transform, "Distance " + id, "panel");
            distance.fontSize = 13;
            var entry = new VertexControl { Face = face, Ring = ring, Number = number, Distance = distance, Button = button };
            _nodeControls.Add(id, entry);
            return entry;
        }

        private LinkControl Link(string id)
        {
            if (_linkControls.TryGetValue(id, out var existing)) return existing;
            var art = Rect(_edges, "Edge " + id).gameObject.AddComponent<GraphLinkGraphic>();
            Stretch(art.rectTransform);
            var button = art.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = art;
            button.transition = UnityEngine.UI.Selectable.Transition.None;
            button.onClick.AddListener(() => _lesson.Edge(id));
            var weight = Badge(art.transform, "Weight " + id, "panel");
            weight.fontSize = 12;
            var entry = new LinkControl { Art = art, Button = button, Weight = weight };
            _linkControls.Add(id, entry);
            return entry;
        }

        private Vector2 Control(string id, Vector2 from, Vector2 to)
        {
            var center = (from + to) / 2;
            if (id == "AE" || id == "AG")
                center.y += Mathf.Min(_graphHeight * .47f, _diameter * 2.4f);
            return center;
        }

        private Vector2 WeightPoint(GraphLinkGraphic link, Vector2 from, Vector2 to)
        {
            Vector2 normal = new Vector2(to.y - from.y, from.x - to.x).normalized;
            Vector2 best = link.PointAt(.5f);
            float clearance = -1;
            foreach (float fraction in new[] { .5f, .35f, .65f })
            foreach (float side in new[] { 10f, -10f, 20f, -20f })
            {
                var point = link.PointAt(fraction) + normal * side;
                float near = _points.Values.Min(node => (node - point).magnitude - _diameter * .55f);
                foreach (var label in _weightPoints) near = Mathf.Min(near, (label - point).magnitude - 23);
                if (near >= 13) return point;
                if (near > clearance) { clearance = near; best = point; }
            }
            return best;
        }

        private static bool OnPath(char[] path, GraphEdge edge)
        {
            for (int i = 1; i < path.Length; i++)
                if (edge.Other(path[i - 1]) == path[i]) return true;
            return false;
        }

        private Vector2 RailPoint(int index, float y) => new(_width / 2 + 47 + (index - 3) * (_cell + 4), y);

        private void Rail(List<TextMeshProUGUI> pool, TextMeshProUGUI title, UnityEngine.UI.Image baseline,
            string heading, char[] entries, float y, string key)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (i == pool.Count) pool.Add(Badge(_rails, key + " " + i, key == "Visited" ? "tile-correct" : "tile"));
                var text = pool[i];
                text.text = entries[i].ToString();
                text.transform.parent.gameObject.SetActive(true);
                At((RectTransform)text.transform.parent, RailPoint(i, y), _cell, _cell * .78f);
            }
            for (int i = entries.Length; i < pool.Count; i++) pool[i].transform.parent.gameObject.SetActive(false);
            float left = RailPoint(0, y).x - _cell / 2;
            title.text = heading;
            Box(title.rectTransform, left - 83, y - 13, 79, 26);
            Box(baseline.rectTransform, left - 3, y + _cell * .4f, Mathf.Max(30, entries.Length * (_cell + 4)), 2);
        }

        internal void Wallet(int cost, int preview, bool visible)
        {
            _wallet.transform.parent.gameObject.SetActive(visible);
            _wallet.text = preview > 0 ? $"{cost}/10 xu  ·  +{preview}" : $"{cost}/10 xu";
            _wallet.color = cost > GraphRoadMission.Budget ? new Color32(139, 25, 53, 255) : Ink;
        }

        internal Vector2 Pointer(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_graph, screen, camera, out var local);
            return new Vector2(local.x - _graph.rect.xMin, _graph.rect.yMax - local.y);
        }

        internal char VertexAt(Vector2 point)
        {
            foreach (var vertex in _points)
                if ((point - vertex.Value).sqrMagnitude <= _diameter * _diameter * .33f) return vertex.Key;
            return '\0';
        }

        internal void Wire(char from, Vector2 to)
        {
            if (!_points.TryGetValue(from, out var start)) return;
            _wire.gameObject.SetActive(true);
            _wire.Draw(start, to, (start + to) / 2, 0, Bright, 3, false);
        }

        internal void HideWire() => _wire.gameObject.SetActive(false);

        internal void Motion(GraphFrame frame, float progress)
        {
            if (frame.Relaxation is GraphRelaxation change)
            {
                Vector2 target = _points[change.To];
                Vector2 comparison = ComparePoint(target);
                Vector2 badge = comparison;
                string text = Comparison(change);
                if (frame.Beat == GraphBeat.Travel)
                {
                    badge = EdgePoint(change.From, change.To, progress);
                    badge.y -= 15;
                    text = $"{change.Base} + {change.Weight}";
                }
                else if (frame.Beat == GraphBeat.Land)
                {
                    badge = Vector2.Lerp(comparison, target + new Vector2(0, _diameter / 2 + 10), Mathf.SmoothStep(0, 1, progress));
                    if (!change.Improves) badge = comparison + new Vector2(0, -Mathf.Sin(progress * Mathf.PI) * 12);
                    text = change.Improves ? change.Candidate.ToString() : "Giữ " + change.Old;
                }
                Callout(text, badge);
                return;
            }
            if (frame.Rejected != '\0')
            {
                if (frame.Comparison.Length > 0) Callout(frame.Comparison, ComparePoint(_points[frame.Rejected]));
                var rect = _nodeControls[frame.Rejected].Face.rectTransform;
                At(rect, _points[frame.Rejected] + Vector2.right * (Mathf.Sin(progress * Mathf.PI * 6) * (1 - progress) * 5),
                    _diameter, _diameter);
                return;
            }
            if (frame.From != '\0' && frame.To != '\0') Signal(EdgePoint(frame.From, frame.To, progress));
            else if (frame.Highlight.Length == 1 && _linkControls.TryGetValue(frame.Highlight[0], out var link) &&
                frame.Board.Style == GraphStyle.Directed) Signal(link.Art.PointAt(progress));
        }

        internal void Transfer(GraphFrame frame, char vertex, char[] route, float progress)
        {
            if (route.Length > 1 && progress < .55f)
            {
                float segment = Mathf.Clamp(progress / .55f * (route.Length - 1), 0, route.Length - 1.001f);
                int i = Mathf.FloorToInt(segment);
                Signal(EdgePoint(route[i], route[i + 1], segment - i));
            }
            else _signal.gameObject.SetActive(false);
            float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 1, progress));
            var point = Vector2.Lerp(RailPoint(_lesson.DepthFirst ? frame.Waiting.Length - 1 : 0, _railTop),
                RailPoint(frame.Visited.Length, _railTop + 44), t);
            _flight.text = vertex.ToString();
            var badge = (RectTransform)_flight.transform.parent;
            badge.gameObject.SetActive(true);
            badge.SetAsLastSibling();
            At(badge, point, _cell, _cell * .8f);
        }

        internal void Wave(char[] nodes, float elapsed)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                float phase = Mathf.Clamp01((elapsed - i * .055f) / .28f);
                if (phase <= 0) continue;
                var face = _nodeControls[nodes[i]].Face;
                face.Paint(Mint);
                face.rectTransform.localScale = Vector3.one * (1 + .1f * Mathf.Sin(phase * Mathf.PI));
            }
        }

        private static string Comparison(GraphRelaxation change) => !change.Old.HasValue ? $"Mới: {change.Candidate}" :
            change.Improves ? $"{change.Old} → {change.Candidate}" : change.Old == change.Candidate ?
                $"{change.Old} = {change.Candidate}" : $"{change.Old} < {change.Candidate}";

        private Vector2 ComparePoint(Vector2 target)
        {
            float distance = _diameter / 2 + 22;
            foreach (var offset in new[] { new Vector2(0, -distance), new Vector2(distance + 20, 0),
                new Vector2(-distance - 20, 0), new Vector2(0, distance + 13) })
            {
                var point = target + offset;
                if (point.x < 48 || point.x > _width - 48 || point.y < 13 || point.y > _graphHeight - 12) continue;
                if (_points.Values.All(node => (node - point).magnitude > distance - 8) &&
                    _weightPoints.All(label => (label - point).magnitude > 24)) return point;
            }
            return new Vector2(Mathf.Clamp(target.x, 48, _width - 48), Mathf.Clamp(target.y - distance, 13, _graphHeight - 12));
        }

        private void Callout(string text, Vector2 point)
        {
            _callout.text = text;
            var rect = (RectTransform)_callout.transform.parent;
            rect.gameObject.SetActive(true);
            rect.SetAsLastSibling();
            At(rect, point, 88, 25);
        }

        private Vector2 EdgePoint(char from, char to, float progress)
        {
            if (_linkControls.TryGetValue(string.Concat(from, to), out var direct)) return direct.Art.PointAt(progress);
            if (_linkControls.TryGetValue(string.Concat(to, from), out var reverse)) return reverse.Art.PointAt(1 - progress);
            return Vector2.Lerp(_points[from], _points[to], progress);
        }

        private void Signal(Vector2 point)
        {
            _signal.gameObject.SetActive(true);
            _signal.transform.SetAsLastSibling();
            At(_signal.rectTransform, point, 12, 12);
        }

        private static void At(RectTransform rect, Vector2 point, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(point.x, -point.y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}

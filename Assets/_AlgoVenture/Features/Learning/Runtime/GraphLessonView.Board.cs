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
        private static readonly Color32 DfsHintBlue = new(126, 207, 255, 255);
        private static readonly Vector2 CostSize = new(40, 22);
        private sealed class VertexControl
        {
            public TreeNodeDisc Face, Ring;
            public GraphCostBadge Cost;
            public UnityEngine.UI.Button Button;
            public TextMeshProUGUI Number, Distance;
        }
        private sealed class LinkControl
        {
            public GraphLinkGraphic Art, WeightGuide;
            public UnityEngine.UI.Button Button, WeightButton;
            public TextMeshProUGUI Weight;
            public GraphCostBadge WeightBadge;
        }

        private RectTransform _graph, _edges, _weights, _vertices, _rails;
        private TextMeshProUGUI _wallet, _pendingName, _outputName, _endMarker, _callout, _wireCost, _mode;
        private UnityEngine.UI.Image _pendingLine, _outputLine, _destination, _demoHand;
        private TreeNodeDisc _signal;
        private GraphLinkGraphic _wire, _trace;
        private readonly Dictionary<char, VertexControl> _nodeControls = new();
        private readonly Dictionary<string, LinkControl> _linkControls = new();
        private readonly Dictionary<char, Vector2> _points = new();
        private readonly List<TextMeshProUGUI> _waiting = new(), _output = new();
        private readonly List<Rect> _labelObstacles = new();
        private readonly Dictionary<char, Vector2> _distancePoints = new();
        private readonly List<(Rect Bounds, Vector2[] Points)> _edgeStrokes = new();
        private readonly Dictionary<string, Vector2> _edgeControls = new();
        private (Vector2 Start, Vector2 Bend, Vector2 End) _costFlight;
        private float _graphWidth, _graphHeight, _diameter, _railTop, _railStep, _railLeft, _pendingLeft, _cell, _pendingCell, _graphScale, _curveY;
        private bool _demoBoard, _sideTraversalRails, _traversalUsesLayers, _cachedTraversalLayers;
        private GraphBoard _cachedTraversalBoard;
        private readonly Dictionary<char, Vector2> _traversalPositions = new();
        private const float RailGap = 5;
        private const float FrontLabelWidth = 42, FrontLabelGap = 6;
        private bool HasPendingRail => _lesson.IsTraversal;

        private void BuildBoard(RectTransform stage)
        {
            _graph = Rect(stage, "Graph board");
            _edges = Rect(_graph, "Edges");
            _weights = Rect(_graph, "Edge weights");
            Stretch(_edges);
            Stretch(_weights);
            _wire = Rect(_graph, "Draft road").gameObject.AddComponent<GraphLinkGraphic>();
            Stretch(_wire.rectTransform);
            _wire.raycastTarget = false;
            _wire.gameObject.SetActive(false);
            _vertices = Rect(_graph, "Vertices");
            Stretch(_vertices);
            _trace = Rect(_edges, "Active edge trace").gameObject.AddComponent<GraphLinkGraphic>();
            Stretch(_trace.rectTransform);
            _trace.raycastTarget = false;
            _signal = Rect(_graph, "Edge signal").gameObject.AddComponent<TreeNodeDisc>();
            _signal.raycastTarget = false;
            _signal.Paint(Bright);
            _destination = Line(_graph, "Destination");
            _destination.sprite = Resources.Load<Sprite>("Graph/finish-flag");
            _destination.color = Color.white;
            _callout = Pill("Calculation");
            _wireCost = Pill("Draft road cost");
            HideWire();
            _demoHand = Line(_graph, "Tay minh họa");
            _demoHand.sprite = Resources.Load<Sprite>("Search/tap-hand");
            _demoHand.color = Color.white;
            _demoHand.preserveAspect = true;
            _rails = Rect(stage, "Traversal rails");
            Stretch(_rails);
            _outputName = _ui.Text(_rails, "Output label", "Đã duyệt", 13, true);
            _outputLine = Line(_rails, "Output baseline");
            if (HasPendingRail)
            {
                _pendingName = _ui.Text(_rails, "Memory label", "", 13, true);
                _endMarker = _ui.Text(_rails, "Memory end", "Front", 10, true);
                _pendingLine = Line(_rails, "Memory baseline");
            }
            _wallet = _ui.Text(stage, "Road budget", "", 18, true);
            _mode = _ui.Text(stage, "Graph mode", "Có hướng", 13, true);
        }

        private TextMeshProUGUI Badge(Transform parent, string name, string sprite)
        {
            var art = _ui.Art(parent, name, sprite, true);
            var text = _ui.Text(art.transform, "Text", "", 15, true);
            Stretch(text.rectTransform);
            return text;
        }

        private TextMeshProUGUI Pill(string name)
        {
            var art = Rect(_graph, name).gameObject.AddComponent<GraphCostBadge>();
            art.raycastTarget = false;
            art.Paint(Color.white, Ink, false);
            var label = _ui.Text(art.transform, "Text", "", 15, true);
            Stretch(label.rectTransform);
            art.gameObject.SetActive(false);
            return label;
        }

        private static UnityEngine.UI.Image Line(Transform parent, string name)
        {
            var line = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            line.raycastTarget = false;
            line.color = Ink;
            return line;
        }

        private void LayoutBoard(bool demo, bool narrow, bool shortScreen, float header, float captionBottom, int level)
        {
            _demoBoard = demo;
            _traversalUsesLayers = demo || level == 0;
            _sideTraversalRails = _lesson.IsTraversal && _width >= 600 && (ShortLandscape || _width >= 840 && _width / _height >= 1.45f);
            float railPanelWidth = _sideTraversalRails ? Mathf.Clamp(_width * .38f, 228, 375) : 0;
            _graphWidth = _width - railPanelWidth;
            float top;
            if (_lesson.IsTraversal)
                top = LayoutTraversalBoard(demo, narrow, shortScreen, header, captionBottom);
            else if (demo)
            {
                float availableTop = Mathf.Max(captionBottom + 2, shortScreen ? header + 46 : header + (narrow ? 74 : 78));
                float availableBottom = -_footer.anchoredPosition.y - (shortScreen ? 8 : 18);
                float widthLimit = Mathf.Min(_width - 32, _lesson.IsDijkstra ? 800 : 920);
                float heightLimit = _lesson.IsBasics && UnityEngine.Device.Application.isMobilePlatform
                    ? (shortScreen ? 210 : 360) : widthLimit / (_lesson.IsDijkstra ? 1.3f : 1.5f);
                _graphHeight = Mathf.Max(65, Mathf.Min(availableBottom - availableTop, heightLimit));
                top = availableTop + Mathf.Max(0, (availableBottom - availableTop - _graphHeight) / 2);
            }
            else
            {
                top = header + (_lesson.IsBasics ? 34 : 6);
                float bottom = _lesson.IsDijkstra ? _height - Mathf.Clamp(_height * .1f, 40, 100) : _height - 12;
                _graphHeight = Mathf.Max(65, bottom - top);
            }
            Box(_graph, 0, top, _graphWidth, _graphHeight);
            _wallet.fontSize = narrow || shortScreen ? 15 : 17;
            Box(_wallet.rectTransform, _width / 2 - 95, top - 33, 190, 26);
            Box(_mode.rectTransform, _width / 2, top, 96, 20);
        }

        private float LayoutTraversalBoard(bool demo, bool narrow, bool shortScreen, float header, float captionBottom)
        {
            const int resultSlots = 7;
            int pendingSlots = _lesson.DepthFirst ? _lesson.DfsStackCapacity : 6;
            int slots = Mathf.Max(pendingSlots, resultSlots);
            float availableTop = (demo ? captionBottom : header) + 6;
            float availableBottom = demo ? -_footer.anchoredPosition.y - 5 :
                _height - (_lesson.DepthFirst ? (shortScreen ? 38 : 46) + 6 : 10);

            if (_sideTraversalRails)
            {
                float panelWidth = _width - _graphWidth;
                float frontSpace = _lesson.DepthFirst ? 0 : FrontLabelWidth + FrontLabelGap;
                _pendingCell = _cell = Mathf.Min(42, (panelWidth - 24 - frontSpace - (slots - 1) * RailGap) / slots);
                float railWidth = slots * (_cell + RailGap) - RailGap;
                _pendingLeft = _railLeft = _graphWidth + (panelWidth - railWidth + frontSpace) / 2;
                _railStep = _cell + 38;
                _railTop = (availableTop + availableBottom - _railStep) / 2;
                _graphHeight = Mathf.Max(50, availableBottom - availableTop);
                return availableTop;
            }

            float labelWidth = narrow ? 74 : 94;
            float cardLimit = shortScreen ? 30 : narrow ? 38 : 47;
            float availableWidth = _width - (narrow ? 20 : 36);
            _pendingCell = _cell = Mathf.Min(cardLimit, (availableWidth - labelWidth - (slots - 1) * RailGap) / slots);
            float width = labelWidth + slots * (_cell + RailGap) - RailGap;
            _pendingLeft = _railLeft = (_width - width) / 2 + labelWidth;
            _railStep = _pendingCell + 19;
            float firstRail = _pendingCell / 2 + 10;
            float railHeight = firstRail + _railStep + _cell / 2 + 8;
            float boardSpace = availableBottom - availableTop - railHeight;
            _graphHeight = Mathf.Clamp(boardSpace, 50, narrow ? 470 : 515);
            float top = availableTop + Mathf.Max(0, (boardSpace - _graphHeight) / 2);
            _railTop = top + _graphHeight + firstRail;
            return top;
        }

        internal static (float Pending, float Result, float Width) MeasureTraversalCards(float width, float height, int pendingSlots = 5)
        {
            const int resultSlots = 7;
            bool shortScreen = height <= 500;
            if (shortScreen && width >= 600)
            {
                const float groupGap = 18, pendingExtra = 6, inlineLabelWidth = 64;
                float cardWidth = width - 24 - 2 * inlineLabelWidth - groupGap - pendingSlots * pendingExtra;
                float result = Mathf.Min(38, cardWidth / (pendingSlots + resultSlots) - RailGap);
                return (result + pendingExtra, result, width);
            }
            float labelWidth = width <= 650 ? 65 : shortScreen ? 76 : 104;
            float resultLimit = shortScreen ? 32 : 62;
            float pendingLimit = shortScreen ? 40 : 72;
            float layoutWidth = Mathf.Min(width - 24, labelWidth + resultSlots * (resultLimit + RailGap) + 12);
            return (Mathf.Min((layoutWidth - labelWidth - (pendingSlots - 1) * RailGap) / pendingSlots, pendingLimit),
                Mathf.Clamp((layoutWidth - labelWidth - 30) / resultSlots, 15, resultLimit), layoutWidth);
        }

        private void PlaceVertices(GraphBoard board)
        {
            _points.Clear();
            if (_demoBoard && _lesson.IsBasics && UnityEngine.Device.Application.isMobilePlatform)
            {
                PlaceMobileBasicsDemoVertices(board);
                return;
            }
            if (_lesson.IsTraversal)
            {
                PlaceTraversalVertices(board);
                return;
            }
            if (!_lesson.IsDijkstra)
            {
                float widthScale = Mathf.Min(_width - 24, 980) / 360;
                _graphScale = Mathf.Min(widthScale, _graphHeight / 240);
                _diameter = 52 * (_demoBoard ? 1f : .85f) * _graphScale;
                var scale = Vector2.one * _graphScale;
                var origin = new Vector2((_width - 360 * scale.x) / 2, (_graphHeight - 240 * scale.y) / 2);
                foreach (var vertex in board.Vertices)
                    _points[vertex.Id] = origin + Vector2.Scale(new Vector2(vertex.X, vertex.Y), scale);
                if (_lesson.IsBasics && _demoBoard && _points.TryGetValue('E', out var end))
                    _points['E'] = new Vector2(Mathf.Min(end.x + 10 * scale.x, _width - _diameter / 2 - 8), end.y);
                _curveY = origin.y - 10 * scale.y;
                return;
            }

            foreach (var vertex in board.Vertices)
                _points[vertex.Id] = new Vector2(180 + (vertex.X - 180) * 1.35f, 120 + (vertex.Y - 120) * 1.45f);
            float minX = _points.Values.Min(p => p.x), maxX = _points.Values.Max(p => p.x);
            float minY = _points.Values.Min(p => p.y), maxY = _points.Values.Max(p => p.y);
            float curve = minY - 245;
            var center = new Vector2((minX + maxX) / 2, (minY + maxY) / 2);
            float halfWidth = (maxX - minX) / 2 + 52;
            float top = minY - 66;
            if (board.Edges.Any(edge => edge.Id == "AG"))
                top = Mathf.Min(top, (_points['A'].y + 2 * curve + _points['G'].y) / 4 - 22);
            float halfHeight = Mathf.Max(center.y - top, maxY + 70 - center.y);
            _graphScale = Mathf.Min(Mathf.Min(_width - 24, 1100) / (2 * halfWidth), _graphHeight / (2 * halfHeight));
            _diameter = (_demoBoard ? 72 : 55) * _graphScale;
            var viewportCenter = new Vector2(_width / 2, _graphHeight / 2);
            foreach (var vertex in board.Vertices) _points[vertex.Id] = viewportCenter + (_points[vertex.Id] - center) * _graphScale;
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                float span = _points.Values.Max(point => point.x) - _points.Values.Min(point => point.x);
                float nodeMargin = DefaultNodeDiameter(_width <= 650, _height <= 500) + 12;
                float available = Mathf.Min(_width - nodeMargin, _graphHeight * 2.4f, 900);
                float stretch = Mathf.Max(1, available / Mathf.Max(1, span));
                foreach (var vertex in board.Vertices)
                {
                    Vector2 point = _points[vertex.Id];
                    point.x = viewportCenter.x + (point.x - viewportCenter.x) * stretch;
                    _points[vertex.Id] = point;
                }
            }
            _curveY = viewportCenter.y + (curve - center.y) * _graphScale;
        }

        private void PlaceTraversalVertices(GraphBoard board)
        {
            if (_cachedTraversalBoard != board || _cachedTraversalLayers != _traversalUsesLayers)
            {
                _cachedTraversalBoard = board;
                _cachedTraversalLayers = _traversalUsesLayers;
                BuildTraversalPositions(board);
            }

            const float nodeSize = 76;
            float halfWidth = _traversalPositions.Values.Max(point => Mathf.Abs(point.x));
            float lastRow = _traversalPositions.Values.Max(point => point.y);
            float widthScale = Mathf.Min(_graphWidth - 24, 850) / (2 * halfWidth + nodeSize);
            float heightScale = (_graphHeight - 12) / (lastRow + nodeSize);
            _graphScale = Mathf.Min(widthScale, heightScale);
            _diameter = Mathf.Min(112, nodeSize * _graphScale);
            float laneScale = Mathf.Min(widthScale, (_traversalUsesLayers ? 2f : 1.35f) * _graphScale);
            foreach (var (id, point) in _traversalPositions)
                _points[id] = new Vector2(
                    _graphWidth / 2 + point.x * laneScale,
                    _graphHeight / 2 + (point.y - lastRow / 2) * _graphScale);
        }

        private void BuildTraversalPositions(GraphBoard board)
        {
            var layers = new List<char[]> { new[] { 'A' } };
            if (_traversalUsesLayers)
            {
                var seen = new HashSet<char> { 'A' };
                while (true)
                {
                    var next = layers.Last().SelectMany(id => board.From(id).Select(edge => edge.Other(id)))
                        .Where(seen.Add).OrderBy(id => id).ToArray();
                    if (next.Length == 0) break;
                    layers.Add(next);
                }
            }
            else layers.Add(board.Vertices.Select(vertex => vertex.Id).Where(id => id != 'A').OrderBy(id => id).ToArray());

            var ids = layers.SelectMany(layer => layer).ToArray();
            var slots = _traversalUsesLayers
                ? layers.SelectMany((layer, row) => layer.Select((_, column) =>
                    new Vector2((column - (layer.Length - 1) / 2f) * 88, row * 84))).ToArray()
                : ids.Select((_, index) =>
                {
                    float angle = index * 2 * Mathf.PI / ids.Length;
                    return new Vector2(148 * Mathf.Sin(angle), 112 * (1 - Mathf.Cos(angle)));
                }).ToArray();
            var groupEnds = new int[ids.Length];
            int groupStart = 0;
            foreach (var layer in layers)
            {
                int end = groupStart + layer.Length;
                for (int i = groupStart; i < end; i++) groupEnds[i] = end;
                groupStart = end;
            }

            // Seven vertices at most. Search their order once per board, then keep it throughout the round.
            var positions = new Dictionary<char, Vector2>();
            float best = float.PositiveInfinity;
            _traversalPositions.Clear();
            void TryOrder(int index)
            {
                if (index == ids.Length)
                {
                    float cost = TraversalLayoutCost(board, positions);
                    if (cost >= best) return;
                    best = cost;
                    foreach (var (id, point) in positions) _traversalPositions[id] = point;
                    return;
                }
                for (int i = index; i < groupEnds[index]; i++)
                {
                    (ids[index], ids[i]) = (ids[i], ids[index]);
                    positions[ids[index]] = slots[index];
                    TryOrder(index + 1);
                    (ids[index], ids[i]) = (ids[i], ids[index]);
                }
            }
            TryOrder(0);
        }

        private static float TraversalLayoutCost(GraphBoard board, Dictionary<char, Vector2> positions)
        {
            float cost = 0;
            for (int i = 0; i < board.Edges.Count; i++)
            {
                var edge = board.Edges[i];
                Vector2 a = positions[edge.From], b = positions[edge.To];
                Vector2 line = b - a;
                cost += line.magnitude * .0001f;
                foreach (var (id, point) in positions)
                {
                    if (id == edge.From || id == edge.To) continue;
                    float along = Vector2.Dot(point - a, line) / line.sqrMagnitude;
                    if (along > 0 && along < 1 && (point - (a + along * line)).sqrMagnitude < 400)
                        cost += 2;
                }
                for (int j = 0; j < i; j++)
                {
                    var other = board.Edges[j];
                    Vector2 c = positions[other.From], d = positions[other.To];
                    if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0)
                        cost++;
                }
            }
            return cost;
        }

        private static float Side(Vector2 a, Vector2 b, Vector2 point) =>
            (b.x - a.x) * (point.y - a.y) - (b.y - a.y) * (point.x - a.x);

        private void PlaceMobileBasicsDemoVertices(GraphBoard board)
        {
            const float padding = 6, gap = 12;
            var columns = board.Vertices.Select(vertex => vertex.X).Distinct().OrderBy(x => x).ToArray();
            _diameter = Mathf.Min(DefaultNodeDiameter(_width <= 650, _height <= 500),
                Mathf.Min((_width - 2 * padding - gap * (columns.Length - 1)) / columns.Length,
                    (_graphHeight - 2 * padding - gap) / 2));
            float minY = board.Vertices.Min(vertex => vertex.Y), maxY = board.Vertices.Max(vertex => vertex.Y);
            float pitch = Mathf.Min((_width - _diameter - 2 * padding) / (columns.Length - 1), 180);
            float scaleY = (_graphHeight - _diameter - 2 * padding) / (maxY - minY);
            _graphScale = Mathf.Min(pitch / 100, scaleY);
            var origin = new Vector2(_width / 2, _graphHeight / 2);
            foreach (var vertex in board.Vertices)
                _points[vertex.Id] = origin + new Vector2(
                    (Array.IndexOf(columns, vertex.X) - (columns.Length - 1) / 2f) * pitch,
                    (vertex.Y - (minY + maxY) / 2) * scaleY);
            // Keep the D–E edge readable without forcing its badge into the gap.
            if (_points.TryGetValue('D', out var from) && _points.TryGetValue('E', out var to))
                _points['D'] = new Vector2(Mathf.Min(from.x, to.x - _diameter - 44), from.y);
            _curveY = padding - 10 * _graphScale;
        }

        private void FitVertexDiameter()
        {
            const float edgePadding = 6, gap = 12;
            float target = DefaultNodeDiameter(_width <= 650, _height <= 500) * (_lesson.IsDijkstra ? 1 : 1.20f);
            foreach (var vertex in _points)
            {
                Vector2 point = vertex.Value;
                float clearance = Mathf.Min(Mathf.Min(point.x, _graphWidth - point.x),
                    Mathf.Min(point.y, _graphHeight - point.y));
                target = Mathf.Min(target, 2 * (clearance - edgePadding));
                foreach (var neighbor in _points)
                    if (neighbor.Key != vertex.Key)
                        target = Mathf.Min(target, Vector2.Distance(point, neighbor.Value) - gap);
            }
            _diameter = Mathf.Max(_diameter, target);
        }

        internal void Board(GraphFrame frame, bool interactive, bool roads)
        {
            PlaceVertices(frame.Board);
            if (!_lesson.IsDijkstra || UnityEngine.Device.Application.isMobilePlatform)
                FitVertexDiameter();
            if (_lesson.IsDijkstra && UnityEngine.Device.Application.isMobilePlatform &&
                frame.Board.Edges.Any(edge => edge.Id == "AG"))
            {
                Vector2 from = _points['A'], to = _points['G'];
                float clearance = Mathf.Max(EdgeClearance("AG", from, OuterEdgeControl(from, to), to),
                    EdgeClearance("AG", from, new Vector2(_width / 2, _curveY), to));
                _diameter = Mathf.Min(_diameter, Mathf.Max(18, 2 * (clearance - StrokeClearance - 1)));
            }
            _edgeControls.Clear();
            _labelObstacles.Clear();
            _distancePoints.Clear();
            _edgeStrokes.Clear();
            foreach (var point in _points.Values)
                _labelObstacles.Add(AtBounds(point + Vector2.up * 2.5f, new Vector2(_diameter + 10, _diameter + 15)));
            if (_lesson.IsDijkstra && _points.TryGetValue('G', out var goal))
                _labelObstacles.Add(AtBounds(FlagPoint(goal), new Vector2(20, 24) * _graphScale));
            foreach (var control in _nodeControls.Values)
            {
                control.Face.gameObject.SetActive(false);
                control.Cost.gameObject.SetActive(false);
            }
            foreach (var control in _linkControls.Values)
            {
                control.Art.gameObject.SetActive(false);
                control.Weight.transform.parent.gameObject.SetActive(false);
                if (control.WeightGuide) control.WeightGuide.gameObject.SetActive(false);
            }
            foreach (var edge in frame.Board.Edges)
            {
                var link = Link(edge.Id);
                link.Art.gameObject.SetActive(true);
                bool editable = interactive && roads;
                link.Button.interactable = link.Art.raycastTarget = editable;
                if (link.WeightButton) link.WeightButton.interactable = link.WeightBadge.raycastTarget = editable;
                Vector2 from = _points[edge.From], to = _points[edge.To];
                bool path = OnPath(frame.Path, edge);
                bool focus = frame.Highlight.Contains(edge.Id) || edge.Id == frame.TeachingEdge ||
                    (frame.From != '\0' && frame.To != '\0' && edge.Other(frame.From) == frame.To);
                bool complete = _lesson.IsBasics && !frame.Wave &&
                    frame.Visited.Contains(edge.From) && frame.Visited.Contains(edge.To);
                Vector2 controlPoint = Control(edge.Id, from, to);
                _edgeControls.Add(edge.Id, controlPoint);
                link.Art.Draw(from, to, controlPoint, EdgeTrim,
                    path && !frame.Wave || complete ? Mint : focus ? new Color32(255, 248, 230, 255) :
                    frame.Path.Length > 0 && !path ? Muted : new Color32(112, 98, 159, 255),
                    (path || focus ? 2.9f : _lesson.IsDijkstra ? 2 : 2.5f) * _graphScale, frame.Board.Style == GraphStyle.Directed);
                if (frame.Board.Style == GraphStyle.Weighted)
                {
                    var samples = new Vector2[33];
                    Vector2 min = link.Art.PointAt(0), max = min;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        Vector2 point = samples[i] = link.Art.PointAt(i / 32f);
                        min = Vector2.Min(min, point);
                        max = Vector2.Max(max, point);
                    }
                    _edgeStrokes.Add((UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y), samples));
                }
            }

            if (_lesson.IsDijkstra)
                PlaceDistances(frame.Board);
            foreach (var edge in frame.Board.Edges)
            {
                var link = _linkControls[edge.Id];
                link.Weight.transform.parent.gameObject.SetActive(frame.Board.Style == GraphStyle.Weighted);
                link.WeightBadge.rectTransform.localScale = Vector3.one;
                if (frame.Board.Style == GraphStyle.Weighted)
                {
                    bool complete = _lesson.IsBasics && !frame.Wave &&
                        frame.Visited.Contains(edge.From) && frame.Visited.Contains(edge.To);
                    link.WeightBadge.Paint(complete ? new Color32(189, 244, 213, 255) : _lesson.IsDijkstra
                        ? new Color32(217, 204, 255, 255) : new Color32(240, 235, 255, 255),
                        new Color32(108, 91, 160, 255), false);
                    bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                    Vector2 size = Vector2.one * Mathf.Max(mobile ? 24 : 18, 22 * _graphScale);
                    Vector2 weight = PlaceWeight(link.Art, size);
                    _labelObstacles.Add(AtBounds(weight, size * BadgeClearanceScale));
                    link.Weight.text = edge.Weight.ToString();
                    link.Weight.fontSize = Mathf.Max(mobile ? 12 : 9, (_lesson.IsDijkstra ? 13 : 15) * _graphScale);
                    link.Weight.textWrappingMode = mobile ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
                    At((RectTransform)link.Weight.transform.parent, weight, size.x, size.y);
                    DrawWeightGuide(link, weight, size.x);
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
                control.Face.raycastPadding = UnityEngine.Device.Application.isMobilePlatform
                    ? Vector4.one * ((_diameter - TouchNodeSize(point, _diameter, _points.Values)) / 2) : Vector4.zero;
                control.Face.rectTransform.localScale = Vector3.one;
                bool highlight = frame.Focus.Contains(id) &&
                    (_demoBoard || _lesson.IsBasics || _lesson.IsTraversal) &&
                    (!_lesson.IsTraversal || frame.Visited.Length > 0 || frame.Teaching != GraphTeachingCue.None ||
                        (!_demoBoard && _lesson.DepthFirst));
                bool distance = frame.Distance?.ContainsKey(id) == true;
                bool visitingBfs = _demoBoard && _lesson.IsTraversal && !_lesson.DepthFirst && highlight;
                Color32 fill = id == frame.Rejected ? Red : frame.Path.Length > 0 && !frame.Path.Contains(id) ? Dormant :
                    frame.DfsStack && highlight ? DfsHintBlue : visitingBfs ? Gold :
                    !frame.Wave && frame.Visited.Contains(id) ? Mint :
                    _lesson.IsBasics || (HasPendingRail && frame.Waiting.Contains(id)) || distance || highlight ? Gold : Dormant;
                control.Face.Paint(fill);
                control.Ring.gameObject.SetActive(highlight);
                Center(control.Ring.rectTransform, 0, 0, _diameter + 9, _diameter + 9);
                control.Number.fontSize = _diameter * .43f;
                control.Cost.gameObject.SetActive(distance || frame.ShowUnknownDistance);
                if (control.Cost.gameObject.activeSelf)
                {
                    control.Distance.text = distance ? frame.Distance[id].ToString() : "∞";
                    bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                    control.Distance.fontSize = Mathf.Max(mobile ? 12 : 10, 16 * _graphScale);
                    control.Distance.textWrappingMode = mobile ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
                    bool settled = frame.Path.Length == 0 ? frame.Visited.Contains(id) : frame.Path.Contains(id);
                    var (background, border) = id == frame.Rejected
                        ? (new Color32(255, 173, 184, 255), new Color32(155, 55, 86, 255))
                        : settled ? (new Color32(129, 233, 180, 255), new Color32(42, 127, 89, 255))
                        : (new Color32(255, 233, 147, 255), new Color32(134, 98, 38, 255));
                    control.Cost.Paint(background, highlight ? new Color32(255, 241, 175, 255) : border, highlight);
                    At(control.Cost.rectTransform, DistancePoint(id), DistanceSize.x, DistanceSize.y);
                }
            }

            _destination.gameObject.SetActive(_lesson.IsDijkstra && _points.ContainsKey('G'));
            if (_destination.gameObject.activeSelf)
            {
                var point = _points['G'];
                At(_destination.rectTransform, FlagPoint(point), 20 * _graphScale, 24 * _graphScale);
            }
            if (frame.Beat == GraphBeat.Travel && frame.Relaxation is GraphRelaxation change)
                LayoutCostFlight(change);
            _signal.gameObject.SetActive(false);
            _trace.gameObject.SetActive(false);
            _callout.transform.parent.gameObject.SetActive(false);
            _demoHand.gameObject.SetActive(false);
            _mode.gameObject.SetActive(_demoBoard && frame.Board.Style == GraphStyle.Directed);
            _rails.gameObject.SetActive(_lesson.IsTraversal);
            if (_lesson.IsTraversal)
                Rail(_output, _outputName, _outputLine, frame.DfsStack ? "Visited" : "Đã duyệt", frame.Visited, false);
            if (HasPendingRail)
            {
                Rail(_waiting, _pendingName, _pendingLine, frame.DfsStack ? "Stack" : "Queue", frame.Waiting, true);
                _endMarker.text = frame.DfsStack ? "Top" : "Front";
                _endMarker.gameObject.SetActive(frame.Waiting.Length > 0);
                if (frame.DfsStack)
                {
                    float markerOffset = _pendingCell / 2 + 12;
                    At(_endMarker.rectTransform, RailPoint(Mathf.Max(0, frame.Waiting.Length - 1), true)
                        + new Vector2(0, markerOffset), 40, _height <= 500 ? 10 : 14);
                }
                else
                {
                    _endMarker.fontSize = 14;
                    _endMarker.alignment = TextAlignmentOptions.Right;
                    Box(_endMarker.rectTransform, _pendingLeft - FrontLabelWidth - FrontLabelGap,
                        _railTop - (_sideTraversalRails ? 9 : 3), FrontLabelWidth, 18);
                }
            }
        }

        private VertexControl Node(char id)
        {
            if (_nodeControls.TryGetValue(id, out var existing)) return existing;
            var face = Rect(_vertices, "Vertex " + id).gameObject.AddComponent<TreeNodeDisc>();
            face.GraphVertex = true;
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
            var cost = Rect(_vertices, "Distance " + id).gameObject.AddComponent<GraphCostBadge>();
            cost.raycastTarget = false;
            var distance = _ui.Text(cost.transform, "Text", "", 13, true);
            distance.color = new Color32(75, 55, 105, 255);
            Stretch(distance.rectTransform);
            var entry = new VertexControl { Face = face, Ring = ring, Number = number, Cost = cost, Distance = distance, Button = button };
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
            var cover = Rect(_weights, "Weight " + id).gameObject.AddComponent<GraphCostBadge>();
            cover.raycastTarget = false;
            UnityEngine.UI.Button weightButton = null;
            if (_lesson.IsBasics)
            {
                weightButton = cover.gameObject.AddComponent<UnityEngine.UI.Button>();
                weightButton.targetGraphic = cover;
                weightButton.transition = UnityEngine.UI.Selectable.Transition.None;
                weightButton.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
                weightButton.onClick.AddListener(() => _lesson.Edge(id));
            }
            var weight = _ui.Text(cover.transform, "Weight value", "", 13, true);
            weight.color = new Color32(69, 48, 100, 255);
            Stretch(weight.rectTransform);
            var entry = new LinkControl { Art = art, Button = button, WeightButton = weightButton, Weight = weight, WeightBadge = cover };
            _linkControls.Add(id, entry);
            return entry;
        }

        private Vector2 Control(string id, Vector2 from, Vector2 to)
        {
            Vector2 center = (from + to) / 2;
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            Vector2 preferred = (_lesson.IsDijkstra && id == "AG" || !mobile && _lesson.IsBasics && id == "AE")
                ? new Vector2(_width / 2, _curveY) : center;
            float required = _diameter / 2 + 6 * _graphScale;
            if (preferred != center && EdgeClearance(id, from, preferred, to) >= required) return preferred;
            if (_lesson.IsDijkstra && id == "AG" && mobile)
            {
                Vector2 outside = OuterEdgeControl(from, to);
                if (EdgeClearance(id, from, outside, to) >= required) return outside;
            }
            float bestClearance = EdgeClearance(id, from, center, to);
            if (bestClearance >= required) return center;

            Vector2 direction = (to - from).normalized;
            Vector2 normal = new(-direction.y, direction.x);
            Vector2 best = center;
            // Take the smallest bend that clears the other vertices and stays inside the board.
            float increment = Mathf.Max(4, _diameter * .4f);
            int steps = Mathf.Clamp(Mathf.CeilToInt((_graphHeight * 1.5f + _width * .16f) / increment), 10, 48);
            for (int step = 1; step <= steps; step++)
            {
                float offset = step * increment;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 candidate = center + normal * (offset * side);
                    float clearance = EdgeClearance(id, from, candidate, to, bestClearance);
                    if (clearance >= required) return candidate;
                    if (clearance <= bestClearance) continue;
                    bestClearance = clearance;
                    best = candidate;
                }
            }
            return best;
        }

        private Vector2 OuterEdgeControl(Vector2 from, Vector2 to)
        {
            Vector2 midpoint = (from + to) / 2;
            // Trimming the curve endpoints toward the control point raises the arc.
            return new Vector2(midpoint.x, 2 * (StrokeClearance + 2) + EdgeTrim - midpoint.y);
        }

        private float EdgeClearance(string id, Vector2 from, Vector2 control, Vector2 to,
            float stopBelow = float.NegativeInfinity)
        {
            float clearance = float.PositiveInfinity;
            from += Vector2.ClampMagnitude((control - from) * .98f, EdgeTrim);
            to += Vector2.ClampMagnitude((control - to) * .98f, EdgeTrim);
            for (int sample = 0; sample <= 32; sample++)
            {
                Vector2 point = CurvePoint(from, control, to, sample / 32f);
                // Penalize routes leaving the visible board using the same clearance threshold.
                float border = Mathf.Min(point.x, _width - point.x, point.y, _graphHeight - point.y);
                clearance = Mathf.Min(clearance, border + _diameter / 2);
                foreach (var vertex in _points)
                    if (vertex.Key != id[0] && vertex.Key != id[1])
                        clearance = Mathf.Min(clearance, Vector2.Distance(point, vertex.Value));
                if (clearance <= stopBelow) break;
            }
            return clearance;
        }

        private float EdgeTrim => _lesson.IsDijkstra || _lesson.IsTraversal ? _diameter * .46f : _diameter * .5f + 4 * _graphScale;

        private const float BadgeClearanceScale = 1.1f;

        private Vector2 PlaceWeight(GraphLinkGraphic link, Vector2 size)
        {
            Vector2 preferred = link.PointAt(.5f);
            Vector2 best = preferred;
            float score = float.PositiveInfinity;
            foreach (float position in new[] { .5f, .4f, .6f, .3f, .7f, .2f, .8f })
            {
                Vector2 anchor = link.PointAt(position);
                Vector2 tangent = (link.PointAt(position + .02f) - link.PointAt(position - .02f)).normalized;
                Vector2 normal = new(-tangent.y, tangent.x);
                float offset = (Mathf.Abs(normal.x) * size.x + Mathf.Abs(normal.y) * size.y) * BadgeClearanceScale / 2
                    + StrokeClearance;
                for (int extra = 2; extra <= 20; extra += 4)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 point = anchor + normal * (offset + extra) * side;
                    float cost = (point - preferred).sqrMagnitude;
                    if (cost >= score || !HasBadgeSpace(point, size * BadgeClearanceScale)) continue;
                    score = cost;
                    best = point;
                }
            }
            return float.IsPositiveInfinity(score)
                ? NearestBadgePoint(preferred, size * BadgeClearanceScale, link) : best;
        }

        private void DrawWeightGuide(LinkControl link, Vector2 weight, float size)
        {
            Vector2 anchor = ClosestEdgePoint(link.Art, weight);
            if (Vector2.Distance(anchor, weight) <= size * .8f + 12) return;
            if (!link.WeightGuide)
            {
                link.WeightGuide = Rect(_weights, "Weight guide").gameObject.AddComponent<GraphLinkGraphic>();
                link.WeightGuide.raycastTarget = false;
                Stretch(link.WeightGuide.rectTransform);
                link.WeightGuide.transform.SetAsFirstSibling();
            }
            link.WeightGuide.gameObject.SetActive(true);
            link.WeightGuide.Draw(anchor, weight, (anchor + weight) / 2, 0, new Color32(74, 54, 126, 220),
                1.4f, false, dashPattern: new Vector2(3, 3));
        }

        private static Vector2 ClosestEdgePoint(GraphLinkGraphic link, Vector2 target)
        {
            Vector2 closest = link.PointAt(0);
            for (int i = 1; i <= 16; i++)
            {
                Vector2 sample = link.PointAt(i / 16f);
                if ((sample - target).sqrMagnitude < (closest - target).sqrMagnitude) closest = sample;
            }
            return closest;
        }

        private void PlaceDistances(GraphBoard board)
        {
            foreach (var vertex in board.Vertices)
            {
                Vector2 origin = _points[vertex.Id];
                float vertical = _diameter / 2 + DistanceSize.y / 2 + 10;
                float horizontal = _diameter / 2 + DistanceSize.x / 2 + 10;
                Vector2 preferred = origin + Vector2.up * vertical;
                Vector2 position = preferred;
                bool placed = false;
                foreach (var offset in new[] { new Vector2(0, vertical), new Vector2(0, -vertical),
                    new Vector2(horizontal, 0), new Vector2(-horizontal, 0),
                    new Vector2(horizontal * .7f, vertical), new Vector2(-horizontal * .7f, vertical),
                    new Vector2(horizontal * .7f, -vertical), new Vector2(-horizontal * .7f, -vertical) })
                {
                    position = origin + offset;
                    if (!HasBadgeSpace(position, DistanceSize)) continue;
                    placed = true;
                    break;
                }
                position = placed ? position : NearestBadgePoint(preferred, DistanceSize);
                _distancePoints[vertex.Id] = position;
                _labelObstacles.Add(AtBounds(position, DistanceSize));
            }
        }

        private float StrokeClearance => Mathf.Max(2, 1.8f * _graphScale + 1.5f);

        private bool HasBadgeSpace(Vector2 point, Vector2 size)
        {
            if (!HasLabelSpace(point, size, 2)) return false;
            Rect bounds = AtBounds(point, size + Vector2.one * (2 * StrokeClearance));
            foreach (var (strokeBounds, points) in _edgeStrokes)
            {
                if (!bounds.Overlaps(strokeBounds)) continue;
                for (int i = 1; i < points.Length; i++)
                    if (SegmentTouchesBounds(points[i - 1], points[i], bounds)) return false;
            }
            return true;
        }

        private static bool SegmentTouchesBounds(Vector2 from, Vector2 to, Rect bounds)
        {
            if (Mathf.Max(from.x, to.x) < bounds.xMin || Mathf.Min(from.x, to.x) > bounds.xMax ||
                Mathf.Max(from.y, to.y) < bounds.yMin || Mathf.Min(from.y, to.y) > bounds.yMax) return false;
            float start = 0, end = 1;
            Vector2 delta = to - from;
            return ClipAxis(from.x, delta.x, bounds.xMin, bounds.xMax, ref start, ref end) &&
                ClipAxis(from.y, delta.y, bounds.yMin, bounds.yMax, ref start, ref end);
        }

        private static bool ClipAxis(float origin, float delta, float min, float max, ref float start, ref float end)
        {
            if (Mathf.Abs(delta) < .001f) return origin >= min && origin <= max;
            float a = (min - origin) / delta, b = (max - origin) / delta;
            start = Mathf.Max(start, Mathf.Min(a, b));
            end = Mathf.Min(end, Mathf.Max(a, b));
            return start <= end;
        }

        private Vector2 NearestBadgePoint(Vector2 target, Vector2 size, GraphLinkGraphic link = null)
        {
            float insetX = size.x / 2 + 6, insetY = size.y / 2 + 3;
            Vector2 best = default;
            float bestCost = float.PositiveInfinity;
            void Consider(Vector2 point)
            {
                float offset = (point - target).sqrMagnitude;
                float cost = link ? offset * .2f : offset;
                if (cost >= bestCost || !HasBadgeSpace(point, size)) return;
                if (link) cost += (point - ClosestEdgePoint(link, point)).sqrMagnitude;
                if (cost >= bestCost) return;
                best = point;
                bestCost = cost;
            }
            const float step = 8;
            for (float y = insetY; y <= _graphHeight - insetY; y += step)
            for (float x = insetX; x <= _width - insetX; x += step)
                Consider(new Vector2(x, y));
            if (float.IsPositiveInfinity(bestCost))
            {
                for (float y = insetY; y <= _graphHeight - insetY; y += 4)
                for (float x = insetX; x <= _width - insetX; x += 4)
                    Consider(new Vector2(x, y));
            }
            else
            {
                Vector2 center = best;
                for (int y = -6; y <= 6; y += 2)
                for (int x = -6; x <= 6; x += 2)
                    Consider(center + new Vector2(x, y));
            }
            return float.IsPositiveInfinity(bestCost) ? NearestLabelPoint(target, size, 2, step) : best;
        }

        private Vector2 DistancePoint(char vertex) => _distancePoints[vertex];

        private Vector2 DistanceSize => UnityEngine.Device.Application.isMobilePlatform
            ? Vector2.Max(CostSize * _graphScale, new Vector2(32, 22)) : CostSize * _graphScale;

        private Vector2 FlagPoint(Vector2 vertex) => vertex +
            new Vector2(28 * _graphScale, -Mathf.Max(37 * _graphScale, _diameter / 2 + 12 * _graphScale + 7));

        private static Rect AtBounds(Vector2 center, Vector2 size) => new(center - size / 2, size);

        private bool HasLabelSpace(Vector2 center, Vector2 size, float gap)
        {
            Rect candidate = AtBounds(center, size + Vector2.one * (2 * gap));
            if (candidate.xMin < 4 || candidate.xMax > _width - 4 || candidate.yMin < 1 || candidate.yMax > _graphHeight - 1)
                return false;
            foreach (var other in _labelObstacles)
                if (other.Overlaps(candidate)) return false;
            return true;
        }

        private static bool OnPath(char[] path, GraphEdge edge)
        {
            for (int i = 1; i < path.Length; i++)
                if (edge.Other(path[i - 1]) == path[i]) return true;
            return false;
        }

        private Vector2 RailPoint(int index, bool pending)
        {
            float size = pending ? _pendingCell : _cell;
            float left = pending ? _pendingLeft : _railLeft;
            return new Vector2(left + size / 2 + index * (size + RailGap), pending ? _railTop : _railTop + _railStep);
        }

        private void Rail(List<TextMeshProUGUI> pool, TextMeshProUGUI title, UnityEngine.UI.Image baseline,
            string heading, char[] entries, bool pending)
        {
            float size = pending ? _pendingCell : _cell;
            float y = pending ? _railTop : _railTop + _railStep;
            for (int i = 0; i < entries.Length; i++)
            {
                if (i == pool.Count) pool.Add(Badge(_rails, (pending ? "Waiting " : "Visited ") + i, pending ? "tile" : "tile-correct"));
                var text = pool[i];
                text.text = entries[i].ToString();
                text.fontSize = Mathf.Clamp(size * .45f, 11, 29);
                text.transform.parent.gameObject.SetActive(true);
                At((RectTransform)text.transform.parent, RailPoint(i, pending), size, size + 3);
            }
            for (int i = entries.Length; i < pool.Count; i++) pool[i].transform.parent.gameObject.SetActive(false);
            float left = pending ? _pendingLeft : _railLeft;
            title.text = heading;
            title.alignment = TextAlignmentOptions.Left;
            title.fontSize = 13;
            if (_sideTraversalRails) Box(title.rectTransform, left, y - size / 2 - 20, 110, 17);
            else
            {
                bool queueHeading = pending && !_lesson.DepthFirst;
                Box(title.rectTransform, Mathf.Max(8, left - 117), y - (queueHeading ? 22 : 13),
                    Mathf.Min(105, left - 12), queueHeading ? 16 : 26);
            }
            baseline.color = new Color32(85, 72, 135, 255);
            float width = size + Mathf.Max(0, entries.Length - 1) * (size + RailGap);
            Box(baseline.rectTransform, left, y + size / 2 + 5, width, 3);
        }

        internal void Wallet(int cost, int preview, bool visible)
        {
            _wallet.gameObject.SetActive(visible);
            if (!visible) return;
            int budget = _lesson.RoadBudget;
            _wallet.text = preview > 0 ? $"{cost}/{budget} xu  ·  +{preview}" : $"{cost}/{budget} xu";
            _wallet.color = cost > budget ? new Color32(139, 25, 53, 255) : Ink;
        }

        internal Vector2 Pointer(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_graph, screen, camera, out var local);
            return new Vector2(local.x - _graph.rect.xMin, _graph.rect.yMax - local.y);
        }

        internal char VertexAt(Vector2 point)
        {
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                foreach (var vertex in _points)
                {
                    Vector2 delta = vertex.Value - point;
                    float half = TouchNodeSize(vertex.Value, _diameter, _points.Values) / 2;
                    if (Mathf.Abs(delta.x) <= half && Mathf.Abs(delta.y) <= half) return vertex.Key;
                }
                return '\0';
            }
            foreach (var vertex in _points)
                if ((point - vertex.Value).sqrMagnitude <= _diameter * _diameter * .33f) return vertex.Key;
            return '\0';
        }

        internal void Wire(char from, Vector2 to, char target, int cost)
        {
            if (!_points.TryGetValue(from, out var start)) return;
            if (cost > 0) to = _points[target];
            _wire.gameObject.SetActive(true);
            Vector2 center = (start + to) / 2;
            _wire.Draw(start, to, center, 0, new Color32(91, 57, 138, 255), 3 * _graphScale, false,
                dashPattern: new Vector2(5, 4) * _graphScale);
            var badge = (RectTransform)_wireCost.transform.parent;
            badge.gameObject.SetActive(cost > 0);
            if (cost <= 0) return;
            _wireCost.text = cost.ToString();
            badge.SetAsLastSibling();
            At(badge, ComparePoint(center), 34, 29);
        }

        internal void HideWire()
        {
            _wire.gameObject.SetActive(false);
            _wireCost.transform.parent.gameObject.SetActive(false);
        }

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
                    badge = CurvePoint(_costFlight.Start, _costFlight.Bend, _costFlight.End, Mathf.SmoothStep(0, 1, progress));
                    text = $"{change.Base} + {change.Weight}";
                    Callout(text, badge, size: FlightSize);
                    return;
                }
                else if (frame.Beat == GraphBeat.Land)
                {
                    badge = change.Improves ? Vector2.Lerp(comparison, DistancePoint(change.To), Mathf.SmoothStep(0, 1, progress)) :
                        comparison + Vector2.up * (Mathf.Sin(progress * Mathf.PI) * 12);
                    Callout(text, badge, change.Improves ? Mathf.Lerp(1, .52f, progress) : 1,
                        change.Improves ? 1 - Mathf.InverseLerp(.82f, 1, progress) : 1 - progress);
                    if (progress >= 1 && change.Improves) ShowLandedDistance(change);
                    return;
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

        private Vector2 FlightSize => new(Mathf.Clamp(44 * _graphScale, 42, 65), Mathf.Clamp(24 * _graphScale, 20, 29));

        private void LayoutCostFlight(GraphRelaxation change)
        {
            Vector2 start = ComparePoint(_points[change.From]), end = ComparePoint(_points[change.To]);
            Vector2 along = (_points[change.To] - _points[change.From]).normalized;
            Vector2 across = new(-along.y, along.x);
            Vector2 size = FlightSize;
            _costFlight = (start, (start + end) / 2, end);
            float score = float.PositiveInfinity;
            foreach (float angle in new[] { 0f, -45f, 45f, -90f, 90f, 180f })
            {
                Vector2 source = _points[change.From] + (Vector2)(Quaternion.Euler(0, 0, angle) * along) *
                    (_diameter * .55f + size.x / 2 + 6);
                if (!HasLabelSpace(source, size, 3)) continue;
                foreach (float offset in new[] { 0f, -24f, 24f, -55f, 55f, -95f, 95f, -145f, 145f })
                {
                    Vector2 bend = (source + end) / 2 + across * offset;
                    float cost = (source - end).magnitude + Mathf.Abs(offset) + Mathf.Abs(angle) * .1f;
                    if (cost >= score) continue;
                    bool clear = true;
                    for (int i = 1; i <= 20 && clear; i++)
                        clear = HasLabelSpace(CurvePoint(source, bend, end, i / 20f), size, 3);
                    if (!clear) continue;
                    _costFlight = (source, bend, end);
                    score = cost;
                }
            }
        }

        private static Vector2 CurvePoint(Vector2 start, Vector2 bend, Vector2 end, float t) =>
            Vector2.Lerp(Vector2.Lerp(start, bend, t), Vector2.Lerp(bend, end, t), t);

        private void ShowLandedDistance(GraphRelaxation change)
        {
            var control = _nodeControls[change.To];
            control.Cost.gameObject.SetActive(true);
            control.Distance.text = change.Candidate.ToString();
            control.Distance.fontSize = Mathf.Max(10, 16 * _graphScale);
            control.Cost.Paint(new Color32(255, 233, 147, 255), new Color32(134, 98, 38, 255), false);
            At(control.Cost.rectTransform, DistancePoint(change.To), DistanceSize.x, DistanceSize.y);
        }

        private const float MemoryFlight = .60f, MemoryStagger = .12f, EnqueueAfterVisit = .42f;

        internal static float MemoryDuration(GraphFrame frame, GraphFrame before)
        {
            int arrivals = frame.DfsStack ? frame.Waiting.Length - KeptStackCards(frame, before) :
                frame.Waiting.Count(id => !before.Waiting.Contains(id));
            if (arrivals == 0) return MemoryFlight;
            return MemoryFlight + (arrivals - 1) * MemoryStagger +
                (frame.Visited.Length > before.Visited.Length ? EnqueueAfterVisit : 0);
        }

        private static int KeptStackCards(GraphFrame frame, GraphFrame before)
            => Math.Min(frame.Waiting.Length, before.Waiting.Length);

        internal void Transfer(GraphFrame frame, GraphFrame before, float elapsed, char[] route = null)
        {
            bool visit = frame.Visited.Length > before.Visited.Length;
            int queued = 0;
            char from = frame.DfsStack ? before.From : frame.From;
            char flowing = '\0';
            float flow = 0;
            int pendingCount = HasPendingRail ? frame.Waiting.Length : 0;
            int keptStackCards = frame.DfsStack ? KeptStackCards(frame, before) : 0;
            for (int i = 0; i < pendingCount; i++)
            {
                char id = frame.Waiting[i];
                int old = frame.DfsStack ? (i < keptStackCards ? i : -1) : Array.IndexOf(before.Waiting, id);
                Vector2 end = RailPoint(i, true);
                if (old >= 0)
                {
                    MoveCard(_waiting[i], RailPoint(old, true), end, _pendingCell, _pendingCell, elapsed / .44f);
                    continue;
                }

                float startAt = (visit ? EnqueueAfterVisit : 0) + queued++ * MemoryStagger;
                float t = (elapsed - startAt) / MemoryFlight;
                var start = _points[id] - Vector2.up * _graph.anchoredPosition.y;
                var rect = (RectTransform)_waiting[i].transform.parent;
                rect.gameObject.SetActive(t >= 0);
                MoveCard(_waiting[i], start, end, _diameter, _pendingCell, t);
                if (t >= 0 && t < 1) { flowing = id; flow = t; }
            }

            if (visit)
            {
                int outputIndex = frame.Visited.Length - 1;
                char id = frame.Visited[outputIndex];
                int old = !frame.DfsStack && HasPendingRail ? Array.IndexOf(before.Waiting, id) : -1;
                Vector2 source = old >= 0 ? RailPoint(old, true) : _points[id] - Vector2.up * _graph.anchoredPosition.y;
                float sourceSize = old >= 0 ? _pendingCell : _diameter;
                MoveCard(_output[outputIndex], source, RailPoint(outputIndex, false), sourceSize, _cell, elapsed / MemoryFlight);
                if (frame.DfsStack) _nodeControls[id].Face.Paint(elapsed < MemoryFlight ? Gold : Mint);
            }
            if (HasPendingRail)
                _endMarker.gameObject.SetActive(frame.Waiting.Length > 0 && elapsed >= MemoryDuration(frame, before));

            _signal.gameObject.SetActive(false);
            _trace.gameObject.SetActive(false);
            if (flowing != '\0' && from != '\0' && flowing != from)
                EdgeFlow(from, flowing, flow);
            else if (route?.Length > 1 && elapsed < .42f)
            {
                float segment = Mathf.Min(elapsed / .42f * (route.Length - 1), route.Length - 1.001f);
                int i = Mathf.FloorToInt(segment);
                EdgeFlow(route[i], route[i + 1], segment - i);
            }
            else if (_demoBoard && !visit && frame.To != '\0' && queued == 0 && from != '\0' && elapsed < .6f)
                EdgeFlow(from, frame.To, elapsed / .6f);
        }

        private static void MoveCard(TextMeshProUGUI label, Vector2 source, Vector2 target, float fromSize, float toSize, float progress)
        {
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
            var rect = (RectTransform)label.transform.parent;
            float size = Mathf.Lerp(fromSize, toSize, t);
            Vector2 point = Vector2.Lerp(source, target, t);
            float bounce = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.78f, 1, t));
            label.fontSize = Mathf.Clamp(size * .45f, 11, 29);
            At(rect, point + Vector2.up * (3 * bounce), size * (1 + .04f * bounce), (size + 3) * (1 - .08f * bounce));
            if (t > 0 && t < 1) rect.SetAsLastSibling();
        }

        internal void DemoMotion(GraphFrame frame, GraphFrame previous, float elapsed)
        {
            float progress = Mathf.Clamp01(elapsed / Mathf.Min(.9f, frame.Seconds));
            if (frame.Wave) Wave(frame, elapsed);
            else if (_lesson.IsTraversal && previous != null)
            {
                char[] route = frame.Route.Length > 1 ? frame.Route :
                    frame.From != '\0' && frame.From != frame.To && frame.To != '\0' ? new[] { frame.From, frame.To } : null;
                Transfer(frame, previous, elapsed, route);
            }
            else if (frame.Flow.Length > 0)
            {
                float along = Mathf.Min(elapsed / .54f, frame.Flow.Length);
                int index = Mathf.FloorToInt(along);
                if (index < frame.Flow.Length) RoadMotion(frame.Flow[index], (along - index) * .55f);
                else { _trace.gameObject.SetActive(false); _signal.gameObject.SetActive(false); }
            }
            else
            {
                Motion(frame, progress);
                if (frame.Relaxation is GraphRelaxation change && frame.Beat != GraphBeat.Travel)
                    Trace(change.From, change.To, .42f, .68f, Bright, arrow: true);
            }
            if (!_lesson.IsTraversal && frame.Route.Length == 2)
            {
                if (elapsed < .7f) EdgeFlow(frame.Route[0], frame.Route[1], elapsed / .7f);
                else
                {
                    _trace.gameObject.SetActive(false);
                    _signal.gameObject.SetActive(false);
                }
            }
            if (!frame.Wave && frame.Teaching != GraphTeachingCue.None) TeachMotion(frame, elapsed);
            char finger = _lesson.IsDijkstra ? frame.Focus.FirstOrDefault(id => _points.ContainsKey(id)) : '\0';
            if (frame.Teaching == GraphTeachingCue.Question) finger = '\0';
            if (_lesson.IsTraversal && previous != null && frame.Visited.Length > previous.Visited.Length)
                finger = frame.Visited[frame.Visited.Length - 1];
            _demoHand.gameObject.SetActive(finger != '\0' && _points.ContainsKey(finger) && (previous == null || progress < .58f));
            if (!_demoHand.gameObject.activeSelf) return;
            var point = _points[finger] + new Vector2(_diameter * .29f, _diameter * .30f);
            float size = Mathf.Clamp(_diameter * .67f, 24, 48);
            At(_demoHand.rectTransform, point + new Vector2(size * .18f, size * .45f), size, size * 1.16f);
        }

        private void TeachMotion(GraphFrame frame, float elapsed)
        {
            float cycle = Mathf.Sin(Mathf.PI * Mathf.Min(elapsed, frame.Seconds) / frame.Seconds * 2);
            float pulse = cycle * cycle;
            float lift = Mathf.Min(5, _diameter * .075f) * pulse;
            foreach (char id in frame.Focus)
            {
                if (!_nodeControls.TryGetValue(id, out var node)) continue;
                if (id != frame.Rejected)
                    At(node.Face.rectTransform, _points[id] - Vector2.up * lift, _diameter, _diameter);
                int index = Array.IndexOf(frame.Waiting, id);
                if (index >= 0 && index < _waiting.Count)
                    At((RectTransform)_waiting[index].transform.parent, RailPoint(index, true) - Vector2.up * lift,
                        _pendingCell, _pendingCell + 3);
            }
            if (_linkControls.TryGetValue(frame.TeachingEdge, out var edge) && edge.WeightBadge.gameObject.activeSelf)
                edge.WeightBadge.rectTransform.localScale = Vector3.one * (1 + .10f * pulse);
        }

        internal void RoadMotion(string edge, float elapsed)
        {
            float progress = Mathf.Clamp01(elapsed / .55f);
            if (progress < 1) EdgeFlow(edge[0], edge[1], progress);
            else { _signal.gameObject.SetActive(false); _trace.gameObject.SetActive(false); }
        }

        private void EdgeFlow(char from, char to, float progress)
        {
            Trace(from, to, 0, progress, Bright);
            Signal(EdgePoint(from, to, progress));
        }

        private void Trace(char from, char to, float start, float end, Color32 color, bool arrow = false)
        {
            Vector2 a = EdgePoint(from, to, start), b = EdgePoint(from, to, end);
            Vector2 middle = EdgePoint(from, to, (start + end) / 2);
            _trace.gameObject.SetActive(true);
            _trace.transform.SetAsLastSibling();
            _trace.Draw(a, b, 2 * middle - (a + b) / 2, 0, color, Mathf.Max(2, 2.8f * _graphScale), arrow);
        }

        private const float WaveSpacing = .15f, WavePulse = .28f;
        internal static float WaveDuration(int count) => Mathf.Max(0, count - 1) * WaveSpacing + WavePulse + .15f;

        internal void Wave(GraphFrame frame, float elapsed)
        {
            var nodes = frame.Path.Length > 0 ? frame.Path : frame.Visited;
            for (int i = 0; i < nodes.Length; i++)
            {
                float phase = Mathf.Clamp01((elapsed - i * WaveSpacing) / WavePulse);
                if (phase <= 0) continue;
                var face = _nodeControls[nodes[i]].Face;
                face.Paint(Mint);
                face.rectTransform.localScale = Vector3.one * (1 + .1f * Mathf.Sin(phase * Mathf.PI));
            }
            if (frame.Path.Length == 0 && !_lesson.IsBasics) return;
            foreach (var edge in frame.Board.Edges)
            {
                int a = Array.IndexOf(nodes, edge.From), b = Array.IndexOf(nodes, edge.To);
                if (a < 0 || b < 0 || frame.Path.Length > 0 && Mathf.Abs(a - b) != 1) continue;
                int end = Math.Max(a, b);
                if (elapsed >= end * WaveSpacing)
                {
                    var link = _linkControls[edge.Id];
                    Vector2 from = _points[edge.From], to = _points[edge.To];
                    Vector2 control = _edgeControls[edge.Id];
                    link.Art.Draw(from, to, control, EdgeTrim, Mint, 3 * _graphScale, false);
                    if (_lesson.IsBasics)
                        link.WeightBadge.Paint(new Color32(189, 244, 213, 255), new Color32(108, 91, 160, 255), false);
                }
                else if (frame.Path.Length > 0 && elapsed >= (end - 1) * WaveSpacing)
                    Trace(nodes[end - 1], nodes[end], 0, (elapsed - (end - 1) * WaveSpacing) / WaveSpacing, Mint);
            }
            if (elapsed >= (nodes.Length - 1) * WaveSpacing) _trace.gameObject.SetActive(false);
        }

        private static string Comparison(GraphRelaxation change) => !change.Old.HasValue ? change.Candidate.ToString() :
            change.Improves ? $"{change.Old} → {change.Candidate}" : change.Old == change.Candidate ?
                $"{change.Old} = {change.Candidate}" : $"{change.Old} < {change.Candidate}";

        private Vector2 ComparePoint(Vector2 target)
        {
            var size = new Vector2(88, 25);
            if (HasLabelSpace(target, size, 3)) return target;
            float vertical = _diameter / 2 + 20, horizontal = _diameter / 2 + 51;
            foreach (var offset in new[] { new Vector2(0, -vertical), new Vector2(horizontal, 0), new Vector2(-horizontal, 0),
                new Vector2(0, vertical), new Vector2(horizontal, -vertical), new Vector2(-horizontal, -vertical),
                new Vector2(horizontal, vertical), new Vector2(-horizontal, vertical) })
            {
                var point = target + offset;
                if (HasLabelSpace(point, size, 3)) return point;
            }
            return NearestLabelPoint(target, size, 3, 16);
        }

        private Vector2 NearestLabelPoint(Vector2 target, Vector2 size, float gap, float step)
        {
            float insetX = size.x / 2 + gap + 4, insetY = size.y / 2 + gap + 1;
            Vector2 nearest = new(Mathf.Clamp(target.x, insetX, _width - insetX),
                Mathf.Clamp(target.y, insetY, _graphHeight - insetY));
            float distance = float.PositiveInfinity;
            for (float y = insetY; y <= _graphHeight - insetY; y += step)
            for (float x = insetX; x <= _width - insetX; x += step)
            {
                var point = new Vector2(x, y);
                float offset = (point - target).sqrMagnitude;
                if (offset >= distance || !HasLabelSpace(point, size, gap)) continue;
                nearest = point;
                distance = offset;
            }
            return nearest;
        }

        private void Callout(string text, Vector2 point, float scale = 1, float alpha = 1, Vector2? size = null)
        {
            _callout.text = text;
            var rect = (RectTransform)_callout.transform.parent;
            rect.gameObject.SetActive(alpha > 0);
            rect.SetAsLastSibling();
            byte opacity = (byte)Mathf.RoundToInt(alpha * 255);
            rect.GetComponent<GraphCostBadge>().Paint(new Color32(255, 255, 255, opacity),
                new Color32(Ink.r, Ink.g, Ink.b, opacity), false);
            _callout.color = new Color(Ink.r / 255f, Ink.g / 255f, Ink.b / 255f, alpha);
            _callout.fontSize = Mathf.Clamp(15 * scale, 10, 15);
            Vector2 bounds = size ?? new Vector2(88, 25);
            At(rect, point, bounds.x * scale, bounds.y * scale);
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

    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class GraphCostBadge : UnityEngine.UI.MaskableGraphic
    {
        private Color32 _fill, _border;
        private bool _highlight;

        internal void Paint(Color32 fill, Color32 border, bool highlight)
        {
            if (_fill.Equals(fill) && _border.Equals(border) && _highlight == highlight) return;
            _fill = fill;
            _border = border;
            _highlight = highlight;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float radius = rect.height / 2 - CourseMesh.Feather;
            float halfStraight = Mathf.Max(0, (rect.width - rect.height) / 2);
            CourseMesh.Disc(mesh, rect.center, radius, _border, halfStraight);
            CourseMesh.Disc(mesh, rect.center, radius - (_highlight ? 1.6f : 1f), _fill, halfStraight);
        }
    }
}

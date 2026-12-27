using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;
using static AlgoVenture.Features.Learning.TreeNodeDisc;
using static AlgoVenture.Features.Learning.GraphEdgeGeometry;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class GraphLessonView
    {
        private static readonly Color32 Dormant = new(197, 181, 255, 255);
        private static readonly Color32 Bright = new(255, 229, 111, 255);
        private static readonly Color32 Muted = new(117, 102, 190, 150);
        private static readonly Color32 DfsHintBlue = new(126, 207, 255, 255);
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
        private TextMeshProUGUI _poppedLabel;
        private CanvasGroup _poppedCard;
        private readonly GraphEdgeLayout _edgeLayout;
        private (Vector2 Start, Vector2 Bend, Vector2 End) _costFlight;
        private float _graphHeight, _diameter, _railTop, _railStep, _railLeft, _cell, _graphScale, _curveY;
        private float _graphTop, _dijkstraZoomScale, _dijkstraZoomRoom;
        private bool _demoBoard, _traversalUsesLayers;
        private readonly GraphTraversalLayout _traversalLayout = new();
        private const float RailGap = 5, RailLabelWidth = 68, RailLabelGap = 8;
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
            if (_lesson.IsDijkstra) _weights.SetAsLastSibling();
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
                _endMarker = _ui.Text(_rails, "Memory end", _lesson.DepthFirst ? "Top" : "Front", 13, true);
                _pendingLine = Line(_rails, "Memory baseline");
                if (_lesson.DepthFirst)
                {
                    _poppedLabel = Badge(_rails, "Popped DFS card", "tile");
                    _poppedCard = _poppedLabel.transform.parent.gameObject.AddComponent<CanvasGroup>();
                    _poppedCard.blocksRaycasts = false;
                    _poppedCard.gameObject.SetActive(false);
                }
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
            float top;
            if (_lesson.IsTraversal)
                top = LayoutTraversalBoard(demo, narrow, header, captionBottom);
            else if (demo)
            {
                float availableTop = Mathf.Max(captionBottom + 2, shortScreen ? header + 46 : header + (narrow ? 74 : 78));
                float availableBottom = _controls.Top - (shortScreen ? 8 : 18);
                float widthLimit = Mathf.Min(_width - 32, _lesson.IsDijkstra ? 800 : 920);
                float heightLimit = _lesson.IsBasics && UnityEngine.Device.Application.isMobilePlatform
                    ? (shortScreen ? 210 : 360) : widthLimit / (_lesson.IsDijkstra ? 1.3f : 1.5f);
                _graphHeight = Mathf.Max(65, Mathf.Min(availableBottom - availableTop, heightLimit));
                top = availableTop + Mathf.Max(0, (availableBottom - availableTop - _graphHeight) / 2);
            }
            else
            {
                top = header + (_lesson.IsBasics ? 34 : 6);
                float bottom = _lesson.IsDijkstra ? _numberLine.Top - 7 : _height - 12;
                _graphHeight = Mathf.Max(65, bottom - top);
            }
            _graphTop = top;
            Box(_graph, 0, top, _width, _graphHeight);
            _graph.localScale = Vector3.one;
            _wallet.fontSize = narrow || shortScreen ? 15 : 17;
            Box(_wallet.rectTransform, _width / 2 - 95, top - 33, 190, 26);
            Box(_mode.rectTransform, _width / 2, top, 96, 20);
        }

        private float LayoutTraversalBoard(bool demo, bool narrow, float header, float captionBottom)
        {
            int slots = _lesson.TraversalCapacity;
            float availableTop = (demo ? captionBottom : header) + 6;
            float availableBottom = demo ? _controls.Top - 6 :
                _lesson.DepthFirst ? -RectOf(_dfsAction).anchoredPosition.y - 6 : _height - 12;
            float availableHeight = availableBottom - availableTop;
            float availableWidth = _width - (narrow ? 20 : 36);
            float cardsWidth = availableWidth - RailLabelWidth - (slots - 1) * RailGap;
            // Giới hạn chiều cao thanh trên màn hình thấp để đồ thị vẫn đủ chỗ cho mọi hàng.
            _cell = Mathf.Min(narrow ? 36 : 42, cardsWidth / slots, Mathf.Max(12, (availableHeight - 52) / 7));
            float width = RailLabelWidth + slots * (_cell + RailGap) - RailGap;
            _railLeft = (_width - width) / 2 + RailLabelWidth;
            _railStep = _cell + 16;
            float firstRail = (_cell + 3) / 2 + TraversalRailMarker.Clearance + 2;
            float railHeight = firstRail + _railStep + _cell / 2 + 8;
            float boardSpace = availableHeight - railHeight;
            float heightLimit = _width * (_traversalUsesLayers ? .9f : .77f);
            _graphHeight = Mathf.Clamp(boardSpace, 26, Mathf.Min(430, heightLimit));
            float top = availableTop + Mathf.Max(0, (boardSpace - _graphHeight) / 2);
            _railTop = top + _graphHeight + firstRail;
            return top;
        }

        private void PlaceVertices(GraphBoard board)
        {
            if (_lesson.IsTraversal)
            {
                (_graphScale, _diameter) = _traversalLayout.Fit(board, _traversalUsesLayers,
                    ShortLandscape && _graphHeight < 185, _width, _graphHeight, _points);
                return;
            }
            _points.Clear();
            if (_demoBoard && _lesson.IsBasics && UnityEngine.Device.Application.isMobilePlatform)
            {
                PlaceMobileBasicsDemoVertices(board);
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

            bool compact = ShortLandscape && !_demoBoard;
            bool outerEdge = board.Edges.Any(edge => edge.Id == "AG");
            foreach (var vertex in board.Vertices)
            {
                // Tách nhãn của đường đi trực tiếp khỏi nhãn các cạnh chéo ở giữa trên màn hình thấp.
                float x = vertex.X + (compact && outerEdge && vertex.Id == 'E' ? 34 : 0);
                _points[vertex.Id] = new Vector2(180 + (x - 180) * 1.35f, 120 + (vertex.Y - 120) * 1.45f);
            }
            float minX = _points.Values.Min(p => p.x), maxX = _points.Values.Max(p => p.x);
            float minY = _points.Values.Min(p => p.y), maxY = _points.Values.Max(p => p.y);
            float curve = minY - 245;
            var center = new Vector2((minX + maxX) / 2, (minY + maxY) / 2);
            float halfWidth = (maxX - minX) / 2 + 52;
            float verticalMargin = compact && outerEdge ? 50 : 70;
            float top = minY - (compact && outerEdge ? verticalMargin : 66);
            if (!compact && outerEdge)
                top = Mathf.Min(top, (_points['A'].y + 2 * curve + _points['G'].y) / 4 - 22);
            float halfHeight = Mathf.Max(center.y - top, maxY + verticalMargin - center.y);
            _graphScale = Mathf.Min(Mathf.Min(_width - 24, 1100) / (2 * halfWidth), _graphHeight / (2 * halfHeight));
            _diameter = (_demoBoard ? 72 : 55) * _graphScale;
            var viewportCenter = new Vector2(_width / 2, _graphHeight / 2);
            foreach (var vertex in board.Vertices) _points[vertex.Id] = viewportCenter + (_points[vertex.Id] - center) * _graphScale;
            if (UnityEngine.Device.Application.isMobilePlatform)
            {
                float span = _points.Values.Max(point => point.x) - _points.Values.Min(point => point.x);
                float nodeMargin = DefaultNodeDiameter(_width <= 650, _height <= 500) + 12;
                float available = Mathf.Min(_width - nodeMargin, _graphHeight * (compact ? 3.9f : 2.4f), 900);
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
            // Giữ cạnh D–E dễ đọc mà không phải ép nhãn trọng số vào khe hẹp.
            if (_points.TryGetValue('D', out var from) && _points.TryGetValue('E', out var to))
                _points['D'] = new Vector2(Mathf.Min(from.x, to.x - _diameter - 44), from.y);
            _curveY = padding - 10 * _graphScale;
        }

        private void FitVertexDiameter(float gap)
        {
            const float edgePadding = 6;
            float target = DefaultNodeDiameter(_width <= 650, _height <= 500) * (_lesson.IsDijkstra ? 1 : 1.20f);
            foreach (var vertex in _points)
            {
                Vector2 point = vertex.Value;
                float clearance = Mathf.Min(Mathf.Min(point.x, _width - point.x),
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
            bool mobile = UnityEngine.Device.Application.isMobilePlatform;
            PlaceVertices(frame.Board);
            float minWeightSize = mobile ? (_lesson.IsDijkstra && ShortLandscape ? 22 : 24) : 18;
            Vector2 weightSize = Vector2.one * Mathf.Max(minWeightSize, 22 * _graphScale);
            if (_lesson.IsBasics || _lesson.IsDijkstra && mobile)
                FitVertexDiameter(_lesson.IsDijkstra ? (ShortLandscape && !_demoBoard ? 16 : weightSize.x + 6) : 12);
            _diameter = _edgeLayout.Arrange(frame.Board, new Vector2(_width, _graphHeight), _graphScale,
                _diameter, _curveY, weightSize, mobile, compactChallenge: ShortLandscape && !_demoBoard);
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
                bool selectable = interactive && (roads || _lesson.IsDijkstra && _lesson.CanReviewEdge(edge.Id));
                link.Button.interactable = link.Art.raycastTarget = selectable;
                if (link.WeightButton) link.WeightButton.interactable = link.WeightBadge.raycastTarget = selectable;
                Vector2 from = _points[edge.From], to = _points[edge.To];
                bool path = OnPath(frame.Path, edge);
                bool focus = frame.Highlight.Contains(edge.Id) || edge.Id == frame.TeachingEdge ||
                    (frame.From != '\0' && frame.To != '\0' && edge.Other(frame.From) == frame.To);
                bool complete = _lesson.IsBasics && !frame.Wave &&
                    frame.Visited.Contains(edge.From) && frame.Visited.Contains(edge.To);
                Vector2 controlPoint = _edgeLayout.ControlPoint(edge.Id);
                float stroke = (path || focus ? 2.9f : _lesson.IsDijkstra ? 2 : 2.5f) * _graphScale;
                if (_lesson.IsTraversal) stroke = Mathf.Max(path || focus ? 2 : 1.5f, stroke);
                link.Art.Draw(from, to, controlPoint, _edgeLayout.EdgeTrim,
                    path && !frame.Wave || complete ? Mint : focus ? new Color32(255, 248, 230, 255) :
                    frame.Path.Length > 0 && !path ? Muted : new Color32(112, 98, 159, 255),
                    stroke, frame.Board.Style == GraphStyle.Directed);
            }

            foreach (var edge in frame.Board.Edges)
            {
                var link = _linkControls[edge.Id];
                link.Weight.transform.parent.gameObject.SetActive(frame.Board.Style == GraphStyle.Weighted);
                link.WeightBadge.rectTransform.localScale = Vector3.one;
                if (frame.Board.Style == GraphStyle.Weighted)
                {
                    bool complete = _lesson.IsBasics && !frame.Wave &&
                        frame.Visited.Contains(edge.From) && frame.Visited.Contains(edge.To);
                    bool reviewing = _lesson.IsDijkstra && !_demoBoard &&
                        (frame.Highlight.Contains(edge.Id) || frame.From != '\0' && edge.Other(frame.From) == frame.To);
                    link.WeightBadge.Paint(reviewing ? Bright : complete ? new Color32(189, 244, 213, 255) :
                        _lesson.IsDijkstra ? new Color32(217, 204, 255, 255) : new Color32(240, 235, 255, 255),
                        new Color32(108, 91, 160, 255), reviewing);
                    Vector2 weight = link.Art.PointAt(.5f);
                    if (!_lesson.IsDijkstra)
                    {
                        weight = PlaceWeight(link.Art, weightSize);
                        _edgeLayout.ReserveWeight(weight, weightSize);
                        DrawWeightGuide(link, weight, weightSize.x);
                    }
                    link.Weight.text = edge.Weight.ToString();
                    link.Weight.fontSize = Mathf.Max(mobile ? 12 : 9, (_lesson.IsDijkstra ? 13 : 15) * _graphScale);
                    link.Weight.textWrappingMode = _lesson.IsDijkstra || mobile ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
                    At(link.WeightBadge.rectTransform, weight, weightSize.x, weightSize.y);
                }
            }

            foreach (var vertex in frame.Board.Vertices)
            {
                char id = vertex.Id;
                var control = Node(id);
                control.Face.gameObject.SetActive(true);
                control.Button.interactable = interactive && (!_lesson.IsDijkstra || _lesson.CanSelectDijkstraVertex(id));
                Vector2 point = _points[id];
                At(control.Face.rectTransform, point, _diameter, _diameter);
                control.Face.raycastPadding = mobile
                    ? Vector4.one * ((_diameter - TouchNodeSize(point, _diameter, _points.Values)) / 2) : Vector4.zero;
                control.Face.rectTransform.localScale = Vector3.one;
                bool highlight = frame.Focus.Contains(id) &&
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
                float ringSize = _diameter + (_lesson.IsTraversal ? Mathf.Min(9, _diameter * .14f) : 9);
                Center(control.Ring.rectTransform, 0, 0, ringSize, ringSize);
                control.Number.fontSize = _lesson.IsDijkstra && mobile ? Mathf.Max(11, _diameter * .43f) : _diameter * .43f;
                control.Cost.gameObject.SetActive(distance || frame.ShowUnknownDistance);
                if (control.Cost.gameObject.activeSelf)
                {
                    control.Distance.text = distance ? frame.Distance[id].ToString() : "∞";
                    control.Distance.fontSize = Mathf.Max(mobile ? 12 : 10, 16 * _graphScale);
                    control.Distance.textWrappingMode = mobile ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
                    bool settled = frame.Path.Length == 0 ? frame.Visited.Contains(id) : frame.Path.Contains(id);
                    var (background, border) = id == frame.Rejected
                        ? (new Color32(255, 173, 184, 255), new Color32(155, 55, 86, 255))
                        : settled ? (new Color32(129, 233, 180, 255), new Color32(42, 127, 89, 255))
                        : (new Color32(255, 233, 147, 255), new Color32(134, 98, 38, 255));
                    control.Cost.Paint(background, highlight ? new Color32(255, 241, 175, 255) : border, highlight);
                    At(control.Cost.rectTransform, _edgeLayout.DistancePoint(id),
                        _edgeLayout.DistanceSize.x, _edgeLayout.DistanceSize.y);
                }
            }

            _destination.gameObject.SetActive(_lesson.IsDijkstra && _points.ContainsKey('G'));
            if (_destination.gameObject.activeSelf)
            {
                var point = _points['G'];
                At(_destination.rectTransform, _edgeLayout.FlagPoint(point), 20 * _graphScale, 24 * _graphScale);
            }
            if (!_demoBoard && _lesson.ExpandDijkstraResult) FitDijkstraResultZoom();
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
                if (_poppedCard) _poppedCard.gameObject.SetActive(false);
                Rail(_waiting, _pendingName, _pendingLine, frame.DfsStack ? "Stack" : "Queue", frame.Waiting, true);
                _endMarker.text = frame.DfsStack ? "Top" : "Front";
                MarkMemoryEnd(MemoryEndIndex(frame.Waiting.Length, frame.DfsStack));
            }
        }

        private void FitDijkstraResultZoom()
        {
            const float margin = 4, maxZoom = 1.22f;
            Vector2 center = new(_width / 2, _graphHeight / 2);
            Vector2 extent = _edgeLayout.ExtentFrom(center);
            _dijkstraZoomRoom = Mathf.Max(0, _height - 12 - _graphTop - _graphHeight);
            float fitX = (center.x - margin) / extent.x;
            float fitY = (center.y + _dijkstraZoomRoom / 2 - margin) / extent.y;
            _dijkstraZoomScale = Mathf.Clamp(Mathf.Min(fitX, fitY), 1, maxZoom);
        }

        internal void ZoomDijkstraResult(float progress)
        {
            float eased = Mathf.SmoothStep(0, 1, progress);
            float growth = (_dijkstraZoomScale - 1) * eased;
            _graph.localScale = Vector3.one * (1 + growth);
            _graph.anchoredPosition = new Vector2(-_width * growth / 2,
                -_graphTop + (_graphHeight * growth - _dijkstraZoomRoom * eased) / 2);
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
            if (_lesson.IsBasics || _lesson.IsDijkstra)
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
                float offset = (Mathf.Abs(normal.x) * size.x + Mathf.Abs(normal.y) * size.y) * GraphEdgeLayout.BadgeClearanceScale / 2
                    + _edgeLayout.StrokeClearance;
                for (int extra = 2; extra <= 20; extra += 4)
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 point = anchor + normal * (offset + extra) * side;
                    float cost = (point - preferred).sqrMagnitude;
                    if (cost >= score || !_edgeLayout.HasBadgeSpace(point, size * GraphEdgeLayout.BadgeClearanceScale)) continue;
                    score = cost;
                    best = point;
                }
            }
            if (!float.IsPositiveInfinity(score)) return best;
            return _edgeLayout.NearestBadgePoint(preferred, size * GraphEdgeLayout.BadgeClearanceScale,
                point => ClosestEdgePoint(link, point));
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

        private static bool OnPath(char[] path, GraphEdge edge)
        {
            for (int i = 1; i < path.Length; i++)
                if (edge.Other(path[i - 1]) == path[i]) return true;
            return false;
        }

        private Vector2 RailPoint(int index, bool pending) =>
            new(_railLeft + _cell / 2 + index * (_cell + RailGap), pending ? _railTop : _railTop + _railStep);

        private static int MemoryEndIndex(int count, bool stack) => count == 0 ? -1 : stack ? count - 1 : 0;

        private Vector2? MemoryEndOrigin(int count, bool stack)
        {
            int index = MemoryEndIndex(count, stack);
            if (index < 0) return null;
            Vector2 point = RailPoint(index, true);
            return TraversalRailMarker.Above(new Vector2(point.x, -point.y), _cell + 3);
        }

        private RectTransform WaitingCard(int index) => (RectTransform)_waiting[index].transform.parent;

        private void MarkMemoryEnd(int index, Vector2? origin = null, float progress = 1) =>
            TraversalRailMarker.Follow(_endMarker, index < 0 ? null : WaitingCard(index), origin, progress);

        private void Rail(List<TextMeshProUGUI> pool, TextMeshProUGUI title, UnityEngine.UI.Image baseline,
            string heading, char[] entries, bool pending)
        {
            float y = pending ? _railTop : _railTop + _railStep;
            for (int i = 0; i < entries.Length; i++)
            {
                if (i == pool.Count) pool.Add(Badge(_rails, (pending ? "Waiting " : "Visited ") + i, pending ? "tile" : "tile-correct"));
                var text = pool[i];
                text.text = entries[i].ToString();
                text.fontSize = Mathf.Clamp(_cell * .45f, 11, 29);
                text.transform.parent.gameObject.SetActive(true);
                At((RectTransform)text.transform.parent, RailPoint(i, pending), _cell, _cell + 3);
            }
            for (int i = entries.Length; i < pool.Count; i++) pool[i].transform.parent.gameObject.SetActive(false);
            title.text = heading;
            title.alignment = TextAlignmentOptions.Right;
            title.fontSize = 13;
            Box(title.rectTransform, _railLeft - RailLabelWidth, y - 10, RailLabelWidth - RailLabelGap, 20);
            baseline.color = new Color32(85, 72, 135, 255);
            SizeRail(baseline, y, entries.Length);
        }

        private void SizeRail(UnityEngine.UI.Image baseline, float y, float count) =>
            Box(baseline.rectTransform, _railLeft, y + _cell / 2 + 5,
                _cell + Mathf.Max(0, count - 1) * (_cell + RailGap), 3);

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
                    badge = change.Improves ? Vector2.Lerp(comparison, _edgeLayout.DistancePoint(change.To), Mathf.SmoothStep(0, 1, progress)) :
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
                if (!_edgeLayout.HasLabelSpace(source, size, 3)) continue;
                foreach (float offset in new[] { 0f, -24f, 24f, -55f, 55f, -95f, 95f, -145f, 145f })
                {
                    Vector2 bend = (source + end) / 2 + across * offset;
                    float cost = (source - end).magnitude + Mathf.Abs(offset) + Mathf.Abs(angle) * .1f;
                    if (cost >= score) continue;
                    bool clear = true;
                    for (int i = 1; i <= 20 && clear; i++)
                        clear = _edgeLayout.HasLabelSpace(CurvePoint(source, bend, end, i / 20f), size, 3);
                    if (!clear) continue;
                    _costFlight = (source, bend, end);
                    score = cost;
                }
            }
        }

        private void ShowLandedDistance(GraphRelaxation change)
        {
            var control = _nodeControls[change.To];
            control.Cost.gameObject.SetActive(true);
            control.Distance.text = change.Candidate.ToString();
            control.Distance.fontSize = Mathf.Max(10, 16 * _graphScale);
            control.Cost.Paint(new Color32(255, 233, 147, 255), new Color32(134, 98, 38, 255), false);
            At(control.Cost.rectTransform, _edgeLayout.DistancePoint(change.To), _edgeLayout.DistanceSize.x, _edgeLayout.DistanceSize.y);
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
            int endIndex = -1;
            Vector2? endOrigin = HasPendingRail ? MemoryEndOrigin(before.Waiting.Length, frame.DfsStack) : null;
            float endProgress = Mathf.Clamp01(elapsed / .22f);
            for (int i = 0; i < pendingCount; i++)
            {
                char id = frame.Waiting[i];
                int old = frame.DfsStack ? (i < keptStackCards ? i : -1) : Array.IndexOf(before.Waiting, id);
                Vector2 end = RailPoint(i, true);
                if (old >= 0)
                {
                    MoveCard(_waiting[i], RailPoint(old, true), end, _cell, _cell, elapsed / .44f);
                    if (frame.DfsStack || i == 0) endIndex = i;
                    continue;
                }

                float startAt = (visit ? EnqueueAfterVisit : 0) + queued++ * MemoryStagger;
                float t = (elapsed - startAt) / MemoryFlight;
                var start = _points[id] - Vector2.up * _graph.anchoredPosition.y;
                var rect = (RectTransform)_waiting[i].transform.parent;
                rect.gameObject.SetActive(t >= 0);
                MoveCard(_waiting[i], start, end, _diameter, _cell, t);
                if (t >= 0 && t < 1) { flowing = id; flow = t; }
                if ((frame.DfsStack || i == 0) && t >= TraversalRailMarker.ArrivalStart)
                {
                    endOrigin = endIndex >= 0 ? TraversalRailMarker.Above(WaitingCard(endIndex)) : null;
                    endIndex = i;
                    endProgress = Mathf.InverseLerp(TraversalRailMarker.ArrivalStart, 1, t);
                }
            }

            if (visit)
            {
                int outputIndex = frame.Visited.Length - 1;
                char id = frame.Visited[outputIndex];
                int old = !frame.DfsStack && HasPendingRail ? Array.IndexOf(before.Waiting, id) : -1;
                Vector2 source = old >= 0 ? RailPoint(old, true) : _points[id] - Vector2.up * _graph.anchoredPosition.y;
                float sourceSize = old >= 0 ? _cell : _diameter;
                MoveCard(_output[outputIndex], source, RailPoint(outputIndex, false), sourceSize, _cell, elapsed / MemoryFlight);
                if (frame.DfsStack) _nodeControls[id].Face.Paint(elapsed < MemoryFlight ? Gold : Mint);
            }
            if (HasPendingRail) MarkMemoryEnd(endIndex, endOrigin, endProgress);
            if (_poppedCard && frame.DfsStack && before.Waiting.Length == pendingCount + 1)
                AnimateStackPop(before.Waiting[pendingCount], pendingCount, endProgress);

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

        // Cùng nhịp với nhãn Top. Thẻ đã lấy ra không còn thuộc danh sách đang chờ.
        private void AnimateStackPop(char vertex, int index, float progress)
        {
            float t = Mathf.SmoothStep(0, 1, progress);
            SizeRail(_pendingLine, _railTop, index + 1 - t);
            if (progress >= 1)
            {
                _poppedCard.gameObject.SetActive(false);
                return;
            }
            if (!_poppedCard.gameObject.activeSelf)
            {
                _poppedLabel.text = vertex.ToString();
                _poppedCard.gameObject.SetActive(true);
            }
            _poppedLabel.fontSize = Mathf.Clamp(_cell * .45f, 11, 29);
            _poppedCard.alpha = 1 - t;
            var rect = (RectTransform)_poppedCard.transform;
            rect.localScale = Vector3.one * (1 - .18f * t);
            At(rect, RailPoint(index, true) - Vector2.up * (_cell * .4f * t), _cell, _cell + 3);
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
            if (!frame.Wave && frame.Teaching != GraphTeachingCue.None)
            {
                TeachMotion(frame, elapsed);
                if (HasPendingRail && (previous == null || elapsed >= MemoryDuration(frame, previous)))
                    MarkMemoryEnd(MemoryEndIndex(frame.Waiting.Length, frame.DfsStack));
            }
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
                        _cell, _cell + 3);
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
                    Vector2 control = _edgeLayout.ControlPoint(edge.Id);
                    link.Art.Draw(from, to, control, _edgeLayout.EdgeTrim, Mint, 3 * _graphScale, false);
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
            if (_edgeLayout.HasLabelSpace(target, size, 3)) return target;
            float vertical = _diameter / 2 + 20, horizontal = _diameter / 2 + 51;
            foreach (var offset in new[] { new Vector2(0, -vertical), new Vector2(horizontal, 0), new Vector2(-horizontal, 0),
                new Vector2(0, vertical), new Vector2(horizontal, -vertical), new Vector2(-horizontal, -vertical),
                new Vector2(horizontal, vertical), new Vector2(-horizontal, vertical) })
            {
                var point = target + offset;
                if (_edgeLayout.HasLabelSpace(point, size, 3)) return point;
            }
            return _edgeLayout.NearestLabelPoint(target, size, 3, 16);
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

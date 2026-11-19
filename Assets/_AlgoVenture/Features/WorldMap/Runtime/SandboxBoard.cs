using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxBoard
    {
        private const string CardSprite = "Bubble/tile";
        private const string ChevronSprite = "Sandbox/focus-chevron";
        private readonly TMP_FontAsset _heading;
        private readonly TMP_Text _name, _context;
        private readonly TMP_Text[] _metrics = new TMP_Text[4];
        private readonly RectTransform _drawing;
        private readonly SandboxConnections _connections;
        private readonly Dictionary<string, RectTransform> _nodes = new();
        private readonly Dictionary<string, TMP_Text> _labels = new();
        private readonly HashSet<string> _visible = new();
        private readonly List<GameObject> _decorations = new();
        private string _kind, _algorithmId;
        private SandboxFrame _collectionFrame;

        internal RectTransform Root { get; }

        internal SandboxBoard(Transform parent, TMP_FontAsset heading, TMP_FontAsset body)
        {
            _heading = heading;
            Root = Rect(parent, "Algorithm panel");
            _name = Text(Root, heading, "", 21);
            _context = Text(Root, body, "", 13);
            _context.richText = false;
            _drawing = Rect(Root, "Diagram");
            var lines = Rect(_drawing, "Connections");
            Fill(lines);
            _connections = lines.gameObject.AddComponent<SandboxConnections>();
            for (int i = 0; i < _metrics.Length; i++) _metrics[i] = Text(Root, heading, "", 14, localize: false);
        }

        internal void Render(SandboxFrame frame, SandboxAlgorithm info, int min, int max, bool compact, bool animate, float speed)
        {
            if (_kind != frame.Kind || _algorithmId != info.Id)
            {
                foreach (var old in _nodes.Values) { old.gameObject.SetActive(false); Object.Destroy(old.gameObject); }
                _nodes.Clear();
                _labels.Clear();
                _kind = frame.Kind;
                _algorithmId = info.Id;
                _collectionFrame = null;
            }
            foreach (var decoration in _decorations) { decoration.SetActive(false); Object.Destroy(decoration); }
            _decorations.Clear();
            _visible.Clear();

            float w = Root.rect.width, h = Root.rect.height;
            bool matrix = frame.Kind == "matrix";
            bool condensedMatrix = matrix && compact && h < 245;
            _name.text = info.Name;
            _name.fontSize = matrix && compact ? 16 : 21;
            Box(_name.rectTransform, 0, 0, w, condensedMatrix ? 24 : 32);
            bool arraySearch = info.InputKey == "array-search";
            bool showContext = matrix ? !condensedMatrix : compact || arraySearch;
            _context.gameObject.SetActive(showContext);
            if (showContext)
            {
                _context.text = frame.Title;
                _context.fontSize = matrix && compact ? 12 : 13;
                Box(_context.rectTransform, 0, 30, w, matrix || compact || arraySearch ? 32 : 52);
            }
            bool grid = compact || w < 440;
            float metricHeight = condensedMatrix ? 44 : compact ? 56 : grid ? 102 : 68;
            float diagramTop = matrix ? condensedMatrix ? 26 : 64 : compact || arraySearch ? 68 : 40;
            float diagramHeight = Mathf.Max(36, h - diagramTop - metricHeight - (condensedMatrix ? 6 : 12));
            float diagramWidth = frame.Kind switch {
                "array" => w,
                "linked" => Mathf.Min(w, compact ? 575 : 830),
                "graph" => Mathf.Min(w, compact ? 630 : 920),
                _ => Mathf.Min(w, compact ? 515 : 690)
            };
            Box(_drawing, (w - diagramWidth) / 2, diagramTop, diagramWidth, diagramHeight);
            UpdateMetrics(frame, info, compact, grid, w, h, metricHeight);

            switch (frame.Kind)
            {
                case "array": DrawArray(frame, min, max, compact, animate, speed); break;
                case "matrix": DrawMatrix(frame, info, compact); break;
                case "linked": DrawLinked(frame, compact, animate, speed); break;
                case "stack": case "queue": DrawCollection(frame, compact, animate, speed); break;
                case "tree": case "graph": DrawNetwork(frame, compact, animate, speed); break;
            }
            foreach (var node in _nodes)
                if (!_visible.Contains(node.Key)) node.Value.gameObject.SetActive(false);
            _connections.Render(frame, _nodes);
        }

        private void UpdateMetrics(SandboxFrame frame, SandboxAlgorithm info, bool compact, bool grid, float w, float h, float height)
        {
            string auxiliary = frame.PeakAuxiliarySlots.ToString();
            if (!compact)
                auxiliary += GameLanguage.IsEnglish ? (frame.PeakAuxiliarySlots == 1 ? " slot" : " slots") : " ô";
            string[] values = { frame.Comparisons.ToString(), frame.DataAccesses.ToString(), auxiliary, info.Complexity };
            string comparisons = GameLanguage.IsEnglish ? "Comparisons" : "So sánh";
            string[] labels = compact ? new[] { comparisons, GameLanguage.Text("Truy cập"), GameLanguage.Text("Ô nhớ"), "Big O" } :
                new[] { comparisons, GameLanguage.Text("Truy cập dữ liệu"), GameLanguage.Text("Bộ nhớ phụ"), GameLanguage.Text("Độ phức tạp") };
            int columns = grid ? 2 : 4;
            float cell = Mathf.Min(w / columns, 185);
            float row = grid ? height / 2 : height;
            for (int i = 0; i < _metrics.Length; i++)
            {
                var metric = _metrics[i];
                metric.text = compact ? $"<size=12>{labels[i]}</size>   <size=17><b>{values[i]}</b></size>" :
                    $"<size={(grid ? 22 : 27)}><b>{values[i]}</b></size>\n<size={(grid ? 13 : 14)}>{labels[i]}</size>";
                Box(metric.rectTransform, (w - columns * cell) / 2 + i % columns * cell, h - height + i / columns * row, cell, row);
            }
        }

        private void DrawArray(SandboxFrame frame, int min, int max, bool compact, bool animate, float speed)
        {
            float w = _drawing.rect.width, h = _drawing.rect.height;
            int count = frame.Values.Length;
            float gap = compact ? 7 : 12;
            float width = Mathf.Min(compact ? 70 : 104, (w - gap * (count - 1)) / Mathf.Max(1, count));
            float start = (w - count * width - (count - 1) * gap) / 2;
            for (int i = 0; i < count; i++)
            {
                float x = start + i * (width + gap);
                float level = max == min ? .5f : (float)(frame.Values[i] - min) / (max - min);
                float topHeight = Mathf.Max(18, Mathf.Min(compact ? 187 : 250, h - 25));
                float barHeight = Mathf.Lerp(Mathf.Min(55, topHeight * .58f), topHeight, level);
                bool active = !frame.Done && frame.Active.Contains(i);
                var node = Node(frame.Ids[i].ToString(), frame.Values[i].ToString());
                Place(node, x, h - barHeight - 10, width, barHeight, animate, speed);
                var label = _labels[node.name];
                label.alignment = TextAlignmentOptions.Top;
                label.rectTransform.offsetMax = new Vector2(-3, -Mathf.Min(10, barHeight * .15f));
                label.fontSize = Mathf.Min(compact ? 28 : 42, width * .49f, barHeight * .7f);
                if (active) Marker(node, width / 2, 0, Mathf.Clamp(width * .3f, 13, 23));
            }
        }

        private void DrawLinked(SandboxFrame frame, bool compact, bool animate, float speed)
        {
            int count = frame.Nodes.Length;
            float w = _drawing.rect.width, h = _drawing.rect.height;
            if (count == 0)
            {
                Decorate("HEAD → NULL", 0, h / 2 - 14, w, 28, 16);
                return;
            }

            int columns = Mathf.Min(count, !compact && w >= 730 ? 5 : 4);
            bool twoRows = count > columns;
            float gap = compact ? 20 : 31;
            float maxWidth = compact ? 108 : 153;
            float heightBudget = twoRows ? (h - 45) / 2 : h - 28;
            float width = Mathf.Max(24, Mathf.Min(maxWidth, (w - 22 - (columns - 1) * gap) / columns, heightBudget / .61f));
            float height = width * .61f;
            float rowGap = twoRows ? Mathf.Clamp(h - height * 2 - 21, 18, compact ? 45 : 72) : 0;
            float top = Mathf.Max(5, (h - height * (twoRows ? 2 : 1) - rowGap) / 2 - 5);
            float pitch = width + gap;
            float left = (w - columns * pitch + gap) / 2;
            int Column(int i) => i < columns ? i : 2 * columns - 1 - i;
            var indices = frame.Nodes.Select((node, i) => (node.Id, Index: i)).ToDictionary(pair => pair.Id, pair => pair.Index);
            var links = frame.Edges.ToDictionary(edge => edge.From);

            for (int i = 0; i < count; i++)
            {
                var n = frame.Nodes[i];
                bool hasNext = links.TryGetValue(n.Id, out var edge);
                bool mirrored = hasNext && indices[edge.To] / columns == i / columns
                    ? Column(indices[edge.To]) < Column(i) : i >= columns;
                bool active = n.Active && !frame.Done;
                var node = Node(n.Id, n.Label);
                Skin(node, "LinkedConstruction/pair", mirrored);
                Place(node, left + Column(i) * pitch, top + (i / columns) * (height + rowGap),
                    width, height, animate, speed);
                var label = _labels[n.Id];
                Box(label.rectTransform, mirrored ? width * .29f : 0, 0, width * .71f, height - 3);
                label.fontSize = Mathf.Min(compact ? 33 : 46, width * .38f);
                float port = width * (mirrored ? .13f : .87f);
                float dot = Mathf.Clamp(width * .12f, 7, 18);
                Sprite(node, "Next port", "LinkedConstruction/dot",
                    port - dot / 2, height * .45f - dot / 2, dot, dot);
                if (active) Marker(node, width * (mirrored ? .645f : .355f), 0, Mathf.Clamp(width * .22f, 15, 25));
                if (i == 0) Decorate("HEAD", mirrored ? width * .29f : 0, height + 2, width * .71f, 17, compact ? 10 : 12, node);
                if (!hasNext) Decorate("NULL", port - 22, height + 2, 44, 17, compact ? 10 : 12, node);
            }
        }

        private void DrawCollection(SandboxFrame frame, bool compact, bool animate, float speed)
        {
            bool stack = frame.Kind == "stack";
            float w = _drawing.rect.width, h = _drawing.rect.height;
            int count = frame.Nodes.Length, capacity = Mathf.Max(3, frame.Capacity);
            float gap = compact ? 4 : 8;
            int traySlots = Mathf.Max(capacity, frame.SupplyCards.Count);
            int columns = Mathf.Min(traySlots, Mathf.Max(4, (traySlots + 1) / 2));
            int rows = (traySlots + columns - 1) / columns;
            float trayGap = compact ? 5 : 9;
            float trayPadding = (columns - 1) * trayGap + 8;
            float stackSpacing = compact ? 16 : 28;
            float endLabelWidth = compact ? 44 : 56;
            float stackWidthLimit = (w - trayPadding - stackSpacing - 24 - endLabelWidth) / (columns + 1);
            float queueHeightLimit = (h - 78 - (rows - 1) * trayGap) / (rows + 1);
            float card = stack
                ? Mathf.Min(compact ? 51 : 72, (h - 40 - (capacity - 1) * gap) / (capacity + 1), stackWidthLimit)
                : Mathf.Min(compact ? 54 : 72, (w - 48 - (capacity - 1) * gap) / (capacity + 2),
                    (w - trayPadding) / columns, queueHeightLimit);
            card = Mathf.Max(8, card);
            float pitch = card + gap;
            float run = capacity * pitch - gap;
            float trayPitch = card + trayGap;
            float trayWidth = columns * card + trayPadding;
            float trayHeight = rows * trayPitch - trayGap;
            float tubeWidth = stack ? card + 24 : run + 39;
            float tubeHeight = stack ? run + 14 : card + 24;
            float trayX = stack ? (w - trayWidth - stackSpacing - tubeWidth - endLabelWidth) / 2 : (w - trayWidth) / 2;
            float tubeX = stack ? trayX + trayWidth + stackSpacing : (w - tubeWidth) / 2;
            float center = tubeX + tubeWidth / 2;
            float tubeY = stack ? Mathf.Max(card + 6, (h - tubeHeight) / 2 - 2)
                : Mathf.Max(18, (h - tubeHeight - trayHeight - 34) / 2);

            if (stack) DrawStackTube(tubeX, tubeY, tubeWidth, tubeHeight);
            else
            {
                var tube = Rect(_drawing, "Queue tube").gameObject.AddComponent<QueueTubeGraphic>();
                tube.raycastTarget = false;
                Box(tube.rectTransform, tubeX, tubeY, tubeWidth, tubeHeight);
                tube.transform.SetAsFirstSibling();
                _decorations.Add(tube.gameObject);
            }

            float row = tubeY + (tubeHeight - card) / 2;
            float lane = center - run / 2;
            Vector2 Slot(int index) => stack
                ? new Vector2(center - card / 2, -(tubeY + tubeHeight - 8 - card - index * pitch))
                : new Vector2(lane + index * pitch, -row);

            float trayTop = stack ? Mathf.Max(2, tubeY + (tubeHeight - trayHeight) / 2) : tubeY + tubeHeight + 12;
            Vector2 Tray(int index)
            {
                int column = stack ? index % columns : columns - 1 - index % columns;
                int rowIndex = index / columns;
                if (stack && frame.SupplyCards.Count == 0) rowIndex = rows - 1 - rowIndex;
                return new Vector2(trayX + 4 + column * trayPitch, -(trayTop + rowIndex * trayPitch));
            }

            var before = _collectionFrame;
            _collectionFrame = frame;
            // Adjacent frames differ by one card on successful mutations, even with duplicate values.
            bool transfer = animate && before != null && Mathf.Abs(count - before.Nodes.Length) == 1;
            bool entering = transfer && count > before.Nodes.Length;
            bool addition = transfer && entering == (frame.Operations > before.Operations);
            int transferIndex = transfer && (stack || addition) ? Mathf.Max(count, before.Nodes.Length) - 1 : 0;
            int trayIndex = !transfer ? -1 : addition ? Mathf.Min(frame.SupplyStart, before.SupplyStart)
                : Mathf.Max(frame.RemovedCards.Length, before.RemovedCards.Length) - 1;
            RectTransform movingCard = null;

            void MoveCard(RectTransform destination, Vector2 source, Vector2 target)
            {
                float aboveMouth = -(tubeY - card - 5);
                float outsideMouth = addition ? tubeX + tubeWidth + 4 : tubeX - card - 4;
                var first = stack ? new Vector2(source.x, aboveMouth) : new Vector2(outsideMouth, source.y);
                var second = stack ? new Vector2(target.x, aboveMouth) : new Vector2(outsideMouth, target.y);
                var motion = destination.GetComponent<SandboxMotion>();
                if (!motion) motion = destination.gameObject.AddComponent<SandboxMotion>();
                motion.Move(source, target, Mathf.Min(.65f, .72f / speed), (first, second));
                movingCard = destination;
            }

            for (int i = 0; i < count; i++)
            {
                var n = frame.Nodes[i];
                bool active = n.Active && !frame.Done;
                var slot = Slot(i);
                var node = Node(n.Id, n.Label);
                Skin(node, CardSprite);
                bool moveFromTray = entering && i == transferIndex;
                Place(node, slot.x, -slot.y, card, card, animate && !moveFromTray, speed);
                if (moveFromTray) MoveCard(node, Tray(trayIndex), slot);
                _labels[n.Id].fontSize = Mathf.Clamp(card * .46f, 8, 34);
                if (active) Marker(node, card / 2, 0, Mathf.Clamp(card * .34f, 11, 22));
            }

            if (stack)
            {
                Decorate("Bottom", center - 41, tubeY + tubeHeight + 2, 82, 18, 12);
                float topY = tubeY + tubeHeight - 8 - Mathf.Max(1, count) * card - Mathf.Max(0, count - 1) * gap;
                Decorate(count == 0 ? "Top ∅" : "← Top", tubeX + tubeWidth, topY, endLabelWidth, card, 12);
            }
            else
            {
                Decorate(count == 0 ? "Front ∅" : count == 1 ? "Front / Rear" : "Front",
                    lane + card / 2 - 46, tubeY - 19, 92, 17, 12);
                if (count != 1) Decorate(count == 0 ? "Rear ∅" : "Rear",
                    lane + Mathf.Max(1, count - 1) * pitch + card / 2 - 40, tubeY - 19, 80, 17, 12);
            }
            Block("Tray rail", trayX, trayTop + trayHeight + 2, trayWidth, 3, Ink, false);
            string action = frame.CollectionAction ?? "Khay thẻ";
            if (frame.PeekValue != null) action = (stack ? "PEEK" : "FRONT") + " → " + frame.PeekValue;
            Decorate(action, trayX, trayTop + trayHeight + 6, trayWidth, 17, 12);
            for (int i = frame.SupplyStart; i < frame.SupplyCards.Count; i++)
            {
                var position = Tray(i);
                var incoming = Card("Khay thẻ", frame.SupplyCards[i], position.x, -position.y, card, false);
                if (!entering && addition && i == trayIndex) MoveCard(incoming, Slot(transferIndex), position);
            }
            for (int i = 0; i < frame.RemovedCards.Length; i++)
            {
                var position = Tray(i);
                bool active = i == frame.RemovedCards.Length - 1 && frame.CollectionAction is "POP" or "DEQUEUE";
                var outgoing = Card("Khay nhận", frame.RemovedCards[i], position.x, -position.y, card, active);
                if (!entering && !addition && i == trayIndex) MoveCard(outgoing, Slot(transferIndex), position);
            }
            if (movingCard) movingCard.SetAsLastSibling();
        }

        private void DrawStackTube(float x, float y, float w, float h)
        {
            const float stroke = 3;
            Block("Stack base", x, y + h - stroke, w, stroke, Ink, true);
            Block("Stack left wall", x, y, stroke, h, Ink, true);
            Block("Stack right wall", x + w - stroke, y, stroke, h, Ink, true);
            Block("Stack left lip", x - 4, y, 11, stroke, Ink, true);
            Block("Stack right lip", x + w - 7, y, 11, stroke, Ink, true);
            Block("Stack tube fill", x, y, w, h, new Color32(218, 210, 255, 80), true);
        }

        private void DrawNetwork(SandboxFrame frame, bool compact, bool animate, float speed)
        {
            bool graph = frame.Kind == "graph";
            float w = _drawing.rect.width, h = _drawing.rect.height;
            int count = frame.Nodes.Length, rows = frame.Nodes.Select(n => n.Y).Distinct().Count();
            bool dense = count >= 6;
            float size = graph ? Mathf.Clamp(Mathf.Min(compact ? 54 : 70, w / (dense && w < 460 ? 8.5f : dense ? 7.5f : 5.5f),
                h / (dense ? 4.8f : 3.8f)), 16, 70) : Mathf.Clamp(Mathf.Min(compact ? 58 : 80, w / 6.4f,
                (h - 13) / Mathf.Max(2.7f, rows * 1.25f)), 16, 80);
            float vertical = graph ? Mathf.Max(0, h - size - 49) : Mathf.Min(h - size - 27, 265);
            float insetY = graph ? 20 : (h - size - vertical) / 2 + 5;
            float horizontal = Mathf.Max(0, w - size - 28);
            var positions = new Dictionary<string, Vector2>();
            var occupied = new List<Rect>();
            for (int i = 0; i < count; i++)
            {
                var n = frame.Nodes[i];
                var node = Node(n.Id, n.Label);
                var face = node.GetComponent<TreeNodeDisc>();
                face.Paint(n.Visited ? TreeNodeDisc.Mint : TreeNodeDisc.Gold);
                bool active = n.Active && !frame.Done;
                var center = new Vector2(size / 2 + n.X * (w - size), insetY + size / 2 + n.Y * vertical);
                if (graph)
                {
                    // The ring uses the available drawing bounds instead of a fixed center cluster.
                    float angle = -Mathf.PI / 2 + 2 * Mathf.PI * i / count;
                    float x = count == 2 ? (i == 0 ? -.65f : .65f) : Mathf.Cos(angle);
                    float y = count == 2 ? 0 : Mathf.Sin(angle);
                    center = new Vector2(w / 2 + x * horizontal / 2, insetY + size / 2 + (y + 1) * vertical / 2);
                    occupied.Add(new Rect(center - Vector2.one * (size / 2 + 3), Vector2.one * (size + 6)));
                }
                Place(node, center.x - size / 2, center.y - size / 2, size, size, animate, speed);
                positions.Add(n.Id, center);
                _labels[n.Id].fontSize = Mathf.Clamp(size * .43f, 8, 34);
                if (active) Marker(node, size / 2, 0, Mathf.Clamp(size * .37f, 13, 24));
                if (n.Annotation != null)
                {
                    var fill = n.Visited ? new Color32(129, 233, 180, 255) : new Color32(255, 233, 147, 255);
                    var border = n.Visited ? new Color32(42, 127, 89, 255) : new Color32(134, 98, 38, 255);
                    float badgeWidth = Mathf.Max(28, size * .54f);
                    const float badgeHeight = 19;
                    Badge(node, n.Annotation, (size - badgeWidth) / 2, size + 3, badgeWidth, badgeHeight, fill, border);
                    occupied.Add(new Rect(center.x - badgeWidth / 2 - 2, center.y + size / 2 + 1, badgeWidth + 4, badgeHeight + 4));
                }
            }
            if (!graph) return;

            float diameter = compact || w < 390 ? 20 : 23;
            var weightedEdges = frame.Edges.Where(edge => edge.Weight != null)
                .OrderBy(edge => (positions[edge.To] - positions[edge.From]).sqrMagnitude);
            foreach (var edge in weightedEdges)
            {
                Vector2 from = positions[edge.From], to = positions[edge.To];
                Vector2 control = SandboxConnections.GraphControl(frame, edge, from, to);
                var area = FindWeightBadge(from, to, control, diameter, w, h, occupied);
                occupied.Add(area);
                var badge = Badge(_drawing, edge.Weight, area.x, area.y, diameter, diameter,
                    new Color32(217, 204, 255, 255), new Color32(108, 91, 160, 255));
                badge.SetSiblingIndex(1);
            }
        }

        private static readonly float[] EdgeLabelSteps = { .5f, .42f, .58f, .34f, .66f, .26f, .74f, .18f, .82f };
        private static readonly float[] EdgeLabelOffsets = { 0, 8, -8, 16, -16, 24, -24, 32, -32 };

        private static Rect FindWeightBadge(Vector2 from, Vector2 to, Vector2 control, float size, float width, float height, List<Rect> occupied)
        {
            var delta = (to - from).normalized;
            var normal = new Vector2(-delta.y, delta.x);
            var best = new Rect(Vector2.zero, Vector2.one * size);
            float bestOverlap = float.PositiveInfinity;
            foreach (float offset in EdgeLabelOffsets)
            {
                foreach (float t in EdgeLabelSteps)
                {
                    Vector2 center = Vector2.Lerp(Vector2.Lerp(from, control, t), Vector2.Lerp(control, to, t), t) + normal * offset;
                    var area = new Rect(
                        Mathf.Clamp(center.x - size / 2, 0, Mathf.Max(0, width - size)),
                        Mathf.Clamp(center.y - size / 2, 0, Mathf.Max(0, height - size)), size, size);
                    float overlap = 0;
                    foreach (var other in occupied)
                        overlap += Mathf.Max(0, Mathf.Min(area.xMax + 2, other.xMax) - Mathf.Max(area.xMin - 2, other.xMin)) *
                            Mathf.Max(0, Mathf.Min(area.yMax + 2, other.yMax) - Mathf.Max(area.yMin - 2, other.yMin));
                    if (overlap == 0) return area;
                    if (overlap >= bestOverlap) continue;
                    best = area;
                    bestOverlap = overlap;
                }
            }
            return best;
        }

        private RectTransform Node(string id, string value)
        {
            _visible.Add(id);
            if (!_nodes.TryGetValue(id, out var node))
            {
                if (_kind is "tree" or "graph")
                {
                    node = Rect(_drawing, id);
                    var disc = node.gameObject.AddComponent<TreeNodeDisc>();
                    disc.GraphVertex = _kind == "graph";
                    disc.raycastTarget = false;
                }
                else if (_kind == "matrix")
                {
                    node = Rect(_drawing, id);
                    node.gameObject.AddComponent<Image>().raycastTarget = false;
                }
                else
                {
                    bool bar = _kind == "array";
                    var image = SandboxShape.Outline(_drawing, id, Gold, Ink, 2.5f, bar ? 15 : 10, highlight: bar ? 2 : 0);
                    if (bar) Depth(image, new Color32(184, 132, 22, 255), 4);
                    node = image.rectTransform;
                }
                _nodes.Add(id, node);
                var text = Text(node, _heading, value, 28);
                Fill(text.rectTransform, 3);
                _labels.Add(id, text);
                node.gameObject.AddComponent<SandboxMotion>();
            }
            node.gameObject.SetActive(true);
            _labels[id].text = value;
            return node;
        }

        private static void Skin(RectTransform node, string path, bool mirror = false)
        {
            node.GetComponent<SandboxShape>().color = Color.clear;
            var face = node.Find("Fill").GetComponent<Image>();
            face.sprite = Resources.Load<Sprite>(path);
            face.type = Image.Type.Simple;
            face.color = Color.white;
            face.rectTransform.localScale = new Vector3(mirror ? -1 : 1, 1, 1);
        }

        private RectTransform Card(string name, string value, float x, float y, float size, bool active)
        {
            var art = Sprite(_drawing, name, CardSprite, x, y, size, size);
            var label = Text(art.transform, _heading, value, Mathf.Clamp(size * .46f, 8, 34));
            Fill(label.rectTransform, 2);
            if (active) Marker(art.rectTransform, size / 2, 0, Mathf.Clamp(size * .34f, 11, 22));
            return art.rectTransform;
        }

        private void Marker(RectTransform node, float centerX, float y, float size) =>
            Sprite(node, "Current element", ChevronSprite, centerX - size / 2, y - size * .86f, size, size);

        private Image Sprite(Transform parent, string name, string path, float x, float y, float w, float h)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>(path);
            image.raycastTarget = false;
            Box(image.rectTransform, x, y, w, h);
            _decorations.Add(image.gameObject);
            return image;
        }

        private void Block(string name, float x, float y, float w, float h, Color tint, bool behind)
        {
            var block = SandboxShape.Surface(_drawing, name, tint, radius: 1);
            Box(block.rectTransform, x, y, w, h);
            if (behind) block.transform.SetSiblingIndex(0);
            _decorations.Add(block.gameObject);
        }

        private RectTransform Badge(Transform parent, string value, float x, float y, float w, float h, Color32 fill, Color32 border)
        {
            var badge = Rect(parent, "Graph badge").gameObject.AddComponent<GraphCostBadge>();
            badge.raycastTarget = false;
            badge.Paint(fill, border, false);
            Box(badge.rectTransform, x, y, w, h);
            var label = Text(badge.transform, _heading, value, Mathf.Clamp(w * .53f, 9, 14));
            Fill(label.rectTransform);
            _decorations.Add(badge.gameObject);
            return badge.rectTransform;
        }

        private static void Place(RectTransform node, float x, float y, float w, float h, bool animate, float speed)
        {
            var before = node.anchoredPosition;
            bool placed = node.rect.width > 0 && node.rect.height > 0;
            Box(node, x, y, w, h);
            node.GetComponent<SandboxMotion>().Move(before, node.anchoredPosition, animate && placed ? Mathf.Min(.48f, .65f / speed) : 0);
        }

        private void Decorate(string value, float x, float y, float w, float h, float size, Transform parent = null)
        {
            var text = Text(parent ? parent : _drawing, _heading, value, size);
            Box(text.rectTransform, x, y, w, h);
            _decorations.Add(text.gameObject);
        }
    }

    internal sealed class SandboxMotion : MonoBehaviour
    {
        private Vector2 _from, _to;
        private (Vector2 First, Vector2 Second)? _turns;
        private float _time, _duration;
        internal bool IsMoving => _time < _duration && _from != _to;

        internal void Move(Vector2 from, Vector2 to, float duration, (Vector2 First, Vector2 Second)? turns = null)
        {
            _from = from;
            _to = to;
            _turns = turns;
            _duration = duration;
            _time = 0;
            ((RectTransform)transform).anchoredPosition = duration > 0 ? from : to;
        }

        private void Update()
        {
            if (_time >= _duration) return;
            _time += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_time / _duration);
            ((RectTransform)transform).anchoredPosition = _turns is { } turns
                ? t < 1f / 3f ? Ease(_from, turns.First, t * 3)
                    : t < 2f / 3f ? Ease(turns.First, turns.Second, t * 3 - 1)
                    : Ease(turns.Second, _to, t * 3 - 2)
                : Ease(_from, _to, t);
        }

        private static Vector2 Ease(Vector2 from, Vector2 to, float t) => Vector2.Lerp(from, to, t * t * (3 - 2 * t));
    }
}


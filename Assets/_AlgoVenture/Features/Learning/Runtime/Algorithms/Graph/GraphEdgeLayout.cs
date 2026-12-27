using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;
using static AlgoVenture.Features.Learning.GraphEdgeGeometry;

namespace AlgoVenture.Features.Learning
{
    // Bố trí cạnh và nhãn trong tọa độ cục bộ của bàn, trước khi vẽ các đối tượng UI.
    internal sealed class GraphEdgeLayout
    {
        private static readonly Vector2 CostSize = new(40, 22);
        private readonly GraphLessonKind _kind;
        private readonly Dictionary<char, Vector2> _points;
        private readonly List<Rect> _labelObstacles = new();
        private readonly Dictionary<char, Vector2> _distancePoints = new();
        private readonly List<(Rect Bounds, Vector2[] Points)> _edgeStrokes = new();
        private readonly Dictionary<string, Vector2> _edgeControls = new();
        private float _width, _graphHeight, _graphScale, _diameter, _curveY;
        private bool _mobile;

        private bool IsDijkstra => _kind == GraphLessonKind.Dijkstra;
        private bool IsBasics => _kind == GraphLessonKind.Basics;

        internal GraphEdgeLayout(GraphLessonKind kind, Dictionary<char, Vector2> points)
        {
            _kind = kind;
            _points = points;
        }

        // Cạnh AG trên điện thoại có thể giới hạn đường kính đỉnh sau khi đã dàn bàn.
        internal float Arrange(GraphBoard board, Vector2 size, float scale, float diameter, float curveY,
            Vector2 weightSize, bool mobile, bool compactChallenge)
        {
            _width = size.x;
            _graphHeight = size.y;
            _graphScale = scale;
            _diameter = diameter;
            _curveY = curveY;
            _mobile = mobile;
            if (IsDijkstra && mobile && board.Edges.Any(edge => edge.Id == "AG"))
            {
                Vector2 from = _points['A'], to = _points['G'];
                float clearance = Mathf.Max(EdgeClearance("AG", from, OuterEdgeControl(from, to), to),
                    EdgeClearance("AG", from, new Vector2(_width / 2, _curveY), to));
                float minimum = compactChallenge ? 26 : 18;
                _diameter = Mathf.Min(_diameter, Mathf.Max(minimum, 2 * (clearance - StrokeClearance - 1)));
            }
            _edgeControls.Clear();
            _labelObstacles.Clear();
            _distancePoints.Clear();
            _edgeStrokes.Clear();
            foreach (var point in _points.Values)
                _labelObstacles.Add(AtBounds(point + Vector2.up * 2.5f, new Vector2(_diameter + 10, _diameter + 15)));
            if (IsDijkstra && _points.TryGetValue('G', out var goal))
                _labelObstacles.Add(AtBounds(FlagPoint(goal), new Vector2(20, 24) * _graphScale));

            if (IsDijkstra)
            {
                LayoutDijkstraEdges(board, weightSize);
                PlaceDistances(board);
            }
            else
            {
                foreach (var edge in board.Edges)
                {
                    Vector2 from = _points[edge.From], to = _points[edge.To];
                    if (!_edgeControls.TryGetValue(edge.Id, out var bend))
                        _edgeControls.Add(edge.Id, bend = Control(edge.Id, from, to));
                    if (board.Style == GraphStyle.Weighted)
                        _edgeStrokes.Add(SampleEdge(from, bend, to, EdgeTrim));
                }
            }
            return _diameter;
        }

        internal Vector2 ControlPoint(string edgeId) => _edgeControls[edgeId];

        internal void ReserveWeight(Vector2 weight, Vector2 size) =>
            _labelObstacles.Add(AtBounds(weight, size * BadgeClearanceScale));

        internal Vector2 ExtentFrom(Vector2 center)
        {
            Vector2 extent = Vector2.one;
            foreach (Rect label in _labelObstacles) Include(label);
            foreach (var (bounds, _) in _edgeStrokes) Include(bounds);
            return extent;

            void Include(Rect area) =>
                extent = Vector2.Max(extent, Vector2.Max(center - area.min, area.max - center));
        }

        private void LayoutDijkstraEdges(GraphBoard board, Vector2 weightSize)
        {
            var edges = board.Edges.OrderBy(edge => (_points[edge.From] - _points[edge.To]).sqrMagnitude).ToArray();
            var midpoints = new List<Vector2>(edges.Length);
            float radius = weightSize.x / 2;
            float strokeRadius = radius + StrokeClearance;
            int labelStart = _labelObstacles.Count;
            for (int i = 0; i < edges.Length; i++)
            {
                var edge = edges[i];
                Vector2 from = _points[edge.From], to = _points[edge.To];
                Record(i, edge.Id, Control(edge.Id, from, to, radius, midpoints), from, to);
            }

            // Cạnh được đặt trước có thể dịch ra xa nhãn trọng số được đặt sau tại một giao điểm chật.
            for (int i = 0; i < edges.Length; i++)
            {
                var edge = edges[i];
                Vector2 from = _points[edge.From], to = _points[edge.To];
                Vector2 bend = _edgeControls[edge.Id];
                Vector2 adjusted = bend;
                var stroke = _edgeStrokes[i];
                Vector2 midpoint = midpoints[i];
                _edgeStrokes.RemoveAt(i);
                midpoints.RemoveAt(i);
                _labelObstacles.RemoveAt(labelStart + i);
                if (StrokeNearWeight(midpoint, strokeRadius) || !HasCenteredWeightSpace(midpoint, radius, midpoints) ||
                    !AvoidsCenteredWeights(stroke.Points[0], bend, stroke.Points[^1], midpoints, strokeRadius))
                    adjusted = Control(edge.Id, from, to, radius, midpoints, fallback: bend);
                Record(i, edge.Id, adjusted, from, to, adjusted == bend ? stroke : null);
            }

            void Record(int index, string id, Vector2 bend, Vector2 from, Vector2 to, (Rect Bounds, Vector2[] Points)? sampled = null)
            {
                var stroke = sampled ?? SampleEdge(from, bend, to, EdgeTrim);
                Vector2 midpoint = stroke.Points[stroke.Points.Length / 2];
                _edgeControls[id] = bend;
                _edgeStrokes.Insert(index, stroke);
                _labelObstacles.Insert(labelStart + index, AtBounds(midpoint, weightSize * BadgeClearanceScale));
                midpoints.Insert(index, midpoint);
            }
        }

        private Vector2 Control(string id, Vector2 from, Vector2 to,
            float weightRadius = 0, List<Vector2> centeredWeights = null, Vector2? fallback = null)
        {
            Vector2? readableWeight = null;
            bool WeightFits(Vector2 bend)
            {
                if (centeredWeights == null) return true;
                Vector2 start = GraphLinkGraphic.Trim(from, bend, EdgeTrim);
                Vector2 end = GraphLinkGraphic.Trim(to, bend, EdgeTrim);
                Vector2 midpoint = CurvePoint(start, bend, end, .5f);
                if (!HasCenteredWeightSpace(midpoint, weightRadius, centeredWeights)) return false;
                readableWeight ??= bend;
                float strokeRadius = weightRadius + StrokeClearance;
                return !StrokeNearWeight(midpoint, strokeRadius) &&
                    AvoidsCenteredWeights(start, bend, end, centeredWeights, strokeRadius);
            }

            Vector2 center = (from + to) / 2;
            Vector2 preferred = (IsDijkstra && id == "AG" || !_mobile && IsBasics && id == "AE")
                ? new Vector2(_width / 2, _curveY) : center;
            float required = IsDijkstra ? _diameter * .46f + StrokeClearance : _diameter / 2 + 6 * _graphScale;
            if (preferred != center && EdgeClearance(id, from, preferred, to) >= required && WeightFits(preferred)) return preferred;
            if (IsDijkstra && id == "AG" && _mobile)
            {
                Vector2 outside = OuterEdgeControl(from, to, weightRadius + 3);
                if (EdgeClearance(id, from, outside, to) >= required && WeightFits(outside)) return outside;
            }
            float bestClearance = EdgeClearance(id, from, center, to);
            if (bestClearance >= required && WeightFits(center)) return center;

            Vector2 direction = (to - from).normalized;
            Vector2 normal = new(-direction.y, direction.x);
            Vector2 best = center;
            // Giữ vị trí giữa cạnh dễ nhìn khi các cạnh giao nhau hoặc chạy sát nhau.
            float increment = IsDijkstra ? Mathf.Max(3, _diameter * .26f) : Mathf.Max(4, _diameter * .4f);
            int steps = Mathf.Clamp(Mathf.CeilToInt((_graphHeight * 1.5f + _width * .16f) / increment), 10, 48);
            for (int step = 1; step <= steps; step++)
            {
                float offset = step * increment;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 candidate = center + normal * (offset * side);
                    float clearance = EdgeClearance(id, from, candidate, to, Mathf.Min(bestClearance, required));
                    if (clearance >= required && WeightFits(candidate)) return candidate;
                    if (clearance <= bestClearance) continue;
                    bestClearance = clearance;
                    best = candidate;
                }
            }
            return fallback ?? readableWeight ?? best;
        }

        private bool HasCenteredWeightSpace(Vector2 point, float radius, List<Vector2> weights)
        {
            if (point.x < radius + 4 || point.x > _width - radius - 4 ||
                point.y < radius + 2 || point.y > _graphHeight - radius - 2) return false;

            float nodeClearance = _diameter * .46f + radius + 3;
            foreach (var vertex in _points.Values)
                if ((point - vertex).sqrMagnitude < nodeClearance * nodeClearance) return false;
            if (_points.TryGetValue('G', out var goal))
            {
                Rect flag = AtBounds(FlagPoint(goal), new Vector2(20, 24) * _graphScale);
                Vector2 nearest = new(Mathf.Clamp(point.x, flag.xMin, flag.xMax), Mathf.Clamp(point.y, flag.yMin, flag.yMax));
                if ((point - nearest).sqrMagnitude < radius * radius) return false;
            }

            float labelClearance = 2 * radius + 2;
            foreach (var weight in weights)
                if ((point - weight).sqrMagnitude < labelClearance * labelClearance) return false;
            return true;
        }

        private bool StrokeNearWeight(Vector2 weight, float radius)
        {
            Rect bounds = AtBounds(weight, Vector2.one * (2 * radius));
            foreach (var (strokeBounds, points) in _edgeStrokes)
            {
                if (!bounds.Overlaps(strokeBounds)) continue;
                for (int i = 1; i < points.Length; i++)
                    if (SegmentNearWeight(points[i - 1], points[i], weight, radius * radius)) return true;
            }
            return false;
        }

        private Vector2 OuterEdgeControl(Vector2 from, Vector2 to, float topInset = 2)
        {
            Vector2 midpoint = (from + to) / 2;
            // Rút hai đầu đường cong về phía điểm điều khiển để nâng cung lên.
            return new Vector2(midpoint.x, 2 * (StrokeClearance + topInset) + EdgeTrim - midpoint.y);
        }

        private float EdgeClearance(string id, Vector2 from, Vector2 control, Vector2 to,
            float stopBelow = float.NegativeInfinity)
        {
            float clearance = float.PositiveInfinity;
            from = GraphLinkGraphic.Trim(from, control, EdgeTrim);
            to = GraphLinkGraphic.Trim(to, control, EdgeTrim);
            for (int sample = 0; sample <= Segments; sample++)
            {
                Vector2 point = CurvePoint(from, control, to, (float)sample / Segments);
                // Cộng điểm phạt cho tuyến đi ra ngoài vùng nhìn thấy của bàn theo cùng ngưỡng khoảng hở.
                float border = Mathf.Min(point.x, _width - point.x, point.y, _graphHeight - point.y);
                clearance = Mathf.Min(clearance, border + _diameter / 2);
                foreach (var vertex in _points)
                    if (vertex.Key != id[0] && vertex.Key != id[1])
                        clearance = Mathf.Min(clearance, Vector2.Distance(point, vertex.Value));
                if (clearance < stopBelow) break;
            }
            return clearance;
        }

        internal float EdgeTrim => !IsBasics ? _diameter * .46f : _diameter * .5f + 4 * _graphScale;

        internal const float BadgeClearanceScale = 1.1f;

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

        internal float StrokeClearance => Mathf.Max(2, 1.8f * _graphScale + 1.5f);

        internal bool HasBadgeSpace(Vector2 point, Vector2 size) =>
            HasLabelSpace(point, size, 2) && !TouchesEdge(AtBounds(point, size + Vector2.one * (2 * StrokeClearance)));

        private bool TouchesEdge(Rect bounds)
        {
            foreach (var (strokeBounds, points) in _edgeStrokes)
            {
                if (!bounds.Overlaps(strokeBounds)) continue;
                for (int i = 1; i < points.Length; i++)
                    if (SegmentTouchesBounds(points[i - 1], points[i], bounds)) return true;
            }
            return false;
        }

        internal Vector2 NearestBadgePoint(Vector2 target, Vector2 size, Func<Vector2, Vector2> closestEdgePoint = null)
        {
            float insetX = size.x / 2 + 6, insetY = size.y / 2 + 3;
            Vector2 best = default;
            float bestCost = float.PositiveInfinity;
            void Consider(Vector2 point)
            {
                float offset = (point - target).sqrMagnitude;
                float cost = closestEdgePoint != null ? offset * .2f : offset;
                if (cost >= bestCost || !HasBadgeSpace(point, size)) return;
                if (closestEdgePoint != null) cost += (point - closestEdgePoint(point)).sqrMagnitude;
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

        internal Vector2 DistancePoint(char vertex) => _distancePoints[vertex];

        internal Vector2 DistanceSize => _mobile
            ? Vector2.Max(CostSize * _graphScale, new Vector2(32, 22)) : CostSize * _graphScale;

        internal Vector2 FlagPoint(Vector2 vertex) => vertex +
            new Vector2(28 * _graphScale, -Mathf.Max(37 * _graphScale, _diameter / 2 + 12 * _graphScale + 7));

        private static Rect AtBounds(Vector2 center, Vector2 size) => new(center - size / 2, size);

        internal bool HasLabelSpace(Vector2 center, Vector2 size, float gap)
        {
            Rect candidate = AtBounds(center, size + Vector2.one * (2 * gap));
            if (candidate.xMin < 4 || candidate.xMax > _width - 4 || candidate.yMin < 1 || candidate.yMax > _graphHeight - 1)
                return false;
            foreach (var other in _labelObstacles)
                if (other.Overlaps(candidate)) return false;
            return true;
        }

        internal Vector2 NearestLabelPoint(Vector2 target, Vector2 size, float gap, float step)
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
    }
}

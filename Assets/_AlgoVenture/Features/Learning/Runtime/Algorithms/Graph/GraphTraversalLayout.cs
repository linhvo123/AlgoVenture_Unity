using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    // Giữ thứ tự đỉnh qua các bước BFS/DFS. Đổi kích thước chỉ cần chiếu lại tọa độ lên bàn.
    internal sealed class GraphTraversalLayout
    {
        private readonly Dictionary<char, Vector2> _positions = new();
        private GraphBoard _board;
        private bool _layered, _compact;
        private float _halfWidth, _lastRow;

        internal (float Scale, float Diameter) Fit(GraphBoard board, bool layered, bool compact, float width,
            float height, Dictionary<char, Vector2> points)
        {
            if (_board != board || _layered != layered || _compact != compact)
            {
                BuildPositions(board, layered, compact);
                _halfWidth = _positions.Values.Max(point => Mathf.Abs(point.x));
                _lastRow = _positions.Values.Max(point => point.y);
                _board = board;
                _layered = layered;
                _compact = compact;
            }

            const float nodeSize = 76, maxDiameter = 88;
            float widthScale = (width - 24) / (2 * _halfWidth + nodeSize);
            float heightScale = (height - 16) / (_lastRow + nodeSize);
            float scale = Mathf.Min(widthScale, heightScale, maxDiameter / nodeSize);
            points.Clear();
            foreach (var (id, point) in _positions)
                points[id] = new Vector2(width / 2 + point.x * scale, height / 2 + (point.y - _lastRow / 2) * scale);
            return (scale, nodeSize * scale);
        }

        private static List<char[]> Layers(GraphBoard board, bool layered)
        {
            var layers = new List<char[]> { new[] { 'A' } };
            if (layered)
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
            return layers;
        }

        private static Vector2[] Slots(List<char[]> layers, char[] ids, bool layered, bool compact)
        {
            var slots = layered
                ? layers.SelectMany((layer, row) => layer.Select((_, column) =>
                    new Vector2((column - (layer.Length - 1) / 2f) * 128, row * 84))).ToArray()
                : ids.Select((_, index) =>
                {
                    float angle = index * 2 * Mathf.PI / ids.Length;
                    return new Vector2(176 * Mathf.Sin(angle), 112 * (1 - Mathf.Cos(angle)));
                }).ToArray();
            if (compact)
            {
                // Dàn các đỉnh theo chiều ngang và giữ nguyên thứ tự theo chiều dọc.
                var columns = Enumerable.Range(0, slots.Length).OrderBy(i => slots[i].x).ToArray();
                for (int column = 0; column < columns.Length; column++)
                {
                    int index = columns[column];
                    slots[index] = new Vector2((column - (slots.Length - 1) / 2f) * 104, slots[index].y * .3f);
                }
            }
            return slots;
        }

        private void BuildPositions(GraphBoard board, bool layered, bool compact)
        {
            var layers = Layers(board, layered);
            var ids = layers.SelectMany(layer => layer).ToArray();
            var slots = Slots(layers, ids, layered, compact);
            var groupEnds = new int[ids.Length];
            int groupStart = 0;
            foreach (var layer in layers)
            {
                int end = groupStart + layer.Length;
                for (int i = groupStart; i < end; i++) groupEnds[i] = end;
                groupStart = end;
            }

            // Có tối đa bảy đỉnh. Tìm thứ tự một lần cho mỗi bàn và dùng lại trong suốt lượt.
            var positions = new Dictionary<char, Vector2>();
            float best = float.PositiveInfinity;
            _positions.Clear();
            void TryOrder(int index)
            {
                if (index == ids.Length)
                {
                    float cost = TraversalLayoutCost(board, positions);
                    if (cost >= best) return;
                    best = cost;
                    foreach (var (id, point) in positions) _positions[id] = point;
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
    }
}

using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxBoard
    {
        private void DrawMatrix(SandboxFrame frame, SandboxAlgorithm info, bool compact)
        {
            var matrix = frame.Matrix;
            int count = frame.Values.Length;
            int columns = matrix.Columns, rows = count / columns;
            bool walk = matrix.Walls.Count > 0;
            bool transpose = matrix.Transposed.Count > 0;
            bool showRails = walk;
            float width = _drawing.rect.width, height = _drawing.rect.height;
            bool sideRails = showRails && height < 210 && width >= 280;
            float railWidth = sideRails ? width * .54f : width;
            float railLabelWidth = sideRails ? 0 : 70;
            float railLabelHeight = sideRails ? 13 : 0;
            int railColumns = Mathf.Min(count, sideRails || width < 440 ? 8 : 16);
            int waitingRows = Mathf.Max(1, Mathf.CeilToInt((float)matrix.Frontier.Count / railColumns));
            int visitedRows = Mathf.CeilToInt((float)count / railColumns);
            float railGap = compact || sideRails ? 3 : 5;
            float groupGap = compact || sideRails ? 5 : 9;
            float noteHeight = showRails ? (compact ? 14 : 18) : 0;
            float railBudget = sideRails ? height - noteHeight : Mathf.Min(140, height * .40f);
            float railSize = Mathf.Max(2, Mathf.Min(compact ? 24 : 42,
                (railWidth - railLabelWidth - (railColumns - 1) * railGap) / railColumns,
                ((railBudget - groupGap - 2 * railLabelHeight) / (waitingRows + visitedRows) - railGap) / MatrixTileArt.Aspect));
            float railStep = railSize * MatrixTileArt.Aspect + railGap;
            float railHeight = 2 * railLabelHeight + (waitingRows + visitedRows) * railStep + groupGap;

            float gridWidth = sideRails ? width - railWidth - 10 : width;
            float gridHeight = height - noteHeight - (showRails && !sideRails ? railHeight + 8 : 0);
            float gap = walk ? (compact ? 8 : 12) : compact ? 4 : 8;
            float axes = compact || walk ? 0 : 16;
            float separation = transpose ? (compact ? 23 : 43) : 0;
            float heading = transpose ? 17 : 0;
            int totalColumns = columns + (transpose ? rows : 0);
            int totalRows = transpose ? Mathf.Max(rows, columns) : rows;
            float horizontalGaps = gap * (totalColumns - (transpose ? 2 : 1));
            float allAxes = axes * (transpose ? 2 : 1);
            float cellSize = Mathf.Max(1, Mathf.Min(compact ? 68 : 112,
                (gridWidth - horizontalGaps - allAxes - separation) / totalColumns,
                (gridHeight - axes - heading - gap * (totalRows - 1)) / (totalRows * MatrixTileArt.Aspect)));
            float cellHeight = cellSize * MatrixTileArt.Aspect;
            float stepX = cellSize + gap, stepY = cellHeight + gap;
            float totalWidth = totalColumns * cellSize + horizontalGaps + allAxes + separation;
            float origin = (gridWidth - totalWidth) / 2 + axes;

            void DrawGrid(int rowCount, int columnCount, float left, bool result)
            {
                float top = axes + heading + (gridHeight - axes - heading - (rowCount * stepY - gap)) / 2;
                if (transpose) Decorate(result ? "Kết quả" : "A", left, top - axes - heading,
                    columnCount * stepX - gap, heading, 12);
                if (axes > 0)
                {
                    for (int col = 0; col < columnCount; col++)
                        Decorate(col.ToString(), left + col * stepX, top - axes, cellSize, axes, 11);
                    for (int row = 0; row < rowCount; row++)
                        Decorate(row.ToString(), left - axes, top + row * stepY, axes, cellHeight, 11);
                }

                int current = frame.Active.Length == 0 || frame.Done ? -1 : frame.Active[0];
                if (result && current >= 0) current = current % columns * rows + current / columns;
                for (int index = 0; index < rowCount * columnCount; index++)
                {
                    bool wall = walk && matrix.Walls[index];
                    bool empty = result && !matrix.Transposed[index].HasValue;
                    string value = result ? matrix.Transposed[index]?.ToString() ?? "+" :
                        wall ? "×" : walk ? MatrixCellLabel(index) : frame.Values[index].ToString();
                    string id = result ? "Result " + index : MatrixTileId(index);
                    var node = Node(id, value);
                    Box(node, left + index % columnCount * stepX, top + index / columnCount * stepY, cellSize, cellHeight);
                    bool active = index == current;
                    bool visited = !result && matrix.Visited.Contains(index);
                    bool placedSource = transpose && visited && !active;
                    var image = node.GetComponent<Image>();
                    image.sprite = wall || empty ? MatrixTileArt.Slot : active || !transpose && visited ? MatrixTileArt.Visited :
                        walk && matrix.Frontier.Contains(index) ? MatrixTileArt.Waiting : MatrixTileArt.Tile;
                    image.color = wall ? MatrixTileArt.WallColor : placedSource ? new Color(1, 1, 1, .30f) : Color.white;
                    var label = _labels[id];
                    label.fontSize = Mathf.Clamp(cellSize * .43f, 7, 64);
                    label.color = wall ? MatrixTileArt.WallText : empty ? BubbleLessonView.DropHighlight :
                        placedSource ? new Color(0, 0, 0, .35f) : Color.black;
                    if (active) DrawMatrixOutline(node, cellSize);
                    if (walk && index == 0)
                        MatrixTileArt.PlaceMarker(MatrixDecoration(node, "Start marker", MatrixTileArt.Start, Color.white).rectTransform,
                            cellSize, count == 1);
                    if (walk && index == count - 1)
                        MatrixTileArt.PlaceMarker(MatrixDecoration(node, "Goal marker", MatrixTileArt.Goal, Color.white).rectTransform, cellSize);
                }
            }

            DrawGrid(rows, columns, origin, false);
            if (transpose)
            {
                float firstEnd = origin + columns * stepX - gap;
                var arrow = Rect(_drawing, "Transpose direction").gameObject.AddComponent<SortGuideArrow>();
                arrow.raycastTarget = false;
                arrow.SetRoute(false, new Vector2(4.5f, 11), new Vector2(18, 11));
                Box(arrow.rectTransform, firstEnd + (separation - 22) / 2, gridHeight / 2 - 11, 22, 22);
                _decorations.Add(arrow.gameObject);
                DrawGrid(columns, rows, firstEnd + separation + axes, true);
            }

            if (walk) DrawGridLinks(frame, info.Id == "matrix-dfs", cellSize, gap);
            else if (info.Id == "matrix-spiral")
            {
                for (int i = 1; i < matrix.Visited.Count; i++)
                    DrawGridLine("Matrix path", matrix.Visited[i - 1], matrix.Visited[i],
                        MatrixTileArt.PathColor, Mathf.Clamp(cellSize * .06f, 2, 4), 0);
            }

            if (!showRails) return;
            float railLeft = sideRails ? width - railWidth : (width - railLabelWidth - railColumns * (railSize + railGap) + railGap) / 2;
            float railTop = sideRails ? (height - noteHeight - railHeight) / 2 : gridHeight + 8;
            DrawMatrixRail(info.Id == "matrix-dfs" ? "Stack" : "Queue", matrix.Frontier, false, matrix.NextCell,
                railLeft, railTop, railLabelWidth, railLabelHeight, railSize, railGap, railColumns);
            DrawMatrixRail("Đã duyệt", matrix.Visited, true, -1, railLeft,
                railTop + railLabelHeight + waitingRows * railStep + groupGap, railLabelWidth, railLabelHeight, railSize, railGap, railColumns);
            if (!string.IsNullOrEmpty(frame.Auxiliary))
                Decorate(frame.Auxiliary, 0, height - noteHeight, width, noteHeight, compact ? 10 : 13);
        }

        private void DrawGridLinks(SandboxFrame frame, bool depthFirst, float cellSize, float gap)
        {
            var matrix = frame.Matrix;
            var links = matrix.GridLinks;
            int order = 0;
            float baseStroke = Mathf.Clamp(cellSize * .055f, 1.5f, 3);
            float activeStroke = Mathf.Clamp(cellSize * .11f, 3, 6);
            var baseColor = matrix.Path.Count > 0 ? new Color32(78, 62, 143, 83) : new Color32(78, 62, 143, 178);
            var activeColor = new Color32(39, 55, 150, 255);

            foreach (var edge in links.Connections)
                DrawGridLine("Grid connection", edge.From, edge.To, baseColor, baseStroke, order++);

            if (matrix.Path.Count > 0)
            {
                Chain(matrix.Path, "Grid route to goal", new Color32(17, 105, 69, 255), activeStroke + 1);
                return;
            }

            if (depthFirst)
            {
                if (frame.Done) return;
                Chain(links.Branch, "Grid DFS branch", activeColor, activeStroke);
                for (int i = 1; i < links.Backtrack.Count; i++)
                {
                    // Place the dashes in the visible gutter, rather than behind the tiles.
                    for (int dash = -1; dash <= 1; dash += 2)
                    {
                        var line = DrawGridLine("Grid DFS backtrack", links.Backtrack[i - 1], links.Backtrack[i],
                            new Color32(142, 73, 19, 255), activeStroke, order++);
                        var rect = line.rectTransform;
                        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, gap * .30f);
                        rect.localPosition += rect.localRotation * (Vector3.right * (dash * gap * .23f));
                    }
                }
                return;
            }

            int current = frame.Active.Length > 0 && !frame.Done ? frame.Active[0] : -1;
            var discoveredColor = new Color32(52, 69, 151, 206);
            for (int to = 0; to < links.Parents.Count; to++)
            {
                int from = links.Parents[to];
                if (from < 0) continue;
                bool active = from == current || to == current;
                DrawGridLine(active ? "Grid BFS current edge" : "Grid BFS discovered edge", from, to,
                    active ? activeColor : discoveredColor, active ? activeStroke : baseStroke + .7f, order++);
            }

            void Chain(IReadOnlyList<int> path, string name, Color color, float stroke)
            {
                for (int i = 1; i < path.Count; i++)
                    DrawGridLine(name, path[i - 1], path[i], color, stroke, order++);
            }
        }

        private Image DrawGridLine(string name, int from, int to, Color color, float stroke, int order)
        {
            var line = MatrixDecoration(_drawing, name, null, color);
            MatrixTileArt.PlacePath(line, _nodes[MatrixTileId(from)], _nodes[MatrixTileId(to)], stroke);
            line.transform.SetSiblingIndex(order);
            return line;
        }

        private void DrawMatrixRail(string title, IReadOnlyList<int> entries, bool visited, int next,
            float left, float top, float labelWidth, float labelHeight, float size, float gap, int columns)
        {
            float tileHeight = size * MatrixTileArt.Aspect;
            var label = Text(_drawing, _heading, title, labelHeight > 0 ? 11 : 14, TextAlignmentOptions.MidlineLeft);
            Box(label.rectTransform, left, top, labelWidth > 0 ? labelWidth : 70, labelHeight > 0 ? labelHeight : tileHeight);
            _decorations.Add(label.gameObject);
            left += labelWidth;
            top += labelHeight;
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)entries.Count / columns));
            for (int row = 0; row < rows; row++)
            {
                float y = top + row * (tileHeight + gap);
                int slots = Mathf.Clamp(entries.Count - row * columns, 0, columns);
                var line = MatrixDecoration(_drawing, title + " line", null, MatrixTileArt.RailColor);
                Box(line.rectTransform, left, y + tileHeight, size + Mathf.Max(0, slots - 1) * (size + gap), 2);
                for (int col = 0; col < slots; col++)
                {
                    int cell = entries[row * columns + col];
                    var tile = MatrixDecoration(_drawing, title + " tile", visited ? MatrixTileArt.Visited : MatrixTileArt.Tile, Color.white);
                    Box(tile.rectTransform, left + col * (size + gap), y, size, tileHeight);
                    var value = Text(tile.transform, _heading, MatrixCellLabel(cell), Mathf.Max(6, size * .52f));
                    value.color = Color.black;
                    Fill(value.rectTransform);
                    if (cell == next) DrawMatrixOutline(tile.transform, size);
                }
            }
        }

        private Image MatrixDecoration(Transform parent, string name, Sprite sprite, Color color)
        {
            var image = BubbleLessonView.TileDecoration(parent, name, sprite);
            image.color = color;
            _decorations.Add(image.gameObject);
            return image;
        }

        private void DrawMatrixOutline(Transform tile, float size)
        {
            var outline = MatrixDecoration(tile, "Current tile outline", MatrixTileArt.Outline, BubbleLessonView.DropHighlight);
            var margin = Vector2.one * Mathf.Min(3, size * .08f);
            outline.rectTransform.offsetMin = -margin;
            outline.rectTransform.offsetMax = margin;
        }

        private static string MatrixTileId(int cell) => "Matrix " + cell;
        private static string MatrixCellLabel(int cell) => ((char)('A' + cell)).ToString();
    }
}

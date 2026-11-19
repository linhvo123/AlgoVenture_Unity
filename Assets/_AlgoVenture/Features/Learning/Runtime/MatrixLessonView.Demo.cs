using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class MatrixLessonView
    {
        private const float Dim = .26f;
        private RectTransform _liftedCell, _liftedRail;
        private float _lift;

        internal void RestoreDemoLift()
        {
            Vector2 offset = Vector2.up * _lift;
            if (_liftedCell) _liftedCell.anchoredPosition -= offset;
            if (_liftedRail) _liftedRail.anchoredPosition -= offset;
            _liftedCell = _liftedRail = null;
            _lift = 0;
        }

        internal void UpdateDemoLift(MatrixExercise round, MatrixDemoFrame frame, float elapsed)
        {
            RestoreDemoLift();
            if (!frame.Teaching || frame.Cell < 0 || elapsed <= 0 || elapsed >= 1.05f) return;

            int cell = frame.Cell;
            var tile = _cells[cell];
            if (round.IsTranspose) tile = round.IsCardPlaced(cell) ? _cells[round.CardCell(cell)] : _cards[cell];
            _liftedCell = RectOf(tile);
            if (round.IsWalk && _showFrontier)
                for (int slot = 0; slot < round.Frontier.Count; slot++)
                    if (round.Frontier[FrontierIndex(round.Algorithm == MatrixAlgorithm.BreadthFirst, round.Frontier.Count, slot)] == cell)
                    {
                        _liftedRail = RectOf(_frontier[slot]);
                        break;
                    }

            float rise = Mathf.Sin(Mathf.PI * elapsed / 1.05f);
            _lift = rise * rise * Mathf.Min(5, _cellSize * .07f);
            Vector2 offset = Vector2.up * _lift;
            _liftedCell.anchoredPosition += offset;
            if (_liftedRail) _liftedRail.anchoredPosition += offset;
        }

        private void RenderDemoFocus(MatrixExercise round, MatrixDemoFrame frame)
        {
            var focus = frame.Focus;
            if (focus == MatrixDemoFocus.None) return;
            switch (round.Algorithm)
            {
                case MatrixAlgorithm.RowTraversal: FocusRowLesson(round, frame); break;
                case MatrixAlgorithm.Transpose: FocusTranspose(round, frame); break;
                case MatrixAlgorithm.Spiral: FocusSpiral(round, frame); break;
                default: FocusWalk(round, frame); break;
            }
        }

        private void FocusRowLesson(MatrixExercise round, MatrixDemoFrame frame)
        {
            var focus = frame.Focus;
            int row = focus switch
            {
                MatrixDemoFocus.Row or MatrixDemoFocus.Coordinate => 1,
                MatrixDemoFocus.RowCell => frame.Cell / round.Columns,
                _ => -1
            };
            int column = focus switch
            {
                MatrixDemoFocus.Column or MatrixDemoFocus.Coordinate => 2,
                MatrixDemoFocus.RowCell => frame.Cell % round.Columns,
                _ => -1
            };
            bool cross = focus == MatrixDemoFocus.Coordinate;
            _rowTitle.alpha = row >= 0 ? 1 : Dim;
            _columnTitle.alpha = column >= 0 ? 1 : Dim;
            FocusAxis(_rowLabels, round.Rows, row);
            FocusAxis(_columnLabels, round.Columns, column);
            FocusGrid(_cells, round.Rows, round.Columns, row, column, _conceptFocus, cross);
        }

        private void FocusTranspose(MatrixExercise round, MatrixDemoFrame frame)
        {
            int sourceRow = frame.Cell < 0 ? -1 : frame.Cell / round.SourceColumns;
            int sourceColumn = frame.Cell < 0 ? -1 : frame.Cell % round.SourceColumns;
            FocusAxis(_sourceRows, round.SourceRows, sourceRow);
            FocusAxis(_sourceColumns, round.SourceColumns, sourceColumn);
            FocusAxis(_rowLabels, round.Rows, sourceColumn);
            FocusAxis(_columnLabels, round.Columns, sourceRow);
            FocusGrid(_cards, round.SourceRows, round.SourceColumns, sourceRow, sourceColumn, _conceptFocus);
            FocusGrid(_cells, round.Rows, round.Columns, sourceColumn, sourceRow, _destinationConceptFocus);
        }

        private void FocusSpiral(MatrixExercise round, MatrixDemoFrame frame)
        {
            int cell = Mathf.Max(0, frame.Cell);
            int row = cell / round.Columns, column = cell % round.Columns;
            int ring = Mathf.Min(row, column, round.Rows - 1 - row, round.Columns - 1 - column);
            int bottom = round.Rows - 1 - ring, right = round.Columns - 1 - ring;
            if (frame.Focus == MatrixDemoFocus.SpiralBorder)
            {
                for (int index = 0; index < round.CellCount; index++)
                {
                    int r = index / round.Columns, c = index % round.Columns;
                    bool border = r >= ring && r <= bottom && c >= ring && c <= right &&
                        (r == ring || r == bottom || c == ring || c == right);
                    if (!border) FadeTile(_cells[index], Dim);
                }
                OutlineArea(_conceptFocus, _cells[ring * round.Columns + ring], _cells[bottom * round.Columns + right]);
                return;
            }
            bool horizontal = frame.Focus is MatrixDemoFocus.SpiralTop or MatrixDemoFocus.SpiralBottom;
            FocusAxis(_rowLabels, round.Rows, horizontal ? row : -1);
            FocusAxis(_columnLabels, round.Columns, horizontal ? -1 : column);
            for (int index = 0; index < round.CellCount; index++)
            {
                if (index == cell) continue;
                int r = index / round.Columns, c = index % round.Columns;
                bool boundary = horizontal ? r == row && c >= ring && c <= right :
                    c == column && r >= ring && r <= bottom;
                FadeTile(_cells[index], boundary && !round.IsDone(index) ? .65f : Dim);
            }
            int first = horizontal ? row * round.Columns + ring : ring * round.Columns + column;
            int last = horizontal ? row * round.Columns + right : bottom * round.Columns + column;
            OutlineArea(_conceptFocus, _cells[first], _cells[last]);
        }

        private void FocusWalk(MatrixExercise round, MatrixDemoFrame frame)
        {
            var focus = frame.Focus;
            if (focus is MatrixDemoFocus.WalkCell or MatrixDemoFocus.BreadthTrace)
            {
                OutlineArea(_conceptFocus, _cells[frame.Cell], _cells[frame.Cell]);
                return;
            }
            if (focus == MatrixDemoFocus.WalkStart)
            {
                for (int cell = 0; cell < round.CellCount; cell++)
                    if (cell != round.Start) FadeTile(_cells[cell], Dim);
                _visitedName.alpha = Dim;
                return;
            }
            if (focus is not (MatrixDemoFocus.GridNeighbors or MatrixDemoFocus.DeadEnd)) return;
            int center = focus == MatrixDemoFocus.DeadEnd && round.DepthCurrent >= 0 ? round.DepthCurrent : round.Start;
            var neighbors = round.Neighbors(center).ToArray();
            for (int cell = 0; cell < round.CellCount; cell++)
            {
                if (cell == center) continue;
                FadeTile(_cells[cell], neighbors.Contains(cell) ? .66f : Dim);
            }
            OutlineArea(_conceptFocus, _cells[center], _cells[center]);
        }

        private static void FocusAxis(TextMeshProUGUI[] labels, int count, int emphasized)
        {
            for (int i = 0; i < count; i++)
            {
                labels[i].alpha = i == emphasized ? 1 : Dim;
                labels[i].fontWeight = i == emphasized ? FontWeight.Bold : FontWeight.Regular;
            }
        }

        private static void FocusGrid(Button[] tiles, int rows, int columns, int row, int column, Image outline, bool cross = false)
        {
            for (int cell = 0; cell < rows * columns; cell++)
            {
                bool matchesRow = row < 0 || cell / columns == row;
                bool matchesColumn = column < 0 || cell % columns == column;
                if (matchesRow && matchesColumn) continue;
                FadeTile(tiles[cell], cross && (matchesRow || matchesColumn) ? .52f : Dim);
            }
            int first = Mathf.Max(0, row) * columns + Mathf.Max(0, column);
            int last = (row < 0 ? rows - 1 : row) * columns + (column < 0 ? columns - 1 : column);
            OutlineArea(outline, tiles[first], tiles[last]);
        }

        private static void FadeTile(Button tile, float opacity)
        {
            var color = tile.image.color;
            color.a *= opacity;
            tile.image.color = color;
            Label(tile).alpha *= opacity;
        }

        private static void OutlineArea(Image focus, Button first, Button last)
        {
            var from = RectOf(first);
            var to = RectOf(last);
            const float margin = 6;
            float x = from.anchoredPosition.x - margin;
            float y = -from.anchoredPosition.y - margin;
            focus.transform.SetParent(from.parent, false);
            Box(focus.rectTransform, x, y, to.anchoredPosition.x + to.rect.width + margin - x,
                -to.anchoredPosition.y + to.rect.height + margin - y);
            focus.gameObject.SetActive(true);
            focus.transform.SetAsLastSibling();
        }
    }
}

using System.Collections.Generic;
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
        private const float RailGap = 5, RailGroupGap = 10;
        private const float BreadthArrivalDelay = .16f, BreadthVisitDuration = .56f, BreadthMotionDuration = .86f;
        private const float DepthVisitDuration = .44f, DepthArrivalDelay = DepthVisitDuration + .04f;
        private const float ArrivalDuration = .46f, ArrivalStagger = .07f;
        private const float BranchVisitDelay = .12f, BranchBacktrackDuration = .46f;
        private static readonly Color32[] BreadthLayers =
        {
            new Color32(255, 240, 131, 255), new Color32(55, 110, 209, 255),
            new Color32(40, 125, 91, 255), new Color32(163, 47, 114, 255),
            new Color32(146, 71, 37, 255), new Color32(76, 44, 143, 255)
        };

        private readonly Button[] _frontier = new Button[16];
        private readonly Image[] _walkLinks = new Image[24];
        private Button _walkBacktrack;
        private Image _poppedTile;
        private TextMeshProUGUI _poppedLabel;
        private CanvasGroup _poppedOpacity;
        private readonly Image[] _visitedTiles = new Image[16], _waitingOutlines = new Image[16], _railLines = new Image[4];
        private readonly TextMeshProUGUI[] _visitedLabels = new TextMeshProUGUI[16];
        private RectTransform _walkRails;
        private TextMeshProUGUI _frontierName, _visitedName;
        private int _railColumns, _visitedCount;
        private bool _showFrontier;
        private float _railSize, _railLeft, _railTop, _railLabelWidth, _walkTileSize, _railGroupGap;

        private static string WalkName(int cell) => ((char)('A' + cell)).ToString();

        private void BuildWalkLinks()
        {
            for (int i = 0; i < _walkLinks.Length; i++)
            {
                var edge = _ui.Art(_board, "Graph link " + i, "fill");
                edge.sprite = null;
                edge.raycastTarget = false;
                edge.color = new Color32(57, 52, 101, 255);
                edge.gameObject.SetActive(false);
                _walkLinks[i] = edge;
            }
        }

        private void LayoutWalkGraph(MatrixExercise round, float left, float top, float width, float height, bool touch)
        {
            float span = Mathf.Min(width, height);
            float pitch = span / round.Columns;
            _walkTileSize = Mathf.Min(pitch * .70f, 96);
            if (touch) _walkTileSize = Mathf.Max(_walkTileSize, Mathf.Min(48, pitch * .90f));
            float inset = (pitch - _walkTileSize) / 2;
            float x = left + (width - span) / 2 + inset;
            float y = top + (height - span) / 2 + inset;
            for (int i = 0; i < round.CellCount; i++)
            {
                int slot = round.Graph.Slots[i];
                Box(RectOf(_cells[i]), x + slot % round.Columns * pitch, y + slot / round.Columns * pitch,
                    _walkTileSize, _walkTileSize);
            }
        }

        private void RenderWalkLinks(MatrixExercise round)
        {
            var links = round.Graph?.Links;
            for (int i = 0; i < _walkLinks.Length; i++)
            {
                var line = _walkLinks[i];
                bool visible = links != null && i < links.Length;
                line.gameObject.SetActive(visible);
                if (!visible) continue;
                var edge = links[i];
                line.transform.SetAsFirstSibling();
                MatrixTileArt.PlacePath(line, RectOf(_cells[edge[0]]), RectOf(_cells[edge[1]]), Mathf.Max(2, _walkTileSize * .055f));
            }
        }

        private static string WalkInstruction(MatrixExercise round)
        {
            if (!round.UsesBranchStack) return "Chọn ô tiếp theo theo BFS. Xét các lối theo thứ tự lên, phải, xuống, trái.";
            if (round.DepthCurrent < 0) return "Bắt đầu tại A. Đi theo các cạnh tới ô kề chưa duyệt.";
            string current = WalkName(round.DepthCurrent);
            return round.RequiresBacktrack ? $"Ô {current} hết lối mới. Quay lui về ô trước." :
                $"Từ {current}, chọn một ô kề chưa duyệt.";
        }

        private void BuildWalkRails(MatrixLesson lesson, Sprite outline)
        {
            _walkRails = Rect(_board, "Traversal rails");
            _frontierName = _ui.Text(_walkRails, "Waiting rail", "", 16, true);
            _visitedName = _ui.Text(_walkRails, "Visited rail", "Đã duyệt", 16, true);
            _frontierName.alignment = _visitedName.alignment = TextAlignmentOptions.MidlineLeft;
            _walkBacktrack = _ui.Action(_walkRails, "DFS backtrack", "Quay lui", null, lesson.Backtrack);
            for (int i = 0; i < _railLines.Length; i++)
            {
                _railLines[i] = _ui.Art(_walkRails, "Rail line " + i, "fill");
                _railLines[i].sprite = null;
                _railLines[i].color = MatrixTileArt.RailColor;
            }
            for (int i = 0; i < _frontier.Length; i++)
            {
                int slot = i;
                _frontier[i] = Tile(_walkRails, "Waiting tile " + i, () => lesson.SelectFrontier(slot));
                _waitingOutlines[i] = TileDecoration(_frontier[i].transform, "Next waiting tile", outline);
                _waitingOutlines[i].color = DropHighlight;
                _visitedTiles[i] = _ui.Art(_walkRails, "Visited tile " + i, "tile-correct");
                _visitedLabels[i] = _ui.Text(_visitedTiles[i].transform, "Value", "", 16, true);
                Stretch(_visitedLabels[i].rectTransform);
            }
            _poppedTile = _ui.Art(_walkRails, "Popped stack tile", "tile");
            _poppedLabel = _ui.Text(_poppedTile.transform, "Value", "", 16, true);
            Stretch(_poppedLabel.rectTransform);
            _poppedOpacity = _poppedTile.gameObject.AddComponent<CanvasGroup>();
            _poppedOpacity.blocksRaycasts = false;
            _poppedTile.gameObject.SetActive(false);
            _walkRails.gameObject.SetActive(false);
        }

        private float MeasureWalkRails(float width, bool portrait, bool compact, bool showFrontier, bool backtrack, bool compactDfs)
        {
            _showFrontier = showFrontier;
            _railColumns = portrait ? 8 : 16;
            _railLabelWidth = portrait ? 66 : 86;
            _railGroupGap = compactDfs ? 6 : RailGroupGap;
            _railSize = Mathf.Min(compactDfs ? 20 : compact ? 25 : portrait ? 32 : 42,
                (width - 24 - _railLabelWidth - (_railColumns - 1) * RailGap) / _railColumns);
            return 14 + RailGroupHeight + VisitedRailOffset + (backtrack ? 50 : 0);
        }

        private float RailTileHeight => _railSize * TileAspect;
        private int RailRows => _frontier.Length / _railColumns;
        private float RailGroupHeight => RailRows * (RailTileHeight + RailGap);
        private float VisitedRailOffset => _showFrontier ? RailGroupHeight + _railGroupGap : 0;

        private void LayoutWalkRails(float width, float top, float left)
        {
            _railTop = top;
            float cardsWidth = _railColumns * (_railSize + RailGap) - RailGap;
            _railLeft = left + (width - cardsWidth + _railLabelWidth) / 2;
            Box(_walkRails, 0, 0, _board.rect.width, _board.rect.height);
            _walkRails.SetAsLastSibling();
            float labelSize = _railColumns == 8 ? 13 : 16;
            _frontierName.fontSize = _visitedName.fontSize = labelSize;
            Box(_frontierName.rectTransform, _railLeft - _railLabelWidth, top, _railLabelWidth - 5, RailTileHeight);
            Box(_visitedName.rectTransform, _railLeft - _railLabelWidth, top + VisitedRailOffset,
                _railLabelWidth - 5, RailTileHeight);
            Box(RectOf(_walkBacktrack), left + (width - 145) / 2, top + VisitedRailOffset + RailGroupHeight + 5, 145, 40);
        }

        private void LayoutWalkBacktrack(bool pinned, float width, float bottom)
        {
            var rect = RectOf(_walkBacktrack);
            rect.SetParent(pinned ? _ui.Stage : _walkRails, false);
            if (pinned)
            {
                rect.SetSiblingIndex(_boardViewport.GetSiblingIndex() + 1);
                Box(rect, (width - 145) / 2, bottom, 145, 50);
            }
        }

        private Vector2 RailPoint(int slot, bool visited) => new Vector2(
            _railLeft + slot % _railColumns * (_railSize + RailGap) + _railSize / 2,
            -(_railTop + slot / _railColumns * (RailTileHeight + RailGap) + RailTileHeight / 2
                + (visited ? VisitedRailOffset : 0)));

        private static int FrontierIndex(bool bfs, int count, int slot) => bfs ? slot : count - 1 - slot;

        private void RenderWalkRails(MatrixExercise round, bool demo, bool animating)
        {
            _poppedTile.gameObject.SetActive(false);
            _walkRails.gameObject.SetActive(round.IsWalk);
            if (!round.IsWalk) return;
            bool bfs = round.Algorithm == MatrixAlgorithm.BreadthFirst;
            _frontierName.gameObject.SetActive(_showFrontier);
            _frontierName.text = bfs ? "Hàng đợi" : "Ngăn xếp";
            _walkBacktrack.gameObject.SetActive(round.UsesBranchStack && !demo && !round.PhaseComplete);
            _walkBacktrack.interactable = round.RequiresBacktrack && !animating;
            _visitedName.alpha = 1;
            for (int i = 0; i < _frontier.Length; i++)
            {
                var button = _frontier[i];
                bool visible = _showFrontier && i < round.Frontier.Count;
                button.gameObject.SetActive(visible);
                if (!visible) continue;
                int cell = round.Frontier[FrontierIndex(bfs, round.Frontier.Count, i)];
                var label = Label(button);
                label.text = demo || cell == round.Start || round.IsDone(cell) ? WalkName(cell) : "?";
                label.fontSize = _railSize * .52f;
                button.image.sprite = _ui.Sprite("tile");
                button.interactable = !round.UsesBranchStack && !demo && !animating && !round.PhaseComplete;
                _waitingOutlines[i].gameObject.SetActive(!animating && !round.PhaseComplete &&
                    (bfs || round.UsesBranchStack ? i == 0 : round.CanVisitDepthCell(cell)));
                PlaceRailTile(button.image, RailPoint(i, false), _railSize);
            }
            int count = 0;
            foreach (int cell in round.VisitedCells())
            {
                var tile = _visitedTiles[count];
                tile.gameObject.SetActive(true);
                _visitedLabels[count].text = WalkName(cell);
                _visitedLabels[count].fontSize = _railSize * .52f;
                PlaceRailTile(tile, RailPoint(count++, true), _railSize);
            }
            _visitedCount = count;
            for (int i = count; i < _visitedTiles.Length; i++) _visitedTiles[i].gameObject.SetActive(false);
            SizeWalkRail(round.Frontier.Count, false);
            SizeWalkRail(count, true);
        }

        private void SizeWalkRail(float count, bool visited)
        {
            int rowsPerGroup = _railLines.Length / 2;
            int firstLine = visited ? rowsPerGroup : 0;
            for (int row = 0; row < rowsPerGroup; row++)
            {
                int firstSlot = row * _railColumns;
                var line = _railLines[firstLine + row];
                bool visible = (visited || _showFrontier) && row < RailRows && (row == 0 || count > firstSlot);
                line.gameObject.SetActive(visible);
                if (!visible) continue;

                float slots = Mathf.Clamp(count - firstSlot, 1, _railColumns);
                float width = _railSize + (slots - 1) * (_railSize + RailGap);
                Vector2 point = RailPoint(firstSlot, visited);
                Box(line.rectTransform, _railLeft, -point.y + RailTileHeight / 2, width, 2);
            }
        }

        internal float WalkMotionDuration(MatrixExercise round, IReadOnlyList<int> before, bool backtracking)
        {
            if (round.UsesBranchStack)
                return backtracking ? BranchBacktrackDuration : BranchVisitDelay + DepthVisitDuration;
            if (round.Algorithm == MatrixAlgorithm.BreadthFirst)
                return _showFrontier ? BreadthMotionDuration : BreadthVisitDuration;
            int arrivals = round.Frontier.Count(cell => !before.Contains(cell));
            return arrivals == 0 ? DepthArrivalDelay :
                DepthArrivalDelay + ArrivalDuration + (arrivals - 1) * ArrivalStagger;
        }

        internal void AnimateWalk(MatrixExercise round, IReadOnlyList<int> before, int cell, float elapsed, bool backtracking)
        {
            if (round.UsesBranchStack)
            {
                AnimateBranchStack(round, before, cell, elapsed, backtracking);
                return;
            }
            if (!_showFrontier)
            {
                AnimateVisitedTile(GridPoint(cell), RectOf(_cells[cell]).rect.width, elapsed / BreadthVisitDuration);
                return;
            }

            bool bfs = round.Algorithm == MatrixAlgorithm.BreadthFirst;
            float arrivalDelay = bfs ? BreadthArrivalDelay : DepthArrivalDelay;
            float slide = Smooth(elapsed / .28f);
            float waitingCount = before.Count - slide;
            int arrivals = 0;
            for (int i = 0; i < round.Frontier.Count; i++)
            {
                int waiting = round.Frontier[FrontierIndex(bfs, round.Frontier.Count, i)];
                int previous = PreviousSlot(before, bfs, waiting);
                var tile = _frontier[i].image;
                Vector2 destination = RailPoint(i, false);
                if (previous >= 0)
                {
                    PlaceRailTile(tile, Vector2.Lerp(RailPoint(previous, false), destination, slide), _railSize);
                    waitingCount = Mathf.Max(waitingCount, Mathf.Lerp(previous + 1, i + 1, slide));
                    continue;
                }
                float t = (elapsed - arrivalDelay - arrivals++ * ArrivalStagger) / ArrivalDuration;
                tile.gameObject.SetActive(t >= 0);
                if (t >= 0)
                {
                    FlyRailTile(tile, GridPoint(waiting), destination, _cellSize, _railSize, t);
                    waitingCount = Mathf.Max(waitingCount, i + Smooth(t));
                }
            }
            SizeWalkRail(waitingCount, false);

            int previousCell = PreviousSlot(before, bfs, cell);
            float visitDuration = bfs ? BreadthVisitDuration : DepthVisitDuration;
            AnimateVisitedTile(RailPoint(previousCell, false), _railSize, elapsed / visitDuration);
        }

        private void AnimateBranchStack(MatrixExercise round, IReadOnlyList<int> before, int cell, float elapsed, bool backtracking)
        {
            float slide = Smooth(elapsed / .28f);
            Vector2 grid = GridPoint(cell);
            float gridSize = RectOf(_cells[cell]).rect.width;
            for (int i = 0; i < round.Frontier.Count; i++)
            {
                int waiting = round.Frontier[FrontierIndex(false, round.Frontier.Count, i)];
                int previous = PreviousSlot(before, false, waiting);
                var tile = _frontier[i].image;
                Vector2 destination = RailPoint(i, false);
                if (previous >= 0)
                    PlaceRailTile(tile, Vector2.Lerp(RailPoint(previous, false), destination, slide), _railSize);
                else
                    FlyRailTile(tile, grid, destination, gridSize, _railSize, elapsed / ArrivalDuration);
            }
            SizeWalkRail(Mathf.Lerp(before.Count, round.Frontier.Count, slide), false);

            if (backtracking)
            {
                float progress = Mathf.Clamp01(elapsed / BranchBacktrackDuration);
                _poppedLabel.text = WalkName(cell);
                _poppedLabel.fontSize = _railSize * .52f;
                _poppedOpacity.alpha = 1 - Smooth(Mathf.InverseLerp(.45f, 1, progress));
                _poppedTile.gameObject.SetActive(true);
                FlyRailTile(_poppedTile, RailPoint(0, false), grid, _railSize, gridSize, progress);
            }
            else
            {
                AnimateVisitedTile(grid, gridSize, (elapsed - BranchVisitDelay) / DepthVisitDuration);
            }
        }

        private void AnimateVisitedTile(Vector2 from, float fromSize, float progress)
        {
            int index = _visitedCount - 1;
            FlyRailTile(_visitedTiles[index], from, RailPoint(index, true), fromSize, _railSize, progress);
            SizeWalkRail(index + Smooth(progress), true);
        }

        private Vector2 GridPoint(int cell)
        {
            var rect = RectOf(_cells[cell]);
            return _walkRails.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
        }

        private static int PreviousSlot(IReadOnlyList<int> before, bool bfs, int cell)
        {
            for (int i = 0; i < before.Count; i++)
                if (before[i] == cell) return FrontierIndex(bfs, before.Count, i);
            return -1;
        }

        private static float Smooth(float progress) => Mathf.SmoothStep(0, 1, progress);

        private static void PlaceRailTile(Image tile, Vector2 point, float size)
        {
            float height = size * TileAspect;
            Box(tile.rectTransform, point.x - size / 2, -point.y - height / 2, size, height);
        }

        private static void FlyRailTile(Image tile, Vector2 from, Vector2 to, float fromSize, float toSize, float progress)
        {
            float t = Smooth(progress);
            Vector2 point = Vector2.Lerp(from, to, t);
            point.y += 24 * Mathf.Sin(Mathf.PI * t);
            float landing = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.8f, 1, progress));
            PlaceRailTile(tile, point, Mathf.Lerp(fromSize, toSize, t) * (1 + .07f * landing));
        }
    }
}

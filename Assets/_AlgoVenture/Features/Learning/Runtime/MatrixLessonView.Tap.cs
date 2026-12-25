using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class MatrixLessonView
    {
        private const float TileTapDuration = .28f;
        private readonly float[] _tapRemaining = new float[32];
        private readonly Vector2[] _tapOffsets = new Vector2[32];
        internal bool HasTileTaps => _tapRemaining.Any(remaining => remaining > 0);

        internal void TapCell(int cell) => _tapRemaining[cell] = TileTapDuration;
        internal void TapCard(int card) => _tapRemaining[_cells.Length + card] = TileTapDuration;

        private Button TappedTile(int index) => index < _cells.Length ? _cells[index] : _cards[index - _cells.Length];

        internal void UpdateTileTaps(float delta)
        {
            for (int i = 0; i < _tapRemaining.Length; i++)
            {
                if (_tapRemaining[i] <= 0) continue;
                RestoreTileTapPose(i);
                _tapRemaining[i] = Mathf.Max(0, _tapRemaining[i] - delta);
                if (_tapRemaining[i] <= 0) continue;

                float progress = 1 - _tapRemaining[i] / TileTapDuration;
                float pulse = progress < .25f ? -Mathf.SmoothStep(0, 1, progress / .25f) :
                    progress < .6f ? Mathf.Lerp(-1, .6f, Mathf.SmoothStep(0, 1, (progress - .25f) / .35f)) :
                    .6f * (1 - Mathf.SmoothStep(0, 1, (progress - .6f) / .4f));
                float scale = 1 + .06f * pulse;
                var tile = RectOf(TappedTile(i));
                // Giữ hiệu ứng nhấp nháy ở chính giữa dù các pivot của lưới nằm ở góc trên trái.
                _tapOffsets[i] = tile.rect.center * (1 - scale) + Vector2.up * (pulse * Mathf.Min(5, _cellSize * .035f));
                tile.anchoredPosition += _tapOffsets[i];
                tile.localScale = Vector3.one * scale;
            }
        }

        private void RestoreTileTapPose(int index)
        {
            var tile = RectOf(TappedTile(index));
            tile.anchoredPosition -= _tapOffsets[index];
            tile.localScale = Vector3.one;
            _tapOffsets[index] = Vector2.zero;
        }

        private void RestoreTileTapPoses()
        {
            // Bố cục, đường đi và vùng tô nổi bật phải dùng vị trí của lưới khi đứng yên.
            for (int i = 0; i < _tapRemaining.Length; i++)
                if (_tapRemaining[i] > 0) RestoreTileTapPose(i);
        }

        internal void ClearTileTaps()
        {
            RestoreTileTapPoses();
            System.Array.Clear(_tapRemaining, 0, _tapRemaining.Length);
        }
    }
}

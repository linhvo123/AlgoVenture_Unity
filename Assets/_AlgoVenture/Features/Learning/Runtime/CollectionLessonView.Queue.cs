using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionLessonView
    {
        private readonly QueueTubeGraphic _queueTube;
        private float _queueCenterY, _queueTubeWidth;

        private void LayoutQueue(bool demo, bool portrait)
        {
            const float buttonHeight = 44;
            float start = demo ? 115 : 138;
            float end = _height - (demo ? DemoFooterInset + 12 : 30);
            float available = end - start;
            float gap = portrait ? 5 : 10;
            float rowGap = Mathf.Clamp(available * .18f, 32, 60);
            // Reserve space beyond both mouths for the card to travel outside the tube.
            float widthLimit = (_width - 56 - gap * (_size - 1)) / (_size + 1.3f);
            float heightLimit = (available - 87 - rowGap) / 2.14f;
            _tile = Mathf.Min(portrait ? 52 : 68, Mathf.Min(widthLimit, heightLimit));
            _tileHeight = _tile * 1.07f;
            _pitch = _tile + gap;
            _tubeX = _width / 2;
            _queueTubeWidth = (_size - 1) * _pitch + _tile + 22;
            float contentHeight = 2 * _tileHeight + rowGap + 87;
            float top = start + (available - contentHeight) / 2;
            _queueCenterY = top + 25 + _tileHeight / 2;
            float tubeHeight = _tileHeight + 17;
            Box(_queueTube.rectTransform, _tubeX - _queueTubeWidth / 2, _queueCenterY - tubeHeight / 2,
                _queueTubeWidth, tubeHeight);

            float tubeBottom = _queueCenterY + _tileHeight / 2;
            _railY = tubeBottom + rowGap + _tileHeight;
            Box(_rail.rectTransform, _tubeX - _queueTubeWidth / 2, _railY + 3, _queueTubeWidth, 3);
            Box(_trayLabel.rectTransform, _tubeX - 80, tubeBottom + (rowGap - 18) / 2, 160, 18);
            float buttonY = _railY + 18;
            if (_remove)
            {
                float buttonWidth = portrait ? 135 : 162;
                Box(RectOf(_mainAction), _tubeX - buttonWidth - 5, buttonY, buttonWidth, buttonHeight);
                Box(RectOf(_remove), _tubeX + 5, buttonY, buttonWidth, buttonHeight);
            }
            else Box(RectOf(_mainAction), _tubeX - 99, buttonY, 198, buttonHeight);

            _top.fontSize = _bottom.fontSize = portrait ? 13 : 15;
            _top.alignment = _bottom.alignment = TextAlignmentOptions.Center;
        }

        private float QueueX(int index) => _tubeX + (index - (_size - 1) * .5f) * _pitch;

        private void QueueEnds(int count, int first, int last)
        {
            _top.text = count == 0 ? "Front ∅" : count == 1 ? "Front / Rear" : "Front";
            _bottom.text = count == 0 ? "Rear ∅" : "Rear";
            _bottom.gameObject.SetActive(count != 1);
            PlaceEndLabel(_top, QueueX(count == 0 ? 0 : first));
            PlaceEndLabel(_bottom, QueueX(count == 0 ? _size - 1 : last));
        }

        private void PlaceEndLabel(TextMeshProUGUI label, float x)
        {
            const float width = 100;
            Box(label.rectTransform, Mathf.Clamp(x - width / 2, 4, _width - width - 4),
                _queueCenterY - _tileHeight / 2 - 32, width, 23);
        }

        private Vector2 QueuePath(Vector2 source, Vector2 target, bool add, float progress)
        {
            // Enqueue approaches Rear from the right. Dequeue clears Front to the left before dropping.
            float corridor = _tubeX + (add ? 1 : -1) * (_queueTubeWidth / 2 + _tile * .58f);
            var firstTurn = new Vector2(corridor, source.y);
            var secondTurn = new Vector2(corridor, target.y);
            return progress < 1f / 3f ? Ease(source, firstTurn, progress * 3) :
                progress < 2f / 3f ? Ease(firstTurn, secondTurn, progress * 3 - 1) :
                Ease(secondTurn, target, progress * 3 - 2);
        }
    }
}

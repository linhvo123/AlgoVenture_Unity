using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionLessonView
    {
        private readonly QueueTubeGraphic _queueTube;
        private float _queueCenterY, _queueTubeWidth;

        private void LayoutQueue(bool demo, bool narrow, bool shortScreen, float boardTop, float boardBottom)
        {
            bool lowDemo = demo && _height < 450;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            float gap = narrow ? (_size == 4 ? 10 : 6) : shortScreen ? (_size == 4 ? 16 : 6) : 18;
            float trayPadding = narrow ? 22 : shortScreen ? 34 : 40;
            const float rimOverhang = 20;
            float tubePadding = lowDemo ? 16 : shortScreen ? 24 : 34;
            float rowGap = lowDemo ? 26 : shortScreen ? 33 : narrow ? 56 : 68;
            float railOffset = shortScreen ? 8 : 12;
            float actionOffset = lowDemo ? 14 : shortScreen ? 18 : 47;
            float actionHeight = lowDemo ? 44 : ActionHeight;
            if (touch && shortScreen)
            {
                rowGap = 18;
                tubePadding = 12;
                actionOffset = 10;
                actionHeight = 44;
            }
            const float labelRoom = 18;
            // Fit the full card outside each mouth during an enqueue or dequeue.
            float widthLimit = (_width - 16 - trayPadding - rimOverhang - gap * (_size - 1)) / (_size + 2.16f);
            float fixedHeight = labelRoom + tubePadding + rowGap + actionOffset + actionHeight;
            if (touch && (!demo || lowDemo)) fixedHeight -= actionOffset + actionHeight;
            float heightLimit = (boardBottom - boardTop - fixedHeight) / 2;
            float cardLimit = shortScreen ? (_size == 4 ? 34 : 38) :
                narrow ? Mathf.Clamp(_width * .095f, 28, 50) : _size == 4 ? 64 : 68;
            _tile = Mathf.Min(cardLimit * _boardScale, Mathf.Min(widthLimit, heightLimit));
            if (touch) _tile = Mathf.Max(12, _tile);
            _pitch = _tile + gap;
            _tubeX = _width / 2;
            float railWidth = (_size - 1) * _pitch + _tile + trayPadding;
            _queueTubeWidth = railWidth + rimOverhang;
            float tubeHeight = _tile + tubePadding;
            float contentHeight = 2 * _tile + fixedHeight;
            float center = _height / 2 + (demo ? -34 : _remove ? 69 : 54);
            float top = Mathf.Clamp(center - contentHeight / 2 - labelRoom / 2, boardTop, boardBottom - contentHeight);
            float tubeTop = top + labelRoom;
            _queueCenterY = tubeTop + tubeHeight / 2;
            Box(_queueTube.rectTransform, _tubeX - _queueTubeWidth / 2, tubeTop, _queueTubeWidth, tubeHeight);

            float tubeBottom = tubeTop + tubeHeight;
            _railY = tubeBottom + rowGap + _tile;
            Box(_rail.rectTransform, _tubeX - railWidth / 2, _railY + railOffset, railWidth, 3 * _boardScale);
            Box(_trayLabel.rectTransform, _tubeX - 80, tubeBottom + (rowGap - 18) / 2, 160, 18);
            float actionX = touch && lowDemo ? _width - 66 : _tubeX;
            float actionY = touch && lowDemo ? boardTop : _railY + actionOffset;
            LayoutActions(actionX, actionY, Mathf.Min(260 * _boardScale, _width - 32),
                Mathf.Min(460 * _boardScale, _width - (demo ? 56 : 32)), actionHeight, narrow || shortScreen);
            if (touch && lowDemo)
            {
                Box(RectOf(_mainAction), _width - 128, boardTop, 120, 48);
                if (_remove) Box(RectOf(_remove), _width - 128, boardTop + 56, 120, 48);
            }

            _top.fontSize = _bottom.fontSize = (narrow || shortScreen ? 11 : 13) * _boardScale;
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
                _queueCenterY - _queueTube.rectTransform.rect.height / 2 - 25, width, 23);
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

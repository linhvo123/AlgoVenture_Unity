using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionLessonView
    {
        private readonly QueueTubeGraphic _queueTube;
        private float _queueCenterY, _queueTubeWidth;
        private float _queuePassageY;

        private void LayoutQueue(bool demo, bool narrow, bool shortScreen, float boardTop, float boardBottom)
        {
            bool lowDemo = demo && _height < 450;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            bool feedbackAbove = UsesQueueFeedbackRow(_width, demo);
            float gap = feedbackAbove ? 5 : narrow || shortScreen ? 6 : 12;
            float trayPadding = feedbackAbove ? 12 : narrow ? 16 : shortScreen ? 22 : 28;
            float rimOverhang = feedbackAbove ? 16 : 20;
            float tubePadding = lowDemo ? 12 : shortScreen ? 17 : 22;
            float passagePadding = shortScreen ? 8 : 16;
            const float railOffset = 4;
            const float actionOffset = 13;
            float actionHeight = demo ? (touch ? 48 : 44) : ActionHeight;
            if (touch && shortScreen)
            {
                tubePadding = 12;
                actionHeight = demo ? 48 : 44;
            }
            const float labelRoom = 32;
            float labelAndFeedback = labelRoom + (feedbackAbove ? QueueFeedbackRow : 0);
            // Chừa đủ chỗ cho toàn bộ thẻ nằm ngoài mỗi đầu ống khi thực hiện Enqueue hoặc Dequeue.
            float widthLimit = (_width - 16 - trayPadding - rimOverhang - gap * (_size - 1)) / (_size + 2.16f);
            if (!feedbackAbove)
                widthLimit = Mathf.Min(widthLimit,
                    (_width - 2 * QueueFeedbackSpace(_width) - trayPadding - rimOverhang - gap * (_size - 1)) / _size);
            float fixedHeight = labelAndFeedback + tubePadding + passagePadding + actionOffset + actionHeight;
            if (touch && (!demo || lowDemo)) fixedHeight -= actionOffset + actionHeight;
            float heightLimit = (boardBottom - boardTop - fixedHeight) / 3;
            float cardLimit = shortScreen ? 60 : narrow ? 76 : 104;
            _tile = Mathf.Max(1, Mathf.Min(cardLimit * _boardScale, widthLimit, heightLimit));
            _pitch = _tile + gap;
            _tubeX = _width / 2;
            float railWidth = (_size - 1) * _pitch + _tile + trayPadding;
            _queueTubeWidth = railWidth + rimOverhang;
            float tubeHeight = _tile + tubePadding;
            float contentHeight = 3 * _tile + fixedHeight;
            float center = _height / 2 + (demo ? -34 : _remove ? 69 : 54);
            float top = Mathf.Clamp(center - contentHeight / 2 - labelRoom / 2, boardTop, boardBottom - contentHeight);
            float tubeTop = top + labelAndFeedback;
            _queueCenterY = tubeTop + tubeHeight / 2;
            Box(_queueTube.rectTransform, _tubeX - _queueTubeWidth / 2, tubeTop, _queueTubeWidth, tubeHeight);

            float tubeBottom = tubeTop + tubeHeight;
            _queuePassageY = tubeBottom + (_tile + passagePadding) / 2;
            _railY = tubeBottom + 2 * _tile + passagePadding;
            Box(_rail.rectTransform, _tubeX - railWidth / 2, _railY + railOffset, railWidth, 3 * _boardScale);
            float actionX = touch && lowDemo ? _width - 66 : _tubeX;
            float actionY = touch && lowDemo ? boardTop : _railY + actionOffset;
            LayoutActions(actionX, actionY, Mathf.Min(demo ? 168 : 260 * _boardScale, _width - 32),
                Mathf.Min(demo ? 296 : 460 * _boardScale, _width - (demo ? 56 : 32)), actionHeight, narrow || shortScreen);
            if (touch && lowDemo)
            {
                Box(RectOf(_mainAction), _width - 128, boardTop, 120, 48);
                if (_remove) Box(RectOf(_remove), _width - 128, boardTop + 56, 120, 48);
            }

            _top.fontSize = _bottom.fontSize = (narrow || shortScreen ? 13 : 16) * _boardScale;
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
                _queueCenterY - _queueTube.rectTransform.rect.height / 2 - 31, width, 23);
        }

        private Vector2 QueuePath(Vector2 source, Vector2 target, bool add, float progress)
        {
            // Enqueue tiến tới Rear từ bên phải. Dequeue dịch thẻ qua khỏi Front về bên trái trước khi hạ xuống.
            Vector2 tray = add ? source : target, tube = add ? target : source;
            float corridor = _tubeX + (add ? 1 : -1) * (_queueTubeWidth / 2 + _tile * .58f);
            float leg = (add ? progress : 1 - progress) * 4;
            var aboveTray = new Vector2(tray.x, _queuePassageY);
            var belowMouth = new Vector2(corridor, _queuePassageY);
            var besideTube = new Vector2(corridor, tube.y);
            return leg < 1 ? Ease(tray, aboveTray, leg) : leg < 2 ? Ease(aboveTray, belowMouth, leg - 1) :
                leg < 3 ? Ease(belowMouth, besideTube, leg - 2) : Ease(besideTube, tube, leg - 3);
        }
    }
}

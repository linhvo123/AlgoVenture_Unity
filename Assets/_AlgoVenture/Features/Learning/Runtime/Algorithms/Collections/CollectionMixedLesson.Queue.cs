using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private const float QueueLabelHeight = 22, QueueLabelGap = 8, QueueClearance = 4;
        private QueueTubeGraphic _queueTube;
        private TextMeshProUGUI _queueFront, _queueRear;
        private Rect _queueBounds;
        private float _queueGap, _queuePassageY;

        private void BuildQueue(Transform stage)
        {
            _queueTube = Rect(stage, "Queue tube").gameObject.AddComponent<QueueTubeGraphic>();
            _queueTube.raycastTarget = false;
            _queueFront = _ui.Text(stage, "Front label", "Front", 15, true);
            _queueRear = _ui.Text(stage, "Rear label", "Rear", 15, true);
        }

        private void LayoutQueue(Rect area, float buttonHeight)
        {
            bool compact = area.width < 560;
            bool shortScreen = area.height < 260;
            float padding = compact ? 12 : 18;
            float tubePadding = shortScreen ? 16 : 24;
            _queueGap = compact ? 5 : 10;
            int capacity = _board.Capacity;
            float tileWidth = (area.width - 2 * (padding + QueueClearance) - (capacity - 1) * _queueGap) / (capacity + 2);
            float feedbackRow = 0;
            if (CollectionLessonView.UsesQueueFeedbackRow(_ui.Stage.rect.width, _demo))
                feedbackRow = CollectionLessonView.QueueFeedbackRow;
            else
            {
                float feedbackWidth = CollectionLessonView.QueueFeedbackSpace(area.width);
                tileWidth = Mathf.Min(tileWidth, (area.width - 2 * (padding + feedbackWidth) - (capacity - 1) * _queueGap) / capacity);
            }
            float aboveTube = feedbackRow + QueueLabelHeight + QueueLabelGap;
            float chrome = aboveTube + tubePadding + 2 * QueueClearance + MaxTrayLift + TrayChromeHeight + buttonHeight;
            float tileHeight = (area.height - chrome) / 3;
            _cardTile = Mathf.Max(1, Mathf.Min(124, tileWidth, tileHeight));

            float tubeWidth = capacity * _cardTile + (capacity - 1) * _queueGap + 2 * padding;
            float tubeHeight = _cardTile + tubePadding;
            float trayWidth = Mathf.Max(tubeWidth, capacity * _cardTile + (capacity - 1) * CardGap);
            float contentHeight = chrome + 3 * _cardTile;
            float contentTop = area.y + Mathf.Max(0, (area.height - contentHeight) / 2);
            _queueBounds = new Rect(area.center.x - tubeWidth / 2, contentTop + aboveTube, tubeWidth, tubeHeight);
            Box(_queueTube.rectTransform, _queueBounds.x, _queueBounds.y, tubeWidth, tubeHeight);
            _queueFront.fontSize = _queueRear.fontSize = compact ? 15 : 18;

            float left = area.center.x - trayWidth / 2;
            _queuePassageY = _queueBounds.yMax + QueueClearance + _cardTile / 2;
            float actionTop = LayoutTray(left, _queuePassageY + _cardTile / 2 + QueueClearance + MaxTrayLift, trayWidth, capacity);
            float actionsWidth = Mathf.Min(_demo ? 340 : 504, area.width);
            LayoutActions(area.center.x - actionsWidth / 2, actionTop, actionsWidth, buttonHeight);
        }

        private void LayoutQueueCards()
        {
            if (_queueBounds.width <= 0) return;
            int count = _board.Cards.Count;
            float pitch = _cardTile + _queueGap;
            float center = _queueBounds.center.x;
            // Cả Enqueue và Dequeue đều dồn các thẻ còn lại sang trái nửa bước.
            float first = QueueFrontCenter(count).x + (1 - ContainerShift) * pitch / 2;
            for (int i = 0; i < count; i++)
            {
                BoxCard(_cards[i], _numbers[i], new Vector2(first + i * pitch, _queueBounds.center.y));
            }

            const float labelWidth = 54;
            float y = _queueBounds.y - QueueLabelGap - QueueLabelHeight;
            if (_demo && count > 0)
            {
                _queueFront.text = count == 1 ? "Front / Rear" : "Front";
                _queueRear.gameObject.SetActive(count > 1);
                float frontWidth = count == 1 ? 110 : labelWidth;
                Box(_queueFront.rectTransform, first - frontWidth / 2, y, frontWidth, QueueLabelHeight);
                Box(_queueRear.rectTransform, first + (count - 1) * pitch - labelWidth / 2, y, labelWidth, QueueLabelHeight);
                return;
            }
            _queueFront.text = "Front";
            _queueRear.gameObject.SetActive(true);
            Box(_queueFront.rectTransform, Mathf.Min(_queueBounds.x, center - labelWidth - 3), y, labelWidth, QueueLabelHeight);
            Box(_queueRear.rectTransform, Mathf.Max(_queueBounds.xMax - labelWidth, center + 3), y, labelWidth, QueueLabelHeight);
        }

        private Vector2 QueueFrontCenter(int count) => _queueBounds.center -
            new Vector2(Mathf.Max(0, count - 1) * (_cardTile + _queueGap) / 2, 0);
    }
}

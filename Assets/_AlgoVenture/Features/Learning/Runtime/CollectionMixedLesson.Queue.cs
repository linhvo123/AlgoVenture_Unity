using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private const float QueueLabelHeight = 22;
        private QueueTubeGraphic _queueTube;
        private TextMeshProUGUI _queueFront, _queueRear;
        private Rect _queueBounds;
        private float _queueTile, _queueGap;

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
            float sectionGap = shortScreen ? 9 : 22;
            float feedbackHeight = shortScreen ? 22 : 30;
            float padding = compact ? 17 : 26;
            float tubePadding = shortScreen ? 16 : 24;
            _queueGap = compact ? 5 : 10;
            int capacity = _level + 4;
            float tileWidth = (area.width - 2 * padding - (capacity - 1) * _queueGap) / capacity;
            float chrome = QueueLabelHeight + tubePadding + sectionGap + TrayChromeHeight + buttonHeight + 6 + feedbackHeight;
            float tileHeight = (area.height - chrome) / 1.75f;
            _queueTile = Mathf.Max(8, Mathf.Min(78, tileWidth, tileHeight));

            float tubeWidth = capacity * _queueTile + (capacity - 1) * _queueGap + 2 * padding;
            float tubeHeight = _queueTile + tubePadding;
            float trayWidth = Mathf.Min(area.width, 504);
            float trayTile = TrayTile(trayWidth, _queueTile * .75f);
            float contentHeight = chrome + _queueTile + trayTile;
            float contentTop = area.y + Mathf.Max(0, (area.height - contentHeight) / 2);
            _queueBounds = new Rect(area.center.x - tubeWidth / 2, contentTop + QueueLabelHeight, tubeWidth, tubeHeight);
            Box(_queueTube.rectTransform, _queueBounds.x, _queueBounds.y, tubeWidth, tubeHeight);
            _queueFront.fontSize = _queueRear.fontSize = compact ? 13 : 15;

            float left = area.center.x - trayWidth / 2;
            float actionTop = LayoutTray(left, _queueBounds.yMax + sectionGap, trayWidth, trayTile);
            LayoutActions(left, actionTop, trayWidth, buttonHeight);
            Box(_feedback.rectTransform, left, actionTop + buttonHeight + 6, trayWidth, feedbackHeight);
            _feedback.fontSize = compact ? 13 : 16;
        }

        private void LayoutQueueCards()
        {
            if (_queueBounds.width <= 0) return;
            int count = _board.Cards.Count;
            float pitch = _queueTile + _queueGap;
            float center = _queueBounds.center.x;
            float first = center - Mathf.Max(0, count - 1) * pitch / 2;
            for (int i = 0; i < count; i++)
            {
                Box(_cards[i].rectTransform, first + i * pitch - _queueTile / 2, _queueBounds.center.y - _queueTile / 2, _queueTile, _queueTile);
                _numbers[i].fontSize = Mathf.Min(38, _queueTile * .5f);
            }

            const float labelWidth = 58;
            float y = _queueBounds.y - QueueLabelHeight;
            float last = center + (center - first);
            Box(_queueFront.rectTransform, Mathf.Min(first - labelWidth / 2, center - labelWidth), y, labelWidth, QueueLabelHeight);
            Box(_queueRear.rectTransform, Mathf.Max(last - labelWidth / 2, center), y, labelWidth, QueueLabelHeight);
        }
    }
}

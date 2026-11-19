using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private const float StackPadding = 10;
        private CollectionLessonView.StackTube _stackTube;
        private TextMeshProUGUI _stackTop, _stackBottom;
        private Rect _stackBounds;
        private float _stackTile, _stackEndLabelWidth;

        private void BuildStack(Transform stage)
        {
            _stackTube = new CollectionLessonView.StackTube(stage);
            _stackTop = _ui.Text(stage, "Top label", "Top", 14, true);
            _stackTop.alignment = TextAlignmentOptions.MidlineLeft;
            _stackBottom = _ui.Text(stage, "Bottom label", "Bottom", 14, true);
        }

        private void LayoutStack(Rect area, float buttonHeight)
        {
            bool compact = area.width < 560;
            float trayWidth = area.width * (compact ? .53f : .56f);
            float tubeLane = trayWidth + (compact ? 12 : 36);
            bool narrowTray = trayWidth < 326;
            bool column = narrowTray && area.height >= 264;
            bool footer = narrowTray && !column;
            float bottom = area.yMax - (footer ? buttonHeight + 10 : 0);
            _stackEndLabelWidth = compact ? 32 : 54;
            float tubeSpace = area.width - tubeLane - _stackEndLabelWidth - 6;
            int capacity = _board.Capacity;
            float tileHeight = (bottom - area.y - 24 - 2 * StackPadding - (capacity - 1) * CardGap) / capacity;
            _stackTile = Mathf.Max(8, Mathf.Min(compact ? 61 : 78, tubeSpace - 2 * StackPadding, tileHeight));
            float tubeWidth = _stackTile + 2 * StackPadding;
            float tubeHeight = capacity * _stackTile + (capacity - 1) * CardGap + 2 * StackPadding;
            float tubeTop = area.y + Mathf.Max(0, (bottom - area.y - tubeHeight - 24) / 2);
            _stackBounds = new Rect(area.x + tubeLane + (tubeSpace - tubeWidth) / 2, tubeTop, tubeWidth, tubeHeight);
            _stackTube.Layout(_stackBounds, 3, 4);
            _stackTop.fontSize = _stackBottom.fontSize = compact ? 12 : 15;
            Box(_stackBottom.rectTransform, _stackBounds.center.x - 40, _stackBounds.yMax + 3, 80, 20);

            float actionsHeight = column ? _actions.Length * buttonHeight + (_actions.Length - 1) * ButtonGap : buttonHeight;
            float feedbackHeight = _demo ? (compact ? 38 : 26) : 0;
            int trayColumns = narrowTray && capacity == CardSlots ? 4 : capacity;
            float tile = TrayTile(trayWidth, _stackTile, trayColumns);
            float trayHeight = TrayChromeHeight + TrayCardsHeight(tile, trayColumns) + feedbackHeight
                + (footer ? 0 : actionsHeight + 8);
            float trayTop = area.y + Mathf.Max(0, (bottom - area.y - trayHeight) / 2);
            float actionTop = LayoutTray(area.x, trayTop, trayWidth, tile, trayColumns);
            LayoutActions(area.x, footer ? bottom + 10 : actionTop, footer ? area.width : trayWidth, buttonHeight, column);
            if (_demo) Box(_feedback.rectTransform, area.x, actionTop + (footer ? 0 : actionsHeight + 6), trayWidth, feedbackHeight);
        }

        private void LayoutStackCards()
        {
            if (_stackBounds.width <= 0) return;
            int count = _board.Cards.Count;
            float pitch = _stackTile + CardGap;
            // Anchor the bottom card to the base. Push and pop only move the top of the stack.
            float topCardY = _stackBounds.yMax - StackPadding - _stackTile - Mathf.Max(0, count - 1) * pitch;
            for (int i = 0; i < count; i++)
            {
                Box(_cards[i].rectTransform, _stackBounds.center.x - _stackTile / 2, topCardY + i * pitch, _stackTile, _stackTile);
                _numbers[i].fontSize = Mathf.Min(38, _stackTile * .5f);
            }
            Box(_stackTop.rectTransform, _stackBounds.xMax + 5, topCardY + (_stackTile - 20) / 2, _stackEndLabelWidth, 20);
        }
    }
}

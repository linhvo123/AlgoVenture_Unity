using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private const float StackPadding = 8, StackCardGap = 5, StackLabelRoom = 22, StackClearance = 4;
        private CollectionLessonView.StackTube _stackTube;
        private TextMeshProUGUI _stackTop, _stackBottom;
        private Rect _stackBounds;
        private float _stackPassageX, _stackEndLabelWidth;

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
            int capacity = _board.Capacity;
            bool touchPortrait = !_demo && compact && area.height >= 350 &&
                UnityEngine.Device.Application.isMobilePlatform;
            int compactColumns = touchPortrait ? (capacity <= 4 ? 2 : 3)
                : compact && area.height >= 460 && capacity > 4 ? 3 : 4;
            if (touchPortrait) area.height -= buttonHeight + 10;
            int columns = area.width < 660 ? Mathf.Min(compactColumns, capacity) : capacity;
            int rows = (capacity + columns - 1) / columns;
            float feedbackHeight = _demo ? (compact ? 54 : 36) : 0;
            _stackEndLabelWidth = compact ? 40 : 54;
            float minimumTrayWidth = compact ? 145 : 270;
            float roomForCards = area.width - _stackEndLabelWidth - 5 - 2 * (StackPadding + StackClearance);
            float stackWidthPerCard = Mathf.Min((roomForCards - (columns - 1) * CardGap) / (columns + 2),
                (roomForCards - minimumTrayWidth) / 2);
            float stackHeightPerCard = (area.height - StackLabelRoom - 2 * StackPadding - (capacity - 1) * StackCardGap - StackClearance) / (CollectionLessonView.StackCardAspect * (capacity + 1));
            float trayFixedHeight = TrayChromeHeight + (touchPortrait ? 0 : buttonHeight) + feedbackHeight
                + MaxTrayLift + StackClearance + (rows - 1) * 2 * CardGap;
            float trayHeightPerCard = (area.height - trayFixedHeight) / (CollectionLessonView.StackCardAspect * 2 * rows);
            _cardTile = Mathf.Max(1, Mathf.Min(124, stackWidthPerCard, stackHeightPerCard, trayHeightPerCard));

            float trayWidth = Mathf.Max(minimumTrayWidth, columns * _cardTile + (columns - 1) * CardGap);
            float tubeWidth = _cardTile + 2 * StackPadding;
            float tubeHeight = capacity * CardHeight + (capacity - 1) * StackCardGap + 2 * StackPadding;
            float passageWidth = _cardTile + 2 * StackClearance;
            float contentWidth = trayWidth + passageWidth + tubeWidth + 5 + _stackEndLabelWidth;
            float left = area.center.x - contentWidth / 2;
            _stackPassageX = left + trayWidth + passageWidth / 2;
            float aboveTube = CardHeight + StackClearance;
            float tubeTop = area.y + aboveTube + Mathf.Max(0, (area.height - aboveTube - tubeHeight - StackLabelRoom) / 2);
            _stackBounds = new Rect(left + trayWidth + passageWidth, tubeTop, tubeWidth, tubeHeight);
            _stackTube.Layout(_stackBounds, 3, 4);
            _stackBottom.fontSize = compact ? 15 : 18;
            FitDemoLabel(_stackTop, _stackBottom.fontSize, 12);
            Box(_stackBottom.rectTransform, _stackBounds.center.x - 40, _stackBounds.yMax + 3, 80, 18);

            float aboveTray = CardHeight + MaxTrayLift + StackClearance;
            float trayHeight = CardHeight + (rows - 1) * TrayRowPitch + TrayChromeHeight + (touchPortrait ? 0 : buttonHeight) + feedbackHeight;
            float trayTop = area.y + aboveTray + Mathf.Max(0, (area.height - aboveTray - trayHeight) / 2);
            float actionTop = LayoutTray(left, trayTop, trayWidth, columns);
            float actionsWidth = Mathf.Min(504, touchPortrait ? area.width : trayWidth);
            LayoutActions(touchPortrait ? area.center.x - actionsWidth / 2 : left + (trayWidth - actionsWidth) / 2,
                touchPortrait ? area.yMax + 10 : actionTop, actionsWidth, buttonHeight);
            if (_demo) LayoutFeedbackCaption(left, actionTop + buttonHeight, trayWidth, feedbackHeight);
        }

        private void LayoutStackCards()
        {
            if (_stackBounds.width <= 0) return;
            int count = _board.Cards.Count;
            // Anchor the bottom card to the base. Push and pop only move the top of the stack.
            Vector2 topCard = StackTopCenter(count);
            for (int i = 0; i < count; i++)
                BoxCard(_cards[i], _numbers[i], topCard + new Vector2(0, i * (CardHeight + StackCardGap)));
            Box(_stackTop.rectTransform, _stackBounds.xMax + 5, topCard.y - 10, _stackEndLabelWidth, 20);
        }

        private Vector2 StackTopCenter(int count) => new(_stackBounds.center.x,
            _stackBounds.yMax - StackPadding - CardHeight / 2 - Mathf.Max(0, count - 1) * (CardHeight + StackCardGap));
    }
}

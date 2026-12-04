using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private static readonly float[] DemoSpeeds = { 1, 1.5f, 2 };
        private static readonly string[] DemoSpeedLabels = { "1x", "1.5x", "2x" };
        private readonly Button[] _demoActions = new Button[3];
        private RectTransform _footer;
        private TextMeshProUGUI _demoOperations, _demoPosition, _complexity;
        private Image _demoTrack, _demoFill, _demoHand;
        private Button _demoSpeedButton;
        private int _demoStep, _demoSpeed;
        private float _demoDelay;
        private bool _demoPlaying;
        private IReadOnlyList<(CollectionOperation Operation, int? Card)> DemoMoves => CollectionMixedDemo.Moves(_queue);
        private const int FirstMove = CollectionLessonView.DemoIntroCount + 1;
        private int LastDemoStep => FirstMove + DemoMoves.Count;

        private void BuildDemoControls(Transform stage)
        {
            _footer = Rect(stage, "Demo controls");
            _demoOperations = _ui.Text(_footer, "Total steps", "", 14);
            _demoOperations.alignment = TextAlignmentOptions.MidlineLeft;
            _complexity = _ui.Text(_footer, "Complexity", "Độ phức tạp: <b>O(1)</b> mỗi thao tác", 17);
            _complexity.alignment = TextAlignmentOptions.MidlineRight;
            _demoPosition = _ui.Text(_footer, "Demo position", "", 14, true);
            _demoActions[0] = _ui.Action(_footer, "Previous step", null, "icon-previous", () => StepDemo(-1));
            _demoActions[1] = _ui.Action(_footer, "Play demo", "", "icon-play", ToggleDemoPlayback);
            _demoActions[2] = _ui.Action(_footer, "Next step", null, "icon-next", () => StepDemo(1));
            _demoSpeedButton = _ui.Action(_footer, "Demo speed", "", null, () =>
            {
                if (Paused) return;
                _demoSpeed = (_demoSpeed + 1) % DemoSpeeds.Length;
                RenderDemoControls();
            });
            _demoTrack = _ui.Art(_footer, "Progress track", "track", true);
            _demoFill = _ui.Art(_footer, "Progress fill", "fill", true);
            _demoHand = CollectionLessonView.Block(stage, "Tay demo", Color.white);
            _demoHand.sprite = Resources.Load<Sprite>("Search/tap-hand");
            _demoHand.preserveAspect = true;
        }

        private void ConfigureModeControls()
        {
            foreach (var button in _actions)
            {
                button.interactable = !_demo;
                var colors = button.colors;
                colors.disabledColor = _demo ? Color.white : ColorBlock.defaultColorBlock.disabledColor;
                button.colors = colors;
            }
            _footer.gameObject.SetActive(_demo);
            _status.gameObject.SetActive(!_demo);
            _demoHand.gameObject.SetActive(false);
        }

        private void ToggleDemoPlayback()
        {
            if (!_demo || Paused) return;
            if (_demoStep == LastDemoStep)
            {
                Next();
                return;
            }
            _demoPlaying = !_demoPlaying;
            if (_demoPlaying && _demoDelay <= 0)
                SeekDemoStep(1, true);
            else RenderDemoControls();
        }

        private void StepDemo(int direction) => SeekDemoStep(direction, false);

        private void SeekDemoStep(int direction, bool keepPlaying)
        {
            if (!_demo || Paused) return;
            LandCard(playSound: false);
            _demoPlaying = keepPlaying;
            int previous = _demoStep;
            _demoStep = direction > 0 && previous == LastDemoStep ? 0
                : Mathf.Clamp(previous + direction, 0, LastDemoStep);
            if (_demoStep == LastDemoStep) _demoPlaying = false;
            _demoDelay = _demoStep < FirstMove ? 4.2f : 2.8f;

            int moveCount = Mathf.Clamp(_demoStep - FirstMove + 1, 0, DemoMoves.Count);
            bool animate = _demoStep == previous + 1 && _demoStep >= FirstMove && _demoStep < LastDemoStep;
            _selectedTray = null;
            if (animate && DemoMoves[moveCount - 1].Card is int card)
                _vacatedTraySlot = FindTraySlot(card);
            _round.SeekMixedDemo(moveCount);
            _queueLeavingFront = animate && _queue && DemoMoves[moveCount - 1].Operation == _board.Remove;
            Render();

            if (!animate) return;
            var move = DemoMoves[moveCount - 1];
            PulseAction(DemoActionIndex(move.Operation));
            if (CollectionExercise.IsPeek(move.Operation)) Sound(_peekSound);
            else StartCardMotion(move.Card.HasValue, 0);
        }

        private string DemoCaption()
        {
            if (_demoStep < CollectionLessonView.DemoIntroCount)
                return CollectionLessonView.DemoIntroduction(_queue, _demoStep);
            if (_demoStep < FirstMove) return GoalText();
            if (_demoStep == LastDemoStep) return DemoComplexity.Text(_lesson);

            var move = DemoMoves[_demoStep - FirstMove];
            if (_board.Finished) return "Dãy thẻ đã đúng thứ tự.";
            if (move.Card is int card)
                return _queue ? $"Chọn thẻ {_board.Values[card]} trong khay, rồi bấm ENQUEUE để đưa vào Rear."
                    : $"Chọn thẻ {_board.Values[card]} trong khay, rồi bấm PUSH để đặt lên Top.";
            if (CollectionExercise.IsPeek(move.Operation))
                return _queue ? $"PEEK cho thấy thẻ {_board.Values[_board.EndIndex]} ở Front. Thẻ vẫn ở đó."
                    : $"PEEK cho thấy thẻ {_board.Values[_board.EndIndex]} ở Top. Thẻ vẫn ở đó.";
            return _queue ? "DEQUEUE chuyển thẻ ở Front về khay. Có thể dùng thẻ đó để xếp lại hàng."
                : "POP chuyển thẻ ở Top về khay. Có thể dùng thẻ đó để xếp lại ngăn xếp.";
        }

        private int DemoActionIndex(CollectionOperation operation) =>
            operation == _board.Add ? 0 : operation == _board.Remove ? 1 : 2;

        private void RenderDemoControls()
        {
            bool finished = _demoStep == LastDemoStep;
            _demoOperations.text = DemoStepTotal(_board.Steps);
            _demoPosition.text = $"{_demoStep + 1}/{LastDemoStep + 1}";
            Label(_demoSpeedButton).text = DemoSpeedLabels[_demoSpeed];
            _demoActions[0].interactable = _demoStep > 0;
            _demoActions[2].transform.Find("Icon").GetComponent<Image>().sprite = _ui.Sprite(finished ? "icon-replay" : "icon-next");
            _ui.WebDemoPlay(_demoActions[1], finished ? _ui.DemoChallengeLabel("Tự mình thử")
                : _demoPlaying ? "Tạm dừng" : _demoStep == 0 ? "Bắt đầu" : "Tiếp tục", _demoPlaying, finished);
            RenderDemoProgress(_demoTrack, _demoFill, (float)_demoStep / LastDemoStep);
        }

        private void LayoutDemoHand()
        {
            bool visible = _demoStep < CollectionLessonView.DemoIntroCount ||
                _demoStep >= FirstMove && _demoStep < LastDemoStep && !_board.Finished;
            _demoHand.gameObject.SetActive(visible);
            if (!visible) return;
            _demoHand.transform.SetAsLastSibling();
            RectTransform target;
            if (_demoStep < FirstMove)
                target = (_queue ? (_demoStep == 1 ? _queueRear : _queueFront) : _stackTop).rectTransform;
            else
                target = RectOf(_actions[DemoActionIndex(DemoMoves[_demoStep - FirstMove].Operation)]);
            var point = CardBounds(target).center;
            float footerTop = -_footer.anchoredPosition.y;
            const float width = 32, height = 38;
            Box(_demoHand.rectTransform, Mathf.Clamp(point.x + 4, 0, _ui.Stage.rect.width - width),
                Mathf.Min(point.y, footerTop - height - 2), width, height);
        }
    }
}

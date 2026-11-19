using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private static readonly int[] DemoValues = { 8, 14, 15, 10 };
        private static readonly (CollectionOperation Operation, int? Card)[] StackDemoMoves =
        {
            (CollectionOperation.Pop, null), (CollectionOperation.Pop, null),
            (CollectionOperation.Pop, null), (CollectionOperation.Pop, null),
            (CollectionOperation.Push, 2), (CollectionOperation.Push, 1),
            (CollectionOperation.Push, 3), (CollectionOperation.Push, 0)
        };
        private static readonly (CollectionOperation Operation, int? Card)[] QueueDemoMoves =
        {
            (CollectionOperation.Dequeue, null), (CollectionOperation.Dequeue, null),
            (CollectionOperation.Dequeue, null), (CollectionOperation.Dequeue, null),
            (CollectionOperation.Enqueue, 2), (CollectionOperation.Enqueue, 1),
            (CollectionOperation.Enqueue, 3), (CollectionOperation.Enqueue, 0)
        };

        private readonly Button[] _demoActions = new Button[3];
        private int _demoStep;
        private float _demoDelay;
        private bool _demoPlaying;
        private string DemoOrder => _queue ? SortDirection.Descending : SortDirection.Ascending;
        private (CollectionOperation Operation, int? Card)[] DemoMoves => _queue ? QueueDemoMoves : StackDemoMoves;

        private void BuildDemoControls(Transform stage)
        {
            _demoActions[0] = _ui.Action(stage, "Previous step", null, "icon-previous", () => StepDemo(-1));
            _demoActions[1] = _ui.Action(stage, "Play demo", "Phát", "icon-play", ToggleDemoPlayback);
            _demoActions[2] = _ui.Action(stage, "Next step", null, "icon-next", () => StepDemo(1));
        }

        private void ConfigureModeControls()
        {
            foreach (var button in _actions) button.gameObject.SetActive(!_demo);
            foreach (var button in _demoActions) button.gameObject.SetActive(_demo);
            _feedback.gameObject.SetActive(_demo);
            if (_demo) RenderDemoCue();
        }

        private void ToggleDemoPlayback()
        {
            if (_ended || Paused) return;
            _demoPlaying = !_demoPlaying;
            if (_demoPlaying) _demoDelay = .15f;
            _ui.WebDemoPlay(_demoActions[1], _demoPlaying ? "Tạm dừng" : "Phát", _demoPlaying, false);
        }

        private void StepDemo(int direction)
        {
            if (!_demo || _ended || Paused) return;
            var moves = DemoMoves;
            int next = Mathf.Clamp(_demoStep + direction, 0, moves.Length);
            if (next == _demoStep) return;
            if (direction < 0) _demoPlaying = false;
            _demoStep = next;
            _board = new CollectionMixedExercise(_queue, 0, DemoValues, DemoOrder);
            for (int i = 0; i < next; i++)
                _board.Apply(moves[i].Operation, moves[i].Card);

            _services.Audio.PlayTap();
            _demoDelay = 2.3f;
            if (_board.Finished)
            {
                _demoPlaying = false;
                _selectedTray = null;
                _feedback.text = "Dãy thẻ đã đúng thứ tự.";
                Render();
                Finish(true);
                return;
            }
            RenderDemoCue();
            Render();
        }

        private void RenderDemoCue()
        {
            _demoActions[0].interactable = _demoStep > 0;
            _ui.WebDemoPlay(_demoActions[1], _demoPlaying ? "Tạm dừng" : "Phát", _demoPlaying, false);
            var move = DemoMoves[_demoStep];
            _selectedTray = move.Card;
            if (_demoStep == 0)
            {
                _feedback.text = _queue ? "Lấy từng thẻ từ đầu hàng ra khay."
                    : "Lấy từng thẻ từ đỉnh Stack ra khay.";
            }
            else if (move.Card is int card)
                _feedback.text = $"Chọn thẻ {_board.Values[card]} trong khay và thêm vào {GameLanguage.Text(_queue ? "cuối hàng" : "đỉnh")}.";
            else
                _feedback.text = $"Lấy thẻ {_board.Values[_board.EndIndex]} ở {GameLanguage.Text(_queue ? "đầu hàng" : "đỉnh")} ra khay.";
        }
    }
}

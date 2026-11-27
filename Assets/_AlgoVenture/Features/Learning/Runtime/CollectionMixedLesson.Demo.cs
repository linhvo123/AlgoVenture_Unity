using System.Collections.Generic;
using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson
    {
        private readonly Button[] _demoActions = new Button[3];
        private int _demoStep;
        private float _demoDelay;
        private bool _demoPlaying;
        private IReadOnlyList<(CollectionOperation Operation, int? Card)> DemoMoves => CollectionMixedDemo.Moves(_queue);

        private void BuildDemoControls(Transform stage)
        {
            _demoActions[0] = _ui.Action(stage, "Previous step", null, "icon-previous", () => StepDemo(-1));
            _demoActions[1] = _ui.Action(stage, "Play demo", "Phát", "icon-play", ToggleDemoPlayback);
            _demoActions[2] = _ui.Action(stage, "Next step", null, "icon-next", () => StepDemo(1));
        }

        private void LayoutFeedbackCaption(float left, float top, float width, float height)
        {
            _feedback.enableAutoSizing = true;
            _feedback.fontSizeMin = 15;
            _feedback.fontSizeMax = 21;
            Box(_feedback.rectTransform, left, top, width, height);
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
            int next = Mathf.Clamp(_demoStep + direction, 0, moves.Count);
            if (next == _demoStep) return;
            if (direction < 0) _demoPlaying = false;
            _demoStep = next;
            _round.SeekMixedDemo(next);

            _services.Audio.PlayTap();
            _demoDelay = 2.3f;
            if (_board.Finished)
            {
                _demoPlaying = false;
                _selectedTray = null;
                _feedback.text = "Dãy thẻ đã đúng thứ tự.";
                Render();
                Finish();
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
            string end = GameLanguage.Text(_queue ? "đầu hàng" : "đỉnh");
            if (CollectionExercise.IsPeek(move.Operation))
                _feedback.text = $"Dùng PEEK để xem số trên thẻ ở {end}.";
            else if (move.Card is int card)
                _feedback.text = $"Chọn thẻ {_board.Values[card]} trong khay và thêm vào {GameLanguage.Text(_queue ? "cuối hàng" : "đỉnh")}.";
            else
                _feedback.text = $"Lấy thẻ {_board.Values[_board.EndIndex]} ở {end} ra khay.";
        }
    }
}

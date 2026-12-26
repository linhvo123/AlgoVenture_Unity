using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    // Mỗi màn tạo một bộ điều khiển. Bài học quyết định khi nào được chuyển bước hoặc vào thử thách.
    internal sealed class DemoControlsView
    {
        internal enum PlayIcon { NextOnFinish, PlayPause, SeparateImage, None }

        private readonly BubbleLessonView _ui;
        private readonly Image _playIcon;
        private readonly PlayIcon _iconStyle;
        private readonly Image _track, _fill, _nextIcon;
        internal RectTransform Root { get; }
        internal TextMeshProUGUI Operations { get; }
        internal TextMeshProUGUI Complexity { get; }
        internal TextMeshProUGUI Position { get; }
        internal Button Previous { get; }
        internal Button Play { get; }
        internal Button Next { get; }
        internal Button Speed { get; }
        internal float Top => -Root.anchoredPosition.y;

        internal DemoControlsView(BubbleLessonView ui, Action previous, Action play, Action next, Action cycleSpeed,
            string complexity = "", PlayIcon icon = PlayIcon.NextOnFinish, bool vietnameseNames = false,
            bool showOperations = true)
        {
            _ui = ui;
            _iconStyle = icon;
            Root = Rect(ui.Stage, vietnameseNames ? "Điều khiển demo" : "Demo controls");
            if (showOperations)
            {
                Operations = ui.Text(Root, vietnameseNames ? "Tổng số bước" : "Step count", "", 14);
                Operations.alignment = TextAlignmentOptions.Left;
            }
            if (complexity != null)
            {
                Complexity = ui.Text(Root, vietnameseNames ? "Độ phức tạp" : "Complexity", complexity, 14);
                Complexity.alignment = TextAlignmentOptions.Right;
            }
            Position = ui.Text(Root, vietnameseNames ? "Khung demo" : "Demo position", "", 14, true);
            Position.alignment = TextAlignmentOptions.Left;
            Previous = ui.Action(Root, vietnameseNames ? "Bước trước" : "Previous step", null, "icon-previous", previous);
            Play = ui.Action(Root, vietnameseNames ? "Phát demo" : "Play demo", "Bắt đầu",
                icon is PlayIcon.SeparateImage or PlayIcon.None ? null : "icon-play", play);
            _playIcon = icon switch
            {
                PlayIcon.None => null,
                PlayIcon.SeparateImage => ui.Art(Play.transform, "Playback icon", "icon-play"),
                _ => Play.transform.Find("Icon").GetComponent<Image>()
            };
            Next = ui.Action(Root, vietnameseNames ? "Bước tiếp" : "Next step", null, "icon-next", next);
            _nextIcon = Next.transform.Find("Icon").GetComponent<Image>();
            Speed = ui.Action(Root, vietnameseNames ? "Tốc độ" : "Demo speed", "1x", null, cycleSpeed);
            _track = ui.Art(Root, vietnameseNames ? "Thanh tiến trình" : "Progress track", "track", true);
            _fill = ui.Art(Root, vietnameseNames ? "Đã xem" : "Progress fill", "fill", true);
        }

        internal static DemoControlsView Linked(BubbleLessonView ui, Action previous, Action play, Action next,
            Action cycleSpeed, string complexity)
        {
            var controls = new DemoControlsView(ui, previous, play, next, cycleSpeed,
                complexity, PlayIcon.PlayPause, vietnameseNames: true);
            controls.Operations.color = controls.Complexity.color = controls.Position.color = Color.black;
            controls.Operations.alignment = controls.Position.alignment = TextAlignmentOptions.MidlineLeft;
            controls.Complexity.alignment = TextAlignmentOptions.MidlineRight;
            Label(controls.Speed).textWrappingMode = TextWrappingModes.NoWrap;
            return controls;
        }

        internal void SetVisible(bool visible) => Root.gameObject.SetActive(visible);

        internal void Layout() =>
            _ui.LayoutDemoFooter(Root, Operations, Complexity, Position, _track, Previous, Play, Next, Speed);

        internal void SetProgress(string position, float fraction)
        {
            Position.text = position;
            RenderDemoProgress(_track, _fill, fraction);
        }

        internal void SetSpeed(string label) => Label(Speed).text = label;
        internal void SetSpeed(float speed) => SetSpeed(speed.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x");

        internal void SetPlayback(bool atStart, bool playing, bool finished, string challengeLabel)
        {
            Label(Play).text = finished ? _ui.DemoChallengeLabel(challengeLabel) :
                playing ? "Tạm dừng" : atStart ? "Bắt đầu" : "Tiếp tục";
            if (_playIcon)
            {
                _playIcon.sprite = _ui.Sprite(finished && _iconStyle == PlayIcon.NextOnFinish ? "icon-next" :
                    playing ? "icon-pause" : "icon-play");
                CenterButtonContent(Play, _playIcon, DemoPlayIconSize);
            }
            SetReplay(finished);
        }

        internal void SetReplay(bool replay) => _nextIcon.sprite = _ui.Sprite(replay ? "icon-replay" : "icon-next");

        // Lấy chỉ số cuối từ bài học vì một số demo có thêm một bước tổng kết.
        internal void RenderSteps(int step, int lastStep, int operations, bool playing, bool finished,
            string speed = null, string challengeLabel = TryLessonLabel)
        {
            Operations.text = DemoStepTotal(operations);
            SetProgress($"{step + 1} / {lastStep + 1}", (float)step / Mathf.Max(1, lastStep));
            SetPlayback(step == 0, playing, finished, challengeLabel);
            Previous.interactable = step > 0;
            if (speed != null) SetSpeed(speed);
        }
    }
}

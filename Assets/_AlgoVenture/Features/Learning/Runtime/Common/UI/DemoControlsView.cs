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
        private readonly BubbleLessonView _ui;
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

        internal DemoControlsView(BubbleLessonView ui, Action previous, Action play, Action next, Action cycleSpeed)
        {
            _ui = ui;
            Root = Rect(ui.Stage, "Demo controls");
            Operations = ui.Text(Root, "Step count", "", 14);
            Operations.alignment = TextAlignmentOptions.Left;
            Complexity = ui.Text(Root, "Complexity", "", 14);
            Complexity.alignment = TextAlignmentOptions.Right;
            Position = ui.Text(Root, "Demo position", "", 14, true);
            Position.alignment = TextAlignmentOptions.Left;
            Previous = ui.Action(Root, "Previous step", null, "icon-previous", previous);
            Play = ui.Action(Root, "Play demo", "Bắt đầu", "icon-play", play);
            Next = ui.Action(Root, "Next step", null, "icon-next", next);
            _nextIcon = Next.transform.Find("Icon").GetComponent<Image>();
            Speed = ui.Action(Root, "Demo speed", "1x", null, cycleSpeed);
            _track = ui.Art(Root, "Progress track", "track", true);
            _fill = ui.Art(Root, "Progress fill", "fill", true);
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

        internal void SetReplay(bool replay) => _nextIcon.sprite = _ui.Sprite(replay ? "icon-replay" : "icon-next");

        // Lấy chỉ số cuối từ bài học vì một số demo có thêm một bước tổng kết.
        internal void RenderSteps(int step, int lastStep, int operations, bool playing, bool finished, string speed)
        {
            Operations.text = DemoStepTotal(operations);
            SetProgress($"{step + 1} / {lastStep + 1}", (float)step / Mathf.Max(1, lastStep));
            _ui.WebDemoPlay(Play, finished ? _ui.DemoChallengeLabel(TryLessonLabel) :
                playing ? "Tạm dừng" : step == 0 ? "Bắt đầu" : "Tiếp tục", playing, finished);
            Previous.interactable = step > 0;
            SetReplay(finished);
            SetSpeed(speed);
        }
    }
}

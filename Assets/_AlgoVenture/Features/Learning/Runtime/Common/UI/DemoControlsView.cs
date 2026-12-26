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
            // Tên GameObject giữ tương thích với scene và test. LocalizedText xử lý ngôn ngữ hiển thị.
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

        internal void Layout()
        {
            var stage = _ui.Stage;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            var available = ((RectTransform)stage.parent).rect.size;
            float canvasScale = stage.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
            bool portrait = available.x / available.y < .92f;
            float referenceWidth = portrait
                ? Mathf.Clamp(available.x * canvasScale, 320, 500)
                : Mathf.Clamp(available.x * canvasScale, 660, 1440);
            float referenceScale = Mathf.Min(available.x / referenceWidth, available.y / (portrait ? 510 : 420));
            // Giữ giao diện nhất quán với Linked List ngay cả khi bài học co giãn bàn chơi theo tỉ lệ khác.
            float unit = touch ? _ui.TouchControlUnit() : referenceScale / stage.localScale.x;
            var bounds = Vector2.Min(available / stage.localScale.x, stage.rect.size) / unit;
            float width = Mathf.Min(500, bounds.x - (touch ? 16 : 32));
            bool compact = !portrait && bounds.y <= (touch ? 440 : 500);
            bool inline = compact && width >= 438;
            const float gap = 8, playHeight = 48, positionWidth = 66;
            float arrow = touch ? 48 : 44;
            float speedHeight = touch ? 48 : 42;
            float playY = compact || touch ? 26 : 31;
            float progressY = inline ? playY + (playHeight - speedHeight) / 2
                : playY + playHeight + (compact || touch ? gap : 11);
            float height = progressY + speedHeight;
            float bottom = (compact || touch ? 8 : 12) * unit;
            float stageInset = (stage.rect.height - bounds.y * unit) / 2;

            Box(Root, (stage.rect.width - width * unit) / 2,
                stage.rect.height - stageInset - height * unit - bottom, width, height);
            Root.localScale = Vector3.one * unit;
            LayoutSummary(width, portrait || compact || touch, playY - 2);

            float playbackWidth = inline ? 260 : width;
            float arrowY = playY + (playHeight - arrow) / 2;
            Box(RectOf(Previous), 0, arrowY, arrow, arrow);
            Box(RectOf(Play), arrow + gap, playY, playbackWidth - 2 * (arrow + gap), playHeight);
            Box(RectOf(Next), playbackWidth - arrow, arrowY, arrow, arrow);
            Center((RectTransform)Previous.transform.Find("Icon"), 0, 2.5f, 24, 24);
            Center(_nextIcon.rectTransform, 0, 2.5f, 24, 24);
            FitDemoLabel(Label(Play), 16, 12);

            float progressX = inline ? playbackWidth + gap : 0;
            Box(Position.rectTransform, progressX, progressY, positionWidth, speedHeight);
            FitDemoLabel(Position, portrait ? 13 : 14, 10);
            LayoutSpeed(width, progressX + positionWidth + 4, progressY, speedHeight);
        }

        private void LayoutSpeed(float right, float trackX, float y, float height)
        {
            const float speedWidth = 60, gap = 10, trackHeight = 12;
            float speedX = right - speedWidth;
            Box(_track.rectTransform, trackX, y + (height - trackHeight) / 2, Mathf.Max(1, speedX - gap - trackX), trackHeight);
            Box(RectOf(Speed), speedX, y, speedWidth, height);
            FitDemoLabel(Label(Speed), 15, 12);
        }

        private void LayoutSummary(float width, bool compact, float height)
        {
            float split = Operations ? width * .46f : 0;
            if (Operations)
            {
                FitDemoLabel(Operations, compact ? 15 : 17, 12);
                Box(Operations.rectTransform, 0, 0, split, height);
            }
            if (!Complexity) return;
            FitDemoLabel(Complexity, compact ? 15 : 17, 12);
            Box(Complexity.rectTransform, split, 0, width - split, height);
        }

        internal void SetProgress(string position, float fraction)
        {
            Position.text = position;
            var rect = _track.rectTransform;
            _fill.gameObject.SetActive(fraction > 0);
            Box(_fill.rectTransform, rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.rect.width * fraction, rect.rect.height);
        }

        internal void SetSpeed(string label) => Label(Speed).text = label;
        internal void SetSpeed(float speed) => SetSpeed(speed switch
        {
            1f => "1x",
            1.5f => "1.5x",
            2f => "2x",
            _ => speed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x"
        });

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
            if (Operations) Operations.text = DemoStepTotal(operations);
            SetProgress($"{step + 1} / {lastStep + 1}", (float)step / Mathf.Max(1, lastStep));
            SetPlayback(step == 0, playing, finished, challengeLabel);
            Previous.interactable = step > 0;
            if (speed != null) SetSpeed(speed);
        }
    }
}

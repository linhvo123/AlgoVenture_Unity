using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class GraphLessonView
    {
        private readonly GraphLesson _lesson;
        private readonly BubbleLessonView _ui;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _input;
        private readonly RectTransform _footer, _settings;
        private readonly LessonResultView _result;
        private readonly TextMeshProUGUI _title, _notice, _clock, _stats, _complexity, _position;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _previous, _play, _next, _speed;
        private readonly UnityEngine.UI.Image _track, _fill, _nextIcon;
        private readonly UnityEngine.UI.Image[] _levels = new UnityEngine.UI.Image[3];
        private readonly Sprite _levelOn, _levelOff;
        private float _width, _height;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal float CanvasScale => _canvas.scaleFactor;
        private bool ShortLandscape => _height <= 500 && _width > _height && _width >= 440;

        internal GraphLessonView(RectTransform root, ApplicationServices services, GraphLesson lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _lesson = lesson;
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView(root, heading, body, "Graph");
            var stage = _ui.Stage;
            _input = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", lesson.IsBasics ? "Graph Basics" : lesson.IsDijkstra ? "Dijkstra" :
                lesson.DepthFirst ? "DFS" : "BFS", 30, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => Settings(true));
            _restart = _ui.HeaderButton("Restart level", "icon-replay", _lesson.Restart);
            _notice = _ui.Text(stage, "Graph instruction", "", 16);
            _notice.fontWeight = FontWeight.SemiBold;
            _clock = _ui.Text(stage, "Remaining time", "", 15);
            _levelOn = _ui.Sprite("fill");
            _levelOff = _ui.Sprite("level");
            for (int i = 0; i < _levels.Length; i++) _levels[i] = Line(stage, "Difficulty mark " + i);
            BuildBoard(stage);

            _footer = Rect(stage, "Demo controls");
            _stats = _ui.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _ui.Text(_footer, "Complexity", "", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _position = _ui.Text(_footer, "Demo position", "", 14, true);
            _position.alignment = TextAlignmentOptions.Left;
            _previous = _ui.Action(_footer, "Previous step", null, "icon-previous", () => _lesson.Step(-1));
            _play = _ui.Action(_footer, "Play demo", "Bắt đầu", "icon-play", _lesson.Play);
            _next = _ui.Action(_footer, "Next step", null, "icon-next", () => _lesson.Step(1));
            _nextIcon = _next.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
            _speed = _ui.Action(_footer, "Demo speed", "1x", null, _lesson.CycleSpeed);
            _track = _ui.Art(_footer, "Progress track", "track", true);
            _fill = _ui.Art(_footer, "Progress fill", "fill", true);

            _settings = _ui.CreateSettings(services, () => Settings(false));

            _result = new LessonResultView(_ui, happy, encouraging, _lesson.Restart, _lesson.Advance, back,
                fitContent: true);
            HideResult();
        }

        internal void Layout(Vector2 available, bool demo, int level)
        {
            float scale = _ui.FitWebStage(available, CanvasScale);
            _width = _ui.Stage.rect.width;
            _height = _ui.Stage.rect.height;
            bool narrow = _width <= 650, shortScreen = _height <= 500;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            _result.Layout();
            float header;
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!demo);
                _levels[i].sprite = i <= level ? _levelOn : _levelOff;
                _levels[i].color = Color.white;
            }
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            _notice.enableAutoSizing = demo;
            if (demo)
            {
                header = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                float captionWidth = Mathf.Min(900, _width - 28);
                Box(_notice.rectTransform, (_width - captionWidth) / 2, header + 5, captionWidth, shortScreen ? 40 : narrow ? 62 : 56);
                _notice.fontSize = narrow || shortScreen ? 14 : 18;
                if (_notice.enableAutoSizing)
                {
                    _notice.fontSizeMin = 12;
                    _notice.fontSizeMax = _notice.fontSize;
                }
                if (touch) _ui.LayoutTouchDemoFooter(_footer, _stats, _complexity, _position, _track, _previous, _play, _next, _speed);
                else _ui.LayoutWebDemoFooter(_footer, _stats, _complexity, _position, _track, _previous, _play, _next, _speed);
                if (!touch && ((_lesson.IsTraversal && ShortLandscape) || (_lesson.IsDijkstra && _height <= 410 && _width >= 440)))
                    LayoutCompactDemoControls();
            }
            else
                header = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart, _gear,
                    _levels, _clock, _notice, touchControls: true).InstructionBottom;
            LayoutBoard(demo, narrow, shortScreen, header);
        }

        private void LayoutCompactDemoControls()
        {
            float width = Mathf.Min(680, _width - 24);
            float playback = width - 184;
            Box(_footer, (_width - width) / 2, _height - 76, width, 76);
            LayoutDemoSummary(_stats, _complexity, width, true, 20);
            Box(RectOf(_previous), 0, 23, 42, 44);
            Box(RectOf(_play), 49, 23, playback - 98, 44);
            Box(RectOf(_next), playback - 42, 23, 42, 44);
            Box(_position.rectTransform, playback + 12, 27, 48, 36);
            LayoutDemoSpeed(_track, _speed, width, playback + 62, 24, 42, trackHeight: 10);
        }

        internal void Demo(int step, int count, int operations, bool playing, bool finished, string speed)
        {
            _stats.text = DemoStepTotal(operations);
            _complexity.text = _lesson.IsDijkstra ? "Độ phức tạp: <b>O(V²)</b>" : "Độ phức tạp: <b>O(V + E)</b>";
            _position.text = $"{step + 1} / {count}";
            RenderDemoProgress(_track, _fill, (float)step / (count - 1));
            _ui.WebDemoPlay(_play, finished ? "Tự mình thử" : playing ? "Tạm dừng" : step == 0 ? "Bắt đầu" : "Tiếp tục", playing, finished);
            _play.image.sprite = _ui.Sprite(finished ? "button-primary" : "button");
            _previous.interactable = step > 0;
            _nextIcon.sprite = _ui.Sprite(finished ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void Clock(int seconds) => _clock.text = $"Còn lại  <b><size=130%>{seconds / 60:00}:{seconds % 60:00}</size></b>";
        internal void Notice(string text) => _notice.text = text;
        internal void Sync(string text) => _result.Sync = text;

        internal void Settings(bool visible)
        {
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void SetTitle(string title) => _title.text = title;

        internal void ShowResult(string title, float elapsed, int stars, bool next, int? score, string note,
            params (string Label, string Value)[] stats)
        {
            if (score is int points) _result.ShowScored(title, elapsed, points, stars, next, note, stats);
            else _result.Show(title, elapsed, stars, next, note: note, statistics: stats);
            StageInput();
        }

        internal void HideResult()
        {
            _result.Hide();
            StageInput();
        }

        private void StageInput() => _input.interactable = _input.blocksRaycasts = !SettingsOpen && !_result.IsOpen;
    }
}

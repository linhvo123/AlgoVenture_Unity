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
        internal int? VisibleTimeScore => _ui.VisibleTimeScore;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _input;
        private readonly RectTransform _footer, _settings;
        private readonly LessonResultView _result;
        private readonly TextMeshProUGUI _title, _notice, _clock, _stats, _complexity, _position;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _previous, _play, _next, _speed, _dfsAction;
        private readonly UnityEngine.UI.Image _track, _fill, _nextIcon;
        private readonly UnityEngine.UI.Image[] _levels = new UnityEngine.UI.Image[3];
        private readonly Sprite _levelOn, _levelOff;
        private float _width, _height;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal float CanvasScale => _canvas.scaleFactor;
        private bool ShortLandscape => _height <= 500 && _width > _height && _width >= 440;

        internal GraphLessonView(RectTransform root, ApplicationServices services, GraphLesson lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _lesson = lesson;
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView(root, heading, body, services.Audio, "Graph");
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
            if (lesson.DepthFirst)
            {
                _dfsAction = _ui.Action(stage, "DFS path action", "Quay lui", null, lesson.DfsPathAction);
                _dfsAction.gameObject.SetActive(false);
            }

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

            _result = new LessonResultView(_ui, happy, encouraging, _lesson.Restart, null, back,
                fitContent: true, playDifficulty: _lesson.StartChallenge);
            HideResult();
        }

        internal void Layout(Vector2 available, bool demo, int level)
        {
            float scale = _ui.FitWebStage(available, CanvasScale);
            _width = _ui.Stage.rect.width;
            _height = _ui.Stage.rect.height;
            bool narrow = _width <= 650, shortScreen = _height <= 500;
            _result.Layout();
            float header;
            float captionBottom = 0;
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!demo);
                _levels[i].sprite = i <= level ? _levelOn : _levelOff;
                _levels[i].color = Color.white;
            }
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            if (demo)
            {
                header = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                float captionWidth = Mathf.Min(900, _width - 28);
                captionBottom = _ui.LayoutLessonCopy(_notice, (_width - captionWidth) / 2, header + 5, captionWidth,
                    shortScreen ? 40 : narrow ? 62 : 56);
                _ui.LayoutDemoFooter(_footer, _stats, _complexity, _position, _track, _previous, _play, _next, _speed);
            }
            else
                header = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart, _gear,
                    _levels, _clock, _notice, touchControls: true).InstructionBottom;
            if (!demo && _dfsAction)
            {
                float buttonHeight = shortScreen ? 30 : 38;
                Box((RectTransform)_dfsAction.transform, (_width - 138) / 2, _height - buttonHeight - 8, 138, buttonHeight);
            }
            LayoutBoard(demo, narrow, shortScreen, header, captionBottom, level);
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

        internal void Clock(int seconds, float limit) => _ui.UpdateChallengeClock(_clock, seconds, limit);
        internal void DfsAction(bool visible, bool interactable, bool advance)
        {
            if (!_dfsAction) return;
            _dfsAction.gameObject.SetActive(visible);
            if (!visible) return;
            _dfsAction.interactable = interactable;
            Label(_dfsAction).text = advance ? "Đi tiếp" : "Quay lui";
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Sync(string text) => _result.Sync = text;

        internal void Settings(bool visible)
        {
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void SetTitle(string title) => _title.text = title;

        internal void ShowResult(string title, float elapsed, int stars, int level, string note,
            params (string Label, string Value)[] stats)
        {
            _result.SetChallenge(level);
            _result.Show(title, elapsed, stars, false, note: note, statistics: stats);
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

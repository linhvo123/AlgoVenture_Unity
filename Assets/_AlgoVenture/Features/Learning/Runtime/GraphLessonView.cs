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
        private readonly CanvasGroup _input;
        private readonly RectTransform _footer, _settings, _result, _resultPanel;
        private readonly TextMeshProUGUI _title, _notice, _clock, _difficulty, _steps, _complexity, _position, _resultTitle, _summary, _sync;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _previous, _play, _next, _speed, _sound, _retry, _advance, _map;
        private readonly UnityEngine.UI.Image _track, _fill, _nextIcon;
        private readonly UnityEngine.UI.Image[] _stars = new UnityEngine.UI.Image[3], _levels = new UnityEngine.UI.Image[3];
        private float _width, _height;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;

        internal GraphLessonView(RectTransform root, GraphLesson lesson, string title, TMP_FontAsset heading, TMP_FontAsset body, Action back)
        {
            _lesson = lesson;
            _ui = new BubbleLessonView(root, heading, body, "Graph");
            var stage = _ui.Stage;
            _input = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", title, 30, true);
            _back = _ui.Action(stage, "Back to map", null, "icon-back", back);
            _gear = _ui.Action(stage, "Settings", null, "icon-settings", () => Settings(true));
            _restart = _ui.Action(stage, "Restart level", null, "icon-replay", _lesson.Restart);
            _notice = _ui.Text(stage, "Graph instruction", "", 17, true);
            _clock = _ui.Text(stage, "Remaining time", "", 15, true);
            _difficulty = _ui.Text(stage, "Difficulty", "", 14, true);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = _ui.Art(stage, "Difficulty mark " + i, "level");
            BuildBoard(stage);

            _footer = Rect(stage, "Demo controls");
            _steps = _ui.Text(_footer, "Step count", "", 14);
            _steps.alignment = TextAlignmentOptions.Left;
            _complexity = _ui.Text(_footer, "Complexity", "Thời gian <b>O(V + E)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _position = _ui.Text(_footer, "Demo position", "", 14, true);
            _position.alignment = TextAlignmentOptions.Left;
            _previous = _ui.Action(_footer, "Previous step", null, "icon-previous", () => _lesson.Step(-1));
            _play = _ui.Action(_footer, "Play demo", "Bắt đầu", null, _lesson.Play);
            _play.image.sprite = _ui.Sprite("button-primary");
            _next = _ui.Action(_footer, "Next step", null, "icon-next", () => _lesson.Step(1));
            _nextIcon = _next.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
            _speed = _ui.Action(_footer, "Demo speed", "1x", null, _lesson.CycleSpeed);
            _track = _ui.Art(_footer, "Progress track", "track", true);
            _fill = _ui.Art(_footer, "Progress fill", "fill", true);

            _settings = Modal("Settings");
            var settingsPanel = _ui.Art(_settings, "Settings panel", "panel", true).rectTransform;
            Center(settingsPanel, 0, 0, 296, 154);
            Box(_ui.Text(settingsPanel, "Settings title", "Cài đặt", 25, true).rectTransform, 12, 10, 206, 43);
            Box(RectOf(_ui.Action(settingsPanel, "Close settings", null, "icon-close", () => Settings(false))), 238, 12, 44, 44);
            _sound = _ui.Action(settingsPanel, "Toggle sound", "", null, _lesson.ToggleSound);
            Box(RectOf(_sound), 18, 78, 260, 50);
            _settings.gameObject.SetActive(false);

            _result = Modal("Graph result");
            _resultPanel = _ui.Art(_result, "Result panel", "panel", true).rectTransform;
            _resultTitle = _ui.Text(_resultPanel, "Result title", "", 24, true);
            _summary = _ui.Text(_resultPanel, "Result summary", "", 17, true);
            _sync = _ui.Text(_resultPanel, "Sync status", "", 13);
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _ui.Art(_resultPanel, "Star " + i, "icon-star");
            _retry = _ui.Action(_resultPanel, "Retry", "Chơi lại", null, _lesson.Restart);
            _advance = _ui.Action(_resultPanel, "Next level", "Tăng độ khó", null, _lesson.Advance);
            _map = _ui.Action(_resultPanel, "Return to map", "Về bản đồ", null, back);
            HideResult();
        }

        private RectTransform Modal(string name)
        {
            var modal = Rect(_ui.Stage.parent, name);
            Stretch(modal);
            modal.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(33, 28, 59, 145);
            return modal;
        }

        internal void Layout(Vector2 available, bool demo, int level)
        {
            bool portrait = available.x / available.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(available.x / available.y * 520, 740, 1130);
            float scale = Mathf.Min(available.x / _width, available.y / (portrait ? 640 : demo ? 575 : 510));
            _height = available.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            ((RectTransform)_sound.transform.parent).localScale = _resultPanel.localScale = Vector3.one * scale;
            Box(RectOf(_back), 14, 11, 44, 44);
            Box(RectOf(_gear), _width - 58, 11, 44, 44);
            Box(RectOf(_restart), _width - 106, 11, 44, 44);
            _restart.gameObject.SetActive(!demo);
            _title.fontSize = portrait ? 21 : 30;
            Box(_title.rectTransform, 58, 10, _width - (demo ? 116 : 163), 44);
            Box(_notice.rectTransform, 13, demo ? 58 : 109, _width - 26, demo ? 50 : 29);
            _notice.fontSize = portrait ? 14 : 17;
            int count = _lesson.IsBasics ? 1 : 3;
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!demo && i < count);
                Box(_levels[i].rectTransform, _width / 2 + (i - (count - 1) * .5f) * 38 - 16, 64, 32, 10);
                _levels[i].color = i <= level ? Color.white : new Color32(185, 180, 220, 125);
            }
            _difficulty.gameObject.SetActive(!demo && !_lesson.IsBasics);
            _difficulty.text = level == 0 ? "Dễ" : level == 1 ? "Vừa" : "Khó";
            Box(_difficulty.rectTransform, _width / 2 + 63, 56, 55, 23);
            _clock.gameObject.SetActive(!demo);
            Box(_clock.rectTransform, 0, 79, _width, 26);
            _footer.gameObject.SetActive(demo);
            if (demo) _ui.LayoutDemoFooter(_footer, portrait, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
            LayoutBoard(demo, portrait);
        }

        internal void Demo(int step, int count, bool playing, string speed)
        {
            _steps.text = $"Số bước: <b>{count}</b>";
            _complexity.text = _lesson.IsDijkstra ? "Chọn đỉnh nhỏ nhất" : "Thời gian <b>O(V + E)</b>";
            _position.text = $"{step + 1}/{count}";
            bool finished = step == count - 1;
            RenderDemoProgress(_track, _fill, (float)step / (count - 1));
            Label(_play).text = finished ? "Tự mình thử" : playing ? "Tạm dừng" : step == 0 ? "Bắt đầu" : "Tiếp tục";
            _previous.interactable = step > 0;
            _nextIcon.sprite = _ui.Sprite(finished ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void Clock(int seconds) => _clock.text = $"Còn lại  {seconds / 60:00}:{seconds % 60:00}";
        internal void Notice(string text) => _notice.text = text;
        internal void SoundLabel(bool enabled) => Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";
        internal void Sync(string text) => _sync.text = text;

        internal void Settings(bool visible)
        {
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void ShowResult(string title, string summary, int stars, bool next)
        {
            Center(_resultPanel, 0, 0, 356, 334);
            _resultTitle.text = title;
            _summary.text = summary;
            Box(_resultTitle.rectTransform, 12, 13, 332, 42);
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i].sprite = _ui.Sprite(i < stars ? "icon-star" : "icon-star-empty");
                Box(_stars[i].rectTransform, 102 + i * 54, 58, 44, 45);
            }
            Box(_summary.rectTransform, 18, 108, 320, 94);
            Box(_sync.rectTransform, 18, 193, 320, 27);
            _advance.gameObject.SetActive(next);
            Box(RectOf(_retry), 18, 224, next ? 152 : 320, 43);
            Box(RectOf(_advance), 186, 224, 152, 43);
            Box(RectOf(_map), 18, 275, 320, 43);
            _result.gameObject.SetActive(true);
            StageInput();
        }

        internal void HideResult()
        {
            _result.gameObject.SetActive(false);
            StageInput();
        }

        private void StageInput() => _input.interactable = _input.blocksRaycasts = !SettingsOpen && !_result.gameObject.activeSelf;
    }
}

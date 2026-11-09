using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class SelectionLesson
    {
        private readonly Image[] _tiles = new Image[8], _focusCorners = new Image[8], _outlines = new Image[8];
        private readonly Button[] _tileButtons = new Button[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly Image[] _levelMarks = new Image[3], _stars = new Image[3];
        private RectTransform _board, _guide, _footer, _settings, _result;
        private Button _back, _restart, _gear, _previous, _play, _next, _speed, _close, _sound, _retry, _harder, _map;
        private TextMeshProUGUI _title, _narration, _clock, _feedback, _steps, _complexity, _position, _relation, _ghostNumber;
        private TextMeshProUGUI _resultTitle, _resultTime, _score, _resultStats, _resultValues, _resultNote, _sync;
        private Image _badge, _compare, _swapTop, _swapBottom, _track, _fill, _playIcon, _ghost, _fox;
        private Sprite _happy, _encouraging;
        private float _width, _height, _tile, _tileHeight, _pitch, _boardWidth, _flightStageHeight;

        private void Build(Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _happy = foxHappy;
            _encouraging = foxEncouraging;
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Selection Sort", 32, true);
            _title.color = Color.black;
            _back = _view.Action(stage, "Back to map", null, "icon-back", () =>
            {
                if (!_demo && _model.Finished && !_finished) Win();
                back();
            });
            _restart = _view.Action(stage, "Replay challenge", null, "icon-replay", () => StartChallenge(_level));
            _gear = _view.Action(stage, "Settings", null, "icon-settings", ShowSettings);
            _narration = _view.Text(stage, "Narration", "", 20, true);
            _narration.color = Color.black;
            _clock = _view.Text(stage, "Remaining time", "", 16);
            for (int i = 0; i < _levelMarks.Length; i++)
                _levelMarks[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Selection board");
            _guide = Rect(_board, "Selection comparison");
            Stretch(_guide);
            _badge = _view.Art(_guide, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 24, true);
            Stretch(_relation.rectTransform);
            _compare = _view.Art(_guide, "Compare arrow", "compare");
            _swapTop = _view.Art(_guide, "Upper swap arc", "arrow");
            _swapBottom = _view.Art(_guide, "Lower swap arc", "arrow");
            _swapBottom.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);

            var corners = Resources.Load<Sprite>("Selection/focus-corners");
            var outline = Resources.Load<Sprite>("Selection/tile-outline");
            for (int i = 0; i < _tiles.Length; i++)
            {
                int id = i;
                var tile = _tiles[i] = _view.Art(_board, "Selection tile " + i, "tile");
                var button = _tileButtons[i] = tile.gameObject.AddComponent<Button>();
                button.targetGraphic = tile;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => Click(id));
                var input = tile.gameObject.AddComponent<SelectionTileInput>();
                input.Lesson = this;
                input.Id = id;
                _numbers[i] = Number(tile.transform);
                _focusCorners[i] = Decoration(tile.transform, "Focus corners", corners);
                _outlines[i] = Decoration(tile.transform, "Drop outline", outline);
            }
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = Number(_ghost.transform);
            _ghost.gameObject.SetActive(false);
            _feedback = _view.Text(stage, "Move feedback", "", 18, true);
            _feedback.color = new Color32(124, 18, 48, 255);

            BuildFooter();
            BuildSettings();
            BuildResult(back);
        }

        private TextMeshProUGUI Number(Transform parent)
        {
            var number = _view.Text(parent, "Value", "", 42, true);
            number.color = Color.black;
            Stretch(number.rectTransform);
            return number;
        }

        private static Image Decoration(Transform parent, string name, Sprite sprite)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            Stretch(image.rectTransform);
            return image;
        }

        private void BuildFooter()
        {
            _footer = Rect(_view.Stage, "Demo controls");
            _steps = _view.Text(_footer, "Step count", "", 14);
            _steps.alignment = TextAlignmentOptions.Left;
            _complexity = _view.Text(_footer, "Complexity", "Độ phức tạp: <b>O(n²)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _previous = _view.Action(_footer, "Previous step", null, "icon-previous", () => Step(-1));
            _play = _view.Action(_footer, "Play demo", "Bắt đầu", null, TogglePlayback);
            _play.image.sprite = _view.Sprite("button-primary");
            _playIcon = _view.Art(_play.transform, "Playback icon", "icon-play");
            Label(_play).rectTransform.offsetMin = new Vector2(25, 5);
            _next = _view.Action(_footer, "Next step", null, "icon-next", () => Step(1));
            _position = _view.Text(_footer, "Demo position", "", 14, true);
            _position.alignment = TextAlignmentOptions.Left;
            _track = _view.Art(_footer, "Progress track", "track", true);
            _fill = _view.Art(_footer, "Progress fill", "fill", true);
            _speed = _view.Action(_footer, "Demo speed", "1x", null, () =>
            {
                _speedIndex = (_speedIndex + 1) % Speeds.Length;
                Label(_speed).text = _speedIndex == 0 ? "1x" : _speedIndex == 1 ? "1.5x" : "2x";
                Sound("tap");
            });
        }

        private RectTransform Modal(string name)
        {
            var rect = Rect(_view.Stage, name);
            Stretch(rect);
            rect.gameObject.AddComponent<Image>().color = new Color32(33, 28, 59, 145);
            return rect;
        }

        private void BuildSettings()
        {
            _settings = Modal("Settings");
            var panel = _view.Art(_settings, "Settings panel", "panel", true).rectTransform;
            Center(panel, 0, 0, 300, 150);
            var title = _view.Text(panel, "Settings title", "Cài đặt", 25, true);
            Box(title.rectTransform, 15, 10, 220, 40);
            _close = _view.Action(panel, "Close settings", null, "icon-close", HideSettings);
            Box(RectOf(_close), 244, 12, 42, 42);
            _sound = _view.Action(panel, "Toggle sound", "Âm thanh: Bật", "icon-sound", ToggleSound);
            Center(_sound.transform.Find("Icon").GetComponent<Image>().rectTransform, -85, 2, 22, 22);
            Box(RectOf(_sound), 20, 76, 260, 50);
            _settings.gameObject.SetActive(false);
        }

        private void BuildResult(Action back)
        {
            _result = Modal("Selection result");
            var panel = _view.Art(_result, "Result panel", "panel", true).rectTransform;
            _resultTitle = _view.Text(panel, "Result title", "", 27, true);
            _fox = Rect(panel, "Cáo").gameObject.AddComponent<Image>();
            _fox.preserveAspect = true;
            _fox.raycastTarget = false;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _view.Art(panel, "Star " + (i + 1), "icon-star");
            _resultTime = _view.Text(panel, "Time spent", "", 16, true);
            _score = _view.Text(panel, "Score", "", 20, true);
            _resultStats = _view.Text(panel, "Statistics", "Lượt sắp xếp\nLần đổi chỗ\nLần thử lại", 14);
            _resultValues = _view.Text(panel, "Statistics values", "", 14, true);
            _resultNote = _view.Text(panel, "Result note", "", 14);
            _sync = _view.Text(panel, "Sync status", "", 13);
            _resultTime.alignment = _score.alignment = _resultStats.alignment =
                _resultNote.alignment = _sync.alignment = TextAlignmentOptions.Left;
            _resultValues.alignment = TextAlignmentOptions.Right;
            _resultStats.lineSpacing = _resultValues.lineSpacing = 9;
            _retry = _view.Action(panel, "Retry", "Chơi lại", null, () => StartChallenge(_level));
            _harder = _view.Action(panel, "Increase difficulty", "Tăng độ khó", null, () => StartChallenge(_level + 1));
            _harder.image.sprite = _view.Sprite("button-hint");
            _map = _view.Action(panel, "Continue to map", "Đi tiếp cùng Cáo", null, back);
            _map.image.sprite = _view.Sprite("button-hint");
            _result.gameObject.SetActive(false);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            bool portrait = _lastSize.x / _lastSize.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(Screen.width, 840, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (portrait ? 560 : 420));
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = portrait ? 43 : _height < 620 ? 44 : 50;
            float margin = portrait ? 12 : 28;
            float top = portrait ? 11 : _height < 620 ? 6 : 16;
            Box(RectOf(_back), margin, top, button, button);
            Box(RectOf(_gear), _width - margin - button, top, button, button);
            Box(RectOf(_restart), _width - margin - button * 2 - 10, top, button, button);
            _restart.gameObject.SetActive(!_demo);
            _title.fontSize = portrait ? (_demo ? 23 : 18) : _height < 620 ? 23 : 32;
            Box(_title.rectTransform, margin + button * 2, top, _width - 2 * (margin + button * 2), button);
            _narration.fontSize = portrait ? 14 : _height < 620 ? 16 : 20;
            Box(_narration.rectTransform, margin, top + button + (portrait ? 24 : 21), _width - 2 * margin, 48);
            _narration.gameObject.SetActive(_demo);
            _clock.gameObject.SetActive(!_demo);
            _clock.fontSize = portrait ? 13 : 16;
            Box(_clock.rectTransform, 0, top + button + 32, _width, 30);
            _clockSeconds = -1;
            RenderClock();
            for (int i = 0; i < _levelMarks.Length; i++)
                Box(_levelMarks[i].rectTransform, _width / 2 - 74 + i * 52, top + button + 16, 44, 12);
            RenderLevelMarks();

            LayoutBoard(portrait, top + button);
            LayoutFooter(portrait);
            LayoutResult();
            RenderBoard();
            if (_demo) RenderDemo();
        }

        private void LayoutBoard(bool portrait, float headerBottom)
        {
            float gap = portrait ? 6 : _demo ? 18 : 20;
            float limit = _demo ? 100 : _height < 500 ? 90 : 160;
            float usable = Mathf.Min(_width - (portrait ? 32 : 56), _demo ? 1200 : 1100);
            _tile = Mathf.Min(limit, (usable - (_items.Count - 1) * gap) / _items.Count);
            _tileHeight = _tile * 104 / 96;
            _pitch = _tile + gap;
            _boardWidth = _items.Count * _pitch - gap;
            float middle = _height * (portrait ? .52f : .57f);
            float boardScale = 1;
            if (_demo)
            {
                float above = _tileHeight * 1.5f + 48;
                float below = _tileHeight * 1.5f + 8;
                float ceiling = headerBottom + (portrait ? 75 : 67);
                float floor = _height - (portrait ? 141 : 152);
                boardScale = Mathf.Min(1, (floor - ceiling) / (above + below));
                middle = Mathf.Clamp(_height * .53f, ceiling + above * boardScale, floor - below * boardScale);
            }
            Center(_board, 0, _height / 2 - middle, _boardWidth, _tileHeight);
            _board.localScale = Vector3.one * boardScale;
            _flightStageHeight = 2 * Mathf.Min(middle, _height - middle) / boardScale;
            _feedback.fontSize = portrait ? 14 : 18;
            Box(_feedback.rectTransform, 14, middle + _tileHeight / 2 + 15, _width - 28, 52);
            _feedback.gameObject.SetActive(!_demo);
            ClearDrag();
        }

        private void LayoutFooter(bool portrait)
        {
            float width = Mathf.Min(500, _width - 32);
            Box(_footer, (_width - width) / 2, _height - (portrait ? 140 : 151), width, 137);
            _footer.gameObject.SetActive(_demo);
            _steps.fontSize = _complexity.fontSize = portrait ? 11 : 14;
            Box(_steps.rectTransform, 0, 0, width / 2, 24);
            Box(_complexity.rectTransform, width / 2, 0, width / 2, 24);
            Box(RectOf(_previous), 0, 32, 44, 46);
            Box(RectOf(_play), 52, 30, width - 104, 50);
            Box(RectOf(_next), width - 44, 32, 44, 46);
            Box(_position.rectTransform, 0, 94, 49, 34);
            Box(_track.rectTransform, 49, 105, width - 98, 12);
            Box(RectOf(_speed), width - 40, 92, 40, 40);
        }

        private void LayoutResult()
        {
            var panel = (RectTransform)_resultTitle.transform.parent;
            float width = Mathf.Min(620, _width - 26);
            float height = Mathf.Min(475, _height - 24);
            float unit = height / 475;
            Center(panel, 0, 0, width, height);
            Box(_resultTitle.rectTransform, 12, 16 * unit, width - 24, 45 * unit);
            _resultTitle.fontSize = width < 400 ? 22 : 27;
            for (int i = 0; i < _stars.Length; i++)
                Box(_stars[i].rectTransform, width / 2 - 102 + i * 72, 64 * unit, 60, 64 * unit);
            float fox = width < 400 ? 76 : 96;
            float left = fox + 39;
            float space = width - left - 24;
            Box(_fox.rectTransform, 20, 148 * unit, fox, 130 * unit);
            Box(_resultTime.rectTransform, left, 140 * unit, space, 29 * unit);
            Box(_score.rectTransform, left, 171 * unit, space, 29 * unit);
            Box(_resultStats.rectTransform, left, 201 * unit, space, 85 * unit);
            Box(_resultValues.rectTransform, left, 201 * unit, space, 85 * unit);
            Box(_resultNote.rectTransform, left, 287 * unit, space, 33 * unit);
            Box(_sync.rectTransform, left, 320 * unit, space, 34 * unit);
            float actionWidth = _harder.gameObject.activeSelf ? (width - 62) / 2 : width - 48;
            Box(RectOf(_retry), 24, 359 * unit, actionWidth, 48 * unit);
            Box(RectOf(_harder), width - 24 - actionWidth, 359 * unit, actionWidth, 48 * unit);
            Box(RectOf(_map), 24, 414 * unit, width - 48, 48 * unit);
        }

        private void RenderBoard()
        {
            if (_items == null || _tile <= 0) return;
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i].gameObject.SetActive(i < _items.Count);
                _tileButtons[i].enabled = !_demo;
                _tiles[i].raycastTarget = !_demo;
            }
            for (int slot = 0; slot < _items.Count; slot++)
            {
                var item = _items[slot];
                var tile = _tiles[item.Id];
                var number = _numbers[item.Id];
                bool moving = item.Id == _movingA || (_movingA >= 0 && item.Id == _movingB);
                bool compared = _demo && (Frame.Kind == SelectionStepKind.Scan || Frame.Kind == SelectionStepKind.Choose) &&
                    (slot == Frame.Left || slot == Frame.Right);
                string sprite = _incorrect && moving ? "tile-retry" : slot < _landed && !moving ? "tile-correct"
                    : compared ? "tile-active" : "tile";
                tile.sprite = _view.Sprite(sprite);
                tile.enabled = number.enabled = item.Id != _drag;
                number.text = item.Value.ToString();
                number.fontSize = Mathf.Clamp(_tile * .43f, 16, _demo ? 42 : 64);
                number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                PlaceTile(tile, slot * _pitch, 0);

                var corners = _focusCorners[item.Id];
                bool focused = !_demo && _drag < 0 && !moving && slot >= _landed &&
                    (item.Id == _selected || item.Id == _hover);
                corners.gameObject.SetActive(focused && item.Id != _wrong);
                var outline = _outlines[item.Id];
                bool error = item.Id == _wrong || (_incorrect && moving);
                bool hoverDrop = _drag >= 0 && slot == _over && item.Id != _drag;
                outline.gameObject.SetActive(item.Id != _drag && (error || hoverDrop));
                outline.color = error ? new Color32(183, 46, 82, 255) : new Color32(107, 69, 188, 255);
                float edge = Mathf.Min(_pitch - _tile, 10) * .33f;
                corners.rectTransform.offsetMin = outline.rectTransform.offsetMin = Vector2.one * -edge;
                corners.rectTransform.offsetMax = outline.rectTransform.offsetMax = Vector2.one * edge;
            }
            RenderFlight();
        }

        private void PlaceTile(Image image, float x, float y, float scale = 1)
        {
            float inset = (1 - scale) / 2;
            var rect = image.rectTransform;
            rect.localScale = Vector3.one * scale;
            Box(rect, x + _tile * inset, y + _tileHeight * inset, _tile, _tileHeight);
        }

        private void RenderDemo()
        {
            if (!_demo) return;
            _narration.text = Frame.Narration;
            _steps.text = "Tổng số bước: <b>" + (Frame.Comparisons + Frame.Swaps) + "</b> bước";
            _position.text = (_cursor + 1) + " / " + _frames.Count;
            float fraction = _cursor / (float)(_frames.Count - 1);
            _fill.gameObject.SetActive(fraction > 0);
            Box(_fill.rectTransform, 49, 105, _track.rectTransform.rect.width * fraction, 12);
            bool landing = DemoComplete && (_movingA >= 0 || _wave >= 0);
            _previous.interactable = _cursor > 0 && !landing;
            _play.interactable = _next.interactable = !landing;
            Label(_play).text = DemoComplete ? "Tự mình thử" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            Center(_playIcon.rectTransform, -Label(_play).preferredWidth / 2 - 4, 2, 19, 19);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(DemoComplete ? "icon-replay" : "icon-next");
            RenderGuide();
        }

        private void RenderGuide()
        {
            bool swapped = _cursor > 0 && Frame.Swaps > _frames[_cursor - 1].Swaps;
            bool swapping = Frame.Kind == SelectionStepKind.Choose || (swapped && (!DemoComplete || _movingA >= 0));
            _guide.gameObject.SetActive(swapping || Frame.Kind == SelectionStepKind.Scan);
            if (!_guide.gameObject.activeSelf) return;
            int left = Frame.Left;
            int right = Frame.Right;
            var operands = swapped ? _frames[_cursor - 1].Items : _items;
            int a = operands[left].Value;
            int b = operands[right].Value;
            _relation.text = a + (a > b ? " > " : a < b ? " < " : " = ") + b;
            float center = (left + right) * _pitch / 2 + _tile / 2;
            float width = (right - left) * _pitch + 18;
            float arc = Mathf.Clamp(_tile * .64f, 30, 64);
            float badgeW = _width <= 390 ? 65 : 92;
            float badgeH = _width <= 390 ? 34 : 46;
            _relation.fontSize = _width <= 390 ? 17 : 24;
            Box(_badge.rectTransform, center - badgeW / 2, -arc - badgeH - 16, badgeW, badgeH);
            Box(_compare.rectTransform, center - width / 2, -arc - 8, width, arc);
            Box(_swapTop.rectTransform, center - width / 2, -arc - 8, width, arc);
            Center(_swapBottom.rectTransform, center - _boardWidth / 2, -_tileHeight / 2 - arc / 2 - 8, width, arc);
            _compare.gameObject.SetActive(!swapping);
            _swapTop.gameObject.SetActive(swapping);
            _swapBottom.gameObject.SetActive(swapping);
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _clock.text = "Còn lại  <b><size=130%>" + Clock(seconds) + "</size></b>";
        }

        private void RenderLevelMarks()
        {
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                _levelMarks[i].gameObject.SetActive(!_demo);
                _levelMarks[i].sprite = _view.Sprite(_progress.IsSelectionLevelCompleted(i) ? "fill" : "level");
            }
        }

        private void RenderSound()
        {
            bool enabled = _progress.SoundEnabled;
            Label(_sound).text = enabled ? "Âm thanh: Bật" : "Âm thanh: Tắt";
            _sound.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(enabled ? "icon-sound" : "icon-mute");
        }

        private void ShowResult()
        {
            _resultTitle.text = _timedOut ? "Hết giờ!" : "Mảng đã được sắp xếp!";
            _fox.sprite = _timedOut ? _encouraging : _happy;
            _fox.enabled = _fox.sprite;
            int stars = _timedOut ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            for (int i = 0; i < _stars.Length; i++) _stars[i].sprite = _view.Sprite(i < stars ? "icon-star" : "icon-star-empty");
            _resultTime.text = "Thời gian: " + Clock(Mathf.FloorToInt(_elapsed));
            _score.text = _timedOut ? "" : (_model.Rounds * 250) + " điểm";
            _resultStats.gameObject.SetActive(!_timedOut);
            _resultValues.text = _timedOut ? "" : _model.Rounds + "\n" + _model.Swaps + "\n" + _mistakes;
            _resultNote.text = _timedOut ? "Đã hết thời gian làm bài. Bạn nhận 0 sao." : "Bạn đã sắp xếp xong dãy số!";
            _harder.gameObject.SetActive(!_timedOut && _level < 2);
            _retry.image.sprite = _view.Sprite(_harder.gameObject.activeSelf ? "button-primary" : "button-hint");
            Label(_map).text = _timedOut ? "Về bản đồ" : "Đi tiếp cùng Cáo";
            LayoutResult();
            _result.gameObject.SetActive(true);
        }

        private static RectTransform RectOf(Button button) => (RectTransform)button.transform;
        private static TextMeshProUGUI Label(Button button) => button.GetComponentInChildren<TextMeshProUGUI>();
        private static string Clock(int seconds) => (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
    }
}

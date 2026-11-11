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
        private const float CompareBadgeGap = 94;
        private const float SwapGuideGap = 14;
        private readonly Image[] _tiles = new Image[8], _outlines = new Image[8];
        private readonly Button[] _tileButtons = new Button[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly Image[] _levelMarks = new Image[3];
        private RectTransform _board, _guide, _footer, _settings;
        private LessonResultView _result;
        private Button _back, _restart, _gear, _previous, _play, _next, _speed, _close, _sound;
        private TextMeshProUGUI _title, _narration, _clock, _instruction, _steps, _complexity, _position, _relation, _ghostNumber;
        private Image _badge, _track, _fill, _playIcon, _ghost, _focusCorners;
        private SortGuideArrow _compare, _swapTop, _swapBottom;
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
            _narration = _view.Text(stage, "Narration", "", 21);
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _instruction = _view.Text(stage, "Challenge instruction", ChallengeInstruction, 16);
            for (int i = 0; i < _levelMarks.Length; i++)
                _levelMarks[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Selection board");
            _guide = Rect(_board, "Selection comparison");
            Stretch(_guide);
            _badge = _view.Art(_guide, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 24, true);
            Stretch(_relation.rectTransform);
            _compare = GuideArrow("Compare arrow", swap: false);
            _swapTop = GuideArrow("Upper swap arc", swap: true);
            _swapBottom = GuideArrow("Lower swap arc", swap: true);
            _swapBottom.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);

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
                _outlines[i] = TileDecoration(tile.transform, "Drop outline", outline);
            }
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = Number(_ghost.transform);
            _ghost.gameObject.SetActive(false);
            _focusCorners = FocusCorners(_board, Resources.Load<Sprite>("Selection/focus-corners"), 16);
            _focusCorners.gameObject.SetActive(false);

            BuildFooter();
            BuildSettings();
            BuildResult(back);
        }

        private SortGuideArrow GuideArrow(string name, bool swap)
        {
            var arrow = Rect(_guide, name).gameObject.AddComponent<SortGuideArrow>();
            arrow.IsSwap = swap;
            arrow.raycastTarget = false;
            return arrow;
        }

        private TextMeshProUGUI Number(Transform parent)
        {
            var number = _view.Text(parent, "Value", "", 42, true);
            number.color = Color.black;
            Stretch(number.rectTransform);
            return number;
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
            _sound = _view.Action(panel, "Toggle sound", "Âm thanh bật", "icon-sound", ToggleSound);
            Label(_sound).fontSize = ActionLabelSize;
            Box(RectOf(_sound), 20, 76, 260, 50);
            _view.AddLanguageSwitch(panel);
            _settings.gameObject.SetActive(false);
        }

        private void BuildResult(Action back)
        {
            _result = new LessonResultView(_view, _happy, _encouraging,
                () => StartChallenge(_level), () => StartChallenge(_level + 1), back);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            bool portrait = _lastSize.x / _lastSize.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(Screen.width, 840, 1440);
            float minHeight = _demo ? (portrait ? 560 : 420) : (portrait ? 565 : 410);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / minHeight);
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
            _narration.fontSize = NarrationSize(portrait, _height);
            Box(_narration.rectTransform, margin, top + button + (portrait ? 24 : 21), _width - 2 * margin, 48);
            _narration.gameObject.SetActive(_demo);
            _clock.gameObject.SetActive(!_demo);
            _clock.fontSize = portrait ? 13 : 16;
            Box(_clock.rectTransform, 0, top + button + 32, _width, 30);
            _instruction.gameObject.SetActive(!_demo);
            _instruction.fontSize = InstructionSize(portrait);
            Box(_instruction.rectTransform, margin, top + button + 62, _width - 2 * margin, 24);
            _clockSeconds = -1;
            RenderClock();
            for (int i = 0; i < _levelMarks.Length; i++)
                Box(_levelMarks[i].rectTransform, _width / 2 - 74 + i * 52, top + button + 16, 44, 12);
            RenderLevelMarks();

            LayoutBoard(portrait, top + button);
            _footer.gameObject.SetActive(_demo);
            if (_demo) _view.LayoutDemoFooter(_footer, portrait, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
            _result.Layout();
            RenderBoard();
            if (_demo) RenderDemo();
        }

        private void LayoutBoard(bool portrait, float headerBottom)
        {
            _tile = TileSize(_width, _height, _items.Count, portrait, _demo, out float gap);
            _tileHeight = _tile * 104 / 96;
            _pitch = _tile + gap;
            _boardWidth = _items.Count * _pitch - gap;
            float middle = _height * (portrait ? .52f : .57f);
            float boardScale = 1;
            if (_demo)
            {
                float above = _tileHeight / 2 + CompareBadgeGap + GuideBadgeHeight;
                float below = _tileHeight / 2 + SwapGuideGap + SwapGuideHeight + 6;
                float ceiling = headerBottom + (portrait ? 75 : 67);
                float floor = _height - DemoFooterInset - 4;
                boardScale = Mathf.Min(1, (floor - ceiling) / (above + below));
                middle = Mathf.Clamp(_height * .53f, ceiling + above * boardScale, floor - below * boardScale);
            }
            Center(_board, 0, _height / 2 - middle, _boardWidth, _tileHeight);
            _board.localScale = Vector3.one * boardScale;
            _flightStageHeight = 2 * Mathf.Min(middle, _height - middle) / boardScale;
            ClearDrag();
        }



        private void RenderBoard()
        {
            if (_items == null || _tile <= 0) return;
            Transform focusTile = _drag >= 0 ? _ghost.transform : null;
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
                number.fontSize = Mathf.Clamp(_tile * .43f, 16, _demo ? DemoNumberSize : 64);
                number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                PlaceTile(tile, slot * _pitch, 0);

                if (!_demo && _drag < 0 && !moving && slot >= _model.SettledCount &&
                    item.Id == _hover && item.Id != _wrong)
                    focusTile = tile.transform;
                var outline = _outlines[item.Id];
                bool error = item.Id == _wrong || (_incorrect && moving);
                bool hoverDrop = _drag >= 0 && slot == _over && item.Id != _drag;
                outline.gameObject.SetActive(item.Id != _drag && (error || hoverDrop));
                outline.color = error ? new Color32(183, 46, 82, 255) : DropHighlight;
                float edge = Mathf.Min(_pitch - _tile, 10) * .33f;
                outline.rectTransform.offsetMin = Vector2.one * -edge;
                outline.rectTransform.offsetMax = Vector2.one * edge;
            }
            PlaceHighlight(_focusCorners, focusTile, Mathf.Min(8, (_pitch - _tile) * .4f));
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
            RenderDemoProgress(_track, _fill, _cursor / (float)(_frames.Count - 1));
            bool landing = DemoComplete && (_movingA >= 0 || _wave >= 0);
            _previous.interactable = _cursor > 0 && !landing;
            _play.interactable = _next.interactable = !landing;
            Label(_play).text = DemoComplete ? "Thử ngay" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, 23);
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
            float width = (right - left) * _pitch + 16;
            float arc = SwapGuideHeight;
            const float compareHeight = 72;
            float badgeW = _width <= 390 ? 65 : 92;
            float badgeH = GuideBadgeHeight;
            _relation.fontSize = _width <= 390 ? 17 : 24;
            float badgeGap = swapping ? arc + 28 : CompareBadgeGap;
            Box(_badge.rectTransform, center - badgeW / 2, -badgeGap - badgeH, badgeW, badgeH);
            Box(_compare.rectTransform, center - width / 2, -compareHeight - 12, width, compareHeight);
            Box(_swapTop.rectTransform, center - width / 2, -arc - SwapGuideGap, width, arc);
            Center(_swapBottom.rectTransform, center - _boardWidth / 2, -_tileHeight / 2 - arc / 2 - SwapGuideGap, width, arc);
            _compare.gameObject.SetActive(!swapping);
            _swapTop.gameObject.SetActive(swapping);
            _swapBottom.gameObject.SetActive(swapping);
        }

        private float GuideBadgeHeight => _width <= 390 ? 34 : 46;
        private float SwapGuideHeight => Mathf.Clamp(_tile * .55f, 42, 64);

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
            Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";
            var icon = _sound.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = _view.Sprite(enabled ? "icon-sound" : "icon-mute");
            CenterButtonContent(_sound, icon, 22);
        }

        private void ShowResult()
        {
            if (_timedOut)
            {
                _result.Show("Hết giờ!", _elapsed, 0, false, note: "Đã hết thời gian làm bài. Bạn nhận 0 sao.");
                return;
            }
            int stars = _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            _result.Show("Mảng đã được sắp xếp!", _elapsed, stars, _level < 2, (_model.Rounds * 250) + " điểm",
                "Bạn đã sắp xếp xong dãy số!",
                ("Lượt sắp xếp", _model.Rounds.ToString()),
                ("Lần đổi chỗ", _model.Swaps.ToString()),
                ("Lần thử lại", _mistakes.ToString()));
        }

        private static string Clock(int seconds) => (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
    }
}

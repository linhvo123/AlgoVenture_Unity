using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DeviceApplication = UnityEngine.Device.Application;
using DeviceScreen = UnityEngine.Device.Screen;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class SelectionLesson
    {
        private const float CompareBadgeGap = 94;
        private const float SwapGuideGap = 14;
        private const float MinimumBadgeHeight = 24;
        private readonly Image[] _tiles = new Image[8], _outlines = new Image[8];
        private readonly Button[] _tileButtons = new Button[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI[] _slotLabels = new TextMeshProUGUI[8];
        private readonly Image[] _levelMarks = new Image[3];
        private RectTransform _board, _guide, _footer, _settings;
        private LessonResultView _result;
        private Button _back, _restart, _gear, _previous, _play, _next, _speed;
        private TextMeshProUGUI _title, _narration, _clock, _instruction, _steps, _complexity, _position, _relation, _ghostNumber;
        private Image _badge, _track, _fill, _playIcon, _ghost, _focusCorners;
        private Image _minimumBadge, _minimumPointer;
        private SortGuideArrow _compare, _swapTop, _swapBottom;
        private Sprite _happy, _encouraging;
        private float _width, _height, _tile, _tileHeight, _pitch, _boardWidth, _flightStageHeight;
        private bool _touchLayout, _wrappedBoard, _touchShortDemo;
        private float _rowPitch, _canvasScale, _deviceDpi, _singleRowFlightHeight;
        private Canvas _canvas;

        private void Build(Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _happy = foxHappy;
            _encouraging = foxEncouraging;
            var stage = _view.Stage;
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _title = _view.Text(stage, "Title", "Selection Sort", 32, true);
            _title.color = Color.black;
            _back = _view.HeaderButton("Back to map", "icon-back", () =>
            {
                if (!_demo && _model.Finished && !_finished) Win();
                back();
            });
            _restart = _view.HeaderButton("Restart lesson", "icon-replay", Restart);
            _gear = _view.HeaderButton("Settings", "icon-settings", ShowSettings);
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
            _minimumPointer = Rect(_board, "Minimum pointer").gameObject.AddComponent<Image>();
            _minimumPointer.color = new Color32(54, 43, 103, 255);
            _minimumPointer.raycastTarget = false;
            _minimumBadge = _view.Art(_board, "Minimum badge", "badge", true);
            var minimumLabel = _view.Text(_minimumBadge.transform, "Minimum label", "Nhỏ nhất đã thấy", 13, true);
            Stretch(minimumLabel.rectTransform);
            _minimumPointer.gameObject.SetActive(false);
            _minimumBadge.gameObject.SetActive(false);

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

        private void BuildSettings()
        {
            _settings = _view.CreateSettings(_services, HideSettings);
        }

        private void BuildResult(Action back)
        {
            _result = new LessonResultView(_view, _happy, _encouraging,
                () => LoadChallenge(_level, playStartSound: false), null, back, playDifficulty: StartChallenge);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _canvasScale = _canvas.scaleFactor;
            _deviceDpi = DeviceScreen.dpi;
            _touchLayout = DeviceApplication.isMobilePlatform;
            if (_touchLayout)
            {
                LayoutTouch();
                CompleteLayout();
                return;
            }
            _touchShortDemo = false;
            _singleRowFlightHeight = 0;
            bool portrait = _lastSize.x / _lastSize.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(Screen.width, 840, 1440);
            float minHeight = _demo ? (portrait ? 560 : 420) : (portrait ? 565 : 410);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / minHeight);
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float margin = portrait ? 12 : 28;
            float header = _view.LayoutLessonHeader(_title, _back, _restart, _gear);
            float narrationBottom = _view.LayoutLessonCopy(_narration, margin, header + (portrait ? 18 : 21), _width - 2 * margin, portrait ? 54 : 48);
            _narration.gameObject.SetActive(_demo);
            _clock.gameObject.SetActive(!_demo);
            _clock.fontSize = portrait ? 13 : 16;
            Box(_clock.rectTransform, 0, header + 32, _width, 30);
            _instruction.gameObject.SetActive(!_demo);
            _view.LayoutLessonCopy(_instruction, margin, header + 62, _width - 2 * margin, 24);
            _clockSeconds = -1;
            RenderClock();
            for (int i = 0; i < _levelMarks.Length; i++)
                Box(_levelMarks[i].rectTransform, _width / 2 - 74 + i * 52, header + 16, 44, 12);
            RenderLevelMarks();

            _footer.gameObject.SetActive(_demo);
            if (_demo) _view.LayoutDemoFooter(_footer, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
            LayoutBoard(portrait, header, narrationBottom);
            ShowSlotLabels(false);
            CompleteLayout();
        }

        private void CompleteLayout()
        {
            _result.Layout();
            RenderBoard();
            if (_demo) RenderDemo();
        }

        private void LayoutTouch()
        {
            float unitsToPixels = _deviceDpi > 0 ? _deviceDpi / 160f : 1;
            float scale = unitsToPixels / _canvasScale;
            _width = _lastSize.x / scale;
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            _narration.gameObject.SetActive(_demo);
            _clock.gameObject.SetActive(!_demo);
            _instruction.gameObject.SetActive(!_demo);
            _footer.gameObject.SetActive(_demo);
            _touchShortDemo = _demo && _height < 440 && _width >= 440;

            float boardTop;
            float boardBottom = _height - 12;
            if (_demo)
            {
                const float edge = 8;
                float header = _view.LayoutLessonHeader(_title, _back, _restart, _gear);
                float narrationBottom = _view.LayoutLessonCopy(_narration, edge, Mathf.Max(68, header + 4), _width - 2 * edge, 54);
                boardTop = Mathf.Max(narrationBottom + 8, _touchShortDemo ? 162 : 240);
                _view.LayoutDemoFooter(_footer, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
                boardBottom = -_footer.anchoredPosition.y - (_touchShortDemo ? 34 : 78);
            }
            else
            {
                boardTop = _view.LayoutTouchChallengeHeader(_title, _back, _restart, _gear, _levelMarks, _clock, _instruction);
            }

            _clockSeconds = -1;
            RenderClock();
            RenderLevelMarks();
            int count = _items.Count;
            float availableHeight = boardBottom - boardTop - 20;
            float gap = 8;
            bool wrapped = false;
            _singleRowFlightHeight = 0;
            if (_demo)
                _tile = Mathf.Clamp(Mathf.Min((_width - 24 - (count - 1) * gap) / count, (boardBottom - boardTop) * 96 / 104), 32, 68);
            else
                wrapped = ArraySwapPath.LayoutTouchBoard(count, _width, availableHeight, out _tile, out gap, out _singleRowFlightHeight);
            int columns = wrapped ? 4 : count;
            _tileHeight = _tile * 104 / 96;
            _pitch = _tile + gap;
            _rowPitch = wrapped ? ArraySwapPath.WrappedRowPitch(_tileHeight, availableHeight) : _tileHeight;
            _boardWidth = columns * _pitch - gap;
            float boardHeight = _tileHeight + (wrapped ? _rowPitch : 0);
            float middle = (boardTop + boardBottom + (wrapped || _singleRowFlightHeight > 0 ? 20 : 0)) / 2;
            Center(_board, 0, _height / 2 - middle, _boardWidth, boardHeight);
            _board.localScale = Vector3.one;
            _flightStageHeight = 2 * Mathf.Min(middle, _height - middle);
            ShowSlotLabels(wrapped);
            ClearDrag();
        }

        private Vector2 SlotPosition(int slot) =>
            _wrappedBoard ? ArraySlotPoint(slot, 4, _pitch, _rowPitch) : new Vector2(slot * _pitch, 0);

        private void ShowSlotLabels(bool wrapped)
        {
                _instruction.text = SortDirection.Instruction(_demo ? SortDirection.Ascending : _challenge.SortOrder, wrapped);
            _wrappedBoard = wrapped;
            for (int i = 0; i < _slotLabels.Length; i++)
            {
                bool visible = _touchLayout && !_demo && i < _items.Count;
                if (visible && !_slotLabels[i])
                    _slotLabels[i] = _view.Text(_board, "Index " + i, i.ToString(), 13, true);
                if (!_slotLabels[i]) continue;
                _slotLabels[i].gameObject.SetActive(visible);
                if (!visible) continue;
                Vector2 position = SlotPosition(i);
                float flightRoom = Mathf.Max(0, (_singleRowFlightHeight - _tileHeight) / 2);
                Box(_slotLabels[i].rectTransform, position.x, position.y - ArraySwapPath.LabelSpace - flightRoom, _tile, 18);
            }
        }

        private void LayoutBoard(bool portrait, float headerBottom, float narrationBottom)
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
                float ceiling = Mathf.Max(narrationBottom + 2, headerBottom + (portrait ? 75 : 67));
                float floor = -_footer.anchoredPosition.y - 4;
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
            int minimum = _demo && _movingA < 0 ? DemoMinimum : -1;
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
                bool highlighted = _demo && (slot == minimum || slot == Frame.ScanSlot ||
                    (Frame.Kind == SelectionStepKind.Choose && slot == Frame.SettledCount));
                string sprite = _incorrect && moving ? "tile-retry" : slot < _landed && !moving ? "tile-correct"
                    : highlighted ? "tile-active" : "tile";
                tile.sprite = _view.Sprite(sprite);
                tile.enabled = number.enabled = item.Id != _drag;
                number.text = item.Value.ToString();
                number.fontSize = Mathf.Clamp(_tile * .43f, 16, _demo ? DemoNumberSize : 64);
                number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                Vector2 position = SlotPosition(slot);
                float lift = _demo && _movingA < 0 ? _demoLift.Offset(slot, _demoLiftTime, _tileHeight) : 0;
                PlaceTile(tile, position.x, position.y - lift);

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
            RenderMinimum(minimum);
            RenderFlight();
        }

        private void RenderMinimum(int slot)
        {
            bool visible = slot >= 0;
            _minimumBadge.gameObject.SetActive(visible);
            _minimumPointer.gameObject.SetActive(visible);
            if (!visible) return;
            Vector2 position = SlotPosition(slot);
            float center = position.x + _tile / 2;
            float width = Mathf.Min(142, _boardWidth);
            float top = position.y + _tileHeight;
            Box(_minimumPointer.rectTransform, center - 1, top, 2, 6);
            Box(_minimumBadge.rectTransform, Mathf.Clamp(center - width / 2, 0, _boardWidth - width), top + 6,
                width, MinimumBadgeHeight);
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
            _narration.text = DemoComplete ? DemoComplexity.Text("selection") : Frame.Narration;
            _steps.text = "Tổng số bước: <b>" + (Frame.Comparisons + Frame.Swaps) + "</b> bước";
            _position.text = (_cursor + 1) + " / " + _frames.Count;
            RenderDemoProgress(_track, _fill, _cursor / (float)(_frames.Count - 1));
            bool landing = DemoComplete && (_movingA >= 0 || _wave >= 0);
            _previous.interactable = _cursor > 0 && !landing;
            _play.interactable = _next.interactable = !landing;
            Label(_play).text = DemoComplete ? "Thử ngay" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, DemoPlayIconSize);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(DemoComplete ? "icon-replay" : "icon-next");
            RenderGuide();
        }

        private void RenderGuide()
        {
            bool swapped = _cursor > 0 && Frame.Swaps > _frames[_cursor - 1].Swaps;
            bool choosingSwap = Frame.Kind == SelectionStepKind.Choose && Frame.Left != Frame.Right;
            bool swapping = choosingSwap || (swapped && (!DemoComplete || _movingA >= 0));
            _guide.gameObject.SetActive(swapping || Frame.Kind == SelectionStepKind.Scan);
            if (!_guide.gameObject.activeSelf) return;
            int left = Frame.Left;
            int right = Frame.Right;
            var operands = swapped ? _frames[_cursor - 1].Items : _items;
            int a = operands[left].Value;
            int b = operands[right].Value;
            _relation.text = a + (swapping ? " ↔ " : a > b ? " > " : a < b ? " < " : " = ") + b;
            float center = (left + right) * _pitch / 2 + _tile / 2;
            float width = (right - left) * _pitch + 16;
            float arc = SwapGuideHeight;
            float compareHeight = _touchShortDemo ? 20 : 72;
            float badgeW = _width <= 390 ? 65 : 92;
            float badgeH = GuideBadgeHeight;
            _relation.fontSize = _width <= 390 ? 17 : 24;
            float badgeGap = _touchShortDemo ? (swapping ? 27 : 32) : swapping ? arc + 28 : CompareBadgeGap;
            float swapGap = _touchShortDemo ? 4 : SwapGuideGap;
            Box(_badge.rectTransform, center - badgeW / 2, -badgeGap - badgeH, badgeW, badgeH);
            Box(_compare.rectTransform, center - width / 2, -compareHeight - 12, width, compareHeight);
            Box(_swapTop.rectTransform, center - width / 2, -arc - swapGap, width, arc);
            Center(_swapBottom.rectTransform, center - _boardWidth / 2, -_tileHeight / 2 - arc / 2 - swapGap, width, arc);
            _compare.gameObject.SetActive(!swapping);
            _swapTop.gameObject.SetActive(swapping);
            _swapBottom.gameObject.SetActive(swapping && !choosingSwap && (!_touchShortDemo || _height >= 340));
        }

        private float GuideBadgeHeight => _touchShortDemo ? 22 : _width <= 390 ? 34 : 46;
        private float SwapGuideHeight => _touchShortDemo ? 22 : Mathf.Clamp(_tile * .55f, 42, 64);

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, TimeLimit, _mistakes));
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _view.UpdateChallengeClock(_clock, seconds, TimeLimit);
        }

        private void RenderLevelMarks()
        {
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                _levelMarks[i].gameObject.SetActive(!_demo);
                _levelMarks[i].sprite = _view.Sprite(_progress.IsSelectionLevelCompleted(i) ? "fill" : "level");
            }
        }

        private void ShowResult()
        {
            if (_timedOut)
            {
                _result.Show("Hết giờ!", LessonTiming.Used(_elapsed, TimeLimit, _mistakes), 0, false,
                    note: "Đã hết thời gian làm bài. Bạn nhận 0 sao.", statistics: new[] { LessonResultView.MistakeStat(_mistakes) });
                return;
            }
            int stars = LessonTiming.Stars(_elapsed, TimeLimit, _mistakes);
            _result.SetChallenge(_level);
            _result.Show("Mảng đã được sắp xếp!", LessonTiming.Used(_elapsed, TimeLimit, _mistakes), stars, false,
                null, "Bạn đã sắp xếp xong dãy số!",
                ("Lượt sắp xếp", _model.Rounds.ToString()),
                ("Lần đổi chỗ", _model.Swaps.ToString()),
                ("Lần thử lại", _mistakes.ToString()));
        }

    }
}

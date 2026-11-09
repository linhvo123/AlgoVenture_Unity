using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class InsertionLesson
    {
        private readonly Image[] _tiles = new Image[8], _levels = new Image[3], _stars = new Image[3];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly Button[] _tileButtons = new Button[8];
        private RectTransform _board, _guide, _footer, _settings, _result;
        private TextMeshProUGUI _title, _narration, _clock, _instruction, _feedback, _tempText, _ghostNumber, _relation;
        private TextMeshProUGUI _stats, _complexity, _position, _resultTitle, _resultTime, _score, _summary, _sync;
        private Image _temp, _hole, _ghost, _focusCorners, _dropOutline, _badge, _track, _fill, _playIcon, _fox;
        private Button _back, _restart, _gear, _previous, _play, _next, _speedButton, _sound, _retry, _harder, _map;
        private SortGuideArrow _arrow;
        private Sprite _happy, _encouraging;
        private float _width, _height, _tile, _tileHeight, _pitch, _row, _boardWidth, _centerOffset;

        private void Build(Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _happy = foxHappy;
            _encouraging = foxEncouraging;
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Insertion Sort", 32, true);
            _title.color = Color.black;
            _back = _view.Action(stage, "Back to map", null, "icon-back", back);
            _restart = _view.Action(stage, "Replay challenge", null, "icon-replay", () => StartChallenge(_level));
            _gear = _view.Action(stage, "Settings", null, "icon-settings", ShowSettings);
            _narration = _view.Text(stage, "Narration", "", 21);
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _instruction = _view.Text(stage, "Challenge instruction", ChallengeInstruction, 16);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Insertion board");
            var slot = Resources.Load<Sprite>("Insertion/slot");
            _temp = BuildSlot("Temporary slot", slot);
            _tempText = _view.Text(_board, "Temporary slot label", "Ô tạm", 15, true);
            _hole = BuildSlot("Empty slot", slot);
            for (int i = 0; i < _tiles.Length; i++)
            {
                int id = i;
                var tile = _tiles[i] = _view.Art(_board, "Insertion tile " + i, "tile");
                _numbers[i] = Number(tile.transform);
                var button = _tileButtons[i] = tile.gameObject.AddComponent<Button>();
                button.targetGraphic = tile;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => Act(id));
                var input = tile.gameObject.AddComponent<InsertionTileInput>();
                input.Lesson = this;
                input.Id = id;
            }
            _focusCorners = FocusCorners(_board, Resources.Load<Sprite>("Selection/focus-corners"), 16);
            _dropOutline = TileDecoration(_board, "Drop outline", Resources.Load<Sprite>("Selection/tile-outline"));
            _dropOutline.color = DropHighlight;
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = Number(_ghost.transform);
            _ghost.gameObject.SetActive(false);

            _guide = Rect(_board, "Insertion guide");
            Stretch(_guide);
            _arrow = Rect(_guide, "Guide arrow").gameObject.AddComponent<SortGuideArrow>();
            Stretch(_arrow.rectTransform);
            _arrow.raycastTarget = false;
            _badge = _view.Art(_guide, "Guide caption", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 20, true);
            Stretch(_relation.rectTransform);
            _feedback = _view.Text(stage, "Move feedback", "", 16);
            BuildFooter();
            BuildSettings();
            BuildResult(back);
        }

        private Image BuildSlot(string name, Sprite sprite)
        {
            var image = TileDecoration(_board, name, sprite);
            var plus = _view.Text(image.transform, "Plus", "+", 27);
            Stretch(plus.rectTransform);
            return image;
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
            _stats = _view.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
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
            _speedButton = _view.Action(_footer, "Demo speed", "1x", null, () =>
            {
                _speed = (_speed + 1) % Speeds.Length;
                Label(_speedButton).text = _speed == 0 ? "1x" : _speed == 1 ? "1.5x" : "2x";
                Sound("tap");
            });
        }

        private RectTransform Modal(string name, out RectTransform overlay)
        {
            overlay = Rect(_view.Stage, name);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 28, 59, 145);
            return _view.Art(overlay, name + " panel", "panel", true).rectTransform;
        }

        private void BuildSettings()
        {
            var panel = Modal("Settings", out _settings);
            Center(panel, 0, 0, 300, 150);
            Box(_view.Text(panel, "Settings title", "Cài đặt", 25, true).rectTransform, 15, 10, 220, 40);
            var close = _view.Action(panel, "Close settings", null, "icon-close", HideSettings);
            Box(RectOf(close), 244, 12, 42, 42);
            _sound = _view.Action(panel, "Toggle sound", "Âm thanh bật", "icon-sound", ToggleSound);
            Label(_sound).fontSize = ActionLabelSize;
            Box(RectOf(_sound), 20, 76, 260, 50);
            _settings.gameObject.SetActive(false);
        }

        private void BuildResult(Action back)
        {
            var panel = Modal("Insertion result", out _result);
            _resultTitle = _view.Text(panel, "Result title", "", 27, true);
            _fox = Rect(panel, "Cáo").gameObject.AddComponent<Image>();
            _fox.preserveAspect = true;
            _fox.raycastTarget = false;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _view.Art(panel, "Star " + (i + 1), "icon-star");
            _resultTime = _view.Text(panel, "Time spent", "", 16, true);
            _score = _view.Text(panel, "Score", "", 20, true);
            _summary = _view.Text(panel, "Move summary", "", 16);
            _sync = _view.Text(panel, "Sync status", "", 13);
            _retry = _view.Action(panel, "Retry", "Chơi lại", null, () => StartChallenge(_level));
            _harder = _view.Action(panel, "Increase difficulty", "Tăng độ khó", null, () => StartChallenge(_level + 1));
            _map = _view.Action(panel, "Continue to map", "Đi tiếp cùng Cáo", null, back);
            _harder.image.sprite = _map.image.sprite = _view.Sprite("button-hint");
            Label(_retry).fontSize = Label(_harder).fontSize = Label(_map).fontSize = ActionLabelSize;
            _result.gameObject.SetActive(false);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            bool compact = _lastSize.x / _lastSize.y < .9f;
            _width = compact ? 390 : Mathf.Clamp(_lastSize.x, 840, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (compact ? 565 : 480));
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = compact ? 43 : _height < 620 ? 44 : 50;
            float margin = compact ? 12 : 28;
            float top = compact ? 11 : _height < 620 ? 6 : 16;
            float header = top + button;
            Box(RectOf(_back), margin, top, button, button);
            Box(RectOf(_gear), _width - margin - button, top, button, button);
            Box(RectOf(_restart), _width - margin - button * 2 - 10, top, button, button);
            _title.fontSize = compact ? (_demo ? 23 : 18) : _height < 620 ? 23 : 32;
            Box(_title.rectTransform, margin + button * 2, top, _width - 2 * (margin + button * 2), button);
            _narration.fontSize = NarrationSize(compact, _height);
            Box(_narration.rectTransform, margin, header + 18, _width - 2 * margin, 48);
            _clock.fontSize = compact ? 13 : 16;
            Box(_clock.rectTransform, 0, header + 32, _width, 30);
            _instruction.fontSize = InstructionSize(compact);
            Box(_instruction.rectTransform, margin, header + 62, _width - 2 * margin, 24);
            for (int i = 0; i < _levels.Length; i++)
                Box(_levels[i].rectTransform, _width / 2 - 74 + 52 * i, header + 16, 44, 12);
            _narration.gameObject.SetActive(_demo);
            _restart.gameObject.SetActive(!_demo);
            _clock.gameObject.SetActive(!_demo);
            _instruction.gameObject.SetActive(!_demo);
            _footer.gameObject.SetActive(_demo);
            _feedback.gameObject.SetActive(!_demo);
            RenderLevels();
            _lastSecond = -1;
            RenderClock();

            float gap = compact ? 6 : 18;
            _tile = Mathf.Min(_demo ? 156 : 142, (_width - 2 * margin - (_state.Items.Count - 1) * gap) / _state.Items.Count);
            _tileHeight = _tile * 104 / 96;
            _pitch = _tile + gap;
            _row = _tileHeight + (compact ? 76 : 104);
            _boardWidth = _state.Items.Count * _pitch - gap;
            float boardHeight = _row + _tileHeight;
            float ceiling = header + (_demo ? 75 : 108);
            float floor = _height - (_demo ? DemoFooterInset + 15 : 110);
            float boardScale = Mathf.Min(1, (floor - ceiling) / boardHeight);
            float boardTop = ceiling + (floor - ceiling - boardHeight * boardScale) / 2;
            Box(_board, (_width - _boardWidth * boardScale) / 2, boardTop, _boardWidth, boardHeight);
            _board.localScale = Vector3.one * boardScale;
            _centerOffset = (_height / 2 - boardTop) / boardScale - _row - _tileHeight / 2;
            _feedback.fontSize = compact ? 14 : 16;
            Box(_feedback.rectTransform, margin, boardTop + boardHeight * boardScale + 15, _width - 2 * margin, 40);
            ClearDrag();
            if (_demo)
            {
                _view.LayoutDemoFooter(_footer, compact, _stats, _complexity, _position, _track, _previous, _play, _next, _speedButton);
                RenderGuide();
                RenderDemoControls();
            }
            else _guide.gameObject.SetActive(false);
            if (_motion >= 0) CompleteMotion();
            else RenderBoard();
            LayoutResult();
        }

        private Vector2 TilePoint(int position)
        {
            if (position != InsertionSort.Temp)
            {
                float offset = _centerProgress < 0 ? 0 : Mathf.SmoothStep(0, _centerOffset, _centerProgress / CenterTime);
                return new Vector2(position * _pitch, _row + offset);
            }
            return new Vector2(_demo ? _state.Cursor * _pitch : (_boardWidth - _tile) / 2, 0);
        }

        private void PositionTile(RectTransform rect, Vector2 point) => Box(rect, point.x, point.y, _tile, _tileHeight);

        private void RenderBoard()
        {
            if (_tile <= 0) return;
            bool holding = _state.Key.HasValue;
            bool showTemp = !_state.Finished && (!_demo || holding || Frame.Guide == InsertionGuide.Lift);
            _temp.gameObject.SetActive(showTemp && !holding);
            _tempText.gameObject.SetActive(showTemp);
            _tempText.text = _demo ? "Số đang xét" : "Ô tạm";
            var tempPoint = TilePoint(InsertionSort.Temp);
            PositionTile(_temp.rectTransform, tempPoint);
            Box(_tempText.rectTransform, tempPoint.x - 22, -24, _tile + 44, 22);
            _hole.gameObject.SetActive(holding);
            if (holding) PositionTile(_hole.rectTransform, TilePoint(_state.Hole));
            Transform focus = _drag >= 0 ? _ghost.transform : null;
            bool showGreen = !_state.Finished || Centered;
            float progress = Mathf.Clamp01(_motion / MoveTime);
            float eased = 1 - Mathf.Pow(1 - progress, 3);
            for (int id = 0; id < _tiles.Length; id++)
            {
                var tile = _tiles[id];
                tile.gameObject.SetActive(id < _state.Items.Count);
                if (id >= _state.Items.Count) continue;
                int position = _state.Position(id);
                var item = position == InsertionSort.Temp ? _state.Key.Value : _state.Items[position].Value;
                bool active = _demo && IsGuideOperand(position);
                string art = id == _wrong ? "tile-retry" : showGreen && _green[id] && _state.IsSettled(position) ? "tile-correct"
                    : active || position == InsertionSort.Temp ? "tile-active" : "tile";
                tile.sprite = _view.Sprite(art);
                tile.enabled = _numbers[id].enabled = id != _drag;
                tile.raycastTarget = !_demo;
                _tileButtons[id].enabled = !_demo;
                _numbers[id].text = item.Value.ToString();
                _numbers[id].fontSize = Mathf.Clamp(_tile * .43f, 16, 64);
                _numbers[id].rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                var point = TilePoint(position);
                PositionTile(tile.rectTransform, _motion < 0 ? point : Vector2.Lerp(_origins[id], point, eased));
                if (_wave < 0) tile.rectTransform.localScale = Vector3.one;
                if (_drag < 0 && CanMove && id == _hover && id != _wrong) focus = tile.transform;
            }
            Transform drop = null;
            if (_drag >= 0 && _over == _state.NextTarget)
                drop = _over == InsertionSort.Temp ? _temp.transform : _hole.transform;
            PlaceHighlight(_focusCorners, focus, 4);
            PlaceHighlight(_dropOutline, drop, 3);
        }

        private bool IsGuideOperand(int position)
        {
            switch (Frame.Guide)
            {
                case InsertionGuide.Compare:
                case InsertionGuide.Explain:
                    return _state.Key.HasValue ? position == InsertionSort.Temp || position == _state.Hole - 1
                        : position == _state.Cursor || position == _state.Cursor - 1;
                case InsertionGuide.Lift: return position == _state.Cursor;
                case InsertionGuide.Shift: return position == _state.Hole - 1;
                case InsertionGuide.Insert: return position == InsertionSort.Temp;
                default: return false;
            }
        }

        private void RenderGuide()
        {
            var guide = Frame.Guide;
            _guide.gameObject.SetActive(guide != InsertionGuide.None);
            if (guide == InsertionGuide.None) return;
            float X(int slot) => slot * _pitch + _tile / 2;
            bool held = _state.Key.HasValue;
            float keyX = X(_state.Cursor);
            float rail = held ? (_row + _tileHeight) / 2 : _row - 48;
            float keyY = held ? _tileHeight + 22 : _row - 25;
            float captionX = keyX;
            float captionY = rail - 42;
            int key = held ? _state.Key.Value.Value : _state.Items[_state.Cursor].Value.Value;
            if (guide == InsertionGuide.Lift)
            {
                _arrow.SetRoute(false, new Vector2(keyX, _row - 13), new Vector2(keyX, _tileHeight + 22));
                _relation.text = $"Lấy {key}";
                captionX += keyX < _boardWidth / 2 ? 60 : -60;
                captionY = (_row + _tileHeight) / 2 - 17;
            }
            else if (guide == InsertionGuide.Shift)
            {
                float from = X(_state.Hole - 1), to = X(_state.Hole);
                _arrow.SetRoute(false, new Vector2(from, _row - 23), new Vector2(to - 13, _row - 23));
                _relation.text = $"Dịch {_state.NextItem.Value}";
                captionX = (from + to) / 2;
                captionY = _row - 63;
            }
            else
            {
                bool compare = guide != InsertionGuide.Insert;
                int leftSlot = compare ? (held ? _state.Hole - 1 : _state.Cursor - 1) : _state.Hole;
                float leftX = X(leftSlot);
                _arrow.SetRoute(compare, new Vector2(keyX, keyY), new Vector2(keyX, rail),
                    new Vector2(leftX, rail), new Vector2(leftX, _row - 25));
                captionX = (keyX + leftX) / 2;
                if (compare)
                {
                    int left = _state.Items[leftSlot].Value.Value;
                    string sign = guide == InsertionGuide.Compare ? "?" : left > key ? ">" : left < key ? "<" : "=";
                    _relation.text = $"{left} {sign} {key}";
                }
                else _relation.text = $"Chèn {key}";
                if (held)
                {
                    // Keep the badge to the side of the held card on compact screens.
                    captionX = leftX;
                    captionY = rail - 37;
                }
            }
            _relation.fontSize = _width <= 390 ? 16 : 21;
            float badgeWidth = Mathf.Max(66, _relation.preferredWidth + 22);
            Box(_badge.rectTransform, Mathf.Clamp(captionX - badgeWidth / 2, 0, _boardWidth - badgeWidth),
                captionY, badgeWidth, 34);
        }

        private void RenderDemoControls()
        {
            _narration.text = Frame.Narration;
            _stats.text = $"Tổng số bước: <b>{_cursor}</b> bước";
            _position.text = $"{_cursor + 1} / {_frames.Count}";
            RenderDemoProgress(_track, _fill, _cursor / (float)(_frames.Count - 1));
            _previous.interactable = _cursor > 0;
            _play.interactable = _next.interactable = !DemoDone || (Centered && _wave < 0);
            Label(_play).text = DemoDone ? "Thử ngay" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, 23);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(DemoDone ? "icon-replay" : "icon-next");
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (seconds == _lastSecond) return;
            _lastSecond = seconds;
            _clock.text = $"Còn lại  <b><size=130%>{Clock(seconds)}</size></b>";
        }

        private void RenderLevels()
        {
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = _view.Sprite(_progress.IsInsertionLevelCompleted(i) ? "fill" : "level");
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

        private void RenderSync()
        {
            if (_reportSync)
                _sync.text = _progress.IsInsertionLevelCompleted(2) ? "Đã đồng bộ tiến độ tài khoản."
                    : _account.SyncStatus ?? "Đang đồng bộ tiến độ…";
        }

        private void LayoutResult()
        {
            var panel = (RectTransform)_resultTitle.transform.parent;
            float width = Mathf.Min(510, _width - 26);
            Center(panel, 0, 0, width, 390);
            _resultTitle.fontSize = width < 400 ? 22 : 27;
            Box(_resultTitle.rectTransform, 12, 14, width - 24, 43);
            for (int i = 0; i < _stars.Length; i++)
                Box(_stars[i].rectTransform, width / 2 - 90 + i * 63, 60, 54, 54);
            Box(_fox.rectTransform, 20, 123, 92, 124);
            Box(_resultTime.rectTransform, 115, 123, width - 130, 26);
            Box(_score.rectTransform, 115, 152, width - 130, 27);
            Box(_summary.rectTransform, 115, 179, width - 130, 76);
            Box(_sync.rectTransform, 12, 252, width - 24, 30);
            float actionWidth = _harder.gameObject.activeSelf ? (width - 56) / 2 : width - 44;
            Box(RectOf(_retry), 22, 287, actionWidth, 44);
            Box(RectOf(_harder), width - 22 - actionWidth, 287, actionWidth, 44);
            Box(RectOf(_map), 22, 337, width - 44, 44);
        }

        private void ShowResult()
        {
            _resultTitle.text = _timedOut ? "Hết giờ!" : "Xếp xong rồi!";
            _fox.sprite = _timedOut ? _encouraging : _happy;
            _fox.enabled = _fox.sprite;
            int stars = _timedOut ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            for (int i = 0; i < _stars.Length; i++)
                _stars[i].sprite = _view.Sprite(i < stars ? "icon-star" : "icon-star-empty");
            _resultTime.text = "Thời gian: " + Clock(Mathf.FloorToInt(_elapsed));
            _score.text = _timedOut ? "" : $"{Mathf.Max(0, _state.Moves * 100 - _mistakes * 25)} điểm";
            _summary.text = _timedOut ? "Thử lại nhé! Đưa số cần chèn vào ô tạm trước."
                : $"Bước đã thực hiện: {_state.Moves}\nLần dịch số: {_state.Shifts}\nLần thử lại: {_mistakes}";
            _harder.gameObject.SetActive(!_timedOut && _level < 2);
            _retry.image.sprite = _view.Sprite(_harder.gameObject.activeSelf ? "button-primary" : "button-hint");
            Label(_map).text = _timedOut ? "Về bản đồ" : "Đi tiếp cùng Cáo";
            LayoutResult();
            _result.gameObject.SetActive(true);
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
    }
}

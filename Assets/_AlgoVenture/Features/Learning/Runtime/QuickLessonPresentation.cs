using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class QuickLesson
    {
        private const int MaxTiles = 8;
        private const int LaneCount = 4;
        private static readonly Color32 Gold = new(255, 219, 59, 255);
        private readonly Image[] _tiles = new Image[MaxTiles], _lines = new Image[LaneCount],
            _levels = new Image[3], _stars = new Image[3];
        private readonly Button[] _cards = new Button[MaxTiles], _receivers = new Button[LaneCount];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[MaxTiles], _labels = new TextMeshProUGUI[LaneCount];
        private readonly Vector2[] _targets = new Vector2[MaxTiles], _origins = new Vector2[MaxTiles],
            _shownPositions = new Vector2[MaxTiles];
        private readonly int[] _columns = new int[LaneCount];
        private readonly Vector2[] _laneCenters = new Vector2[LaneCount];
        private readonly Rect[] _hits = new Rect[LaneCount];
        private readonly Rect[] _laneBounds = new Rect[LaneCount], _laneOrigins = new Rect[LaneCount];
        private readonly bool[] _settled = new bool[MaxTiles];
        private BubbleLessonView _view;
        private RectTransform _board, _footer, _settings, _result, _resultPanel;
        private Button _back, _gear, _restart, _previous, _play, _next, _speedButton,
            _sound, _retry, _harder, _map;
        private TextMeshProUGUI _title, _clock, _feedback, _narration, _stats, _complexity,
            _position, _relation, _resultTitle, _resultTime, _summary, _sync;
        private Image _track, _fill, _playIcon, _nextIcon, _badge, _corners, _pivotCorners, _fox;
        private Sprite _happy, _encouraging, _plain, _active, _green;
        private SortGuideArrow _arrow;
        private Vector2 _lastSize;
        private float _width, _height, _tile, _tileHeight, _gap, _sourceTop, _sourceBottom;
        private bool _portrait;
        private int _clockSeconds = -1;

        private void Build(Sprite happy, Sprite encouraging, Action back)
        {
            _happy = happy;
            _encouraging = encouraging;
            _plain = _view.Sprite("tile");
            _active = _view.Sprite("tile-active");
            _green = _view.Sprite("tile-settled");
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Quick Sort", 32, true);
            _title.color = Color.black;
            _back = _view.Action(stage, "Back to map", null, "icon-back", back);
            _gear = _view.Action(stage, "Settings", null, "icon-settings", ShowSettings);
            _restart = _view.Action(stage, "Replay challenge", null, "icon-replay", () => StartChallenge(_level));
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _feedback = _view.Text(stage, "Move feedback", "", 15);
            _feedback.color = new Color32(112, 35, 51, 255);
            _narration = _view.Text(stage, "Narration", "", 21);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Quick Sort board");
            Stretch(_board);
            for (int i = 0; i < LaneCount; i++)
            {
                var lane = (QuickLane)i;
                var receiver = _receivers[i] = Rect(_board, lane + " receiver").gameObject.AddComponent<Button>();
                var hit = receiver.gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                receiver.targetGraphic = hit;
                receiver.transition = Selectable.Transition.None;
                receiver.onClick.AddListener(() =>
                {
                    if (CanMove && _selected >= 0 && _drag < 0) Place(_selected, lane);
                });
                _lines[i] = FlatImage(_board, lane + " line", Color.black);
                _labels[i] = _view.Text(_board, lane + " label", "", 19, true);
                _labels[i].color = Color.black;
            }
            for (int i = 0; i < MaxTiles; i++)
            {
                int id = i;
                var tile = _tiles[i] = _view.Art(_board, "Number " + i, "tile");
                var number = _numbers[i] = _view.Text(tile.transform, "Value", "", 48, true);
                number.color = Color.black;
                Stretch(number.rectTransform);
                number.rectTransform.offsetMin = new Vector2(0, 5);
                var button = _cards[i] = tile.gameObject.AddComponent<Button>();
                button.targetGraphic = tile;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => Select(id));
                var input = tile.gameObject.AddComponent<QuickTileInput>();
                input.Lesson = this;
                input.Id = id;
            }
            _arrow = Rect(_board, "Quick Sort guide").gameObject.AddComponent<SortGuideArrow>();
            Stretch(_arrow.rectTransform);
            _arrow.raycastTarget = false;
            _badge = _view.Art(_board, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Comparison", "", 17, true);
            Stretch(_relation.rectTransform);
            var corners = Resources.Load<Sprite>("Selection/focus-corners");
            _corners = FocusCorners(_board, corners, 14);
            _pivotCorners = FocusCorners(_board, corners, 14);
            _arrow.gameObject.SetActive(false);
            _badge.gameObject.SetActive(false);
            BuildFooter();
            BuildModals(back);
        }

        private static Image FlatImage(Transform parent, string name, Color color)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void BuildFooter()
        {
            _footer = Rect(_view.Stage, "Demo controls");
            _stats = _view.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _view.Text(_footer, "Complexity", "Độ phức tạp: <b>O(n log n)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _position = _view.Text(_footer, "Playback position", "", 14, true);
            _track = _view.Art(_footer, "Progress track", "track", true);
            _fill = _view.Art(_footer, "Progress fill", "fill", true);
            _previous = _view.Action(_footer, "Previous step", null, "icon-previous", () => Step(-1));
            _play = _view.Action(_footer, "Demo primary action", "Bắt đầu", "icon-play", ActivateDemoMain);
            _play.image.sprite = _view.Sprite("button-primary");
            _playIcon = _play.transform.Find("Icon").GetComponent<Image>();
            _next = _view.Action(_footer, "Next or replay demo", null, "icon-next", () => Step(DemoDone ? -_cursor : 1));
            _nextIcon = _next.transform.Find("Icon").GetComponent<Image>();
            _speedButton = _view.Action(_footer, "Playback speed", "1x", null, () =>
            {
                _speed = (_speed + 1) % Speeds.Length;
                RenderDemoControls();
            });
        }

        private RectTransform Modal(string name, out RectTransform overlay)
        {
            overlay = Rect(_view.Stage, name);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = new Color32(33, 28, 59, 145);
            var panel = _view.Art(overlay, name + " panel", "panel", true).rectTransform;
            overlay.gameObject.SetActive(false);
            return panel;
        }

        private void BuildModals(Action back)
        {
            var settings = Modal("Settings", out _settings);
            Center(settings, 0, 0, 300, 150);
            Box(_view.Text(settings, "Settings title", "Cài đặt", 25, true).rectTransform, 15, 10, 220, 40);
            Box(RectOf(_view.Action(settings, "Close settings", null, "icon-close", HideSettings)), 244, 12, 42, 42);
            _sound = _view.Action(settings, "Toggle sound", "", "icon-sound", ToggleSound);
            Label(_sound).fontSize = ActionLabelSize;
            Box(RectOf(_sound), 20, 76, 260, 50);

            _resultPanel = Modal("Quick Sort result", out _result);
            _resultTitle = _view.Text(_resultPanel, "Result title", "", 27, true);
            _resultTime = _view.Text(_resultPanel, "Time spent", "", 16, true);
            _summary = _view.Text(_resultPanel, "Result summary", "", 16);
            _sync = _view.Text(_resultPanel, "Sync status", "", 13);
            _fox = FlatImage(_resultPanel, "Cáo", Color.white);
            _fox.preserveAspect = true;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _view.Art(_resultPanel, "Star " + (i + 1), "icon-star");
            _retry = _view.Action(_resultPanel, "Retry", "Chơi lại", null, () => StartChallenge(_level));
            _harder = _view.Action(_resultPanel, "Increase difficulty", "Tăng độ khó", null, () => StartChallenge(_level + 1));
            _map = _view.Action(_resultPanel, "Continue to map", "Về bản đồ", null, back);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _portrait = _lastSize.x / _lastSize.y < .9f;
            _width = _portrait ? 390 : Mathf.Clamp(_lastSize.x, 800, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (_portrait ? 565 : 480));
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = _portrait || _height < 620 ? 43 : 50;
            float margin = _portrait ? 12 : 28;
            float top = _height < 620 ? 8 : 16;
            float header = top + button;
            Box(RectOf(_back), margin, top, button, button);
            Box(RectOf(_gear), _width - margin - button, top, button, button);
            Box(RectOf(_restart), _width - margin - button * 2 - 9, top, button, button);
            _title.fontSize = _portrait ? 22 : _height < 620 ? 25 : 32;
            Box(_title.rectTransform, margin + button * 2 + 9, top, _width - 2 * (margin + button * 2 + 9), button);
            _narration.fontSize = NarrationSize(_portrait, _height);
            Box(_narration.rectTransform, margin, header + 12, _width - 2 * margin, _portrait ? 62 : 46);
            Box(_clock.rectTransform, 0, header + 25, _width, 27);
            Box(_feedback.rectTransform, margin, header + 49, _width - margin * 2, 29);
            for (int i = 0; i < _levels.Length; i++)
                Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, header + 10, 44, 12);
            _narration.gameObject.SetActive(_demo);
            _footer.gameObject.SetActive(_demo);
            _restart.gameObject.SetActive(!_demo);
            _clock.gameObject.SetActive(!_demo);
            _feedback.gameObject.SetActive(!_demo);
            _sourceTop = header + (_portrait ? 86 : 70);
            _sourceBottom = _height - (_demo ? DemoFooterInset + 10 : 22);
            CancelPointer();
            Array.Clear(_hits, 1, LaneCount - 1);
            PlanBoard(!_timeout && _phase is (Phase.Returning or Phase.Centering) ? .15f : 0);
            _clockSeconds = -1;
            RenderClock();
            RenderLevels();
            if (_demo)
            {
                _view.LayoutDemoFooter(_footer, _portrait, _stats, _complexity, _position, _track, _previous, _play, _next, _speedButton);
                RenderDemoControls();
            }
            LayoutResult();
        }

        private void PlanBoard(float duration)
        {
            Array.Copy(_shownPositions, _origins, MaxTiles);
            for (int lane = 1; lane < LaneCount; lane++)
                _laneOrigins[lane] = CurrentLaneBounds(lane);
            int total = _model.Items.Count;
            bool centered = DemoDone || _phase is Phase.Centering or Phase.Wave or Phase.Result;
            bool returning = _phase == Phase.Returning;
            bool showGroups = !centered;
            bool hasPivot = _model.Pivot >= 0;
            int leftSlots = GroupSlots(QuickLane.Small);
            int pivotSlots = GroupSlots(QuickLane.Equal);
            int rightSlots = GroupSlots(QuickLane.Large);

            _gap = _demo ? (_portrait ? 8 : 16) : (_portrait ? 6 : 10);
            int sourceColumns = _portrait && total > 5 ? (total + 1) / 2 : total;
            int sourceRows = Mathf.CeilToInt((float)total / sourceColumns);
            float available = Mathf.Max(90, _sourceBottom - _sourceTop);
            float laneGap = _demo ? Mathf.Clamp(available * .13f, 34, _portrait ? 48 : 76) : _portrait ? 20 : 28;
            int reservedRows = _portrait ? sourceRows + 4 : 2;
            float rowsHeight = available - (_portrait ? 2 : 1) * (laneGap + 26) - reservedRows * (_gap + 2);
            int desktopCapacity = Mathf.Max(total + 1, leftSlots + pivotSlots + rightSlots + (_previewLane.HasValue ? 1 : 0));
            float widthLimit = _portrait ? (_width - 48 - _gap * 4) / 6 : (_width - 116 - _gap * (desktopCapacity - 1)) / desktopCapacity;
            _tile = Mathf.Clamp(Mathf.Min(widthLimit, rowsHeight / (reservedRows * 1.09f)), 20, _demo ? 128 : 150);
            _tileHeight = _tile * 1.09f;
            float sourceHeight = sourceRows * (_tileHeight + _gap) - _gap;
            float sourceY = centered ? (_sourceTop + _sourceBottom - sourceHeight) / 2
                : _portrait ? _sourceTop + Mathf.Max(0, (available - sourceHeight - (_tileHeight + _gap) * 4 - 2 * (laneGap + 24)) / 2)
                : _sourceTop + Mathf.Min(available * .12f, Mathf.Max(0, available - sourceHeight * 2 - laneGap - 46));
            float sourceWidth = LineWidth(sourceColumns);
            float sourceX = (_width - sourceWidth) / 2;
            _hits[0] = new Rect(sourceX - 8, sourceY - 8, sourceWidth + 16, sourceHeight + 22);
            Box(_lines[0].rectTransform, sourceX - 6, sourceY + sourceHeight + 7, sourceWidth + 12, 3);
            for (int i = 0; i < total; i++)
            {
                int row = i / sourceColumns, col = i % sourceColumns;
                int inRow = Mathf.Min(sourceColumns, total - row * sourceColumns);
                _targets[_model.Order[i]] = new Vector2((_width - LineWidth(inRow)) / 2 + col * (_tile + _gap), sourceY + row * (_tileHeight + _gap));
            }

            float labelY = sourceY + sourceHeight + laneGap;
            float groupY = labelY + 30;
            if (!returning && _portrait)
            {
                SetLane(QuickLane.Equal, _width / 2, groupY, pivotSlots, showGroups);
                float sideY = groupY + RowsHeight(pivotSlots, 3) + laneGap + 30;
                SetLane(QuickLane.Small, _width / 4, sideY, leftSlots, showGroups && hasPivot);
                SetLane(QuickLane.Large, _width * .75f, sideY, rightSlots, showGroups && hasPivot);
            }
            else if (!returning)
            {
                float leftWidth = LaneWidth(QuickLane.Small, leftSlots);
                float centerWidth = LaneWidth(QuickLane.Equal, pivotSlots);
                float rightWidth = LaneWidth(QuickLane.Large, rightSlots);
                float leftover = _width - 76 - leftWidth - centerWidth - rightWidth;
                float x = 38 + leftover / 6;
                SetLane(QuickLane.Small, x + leftWidth / 2, groupY, leftSlots, showGroups && hasPivot);
                SetLane(QuickLane.Equal, _width / 2 + (leftWidth - rightWidth) / 2, groupY, pivotSlots, showGroups);
                SetLane(QuickLane.Large, _width - x - rightWidth / 2, groupY, rightSlots, showGroups && hasPivot);
            }

            if (!centered && !returning)
                for (int lane = 1; lane < LaneCount; lane++)
                {
                    var items = _model.Group((QuickLane)lane);
                    for (int i = 0; i < items.Count; i++) _targets[items[i]] = GroupPosition(lane, i);
                }
            for (int i = 0; i < LaneCount; i++)
            {
                var hit = _hits[i];
                Box(RectOf(_receivers[i]), hit.x, hit.y, hit.width, hit.height);
            }
            if (duration > 0)
            {
                bool moved = false;
                for (int id = 0; id < total; id++) moved |= (_targets[id] - _origins[id]).sqrMagnitude > .5f;
                for (int lane = 1; lane < LaneCount; lane++)
                    moved |= _hits[lane].width > 0 && _laneBounds[lane] != _laneOrigins[lane];
                if (!moved && _phase is not (Phase.Returning or Phase.Centering)) duration = 0;
            }
            _motionDuration = _motion = duration;
            RenderTiles();
            RenderLines();
            RenderGuide();
        }

        private int GroupSlots(QuickLane lane) => Mathf.Max(1, _model.Group(lane).Count);
        private int LaneColumns(int slots) => _portrait ? Mathf.Min(3, slots) : slots;
        private float LineWidth(int slots) => slots * _tile + (slots - 1) * _gap;
        private float RowsHeight(int slots, int columns) => Mathf.CeilToInt((float)slots / columns) * (_tileHeight + _gap) - _gap;

        private float LaneWidth(QuickLane lane, int slots)
        {
            float width = LineWidth(LaneColumns(slots));
            if (_previewLane != lane) return width;

            // Add space around the group while keeping the occupied columns in place.
            float expanded = width + _tile + _gap;
            return _portrait && lane != QuickLane.Equal ? Mathf.Min(expanded, _width / 2 - 14) : expanded;
        }

        private void SetLane(QuickLane lane, float x, float y, int slots, bool visible)
        {
            int i = (int)lane;
            _columns[i] = LaneColumns(slots);
            _laneCenters[i] = new Vector2(x, y);
            float width = LaneWidth(lane, slots);
            float height = RowsHeight(slots, _columns[i]);
            _laneBounds[i] = new Rect(x - width / 2, y, width, height);
            if (!_lines[i].gameObject.activeSelf) _laneOrigins[i] = _laneBounds[i];
            _hits[i] = visible ? new Rect(x - width / 2 - 7, y - 30, width + 14, height + 46) : default;
            string symbol = lane == QuickLane.Small ? "<" : lane == QuickLane.Large ? ">" : "=";
            _labels[i].text = _model.Pivot < 0 ? "Chốt" : symbol + " " + _model.Items[_model.Pivot].Value;
            _labels[i].fontSize = _portrait || _height < 620 ? 15 : 21;
        }

        private Rect CurrentLaneBounds(int lane) => new(
            Vector2.LerpUnclamped(_laneOrigins[lane].position, _laneBounds[lane].position, MotionProgress),
            Vector2.LerpUnclamped(_laneOrigins[lane].size, _laneBounds[lane].size, MotionProgress));

        private float MotionProgress
        {
            get
            {
                float remaining = _motion > 0 ? _motion / _motionDuration : 0;
                return 1 - remaining * remaining * remaining;
            }
        }

        private Vector2 GroupPosition(int lane, int index)
        {
            int columns = _columns[lane];
            var center = _laneCenters[lane];
            return new Vector2(center.x - LineWidth(columns) / 2 + index % columns * (_tile + _gap),
                center.y + index / columns * (_tileHeight + _gap));
        }

        private QuickLane? DropLane(Vector2 point)
        {
            // The lane can shift as it expands. Keep the original drop area reachable.
            if (_previewLane.HasValue && _previewOriginHit.Contains(point)) return _previewLane;
            for (int i = 0; i < LaneCount; i++)
                if (_hits[i].Contains(point)) return (QuickLane)i;
            return null;
        }

        private void RenderLines()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                bool visible = _hits[i].width > 0;
                float opacity = i == 0 ? 1 : _phase == Phase.Returning ? Mathf.Clamp01(_motion / .14f)
                    : _phase == Phase.Entering ? 1 - Mathf.Clamp01(_phaseTime / .28f) : 1;
                _lines[i].gameObject.SetActive(visible);
                Color color = (int?)_over == i ? Gold : Color.black;
                color.a = opacity;
                _lines[i].color = color;
                _receivers[i].gameObject.SetActive(visible && !_demo);
                _receivers[i].interactable = CanMove;
                _labels[i].gameObject.SetActive(visible && i != 0);
                _labels[i].alpha = opacity;
                if (visible && i != 0)
                {
                    var bounds = CurrentLaneBounds(i);
                    Box(_labels[i].rectTransform, bounds.center.x - 50, bounds.y - 28, 100, 25);
                    Box(_lines[i].rectTransform, bounds.x, bounds.yMax + 7, bounds.width, 3);
                }
            }
        }

        private void RenderTiles()
        {
            if (_model == null) return;
            float progress = MotionProgress;
            bool finishing = _phase is Phase.Wave or Phase.Result;
            bool deferGreen = _phase is Phase.Returning or Phase.Centering ||
                _demo && (DemoDone && !finishing || Frame.Kind == QuickDemoStep.Settled && _motion > 0);
            for (int id = 0; id < MaxTiles; id++)
            {
                var tile = _tiles[id];
                bool shown = id < _model.Items.Count;
                tile.gameObject.SetActive(shown);
                if (!shown) continue;
                if (id != _drag) _shownPositions[id] = Vector2.LerpUnclamped(_origins[id], _targets[id], progress);
                var point = _shownPositions[id];
                bool wrong = _wrong == id && _errorTime > 0;
                if (wrong) point.x += Mathf.Sin(_errorTime * 80) * _errorTime * 15;
                float wave = _phase == Phase.Wave
                    ? Mathf.Sin(Mathf.Clamp01((_phaseTime - IndexInOrder(id) * WaveStep) / WavePulse) * Mathf.PI) : 0;
                point.y -= wave * (_portrait ? 7 : 14);
                Box(tile.rectTransform, point.x, point.y, _tile, _tileHeight);
                bool green = deferGreen ? _settled[id] : _model.IsFixed(id);
                if (!deferGreen) _settled[id] = green;
                tile.sprite = green ? _green : id == _model.Pivot ? _active : _plain;
                tile.color = wrong ? new Color32(255, 158, 163, 255) : Color.white;
                var value = _model.Items[id].Value;
                _numbers[id].text = value.ToString();
                _numbers[id].fontSize = Mathf.Min(66, _tile * (value < -9 ? .42f : .55f));
                bool interactable = CanMove && _model.IsActive(id);
                _cards[id].interactable = interactable;
                tile.raycastTarget = interactable && id != _drag;
                tile.rectTransform.localScale = Vector3.one * (1 + .07f * wave);
            }
            int focus = _demo ? Frame.Focus : _drag >= 0 ? _drag : _hover >= 0 ? _hover : _selected;
            if (!_demo && (!CanInteract || _drag < 0 && !CanMove || focus >= 0 && !_model.IsActive(focus))) focus = -1;
            if (_demo && _motion > 0) focus = -1;
            PlaceHighlight(_corners, focus >= 0 ? _tiles[focus].transform : null, _portrait ? 2 : 4);
            PlaceHighlight(_pivotCorners, _demo && _motion <= 0 && Frame.Kind == QuickDemoStep.Compare ? _tiles[_model.Pivot].transform : null, _portrait ? 2 : 4);
            if (_drag >= 0) _tiles[_drag].transform.SetAsLastSibling();
        }

        private int IndexInOrder(int id)
        {
            for (int i = 0; i < _model.Order.Count; i++)
                if (_model.Order[i] == id) return i;
            return 0;
        }

        private void RenderGuide()
        {
            bool compare = _demo && Frame.Kind == QuickDemoStep.Compare;
            bool guide = _demo && _motion <= 0 && (compare || Frame.Kind is QuickDemoStep.Pivot or QuickDemoStep.Direct);
            _arrow.gameObject.SetActive(guide);
            _badge.gameObject.SetActive(guide && compare);
            if (!guide) return;
            var from = _targets[Frame.Focus] + new Vector2(_tile / 2, _tileHeight);
            if (!compare)
            {
                var to = _laneCenters[(int)Frame.Target] - new Vector2(0, 33 + SortGuideArrow.HeadLength);
                from.y += 13;
                var turn = new Vector2(to.x, from.y);
                if (Mathf.Abs(from.x - to.x) < 8) _arrow.SetRoute(false, turn, to);
                else _arrow.SetRoute(false, from, turn, to);
                return;
            }

            int a = _model.Items[Frame.Focus].Value, b = _model.Items[_model.Pivot].Value;
            _relation.text = $"{a} {(a < b ? "<" : a > b ? ">" : "=")} {b}";
            float startX = DrawComparison(from);
            float badgeWidth = _portrait ? 68 : 84;
            float badgeX = startX <= _targets[_model.Pivot].x + _tile / 2 ? startX - badgeWidth - 13 : startX + 13;
            Box(_badge.rectTransform, Mathf.Clamp(badgeX, 2, _width - badgeWidth - 2), from.y + 5, badgeWidth, 30);
        }

        private float DrawComparison(Vector2 source)
        {
            const float headGap = SortGuideArrow.HeadLength + 3;
            var pivot = _targets[_model.Pivot];
            float pivotX = pivot.x + _tile / 2;
            float side = source.x < pivotX ? -1 : 1;
            float edge = side < 0 ? pivot.x : pivot.x + _tile;
            var to = new Vector2(edge + side * headGap, pivot.y + _tileHeight / 2);
            float track = to.x + side * Mathf.Max(9, side * (source.x - to.x));
            float startY = source.y + headGap;
            var corridor = UnityEngine.Rect.MinMaxRect(Mathf.Min(track, edge) - 5, startY,
                Mathf.Max(track, edge) + 5, to.y + 7);

            if (Mathf.Abs(track - source.x) <= _tile / 2 - 8 && corridor.xMin > 0 && corridor.xMax < _width &&
                ComparisonCorridorIsClear(corridor))
            {
                _arrow.SetRoute(true, new Vector2(track, startY), new Vector2(track, to.y), to);
                return track;
            }

            // Where a side approach is blocked, connect the bottom and top edges directly.
            float overlapLeft = Mathf.Max(source.x, pivotX) - _tile / 2 + 8;
            float overlapRight = Mathf.Min(source.x, pivotX) + _tile / 2 - 8;
            bool aligned = overlapLeft <= overlapRight;
            float sharedX = (overlapLeft + overlapRight) / 2;
            var fromTip = new Vector2(aligned ? sharedX : source.x, source.y + 3);
            var toTip = new Vector2(aligned ? sharedX : pivotX, pivot.y - 3);
            var head = (toTip - fromTip).normalized * SortGuideArrow.HeadLength;
            _arrow.SetRoute(true, fromTip + head, toTip - head);

            var label = _labels[(int)QuickLane.Equal].rectTransform;
            float labelX = label.anchoredPosition.x;
            if (toTip.x >= labelX - 10 && toTip.x <= labelX + label.rect.width + 10)
                Box(label, fromTip.x <= toTip.x ? toTip.x + 16 : toTip.x - label.rect.width - 16,
                    -label.anchoredPosition.y, label.rect.width, label.rect.height);
            return fromTip.x;
        }

        private bool ComparisonCorridorIsClear(Rect corridor)
        {
            foreach (var item in _model.Items)
            {
                if (item.Id == _model.Pivot || _model.Location(item.Id) == QuickLane.Source) continue;
                if (corridor.Overlaps(new Rect(_targets[item.Id], new Vector2(_tile, _tileHeight)))) return false;
            }
            return true;
        }

        private void RenderDemoControls()
        {
            _narration.text = Frame.Text;
            _stats.text = $"Tổng số bước: <b>{Frame.Steps}</b> bước";
            _position.text = $"{_cursor + 1} / {_frames.Count}";
            Label(_speedButton).text = Speeds[_speed].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x";
            Label(_play).text = DemoDone ? "Thử ngay" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            _nextIcon.sprite = _view.Sprite(DemoDone ? "icon-replay" : "icon-next");
            CenterButtonContent(_play, _playIcon, 22);
            bool ready = !DemoDone || _phase == Phase.Result;
            _play.interactable = _next.interactable = ready;
            _previous.interactable = ready && _cursor > 0;
            RenderDemoProgress(_track, _fill, (float)_cursor / (_frames.Count - 1));
        }

        private void RenderClock()
        {
            if (_demo) return;
            int remaining = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (_clockSeconds == remaining) return;
            _clockSeconds = remaining;
            _clock.text = $"Còn lại  <b>{Clock(remaining)}</b>";
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private void RenderLevels()
        {
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = _view.Sprite(i <= _level ? "fill" : "level");
            }
        }

        private void ShowSettings()
        {
            CancelPointer();
            _audio.Stop();
            _settings.gameObject.SetActive(true);
            _services.Audio.Play(AudioCue.UiOpen);
            RenderSound();
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            _services.Audio.Play(AudioCue.UiClose);
            RenderTiles();
            RenderLines();
        }

        private void ToggleSound()
        {
            try
            {
                _services.Progress.SetSoundEnabled(!_services.Progress.SoundEnabled);
                _services.Audio.Enabled = _services.Progress.SoundEnabled;
                _audio.Stop();
                RenderSound();
                if (_services.Progress.SoundEnabled) _services.Audio.Play(AudioCue.SoundOn);
            }
            catch (Exception error) { Debug.LogException(error); }
        }

        private void RenderSound()
        {
            bool enabled = _services.Progress.SoundEnabled;
            Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";
            var icon = _sound.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = _view.Sprite(enabled ? "icon-sound" : "icon-mute");
            CenterButtonContent(_sound, icon, 23);
        }

        private void RenderSync()
        {
            if (_reportSync)
                _sync.text = _services.Progress.IsQuickLevelCompleted(2) ? "Đã đồng bộ tiến độ tài khoản."
                    : _services.Account.SyncStatus ?? "Đang đồng bộ tiến độ…";
        }

        private void LayoutResult()
        {
            float w = Mathf.Min(500, _width - 26);
            Center(_resultPanel, 0, 0, w, 350);
            Box(_resultTitle.rectTransform, 0, 10, w, 44);
            for (int i = 0; i < 3; i++) Box(_stars[i].rectTransform, w / 2 - 69 + 48 * i, 54, 42, 42);
            Box(_fox.rectTransform, 18, 103, 73, 101);
            Box(_resultTime.rectTransform, 88, 101, w - 100, 29);
            Box(_summary.rectTransform, 89, 128, w - 103, 74);
            Box(_sync.rectTransform, 12, 205, w - 24, 31);
            bool harder = !_timeout && _level < 2;
            _harder.gameObject.SetActive(harder);
            Box(RectOf(_harder), 12, 240, w - 24, 44);
            Box(RectOf(_retry), 12, harder ? 292 : 240, harder ? (w - 34) / 2 : w - 24, 44);
            Box(RectOf(_map), harder ? (w + 10) / 2 : 12, 292, harder ? (w - 34) / 2 : w - 24, 44);
        }

        private void ShowResult()
        {
            _resultTitle.text = _timeout ? "Hết giờ!" : "Xếp xong rồi!";
            _fox.sprite = _timeout ? _encouraging : _happy;
            _fox.enabled = _fox.sprite;
            int stars = _timeout ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            for (int i = 0; i < _stars.Length; i++) _stars[i].sprite = _view.Sprite(i < stars ? "icon-star" : "icon-star-empty");
            _resultTime.text = "Thời gian: " + Clock(Mathf.FloorToInt(_elapsed));
            int score = Mathf.Max(0, (_model.Items.Count + _model.Partitions) * 100 - _mistakes * 25);
            _summary.text = _timeout ? "Chọn chốt rồi so sánh từng số với chốt nhé!"
                : $"<b>{score} điểm</b>\nLần phân nhóm: {_model.Partitions}\nLần thử lại: {_mistakes}";
            LayoutResult();
            _result.gameObject.SetActive(true);
        }
    }
}

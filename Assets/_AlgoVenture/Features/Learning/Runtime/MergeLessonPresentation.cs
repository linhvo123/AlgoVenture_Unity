using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class MergeLesson
    {
        private const int MaxTiles = 10;
        private sealed class GroupView
        {
            internal RectTransform Rect;
            internal Image Line;
            internal Button Split;
            internal Button[] Slots;
            internal Vector2 Origin, Target;
            internal bool WasVisible;
        }

        private readonly Image[] _tiles = new Image[MaxTiles], _copies = new Image[MaxTiles],
            _demoSlots = new Image[MaxTiles], _demoLines = new Image[MaxTiles * 2], _levels = new Image[3], _stars = new Image[3];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[MaxTiles], _copyNumbers = new TextMeshProUGUI[MaxTiles];
        private readonly Button[] _tileButtons = new Button[MaxTiles];
        private readonly SortGuideArrow[] _arrows = new SortGuideArrow[MaxTiles];
        private readonly Vector2[] _positions = new Vector2[MaxTiles], _origins = new Vector2[MaxTiles];
        private readonly bool[] _shown = new bool[MaxTiles], _accent = new bool[MaxTiles], _placed = new bool[MaxTiles];
        private GroupView[] _groups = Array.Empty<GroupView>();
        private RectTransform _board, _challengeLayer, _groupRoot, _footer, _settings, _result;
        private Image _ghost, _corners, _dropLine, _track, _fill, _badge, _playIcon, _fox;
        private TextMeshProUGUI _title, _clock, _instruction, _feedback, _narration, _stats, _complexity, _position,
            _ghostNumber, _relation, _resultTitle, _resultTime, _score, _summary, _sync;
        private Button _back, _restart, _gear, _previous, _play, _next, _speedButton, _sound, _retry, _harder, _map;
        private Sprite _happy, _encouraging, _scissors;
        private float _width, _height, _boardTop, _boardBottom, _tile, _tileHeight, _pitch;
        private bool _compact;
        private int _lineCount, _copyCount, _arrowCount;

        private void Build(Sprite happy, Sprite encouraging, Action back)
        {
            _happy = happy;
            _encouraging = encouraging;
            _scissors = Resources.Load<Sprite>("Merge/scissors");
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Merge Sort", 32, true);
            _title.color = Color.black;
            _back = _view.Action(stage, "Back to map", null, "icon-back", back);
            _restart = _view.Action(stage, "Replay challenge", null, "icon-replay", () => StartChallenge(_level));
            _gear = _view.Action(stage, "Settings", null, "icon-settings", ShowSettings);
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _instruction = _view.Text(stage, "Challenge instruction", "", 16);
            _feedback = _view.Text(stage, "Move feedback", "", 15);
            _narration = _view.Text(stage, "Narration", "", 21);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Merge board");
            Stretch(_board);
            _challengeLayer = Rect(_board, "Challenge layers");
            Stretch(_challengeLayer);
            var slot = Resources.Load<Sprite>("Insertion/slot");
            for (int i = 0; i < MaxTiles; i++)
            {
                _demoSlots[i] = TileDecoration(_board, "Merge output slot " + i, slot);
                _copies[i] = _view.Art(_board, "Split source " + i, "tile");
                _copyNumbers[i] = Number(_copies[i].transform);
            }
            for (int i = 0; i < _demoLines.Length; i++) _demoLines[i] = Line(_board, "Group line " + i, Color.black);
            for (int i = 0; i < MaxTiles; i++)
            {
                int id = i;
                var tile = _tiles[i] = _view.Art(_board, "Merge tile " + i, "tile");
                _numbers[i] = Number(tile.transform);
                var button = _tileButtons[i] = tile.gameObject.AddComponent<Button>();
                button.targetGraphic = tile;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => SelectTile(id));
                var input = tile.gameObject.AddComponent<MergeTileInput>();
                input.Lesson = this;
                input.Id = id;
            }
            for (int i = 0; i < _arrows.Length; i++)
            {
                _arrows[i] = Rect(_board, "Merge route " + i).gameObject.AddComponent<SortGuideArrow>();
                Stretch(_arrows[i].rectTransform);
                _arrows[i].raycastTarget = false;
            }
            _badge = _view.Art(_board, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 21, true);
            Stretch(_relation.rectTransform);
            _corners = FocusCorners(_board, Resources.Load<Sprite>("Selection/focus-corners"), 15);
            _dropLine = Line(_board, "Drop highlight", new Color32(255, 219, 59, 255));
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = Number(_ghost.transform);
            _ghost.gameObject.SetActive(false);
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

        private static Image Line(Transform parent, string name, Color color)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void BuildChallengeGroups()
        {
            if (_groupRoot)
            {
                _groupRoot.gameObject.SetActive(false);
                Destroy(_groupRoot.gameObject);
            }
            _groupRoot = Rect(_challengeLayer, "Working groups");
            Stretch(_groupRoot);
            _groups = new GroupView[_model.Groups.Count];
            foreach (var group in _model.Groups)
            {
                var rect = Rect(_groupRoot, "Group " + group.Id);
                rect.gameObject.SetActive(false);
                var view = _groups[group.Id] = new GroupView
                {
                    Rect = rect, Line = Line(rect, "Group line", Color.black), Slots = new Button[group.Count]
                };
                for (int i = 0; i < view.Slots.Length; i++)
                {
                    int slot = i;
                    var hit = Line(rect, "Slot " + i, Color.clear);
                    var button = view.Slots[i] = hit.gameObject.AddComponent<Button>();
                    button.targetGraphic = hit;
                    button.transition = Selectable.Transition.None;
                    button.onClick.AddListener(() =>
                    {
                        if (CanMove && _selected >= 0 && _drag < 0) Place(_selected, (group.Id, slot));
                    });
                }
                if (group.Leaf) continue;
                view.Split = _view.Action(rect, "Quick split " + group.Id, null, null, () => Split(group.Id));
                view.Split.image.type = Image.Type.Simple;
                view.Split.image.sprite = _scissors;
            }
        }

        private void BuildFooter()
        {
            _footer = Rect(_view.Stage, "Demo controls");
            _stats = _view.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _view.Text(_footer, "Complexity", "Độ phức tạp: <b>O(n log n)</b>", 14);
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
            var panel = Modal("Merge result", out _result);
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
            _map = _view.Action(panel, "Continue to map", "Về bản đồ", null, back);
            _harder.image.sprite = _map.image.sprite = _view.Sprite("button-hint");
            Label(_retry).fontSize = Label(_harder).fontSize = Label(_map).fontSize = ActionLabelSize;
            _result.gameObject.SetActive(false);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _compact = _lastSize.x / _lastSize.y < .9f;
            _width = _compact ? 390 : Mathf.Clamp(_lastSize.x, 840, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (_compact ? 565 : 480));
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = _compact ? 43 : _height < 620 ? 44 : 50;
            float margin = _compact ? 12 : 28;
            float top = _compact ? 11 : _height < 620 ? 6 : 16;
            float header = top + button;
            Box(RectOf(_back), margin, top, button, button);
            Box(RectOf(_gear), _width - margin - button, top, button, button);
            Box(RectOf(_restart), _width - margin - button * 2 - 10, top, button, button);
            _title.fontSize = _compact ? (_demo ? 23 : 18) : _height < 620 ? 23 : 32;
            Box(_title.rectTransform, margin + button * 2, top, _width - 2 * (margin + button * 2), button);
            _narration.fontSize = NarrationSize(_compact, _height);
            Box(_narration.rectTransform, margin, header + 17, _width - 2 * margin, 48);
            _clock.fontSize = _compact ? 13 : 16;
            Box(_clock.rectTransform, 0, header + 32, _width, 30);
            _instruction.fontSize = InstructionSize(_compact);
            Box(_instruction.rectTransform, margin, header + 62, _width - 2 * margin, 42);
            _feedback.fontSize = _compact ? 13 : 16;
            Box(_feedback.rectTransform, margin, _height - 54, _width - 2 * margin, 38);
            for (int i = 0; i < _levels.Length; i++)
                Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, header + 16, 44, 12);
            _narration.gameObject.SetActive(_demo);
            _footer.gameObject.SetActive(_demo);
            _restart.gameObject.SetActive(!_demo);
            _clock.gameObject.SetActive(!_demo);
            _instruction.gameObject.SetActive(!_demo);
            _feedback.gameObject.SetActive(!_demo);
            _challengeLayer.gameObject.SetActive(!_demo);
            _boardTop = header + (_demo ? 78 : 111);
            _boardBottom = _height - (_demo ? DemoFooterInset + 15 : 58);
            RenderLevels();
            _clockSeconds = -1;
            RenderClock();
            ClearDrag();
            CommitPendingSplit();
            _rebuildAfterLanding = false;
            if (_demo) _view.LayoutDemoFooter(_footer, _compact, _stats, _complexity, _position, _track, _previous, _play, _next, _speedButton);
            RebuildBoard(false);
            LayoutResult();
        }

        private void RebuildBoard(bool animate, int dragged = -1, Vector2 from = default)
        {
            _movingLayers = false;
            for (int i = 0; i < MaxTiles; i++) _origins[i] = i == dragged ? from : Position(_tiles[i].rectTransform);
            var previous = (bool[])_shown.Clone();
            Array.Clear(_shown, 0, MaxTiles);
            Array.Clear(_accent, 0, MaxTiles);
            Array.Clear(_placed, 0, MaxTiles);
            _lineCount = _copyCount = _arrowCount = 0;
            foreach (var slot in _demoSlots) slot.gameObject.SetActive(false);
            _badge.gameObject.SetActive(false);
            if (_demo) PlanDemo();
            else
            {
                foreach (var group in _groups)
                {
                    group.WasVisible = group.Rect.gameObject.activeSelf;
                    group.Origin = Position(group.Rect);
                }
                PlanChallenge();
                if (animate) PrepareLayerPan();
            }
            for (int i = _lineCount; i < _demoLines.Length; i++) _demoLines[i].gameObject.SetActive(false);
            for (int i = _copyCount; i < MaxTiles; i++) _copies[i].gameObject.SetActive(false);
            for (int i = _arrowCount; i < _arrows.Length; i++) _arrows[i].gameObject.SetActive(false);
            bool moving = _movingLayers;
            for (int i = 0; i < MaxTiles; i++)
            {
                if (!_shown[i]) continue;
                if (!previous[i] && i != dragged) _origins[i] = _positions[i];
                moving |= (_origins[i] - _positions[i]).sqrMagnitude > .1f;
            }
            if (animate && moving)
            {
                _motion = 0;
                RenderTiles();
                if (_demo) RenderDemoControls();
            }
            else EndMotion();
        }

        private void PrepareLayerPan()
        {
            var anchor = _groups.FirstOrDefault(group => group.WasVisible && group.Rect.gameObject.activeSelf);
            if (anchor == null) return;
            // The row that survives the change anchors the entering row before both slide together.
            Vector2 offset = anchor.Origin - anchor.Target;
            foreach (var group in _groups)
            {
                if (!group.Rect.gameObject.activeSelf) continue;
                if (!group.WasVisible) group.Origin = group.Target + offset;
                _movingLayers |= (group.Origin - group.Target).sqrMagnitude > .1f;
            }
        }

        private void Measure(float tile, float gap)
        {
            _tile = tile;
            _tileHeight = _tile * 104 / 96;
            _pitch = _tile + gap;
        }

        private void PlanChallenge()
        {
            var visible = new HashSet<MergeGroup>();
            int depth = _model.Depth;
            if (!Done)
            {
                foreach (var group in _model.Groups)
                    if (group.Depth == depth || group.Depth == depth + 1) visible.Add(group);
                foreach (var item in _model.Input) visible.Add(_model.Owner(item.Id));
            }
            foreach (var group in _model.Groups) _groups[group.Id].Rect.gameObject.SetActive(visible.Contains(group));
            float gap = _compact ? 6 : 12;
            float rowGap = _compact ? 25 : 33;
            float widthLimit = (_width - (_compact ? 24 : 56) - (_model.Input.Count - 1) * gap) / _model.Input.Count;
            if (Done)
            {
                Measure(Mathf.Min(widthLimit, _compact ? 64 : 112), gap);
                PlanFinal(_model.Root.Items);
                _instruction.text = "Xếp xong rồi!";
                return;
            }
            int min = visible.Min(group => group.Depth), rows = visible.Max(group => group.Depth) - min + 1;
            float area = _boardBottom - _boardTop;
            float heightLimit = (area - (rows - 1) * rowGap - 14) * 96 / (rows * 104);
            Measure(Mathf.Min(widthLimit, heightLimit, _compact ? 64 : 112), gap);
            float y = _boardTop + (area - rows * _tileHeight - (rows - 1) * rowGap) / 2;
            float x = (_width - RowWidth(_model.Input.Count)) / 2;
            foreach (var group in visible)
            {
                var view = _groups[group.Id];
                float gx = x + group.Start * _pitch, gy = y + (group.Depth - min) * (_tileHeight + rowGap);
                float width = RowWidth(group.Count);
                view.Target = new Vector2(gx, gy);
                Box(view.Rect, gx, gy, width, _tileHeight + 10);
                Box(view.Line.rectTransform, 0, _tileHeight + 7, width, 3);
                bool destination = group.Depth == (_model.Phase == MergePhase.Split ? depth + 1 : depth);
                bool occupied = false;
                for (int i = 0; i < group.Count; i++)
                {
                    Box(RectOf(view.Slots[i]), i * _pitch, 0, _tile, _tileHeight + 10);
                    if (i < group.Items.Count && _model.Owner(group.Items[i].Id) == group)
                    {
                        int id = group.Items[i].Id;
                        occupied = true;
                        PlanTile(id, gx + i * _pitch, gy);
                        _placed[id] = group == _model.Root && _model.Phase == MergePhase.Merge;
                    }
                }
                view.Line.gameObject.SetActive(destination || occupied);
                if (!view.Split) continue;
                bool split = _model.CanSplit(group);
                view.Split.gameObject.SetActive(split);
                if (split)
                {
                    float size = Mathf.Clamp(_tile * .85f, 24, 45);
                    Box(RectOf(view.Split), (width - size) / 2, _tileHeight + 8 - size / 2, size, size);
                }
            }
            _instruction.text = _model.Phase == MergePhase.Split
                ? "Chia số xuống hai nhóm con. Giữ nguyên thứ tự."
                : "Lấy số nhỏ hơn ở hai đầu nhóm, kéo lên ô trống đầu tiên.";
        }

        private void PlanDemo()
        {
            float gap = _compact ? 5 : 9;
            float room = _boardBottom - _boardTop;
            float rowGap = Mathf.Clamp(room * .22f, 76, 91);
            float widthLimit = (_width - (_compact ? 25 : 72) - (_model.Input.Count - 1) * gap -
                (_model.Input.Count - 1) * (_compact ? 5 : 17)) / _model.Input.Count;
            Measure(Mathf.Min(widthLimit, (room - rowGap - 10) * 96 / 208, _compact ? 64 : 116), gap);
            float mid = (_boardTop + _boardBottom) / 2;
            float upper = mid - rowGap / 2 - _tileHeight, lower = mid + rowGap / 2;
            if (Frame.Kind == MergeFrameKind.Done)
            {
                PlanFinal(Frame.Output);
                return;
            }
            if (Frame.Groups != null)
            {
                float[] next = DemoGroupRow(Frame.Groups, Frame.PreviousGroups == null ? mid - _tileHeight / 2 : lower, false);
                if (Frame.PreviousGroups == null) return;
                float[] previous = DemoGroupRow(Frame.PreviousGroups, upper, true);
                for (int i = 0; i < Frame.Groups.Count; i++)
                {
                    var child = Frame.Groups[i];
                    int parent = 0;
                    while (Frame.PreviousGroups[parent] != child && Frame.PreviousGroups[parent] != child.Parent) parent++;
                    float spread = Frame.PreviousGroups[parent] == child ? 0 : child.Count * _tile * .13f;
                    float from = previous[parent] + (child.Parent?.Left == child ? -spread : spread);
                    Route(false, new Vector2(from, upper + _tileHeight + 12), new Vector2(next[i], lower - 17));
                }
                return;
            }
            int count = Frame.Left.Count + Frame.Right.Count;
            float separation = _compact ? 13 : 38;
            float outputX = (_width - RowWidth(count)) / 2;
            float leftX = outputX - separation / 2, rightX = outputX + Frame.Left.Count * _pitch + separation / 2;
            DrawLine(leftX, lower, RowWidth(Frame.Left.Count));
            DrawLine(rightX, lower, RowWidth(Frame.Right.Count));
            DrawRun(Frame.Left, Frame.LeftTaken, leftX);
            DrawRun(Frame.Right, Frame.RightTaken, rightX);
            for (int i = 0; i < count; i++)
            {
                float x = outputX + i * _pitch;
                if (i < Frame.Output.Count) PlanTile(Frame.Output[i].Id, x, upper);
                else
                {
                    _demoSlots[i].gameObject.SetActive(true);
                    Box(_demoSlots[i].rectTransform, x, upper, _tile, _tileHeight);
                }
            }
            if (Frame.Kind == MergeFrameKind.Compare)
            {
                var a = Frame.Left[Frame.LeftTaken];
                var b = Frame.Right[Frame.RightTaken];
                _accent[a.Id] = _accent[b.Id] = true;
                float ax = _positions[a.Id].x + _tile / 2, bx = _positions[b.Id].x + _tile / 2;
                float rail = lower - rowGap * .48f;
                Route(true, new Vector2(ax, lower - 16), new Vector2(ax, rail),
                    new Vector2(bx, rail), new Vector2(bx, lower - 16));
                string sign = a.Value < b.Value ? "<" : a.Value > b.Value ? ">" : "=";
                _relation.text = $"{a.Value} {sign} {b.Value}";
                _relation.fontSize = _compact ? 15 : 21;
                float width = Mathf.Max(65, _relation.preferredWidth + 20);
                float badgeHeight = _compact ? 26 : 32;
                Box(_badge.rectTransform, (ax + bx - width) / 2, rail - badgeHeight - 5, width, badgeHeight);
                _badge.gameObject.SetActive(true);
            }
            else if (Frame.Kind == MergeFrameKind.Direct)
            {
                _accent[Frame.Chosen] = true;
                Route(false, new Vector2(_positions[Frame.Chosen].x + _tile / 2, lower - 7),
                    new Vector2(outputX + Frame.Output.Count * _pitch + _tile / 2, upper + _tileHeight + 17));
            }

            void DrawRun(IReadOnlyList<BubbleItem> run, int taken, float x)
            {
                for (int i = taken; i < run.Count; i++) PlanTile(run[i].Id, x + i * _pitch, lower);
            }
        }

        private float[] DemoGroupRow(IReadOnlyList<MergeGroup> groups, float y, bool copies)
        {
            float groupGap = _compact ? 10 : 26;
            float width = groups.Sum(group => RowWidth(group.Count)) + (groups.Count - 1) * groupGap;
            float x = (_width - width) / 2;
            var centers = new float[groups.Count];
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                float span = RowWidth(group.Count);
                centers[i] = x + span / 2;
                DrawLine(x, y, span);
                for (int j = 0; j < group.Count; j++)
                {
                    var item = group.Items[j];
                    float tileX = x + j * _pitch;
                    if (!copies) PlanTile(item.Id, tileX, y);
                    else
                    {
                        int index = _copyCount++;
                        _copies[index].gameObject.SetActive(true);
                        Box(_copies[index].rectTransform, tileX, y, _tile, _tileHeight);
                        SetNumber(_copyNumbers[index], item.Value);
                    }
                }
                x += span + groupGap;
            }
            return centers;
        }

        private void DrawLine(float x, float y, float width)
        {
            var line = _demoLines[_lineCount++];
            line.gameObject.SetActive(true);
            Box(line.rectTransform, x, y + _tileHeight + 6, width, 3);
        }

        private void Route(bool doubleHead, params Vector2[] points)
        {
            var arrow = _arrows[_arrowCount++];
            arrow.gameObject.SetActive(true);
            arrow.SetRoute(doubleHead, points);
        }

        private void PlanFinal(IReadOnlyList<BubbleItem> output)
        {
            float x = (_width - RowWidth(output.Count)) / 2;
            float y = (_height - _tileHeight) / 2;
            for (int i = 0; i < output.Count; i++) PlanTile(output[i].Id, x + i * _pitch, y);
        }

        private float RowWidth(int count) => (count - 1) * _pitch + _tile;
        private static Vector2 Position(RectTransform rect) => new Vector2(rect.anchoredPosition.x, -rect.anchoredPosition.y);
        private Vector2 SlotPosition(int groupId, int slot) => Position(_groups[groupId].Rect) + new Vector2(slot * _pitch, 0);
        private void PlanTile(int id, float x, float y)
        {
            _shown[id] = true;
            _positions[id] = new Vector2(x, y);
        }

        private void SetNumber(TextMeshProUGUI number, int value)
        {
            number.text = value.ToString();
            number.fontSize = Mathf.Clamp(_tile * .46f, 15, 54);
            number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
        }

        private void RenderTiles()
        {
            if (_tile <= 0) return;
            float progress = _motion < 0 ? 1 : Mathf.Clamp01(_motion / MotionTime);
            float ease = _pendingSplit >= 0 && progress < 1
                ? 1 - Mathf.Exp(-7 * progress) * Mathf.Cos(11 * progress)
                : 1 - Mathf.Pow(1 - progress, 3);
            for (int id = 0; id < MaxTiles; id++)
            {
                var tile = _tiles[id];
                tile.gameObject.SetActive(_shown[id]);
                if (!_shown[id]) continue;
                string art = id == _wrong ? "tile-retry" : Done && _celebrated || _placed[id] ? "tile-correct"
                    : _accent[id] || id == _selected ? "tile-active" : "tile";
                tile.sprite = _view.Sprite(art);
                tile.enabled = _numbers[id].enabled = id != _drag;
                tile.raycastTarget = !_demo && !_timedOut && id != _drag;
                _tileButtons[id].enabled = !_demo;
                _tileButtons[id].interactable = CanMove;
                SetNumber(_numbers[id], _model.Input[id].Value);
                var point = Vector2.LerpUnclamped(_origins[id], _positions[id], ease);
                Box(tile.rectTransform, point.x, point.y, _tile, _tileHeight);
                if (_wave < 0) tile.rectTransform.localScale = Vector3.one;
            }
            if (!_demo)
                foreach (var group in _model.Groups)
                {
                    var view = _groups[group.Id];
                    if (!view.Rect.gameObject.activeSelf) continue;
                    if (_movingLayers)
                    {
                        var point = Vector2.Lerp(view.Origin, view.Target, ease);
                        view.Rect.anchoredPosition = new Vector2(point.x, -point.y);
                    }
                    for (int i = 0; i < group.Count; i++)
                    {
                        var button = view.Slots[i];
                        button.image.raycastTarget = CanMove && _selected >= 0 && !Occupied(group, i);
                        button.interactable = button.image.raycastTarget;
                    }
                    if (view.Split) view.Split.interactable = CanMove && _drag < 0;
                }
            RenderHighlights();
        }

        private bool Occupied(MergeGroup group, int slot) =>
            slot < group.Items.Count && _model.Owner(group.Items[slot].Id) == group;

        private void RenderHighlights()
        {
            Transform focus = _drag >= 0 ? _ghost.transform :
                CanMove && _hover >= 0 && _shown[_hover] && _hover != _wrong ? _tiles[_hover].transform : null;
            PlaceHighlight(_corners, focus, Mathf.Min(6, _tile * .09f));
            bool over = _drag >= 0 && _over.Group >= 0 && !Occupied(_model.Groups[_over.Group], _over.Slot);
            _dropLine.gameObject.SetActive(over);
            if (!over) return;
            var group = _groups[_over.Group];
            var p = Position(group.Rect);
            Box(_dropLine.rectTransform, p.x + _over.Slot * _pitch, p.y + _tileHeight + 7, _tile, 4);
        }

        private (int Group, int Slot) DropTarget(int id, Vector2 pointer, Vector2 center)
        {
            var owner = _model.Owner(id);
            int depth = owner.Depth == _model.Depth ? owner.Depth + 1 : owner.Depth - 1;
            var result = (-1, -1);
            float best = float.MaxValue;
            foreach (var group in _model.Groups)
            {
                var view = _groups[group.Id];
                if (group.Depth != depth || !view.Rect.gameObject.activeSelf) continue;
                var origin = Position(view.Rect);
                for (int i = 0; i < group.Count; i++)
                {
                    var rect = new Rect(origin.x + i * _pitch, origin.y, _tile, _tileHeight + 12);
                    if (rect.Contains(pointer)) return (group.Id, i);
                    var nearest = new Vector2(Mathf.Clamp(center.x, rect.xMin, rect.xMax),
                        Mathf.Clamp(center.y, rect.yMin, rect.yMax));
                    if ((nearest - center).sqrMagnitude > 20 * 20) continue;
                    float distance = (rect.center - center).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    result = (group.Id, i);
                }
            }
            return result;
        }

        private void RenderDemoControls()
        {
            _narration.text = Frame.Narration;
            _stats.text = $"Tổng số bước: <b>{Frame.Steps}</b> bước";
            _position.text = $"{_cursor + 1} / {_frames.Count}";
            RenderDemoProgress(_track, _fill, _cursor / (float)(_frames.Count - 1));
            _previous.interactable = _cursor > 0 && _motion < 0;
            _next.interactable = _motion < 0 && (!Done || _wave < 0);
            _play.interactable = !Done || (_celebrated && _wave < 0);
            Label(_play).text = Done ? "Thử ngay" : _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, 23);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(Done ? "icon-replay" : "icon-next");
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (seconds == _clockSeconds) return;
            _clockSeconds = seconds;
            _clock.text = $"Còn lại  <b><size=130%>{Clock(seconds)}</size></b>";
        }

        private void RenderLevels()
        {
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = _view.Sprite(_progress.IsMergeLevelCompleted(i) ? "fill" : "level");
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
                _sync.text = _progress.IsMergeLevelCompleted(2) ? "Đã đồng bộ tiến độ tài khoản."
                    : _account.SyncStatus ?? "Đang đồng bộ tiến độ…";
        }

        private void LayoutResult()
        {
            var panel = (RectTransform)_resultTitle.transform.parent;
            float width = Mathf.Min(510, _width - 26);
            Center(panel, 0, 0, width, 390);
            _resultTitle.fontSize = width < 400 ? 22 : 27;
            Box(_resultTitle.rectTransform, 12, 14, width - 24, 43);
            for (int i = 0; i < _stars.Length; i++) Box(_stars[i].rectTransform, width / 2 - 90 + i * 63, 60, 54, 54);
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
            for (int i = 0; i < _stars.Length; i++) _stars[i].sprite = _view.Sprite(i < stars ? "icon-star" : "icon-star-empty");
            _resultTime.text = "Thời gian: " + Clock(Mathf.FloorToInt(_elapsed));
            _score.text = _timedOut ? "" : $"{_model.Score} điểm";
            _summary.text = _timedOut ? "Thử lại nhé! Khi ghép, bắt đầu từ hai số đứng đầu nhóm."
                : $"Số nhóm đã ghép: {_model.Merged}\nSố lượt chuyển: {_model.Moves}\nLần thử lại: {_model.Mistakes}";
            _harder.gameObject.SetActive(!_timedOut && _level < 2);
            _retry.image.sprite = _view.Sprite(_harder.gameObject.activeSelf ? "button-primary" : "button-hint");
            LayoutResult();
            _result.gameObject.SetActive(true);
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
    }
}

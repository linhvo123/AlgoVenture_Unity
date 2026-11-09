using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;
using static AlgoVenture.Features.Learning.TreeNodeDisc;

namespace AlgoVenture.Features.Learning
{
    internal sealed class TreeLessonView
    {
        private sealed class NodeControl
        {
            public UnityEngine.UI.Button Button;
            public TreeNodeDisc Face;
            public TextMeshProUGUI Number, Tag;
            public TreeDragSource Drag;
        }

        private readonly BubbleLessonView _ui;
        private readonly TreeLesson _lesson;
        private readonly RectTransform _board, _wires, _nodes, _footer, _settings, _result, _resultPanel;
        private readonly CanvasGroup _stageInput;
        private readonly TextMeshProUGUI _title, _notice, _clock, _steps, _complexity, _position, _resultTitle, _summary, _sync;
        private readonly TextMeshProUGUI _pendingName, _outputName, _ghostText;
        private readonly UnityEngine.UI.Button _back, _gear, _restart, _previous, _play, _next, _speed, _sound, _retry, _advance, _map, _tray;
        private readonly UnityEngine.UI.Image _track, _fill, _nextIcon, _pendingLine, _outputLine, _fox;
        private readonly UnityEngine.UI.Image[] _stars = new UnityEngine.UI.Image[3];
        private readonly TreeNodeDisc _ring, _ghost;
        private readonly Sprite _happy, _encouraging;
        private readonly List<NodeControl> _nodePool = new();
        private readonly List<UnityEngine.UI.Image> _wirePool = new();
        private readonly List<UnityEngine.UI.Button> _supply = new();
        private readonly List<TextMeshProUGUI> _pending = new(), _output = new();
        private readonly Dictionary<int, Vector2> _points = new();
        private readonly Dictionary<int, Vector2> _supplyPoints = new();
        private int[] _visibleSlots = Array.Empty<int>();
        private float _width, _height, _nodeSize, _railY, _railSize;
        private bool _demo;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;

        internal TreeLessonView(RectTransform root, TreeLesson lesson, string title, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _lesson = lesson;
            _happy = happy;
            _encouraging = encouraging;
            _ui = new BubbleLessonView(root, heading, body, "Tree");
            var stage = _ui.Stage;
            _stageInput = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", title, 28, true);
            _back = _ui.Action(stage, "Back to map", null, "icon-back", back);
            _gear = _ui.Action(stage, "Settings", null, "icon-settings", () => Settings(true));
            _restart = _ui.Action(stage, "Restart round", null, "icon-replay", _lesson.Restart);
            _notice = _ui.Text(stage, "Tree instruction", "", 16, true);
            _clock = _ui.Text(stage, "Remaining time", "", 15, true);
            _board = Rect(stage, "Tree board");
            Stretch(_board);
            _wires = Rect(_board, "Wires");
            Stretch(_wires);
            _nodes = Rect(_board, "Nodes");
            Stretch(_nodes);
            _ring = Disc(_board, "Current node ring", false);
            _pendingLine = Line(_board, "Pending baseline");
            _outputLine = Line(_board, "Result baseline");
            _pendingName = _ui.Text(_board, "Pending label", "", 12, true);
            _outputName = _ui.Text(_board, "Output label", "Kết quả", 12, true);
            _tray = _ui.Action(_board, "Remove tray", "Thùng rác", null, _lesson.RemoveSelected);
            _ghost = Disc(_board, "Moving node", false);
            _ghostText = _ui.Text(_ghost.transform, "Value", "", 18, true);
            Stretch(_ghostText.rectTransform);
            _footer = Rect(stage, "Demo controls");
            _steps = _ui.Text(_footer, "Step count", "", 14);
            _steps.alignment = TextAlignmentOptions.Left;
            _complexity = _ui.Text(_footer, "Complexity", "", 14);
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
            Box(_ui.Text(settingsPanel, "Settings title", "Cài đặt", 24, true).rectTransform, 12, 10, 208, 43);
            Box(RectOf(_ui.Action(settingsPanel, "Close settings", null, "icon-close", () => Settings(false))), 238, 12, 44, 44);
            _sound = _ui.Action(settingsPanel, "Toggle sound", "", null, _lesson.ToggleSound);
            Box(RectOf(_sound), 18, 78, 260, 50);
            _settings.gameObject.SetActive(false);

            _result = Modal("Tree result");
            _resultPanel = _ui.Art(_result, "Result panel", "panel", true).rectTransform;
            _resultTitle = _ui.Text(_resultPanel, "Result title", "", 25, true);
            _summary = _ui.Text(_resultPanel, "Result summary", "", 17);
            _summary.alignment = TextAlignmentOptions.MidlineLeft;
            _sync = _ui.Text(_resultPanel, "Sync status", "", 13);
            _fox = Rect(_resultPanel, "Cáo").gameObject.AddComponent<UnityEngine.UI.Image>();
            _fox.raycastTarget = false;
            _fox.preserveAspect = true;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _ui.Art(_resultPanel, "Star " + i, "icon-star");
            _retry = _ui.Action(_resultPanel, "Retry", "Chơi lại", null, _lesson.Restart);
            _advance = _ui.Action(_resultPanel, "Next round", "Chặng tiếp", null, _lesson.Advance);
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

        private static UnityEngine.UI.Image Line(Transform parent, string name)
        {
            var image = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Ink;
            image.raycastTarget = false;
            return image;
        }

        private static TreeNodeDisc Disc(Transform parent, string name, bool interactive)
        {
            var disc = Rect(parent, name).gameObject.AddComponent<TreeNodeDisc>();
            disc.raycastTarget = interactive;
            return disc;
        }

        internal void Layout(Vector2 available, bool demo)
        {
            if (available.x <= 0 || available.y <= 0) return;
            _demo = demo;
            bool portrait = available.x / available.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(available.x / available.y * 530, 700, 1130);
            float minHeight = portrait ? 650 : demo ? 600 : 535;
            float scale = Mathf.Min(available.x / _width, available.y / minHeight);
            _height = available.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            ((RectTransform)_sound.transform.parent).localScale = Vector3.one * scale;
            _resultPanel.localScale = Vector3.one * scale;
            Box(RectOf(_back), 14, 11, 44, 44);
            Box(RectOf(_gear), _width - 58, 11, 44, 44);
            Box(RectOf(_restart), _width - 106, 11, 44, 44);
            _restart.gameObject.SetActive(!demo);
            _title.fontSize = portrait ? 20 : 29;
            Box(_title.rectTransform, 58, 10, _width - (demo ? 116 : 163), 44);
            Box(_notice.rectTransform, 16, 56, _width - 32, 55);
            _notice.fontSize = portrait ? 14 : 17;
            Box(_clock.rectTransform, 0, 109, _width, 24);
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            if (demo) _ui.LayoutDemoFooter(_footer, portrait, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
            _railY = _height - (demo ? DemoFooterInset + 70 : 70);
            _railSize = Mathf.Min(44, (_width - 116) / 7f);
        }

        internal void Render(TreeLessonRound round, int? selectedItem, int selectedNode, bool interactive, bool removable)
        {
            var open = new HashSet<int>(round.OpenSlots);
            _visibleSlots = round.Nodes.Keys.Concat(open).Distinct().OrderBy(slot => slot).ToArray();
            BuildPoints(round.LayoutSlots);
            int drawnEdges = 0;
            for (int i = 0; i < _visibleSlots.Length; i++)
            {
                int slot = _visibleSlots[i];
                bool exists = round.Nodes.TryGetValue(slot, out int value);
                var node = GetNode(i);
                node.Face.name = "Node " + slot;
                node.Drag.Item = slot;
                node.Button.interactable = interactive;
                node.Face.Paint(slot == selectedNode ? new Color32(255, 170, 69, 255) :
                    !exists ? Empty : round.Lit.Contains(slot) ? Mint : Gold);
                node.Face.rectTransform.localScale = Vector3.one;
                At(node.Face.rectTransform, _points[slot], _nodeSize);
                node.Number.text = !exists ? "+" : round.ConcealValues && !round.Lit.Contains(slot) ? "?" : value.ToString();
                node.Number.fontSize = _nodeSize * .43f;
                node.Tag.text = round.LabelAt(slot).Replace(" · ", "\n");
                Box(node.Tag.rectTransform, (_nodeSize - 62) / 2, _nodeSize + 1, 62, 28);
                if (slot != 0 && (round.Nodes.ContainsKey(BinaryTreeSlots.Parent(slot)) || open.Contains(BinaryTreeSlots.Parent(slot))))
                    DrawWire(drawnEdges++, _points[BinaryTreeSlots.Parent(slot)], _points[slot], round.Lit.Contains(slot), exists);
            }
            for (int i = _visibleSlots.Length; i < _nodePool.Count; i++) _nodePool[i].Face.gameObject.SetActive(false);
            for (int i = drawnEdges; i < _wirePool.Count; i++) _wirePool[i].gameObject.SetActive(false);
            SetRing(round.Cursor, Gold);
            _ghost.gameObject.SetActive(false);

            bool traversal = round.PendingName.Length > 0;
            DrawRail(_pending, _pendingName, _pendingLine, round.PendingName,
                round.Pending.Select(slot => round.Nodes[slot]), _railY - 46, traversal);
            DrawRail(_output, _outputName, _outputLine, "Kết quả", round.Output, _railY, traversal);
            DrawSupply(round, selectedItem, interactive);
            _tray.gameObject.SetActive(removable);
            _tray.interactable = interactive;
            Label(_tray).text = _lesson.IsBasics ? "Tháo nhánh" : "Thùng rác";
            Box(RectOf(_tray), (_width - 126) / 2, _railY + 14, 126, 43);
        }

        private void BuildPoints(IEnumerable<int> layout)
        {
            _points.Clear();
            var slots = new HashSet<int>(layout);
            if (slots.Count == 0) return;
            // Include the comparison route even while a deleted node leaves a temporary hole.
            foreach (int slot in slots.ToArray())
                for (int parent = BinaryTreeSlots.Parent(slot); parent >= 0; parent = BinaryTreeSlots.Parent(parent)) slots.Add(parent);
            var weights = new Dictionary<int, int>();
            int Weight(int slot)
            {
                if (!slots.Contains(slot)) return 0;
                return weights[slot] = Math.Max(1, Weight(BinaryTreeSlots.Left(slot)) + Weight(BinaryTreeSlots.Right(slot)));
            }
            int leaves = Weight(0);
            int depth = slots.Max(BinaryTreeSlots.Depth);
            float span = Mathf.Min(800, _width - 30);
            float top = _demo ? 119 : 142;
            float bottom = _railY - 71;
            float pitch = Mathf.Min(107, (bottom - top) / (depth + 1));
            _nodeSize = Mathf.Clamp(Mathf.Min(span / leaves * .74f, pitch * .73f), 22, 76);
            float lane = span / leaves;
            float y = top + (bottom - top - depth * pitch) / 2;
            void Assign(int slot, int start)
            {
                if (!weights.TryGetValue(slot, out int length)) return;
                int left = BinaryTreeSlots.Left(slot);
                _points[slot] = new Vector2((_width - span) / 2 + (start + length * .5f) * lane,
                    y + BinaryTreeSlots.Depth(slot) * pitch);
                Assign(left, start);
                Assign(BinaryTreeSlots.Right(slot), start + (weights.TryGetValue(left, out int leftLength) ? leftLength : 0));
            }
            Assign(0, 0);
        }

        private NodeControl GetNode(int i)
        {
            if (i == _nodePool.Count)
            {
                var face = Disc(_nodes, "Node", true);
                var button = face.gameObject.AddComponent<UnityEngine.UI.Button>();
                button.targetGraphic = face;
                button.transition = UnityEngine.UI.Selectable.Transition.None;
                var drag = face.gameObject.AddComponent<TreeDragSource>();
                drag.Lesson = _lesson;
                button.onClick.AddListener(() => _lesson.Node(drag.Item));
                var number = _ui.Text(face.transform, "Value", "", 20, true);
                Stretch(number.rectTransform);
                var tag = _ui.Text(face.transform, "Concept labels", "", 10, true);
                tag.alignment = TextAlignmentOptions.Top;
                _nodePool.Add(new NodeControl { Button = button, Face = face, Number = number, Tag = tag, Drag = drag });
            }
            _nodePool[i].Face.gameObject.SetActive(true);
            return _nodePool[i];
        }

        private void DrawWire(int index, Vector2 from, Vector2 to, bool lit, bool connected)
        {
            if (index == _wirePool.Count) _wirePool.Add(Line(_wires, "Parent–child wire"));
            var line = _wirePool[index];
            line.gameObject.SetActive(true);
            Vector2 delta = to - from;
            line.color = lit ? Mint : connected ? Ink : new Color32(104, 91, 171, 180);
            At(line.rectTransform, (from + to) / 2, Mathf.Max(1, delta.magnitude - _nodeSize * .86f), 3);
            line.rectTransform.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        private void DrawSupply(TreeLessonRound round, int? selected, bool enabled)
        {
            var items = round.Supply;
            _supplyPoints.Clear();
            bool labels = items.Count > 0 && round.ItemText(items[0]) != items[0].ToString();
            float width = labels ? Mathf.Min(95, (_width - 24) / 3 - 5) : Mathf.Min(55, (_width - 36) / 7 - 5);
            int columns = labels ? 3 : 7;
            for (int i = 0; i < items.Count; i++)
            {
                if (i == _supply.Count)
                {
                    var button = _ui.Action(_board, "Supply", "", null, () => { });
                    var input = button.gameObject.AddComponent<TreeDragSource>();
                    input.Lesson = _lesson;
                    input.Supply = true;
                    button.onClick.AddListener(() => _lesson.Supply(input.Item));
                    _supply.Add(button);
                }
                int item = items[i];
                var tile = _supply[i];
                tile.gameObject.SetActive(true);
                tile.name = "Supply " + item;
                tile.GetComponent<TreeDragSource>().Item = item;
                tile.interactable = enabled;
                tile.image.sprite = _ui.Sprite(item == selected ? "button-hint" : "button");
                Label(tile).text = round.ItemText(item);
                Label(tile).fontSize = labels ? 13 : 18;
                int row = i / columns;
                int rowCount = Mathf.Min(columns, items.Count - row * columns);
                var point = new Vector2(_width / 2 + (i % columns - (rowCount - 1) * .5f) * (width + 5), _railY - 8 + row * 38);
                _supplyPoints.Add(item, point);
                At(RectOf(tile), point, width, 36);
            }
            for (int i = items.Count; i < _supply.Count; i++) _supply[i].gameObject.SetActive(false);
        }

        private void DrawRail(List<TextMeshProUGUI> pool, TextMeshProUGUI label, UnityEngine.UI.Image line,
            string title, IEnumerable<int> values, float y, bool visible)
        {
            var entries = values.ToArray();
            for (int i = 0; i < entries.Length; i++)
            {
                if (i == pool.Count)
                {
                    var tile = _ui.Art(_board, "Rail tile", "tile-correct");
                    var value = _ui.Text(tile.transform, "Value", "", 16, true);
                    Stretch(value.rectTransform);
                    pool.Add(value);
                }
                var text = pool[i];
                text.text = entries[i].ToString();
                text.transform.parent.gameObject.SetActive(visible);
                At((RectTransform)text.transform.parent, RailPoint(i, y), _railSize, _railSize * .8f);
            }
            for (int i = entries.Length; i < pool.Count; i++) pool[i].transform.parent.gameObject.SetActive(false);
            label.text = title;
            label.gameObject.SetActive(visible);
            line.gameObject.SetActive(visible);
            Box(label.rectTransform, RailPoint(0, y).x - _railSize / 2 - 86, y - 15, 82, 30);
            Box(line.rectTransform, RailPoint(0, y).x - _railSize / 2 - 4, y + _railSize * .42f,
                Mathf.Max(34, entries.Length * (_railSize + 3) + 5), 2);
        }

        private Vector2 RailPoint(int index, float y) =>
            new(_width / 2 + 46 + (index - 3) * (_railSize + 3), y);

        internal Vector2 Local(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui.Stage, screen, camera, out var point);
            return new Vector2(point.x + _width / 2, _height / 2 - point.y);
        }

        internal int SlotAt(Vector2 point)
        {
            foreach (int slot in _visibleSlots)
                if ((_points[slot] - point).sqrMagnitude <= _nodeSize * _nodeSize / 4) return slot;
            return -1;
        }

        internal bool OverResult(Vector2 point) => point.x >= 0 && point.x <= _width &&
            Mathf.Abs(point.y - _railY) <= 22;
        internal bool OverTray(Vector2 point) => _tray.gameObject.activeSelf && point.y >= _railY + 14 &&
            point.y <= _railY + 57 && Mathf.Abs(point.x - _width / 2) <= 63;

        internal void DragToken(string label, Vector2 point) => Ghost(label, point, _nodeSize, Gold);
        internal void ClearGhost() => _ghost.gameObject.SetActive(false);

        internal void Wave(float elapsed)
        {
            for (int i = 0; i < _visibleSlots.Length; i++)
            {
                float phase = Mathf.Clamp01((elapsed - i * .027f) / .22f);
                if (phase <= 0) continue;
                var face = _nodePool[i].Face;
                face.Paint(Mint);
                face.rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
        }

        internal void Motion(TreeLessonRound round, TreeMove move, int[] route, bool accepted, float progress)
        {
            float eased = accepted ? Mathf.SmoothStep(0, 1, progress) : Mathf.Sin(progress * Mathf.PI) * .65f;
            if (move.Kind == TreeMoveKind.Visit)
            {
                if (route.Length == 0 || !_points.ContainsKey(move.Slot)) return;
                float travel = round.PendingName.Length > 0 && accepted ? Mathf.Clamp01(progress / .48f) : eased;
                float along = travel * (route.Length - 1);
                int index = Mathf.FloorToInt(along);
                Vector2 point = Vector2.Lerp(_points[route[index]], _points[route[Mathf.Min(index + 1, route.Length - 1)]], along - index);
                PlaceRing(point, accepted ? Gold : Red);
                if (accepted && round.PendingName.Length > 0 && progress >= .48f)
                {
                    float fly = Mathf.SmoothStep(0, 1, (progress - .48f) / .52f);
                    Ghost(round.Nodes[move.Slot].ToString(), Vector2.Lerp(_points[move.Slot], RailPoint(round.Output.Count, _railY), fly),
                        Mathf.Lerp(_nodeSize, _railSize * .8f, fly), Mint);
                }
                return;
            }

            if (!_points.TryGetValue(move.Slot, out Vector2 slotPoint)) return;
            bool fromSupply = move.Kind is TreeMoveKind.Place or TreeMoveKind.Label;
            bool remove = move.Kind == TreeMoveKind.Remove;
            Vector2 from = fromSupply ? _supplyPoints.GetValueOrDefault(move.Item, slotPoint) :
                remove ? slotPoint : _points.GetValueOrDefault(move.Item, slotPoint);
            Vector2 to = remove ? new Vector2(_width / 2, _railY + 35) : slotPoint;
            string label = fromSupply ? round.ItemText(move.Item) : round.Nodes.GetValueOrDefault(remove ? move.Slot : move.Item).ToString();
            Vector2 position = Vector2.Lerp(from, to, eased);
            position.y -= Mathf.Sin(eased * Mathf.PI) * 16;
            Ghost(label, position, _nodeSize, accepted ? Gold : Red);
        }

        private void SetRing(int slot, Color32 color)
        {
            bool visible = _points.TryGetValue(slot, out var point);
            _ring.gameObject.SetActive(visible);
            if (visible) PlaceRing(point, color);
        }

        private void PlaceRing(Vector2 point, Color32 color)
        {
            _ring.gameObject.SetActive(true);
            _ring.Paint(color, ring: true);
            At(_ring.rectTransform, point, _nodeSize + 10);
        }

        private void Ghost(string text, Vector2 point, float size, Color32 color)
        {
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            _ghost.Paint(color);
            At(_ghost.rectTransform, point, text.Length > 3 ? size + 21 : size, size);
            _ghostText.text = text;
            _ghostText.fontSize = text.Length > 3 ? Mathf.Min(13, size * .34f) : size * .42f;
        }

        private static void At(RectTransform rect, Vector2 point, float size) => At(rect, point, size, size);

        private static void At(RectTransform rect, Vector2 point, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(point.x, -point.y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Clock(int seconds) => _clock.text = $"Còn lại  {seconds / 60:00}:{seconds % 60:00}";
        internal void SoundLabel(bool enabled) => Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";
        internal void Sync(string text) => _sync.text = text;

        internal void Settings(bool visible)
        {
            _settings.gameObject.SetActive(visible);
            StageInput();
        }

        internal void Demo(int step, int count, bool playing, bool finished, bool final, string speed, string complexity)
        {
            _steps.text = $"Số bước: <b>{count}</b>";
            _complexity.text = complexity;
            _position.text = $"{step}/{count}";
            RenderDemoProgress(_track, _fill, (float)step / Mathf.Max(1, count));
            Label(_play).text = finished ? (final ? "Tự mình thử" : "Phần tiếp theo") :
                playing ? "Tạm dừng" : step == 0 ? "Bắt đầu" : "Tiếp tục";
            _previous.interactable = step > 0;
            _nextIcon.sprite = _ui.Sprite(step == count ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void ShowResult(string title, string summary, int stars, bool next)
        {
            Center(_resultPanel, 0, 0, 354, 352);
            _resultTitle.text = title;
            _summary.text = summary;
            _fox.sprite = stars > 0 ? _happy : _encouraging;
            _fox.gameObject.SetActive(_fox.sprite);
            Box(_resultTitle.rectTransform, 14, 12, 326, 42);
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i].sprite = _ui.Sprite(i < stars ? "icon-star" : "icon-star-empty");
                Box(_stars[i].rectTransform, 101 + i * 54, 60, 44, 46);
            }
            Box(_fox.rectTransform, 18, 119, 74, 94);
            Box(_summary.rectTransform, 104, 110, 231, 105);
            Box(_sync.rectTransform, 18, 213, 318, 28);
            _advance.gameObject.SetActive(next);
            Box(RectOf(_retry), 18, 245, next ? 151 : 318, 44);
            Box(RectOf(_advance), 185, 245, 151, 44);
            Box(RectOf(_map), 18, 295, 318, 44);
            _result.gameObject.SetActive(true);
            StageInput();
        }

        internal void HideResult()
        {
            _result.gameObject.SetActive(false);
            StageInput();
        }

        private void StageInput() =>
            _stageInput.interactable = _stageInput.blocksRaycasts = !SettingsOpen && !_result.gameObject.activeSelf;
    }
}

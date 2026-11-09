using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionLessonView
    {
        private static readonly Color32 Ink = new Color32(34, 28, 54, 255);
        private static readonly Color32 TubeFill = new Color32(218, 210, 255, 80);
        private readonly BubbleLessonView _ui;
        private readonly CollectionOperation _lesson;
        private readonly bool _queue;
        private readonly RectTransform _backdrop, _footer, _settings, _result, _resultPanel;
        private readonly CanvasGroup _stageInput;
        private readonly TextMeshProUGUI _title, _notice, _clock, _top, _bottom, _trayLabel, _callout;
        private readonly TextMeshProUGUI _steps, _complexity, _position, _resultTitle, _stats, _sync;
        private readonly UnityEngine.UI.Button _back, _gear, _mainAction, _remove, _previous, _play, _next, _speed;
        private readonly UnityEngine.UI.Button _sound, _retry, _harder, _map;
        private readonly UnityEngine.UI.Image _rail, _tubeFill, _tubeLeft, _tubeRight, _tubeBase, _tubeLipLeft, _tubeLipRight;
        private readonly UnityEngine.UI.Image _track, _fill, _ghost, _fox, _nextIcon;
        private readonly CanvasGroup _calloutFade;
        private readonly UnityEngine.UI.Image[] _tiles = new UnityEngine.UI.Image[8], _stars = new UnityEngine.UI.Image[3];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI _ghostNumber;
        private readonly Sprite _normal, _active, _correct, _retryTile, _happy, _encouraging, _star, _emptyStar;
        private float _tile, _tileHeight, _pitch, _railX, _railY, _tubeX, _tubeY, _tubeBottom;
        private float _width, _height;
        private int _size;

        internal bool SettingsOpen => _settings.gameObject.activeSelf;

        internal CollectionLessonView(RectTransform root, CollectionOperation lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action<CollectionOperation> act, Action<int> step, Action playback, Action speed,
            Action back, Action retry, Action harder, Action toggleSound)
        {
            _lesson = lesson;
            _queue = CollectionExercise.IsQueue(lesson);
            _happy = happy;
            _encouraging = encouraging;
            string topic = _queue ? "Queue" : "Stack";
            _ui = new BubbleLessonView(root, heading, body, topic);
            _backdrop = (RectTransform)_ui.Stage.parent;
            var stage = _ui.Stage;
            _stageInput = stage.gameObject.AddComponent<CanvasGroup>();
            _normal = _ui.Sprite("tile");
            _active = _ui.Sprite("tile-active");
            _correct = _ui.Sprite("tile-correct");
            _retryTile = _ui.Sprite("tile-retry");
            _star = _ui.Sprite("icon-star");
            _emptyStar = _ui.Sprite("icon-star-empty");
            string name = OperationName(lesson);
            _title = _ui.Text(stage, "Lesson title", topic + " · " + name, 28, true);
            _back = _ui.Action(stage, "Back to map", null, "icon-back", back);
            _gear = _ui.Action(stage, "Settings", null, "icon-settings", () => ShowSettings(true));
            _notice = _ui.Text(stage, "Lesson instruction", "", 17, true);
            _clock = _ui.Text(stage, "Remaining time", "", 16, true);
            if (_queue)
            {
                _queueTube = Rect(stage, "Queue tube").gameObject.AddComponent<QueueTubeGraphic>();
                _queueTube.raycastTarget = false;
            }
            else
            {
                _tubeFill = Block(stage, "Tube fill", TubeFill);
                _tubeLeft = Block(stage, "Tube left wall", Ink);
                _tubeRight = Block(stage, "Tube right wall", Ink);
                _tubeBase = Block(stage, "Tube base", Ink);
                _tubeLipLeft = Block(stage, "Tube left lip", Ink);
                _tubeLipRight = Block(stage, "Tube right lip", Ink);
            }
            _rail = Block(stage, "Tray rail", Ink);
            _trayLabel = _ui.Text(stage, "Tray label", CollectionExercise.IsAddition(lesson) ? "Khay thẻ" : "Khay nhận", 15, true);
            _top = _ui.Text(stage, _queue ? "Front label" : "Top label", "", 14, true);
            _bottom = _ui.Text(stage, _queue ? "Rear label" : "Bottom label", _queue ? "" : "Bottom", 14, true);
            _mainAction = ActionButton(stage, name, () => act(lesson));
            if (CollectionExercise.IsPeek(lesson))
            {
                var removal = _queue ? CollectionOperation.Dequeue : CollectionOperation.Pop;
                _remove = ActionButton(stage, OperationName(removal), () => act(removal));
            }
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = _ui.Art(stage, topic + " card " + i, "tile");
                _numbers[i] = CardNumber(_tiles[i]);
            }
            _ghost = _ui.Art(stage, "Moving card", "tile");
            _ghostNumber = CardNumber(_ghost);
            var badge = _ui.Art(stage, "Operation feedback", "badge", true);
            _calloutFade = badge.gameObject.AddComponent<CanvasGroup>();
            _calloutFade.blocksRaycasts = false;
            _callout = _ui.Text(badge.transform, "Operation", "", _queue ? 14 : 16, true);
            Stretch(_callout.rectTransform);

            _footer = Rect(stage, "Demo controls");
            _steps = _ui.Text(_footer, "Step count", "", 14);
            _steps.alignment = TextAlignmentOptions.Left;
            _complexity = _ui.Text(_footer, "Complexity", "Độ phức tạp: <b>O(1)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _previous = _ui.Action(_footer, "Previous step", null, "icon-previous", () => step(-1));
            _play = _ui.Action(_footer, "Play demo", "Bắt đầu", null, playback);
            _play.image.sprite = _ui.Sprite("button-primary");
            _next = _ui.Action(_footer, "Next step", null, "icon-next", () => step(1));
            _nextIcon = _next.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
            _position = _ui.Text(_footer, "Demo position", "", 14, true);
            _position.alignment = TextAlignmentOptions.Left;
            _track = _ui.Art(_footer, "Progress track", "track", true);
            _fill = _ui.Art(_footer, "Progress fill", "fill", true);
            _speed = _ui.Action(_footer, "Demo speed", "1x", null, speed);

            _settings = Modal("Settings");
            var settingsPanel = _ui.Art(_settings, "Settings panel", "panel", true).rectTransform;
            Center(settingsPanel, 0, 0, 296, 154);
            Box(_ui.Text(settingsPanel, "Settings title", "Cài đặt", 25, true).rectTransform, 12, 10, 206, 43);
            Box(RectOf(_ui.Action(settingsPanel, "Close settings", null, "icon-close", () => ShowSettings(false))),
                238, 12, 44, 44);
            _sound = _ui.Action(settingsPanel, "Toggle sound", "Âm thanh", null, toggleSound);
            Box(RectOf(_sound), 18, 78, 260, 50);
            _settings.gameObject.SetActive(false);

            _result = Modal(topic + " result");
            _resultPanel = _ui.Art(_result, "Result panel", "panel", true).rectTransform;
            _resultTitle = _ui.Text(_resultPanel, "Result title", "", 25, true);
            _fox = Rect(_resultPanel, "Cáo").gameObject.AddComponent<UnityEngine.UI.Image>();
            _fox.raycastTarget = false;
            _fox.preserveAspect = true;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _ui.Art(_resultPanel, "Star " + i, "icon-star");
            _stats = _ui.Text(_resultPanel, "Result summary", "", 17);
            _stats.alignment = TextAlignmentOptions.MidlineLeft;
            _sync = _ui.Text(_resultPanel, "Sync status", "", 13);
            _retry = _ui.Action(_resultPanel, "Retry", "Chơi lại", null, retry);
            _harder = _ui.Action(_resultPanel, "Increase difficulty", "Tăng độ khó", null, harder);
            _harder.image.sprite = _ui.Sprite("button-hint");
            _map = _ui.Action(_resultPanel, "Return to map", "Về bản đồ", null, back);
            _map.image.sprite = _ui.Sprite("button-hint");
            HideResult();
        }

        private static string OperationName(CollectionOperation operation) =>
            operation == CollectionOperation.PeekFront ? "PEEK" : operation.ToString().ToUpperInvariant();

        private UnityEngine.UI.Button ActionButton(Transform parent, string name, Action action)
        {
            var button = _ui.Action(parent, name, name, null, action);
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
            Label(button).fontSize = 22;
            return button;
        }

        private TextMeshProUGUI CardNumber(UnityEngine.UI.Image card)
        {
            var label = _ui.Text(card.transform, "Value", "", 24, true);
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(0, 4);
            return label;
        }

        private static UnityEngine.UI.Image Block(Transform parent, string name, Color color)
        {
            var image = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private RectTransform Modal(string name)
        {
            // Cover the full backdrop, including the area outside the scaled stage.
            var modal = Rect(_backdrop, name);
            Stretch(modal);
            modal.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(33, 28, 59, 145);
            return modal;
        }

        internal void Layout(Vector2 available, int count, bool demo)
        {
            if (available.x <= 0 || available.y <= 0) return;
            _size = count;
            bool portrait = available.x / available.y < .9f;
            _width = portrait ? 390 : Mathf.Clamp(available.x / available.y * 500, 730, 1250);
            float scale = Mathf.Min(available.x / _width, available.y / (portrait ? 610 : 480));
            _height = available.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            ((RectTransform)_sound.transform.parent).localScale = Vector3.one * scale;
            _resultPanel.localScale = Vector3.one * scale;
            const float margin = 16, button = 46;
            Box(RectOf(_back), margin, 12, button, button);
            Box(RectOf(_gear), _width - margin - button, 12, button, button);
            _title.fontSize = portrait ? 23 : 30;
            Box(_title.rectTransform, 68, 12, _width - 136, button);
            _notice.fontSize = portrait ? 15 : 18;
            Box(_notice.rectTransform, margin, 64, _width - 2 * margin, 44);
            Box(_clock.rectTransform, 0, 108, _width, 23);
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            if (demo) _ui.LayoutDemoFooter(_footer, portrait, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);

            if (_queue) LayoutQueue(demo, portrait);
            else LayoutStack(demo, portrait);
        }

        private void LayoutStack(bool demo, bool portrait)
        {
            float boardTop = demo ? 142 : 163;
            float boardBottom = _height - (demo ? DemoFooterInset + 35 : 38);
            float gap = portrait || _height < 570 ? 5 : 7;
            _tile = Mathf.Min(portrait ? 42 : 68, ((boardBottom - boardTop - 18) / _size - gap) / 1.07f);
            _tileHeight = _tile * 1.07f;
            _pitch = _tileHeight + gap;
            float tubeHeight = _size * _pitch + 12;
            _tubeX = _width * (portrait ? .72f : .64f);
            _tubeY = (boardTop + boardBottom - tubeHeight) / 2;
            _tubeBottom = _tubeY + tubeHeight;
            float wallX = _tubeX - _tile / 2 - 9;
            float tubeWidth = _tile + 18;
            Box(_tubeFill.rectTransform, wallX, _tubeY, tubeWidth, tubeHeight);
            Box(_tubeLeft.rectTransform, wallX, _tubeY, 3, tubeHeight);
            Box(_tubeRight.rectTransform, wallX + tubeWidth - 3, _tubeY, 3, tubeHeight);
            Box(_tubeBase.rectTransform, wallX, _tubeBottom - 3, tubeWidth, 3);
            Box(_tubeLipLeft.rectTransform, wallX - 4, _tubeY, 11, 3);
            Box(_tubeLipRight.rectTransform, wallX + tubeWidth - 7, _tubeY, 11, 3);
            Box(_bottom.rectTransform, _tubeX - 40, _tubeBottom + 4, 80, 22);
            _bottom.fontSize = _top.fontSize = portrait ? 12 : 15;
            _top.alignment = TextAlignmentOptions.Left;

            _railX = _width * (portrait ? .285f : .34f);
            _railY = (boardTop + boardBottom) / 2 + (_size > 4 ? 9 : 0);
            float railWidth = 4 * (_tile + 6) + 10;
            Box(_rail.rectTransform, _railX - railWidth / 2, _railY + 5, railWidth, 3);
            float rowHeight = _pitch * ((_size + 3) / 4);
            Box(_trayLabel.rectTransform, _railX - 80, _railY - rowHeight - 25, 160, 20);
            float actionY = _railY + 22;
            if (_remove)
            {
                float actionWidth = portrait ? 78 : 110;
                Box(RectOf(_mainAction), _railX - actionWidth - 4, actionY, actionWidth, 48);
                Box(RectOf(_remove), _railX + 4, actionY, actionWidth, 48);
            }
            else Box(RectOf(_mainAction), _railX - 64, actionY, 128, 48);
        }

        internal void RenderBoard(CollectionExercise state, int[] deck, bool enabled, CollectionOperation? action)
        {
            bool removing = action.HasValue && CollectionExercise.IsRemoval(action.Value);
            int moving = action.HasValue && !CollectionExercise.IsPeek(action.Value) ? state.CardIndex(action.Value) : -1;
            for (int id = 0; id < _tiles.Length; id++)
            {
                var tile = _tiles[id];
                bool visible = id < _size && id != moving;
                tile.gameObject.SetActive(visible);
                tile.rectTransform.localScale = Vector3.one;
                if (!visible) continue;
                tile.sprite = state.EndWasRead && id == state.ReadIndex ? _active : _normal;
                int trayIndex = _queue || _lesson == CollectionOperation.Push ? id : _size - 1 - id;
                PlaceCard(tile, _numbers[id], state.ContainsCard(id) ? Tube(id) : Tray(trayIndex), deck[id]);
            }
            int visibleCount = state.Count - (removing ? 1 : 0);
            if (_queue) QueueEnds(visibleCount, state.FirstIndex + (removing ? 1 : 0), state.LastIndex);
            else
            {
                _top.text = visibleCount == 0 ? "Top ∅" : "Top";
                float topY = visibleCount == 0 ? _tubeY - 7 : Tube(visibleCount - 1).y - 10;
                Box(_top.rectTransform, _tubeX + _tile / 2 + 15, topY, 58, 22);
            }
            _mainAction.gameObject.SetActive(!state.Finished);
            _mainAction.interactable = enabled;
            if (_remove)
            {
                _remove.gameObject.SetActive(!state.Finished);
                _remove.interactable = enabled;
            }
            ClearMotion();
        }

        internal void Motion(CollectionOperation action, CollectionExercise state, int[] deck, bool wrong, float progress)
        {
            var button = action == _lesson ? _mainAction : _remove;
            button.transform.localScale = Vector3.one * (1f - .07f * Mathf.Sin(Mathf.Min(1, progress * 4) * Mathf.PI));
            int id = state.CardIndex(action);
            int value = deck[id];
            string call = OperationName(action).ToLowerInvariant() + "()";
            if (CollectionExercise.IsPeek(action))
            {
                ShowCallout(call + " → " + value, progress, Tube(id).x);
                return;
            }

            bool add = CollectionExercise.IsAddition(action);
            Vector2 source = add ? Tray(id) : Tube(id);
            Vector2 target = add ? Tube(id) : Tray(state.Removed);
            float arrival = _queue ? .36f : .42f;
            float returnTime = _queue ? .39f : .43f;
            float travel = wrong ? (progress < arrival ? progress / arrival : Mathf.Clamp01((1 - progress) / returnTime)) : progress;
            Vector2 point = _queue ? QueuePath(source, target, add, travel) : StackPath(source, target, travel);
            _ghost.gameObject.SetActive(true);
            _ghost.sprite = wrong && progress >= arrival ? _retryTile : _normal;
            PlaceCard(_ghost, _ghostNumber, point, value);
            ShowCallout(wrong ? _queue ? "PEEK trước khi DEQUEUE" : "PEEK trước khi POP" : call, progress, target.x);
        }

        private Vector2 StackPath(Vector2 source, Vector2 target, float travel)
        {
            Vector2 outside = new Vector2(source.x, _tubeY - _tileHeight * .6f);
            Vector2 inside = new Vector2(target.x, outside.y);
            return travel < .24f ? Ease(source, outside, travel / .24f) :
                travel < .68f ? Ease(outside, inside, (travel - .24f) / .44f) :
                Ease(inside, target, (travel - .68f) / .32f);
        }

        private void ShowCallout(string text, float progress, float cardX)
        {
            var badge = (RectTransform)_callout.transform.parent;
            badge.gameObject.SetActive(true);
            _callout.text = text;
            _calloutFade.alpha = Mathf.Min(Mathf.InverseLerp(0, .16f, progress),
                1 - Mathf.InverseLerp(.75f, 1, progress));
            if (_queue)
            {
                _trayLabel.gameObject.SetActive(false);
                const float width = 220;
                Box(badge, Mathf.Clamp(cardX - width / 2, 8, _width - width - 8),
                    _queueCenterY + _tileHeight * .5f + 10 - 5 * progress, width, 26);
            }
            else Box(badge, _tubeX - 81, _tubeY - 37 - 10 * progress, 162, 30);
        }

        private void ClearMotion()
        {
            _ghost.gameObject.SetActive(false);
            _callout.transform.parent.gameObject.SetActive(false);
            _mainAction.transform.localScale = Vector3.one;
            _trayLabel.gameObject.SetActive(true);
            if (_remove) _remove.transform.localScale = Vector3.one;
        }

        internal void Wave(float elapsed)
        {
            for (int i = 0; i < _size; i++)
            {
                float phase = Mathf.Clamp01((elapsed - i * .075f) / .24f);
                if (phase <= 0f) continue;
                var tile = _tiles[_queue || _lesson == CollectionOperation.Push ? i : _size - 1 - i];
                tile.sprite = _correct;
                tile.rectTransform.localScale = Vector3.one * (1 + .1f * Mathf.Sin(phase * Mathf.PI));
            }
        }

        private Vector2 Tray(int index) => _queue ? new Vector2(QueueX(index), _railY - _tileHeight / 2) :
            new Vector2(_railX + (index % 4 - 1.5f) * (_tile + 6),
            _railY - _tileHeight / 2 - index / 4 * _pitch);

        private Vector2 Tube(int index) => _queue ? new Vector2(QueueX(index), _queueCenterY) :
            new Vector2(_tubeX, _tubeBottom - 8 - _tileHeight / 2 - index * _pitch);

        private static Vector2 Ease(Vector2 from, Vector2 to, float t) =>
            Vector2.Lerp(from, to, Mathf.SmoothStep(0, 1, t));

        private void PlaceCard(UnityEngine.UI.Image card, TextMeshProUGUI label, Vector2 center, int value)
        {
            Box(card.rectTransform, center.x - _tile / 2, center.y - _tileHeight / 2, _tile, _tileHeight);
            label.fontSize = Mathf.Clamp(_tile * .43f, 11, 31);
            label.SetText("{0}", value);
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Clock(int seconds) => _clock.text = $"Còn lại  {seconds / 60:00}:{seconds % 60:00}";
        internal void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            SetStageInput();
        }
        internal void SoundLabel(bool enabled) => Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";

        internal void DemoControls(int cursor, int total, bool playing, bool finished, bool waveDone, string speed)
        {
            _steps.text = $"Số thao tác: <b>{total}</b>";
            _position.text = $"{cursor}/{total}";
            RenderDemoProgress(_track, _fill, (float)cursor / total);
            Label(_play).text = finished && waveDone ? "Tự mình thử" : playing ? "Tạm dừng" : cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _play.interactable = !finished || waveDone;
            _previous.interactable = cursor > 0;
            _nextIcon.sprite = _ui.Sprite(cursor == total ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void ShowResult(CollectionExercise state, float elapsed, int stars, bool harder)
        {
            _resultTitle.text = stars == 0 ? "Hết thời gian" : "Hoàn thành " + OperationName(_lesson) + "!";
            _fox.sprite = stars > 0 ? _happy : _encouraging;
            _fox.gameObject.SetActive(_fox.sprite);
            int seconds = Mathf.FloorToInt(elapsed);
            string operations = _lesson switch
            {
                CollectionOperation.Peek => $"Đã PEEK: {state.Reads} · Đã POP: {state.Removed}\nLần thử sai: {state.Mistakes}",
                CollectionOperation.PeekFront => $"Đã PEEK: {state.Reads}\nLần thử sai: {state.Mistakes}",
                _ => $"Số thẻ đã {OperationName(_lesson)}: {state.Steps}/{state.Size}"
            };
            _stats.text = $"Thời gian: {seconds / 60:00}:{seconds % 60:00}\nĐiểm: {state.Score}\n{operations}";
            Center(_resultPanel, 0, 0, 354, 356);
            Box(_resultTitle.rectTransform, 10, 13, 334, 39);
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i].sprite = i < stars ? _star : _emptyStar;
                Box(_stars[i].rectTransform, 102 + i * 53, 60, 44, 46);
            }
            Box(_fox.rectTransform, 21, 119, 75, 95);
            Box(_stats.rectTransform, 106, 117, 230, 97);
            Box(_sync.rectTransform, 18, 216, 318, 28);
            _harder.gameObject.SetActive(harder);
            Box(RectOf(_retry), 18, 251, harder ? 151 : 318, 44);
            Box(RectOf(_harder), 185, 251, 151, 44);
            Box(RectOf(_map), 18, 301, 318, 44);
            _result.gameObject.SetActive(true);
            SetStageInput();
        }

        internal void HideResult()
        {
            _result.gameObject.SetActive(false);
            SetStageInput();
        }

        private void SetStageInput() =>
            _stageInput.interactable = _stageInput.blocksRaycasts = !SettingsOpen && !_result.gameObject.activeSelf;

        internal void Sync(string text) => _sync.text = text;
    }
}

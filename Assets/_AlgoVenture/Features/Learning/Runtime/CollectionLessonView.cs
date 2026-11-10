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
        private static readonly Color32 TimeWarning = new Color32(92, 18, 38, 255);
        private static readonly Color32 TubeFill = new Color32(218, 210, 255, 80);
        private readonly BubbleLessonView _ui;
        private readonly Canvas _canvas;
        private readonly CollectionOperation _lesson;
        private readonly bool _queue;
        private readonly RectTransform _backdrop, _footer, _settings;
        private readonly LessonResultView _result;
        private readonly CanvasGroup _stageInput;
        private readonly TextMeshProUGUI _title, _notice, _clock, _top, _bottom, _trayLabel, _callout;
        private readonly TextMeshProUGUI _steps, _complexity, _position;
        private readonly UnityEngine.UI.Button _back, _gear, _mainAction, _remove, _previous, _play, _next, _speed;
        private readonly UnityEngine.UI.Button _sound;
        private readonly UnityEngine.UI.Image _rail, _tubeFill, _tubeLeft, _tubeRight, _tubeBase, _tubeLipLeft, _tubeLipRight;
        private readonly UnityEngine.UI.Image _track, _fill, _ghost, _nextIcon;
        private readonly UnityEngine.UI.Image _demoHand, _demoRipple;
        private readonly UnityEngine.UI.Image[] _levelMarks = new UnityEngine.UI.Image[3];
        private readonly UnityEngine.UI.Image[] _tiles = new UnityEngine.UI.Image[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI _ghostNumber;
        private readonly Sprite _normal, _active, _correct, _retryTile;
        private readonly Sprite _levelOn, _levelOff;
        private float _tile, _pitch, _trayPitch, _railX, _railY, _tubeX, _tubeY, _tubeBottom;
        private float _width, _height, _boardScale;
        private int _size;

        private float ActionHeight => 56 * _boardScale;
        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal float CanvasScale => _canvas.scaleFactor;

        internal CollectionLessonView(RectTransform root, CollectionOperation lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action<CollectionOperation> act, Action<int> step, Action playback, Action speed,
            Action back, Action retry, Action harder, Action toggleSound)
        {
            _lesson = lesson;
            _queue = CollectionExercise.IsQueue(lesson);
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            string topic = _queue ? "Queue" : "Stack";
            _ui = new BubbleLessonView(root, heading, body, topic);
            _backdrop = (RectTransform)_ui.Stage.parent;
            var stage = _ui.Stage;
            _stageInput = stage.gameObject.AddComponent<CanvasGroup>();
            _normal = _ui.Sprite("tile");
            _active = _ui.Sprite("tile-active");
            _correct = _ui.Sprite("tile-correct");
            _retryTile = _ui.Sprite("tile-retry");
            string name = OperationName(lesson);
            _title = _ui.Text(stage, "Lesson title", topic + " · " + name, 28, true);
            _title.textWrappingMode = TextWrappingModes.NoWrap;
            _back = _ui.Action(stage, "Back to map", null, "icon-back", back);
            _gear = _ui.Action(stage, "Settings", null, "icon-settings", () => ShowSettings(true));
            _notice = _ui.Text(stage, "Lesson instruction", "", 16);
            _notice.fontWeight = FontWeight.SemiBold;
            _clock = _ui.Text(stage, "Remaining time", "", 16);
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                var mark = Rect(stage, $"Chặng {i + 1}").gameObject.AddComponent<UnityEngine.UI.Image>();
                mark.sprite = _levelOff;
                mark.raycastTarget = false;
                _levelMarks[i] = mark;
            }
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
            _callout = _ui.Text(stage, "Operation feedback", "", 24, true);
            _callout.textWrappingMode = TextWrappingModes.NoWrap;
            _callout.enableAutoSizing = true;
            _callout.fontSizeMin = 13;
            _callout.color = new Color32(255, 226, 106, 255);
            _callout.outlineColor = new Color32(32, 35, 38, 255);
            _callout.fontMaterial.EnableKeyword("OUTLINE_ON");
            _callout.outlineWidth = .36f;

            _demoRipple = Block(stage, "Vòng nhấn demo", Color.white);
            _demoRipple.sprite = Resources.Load<Sprite>("LinkedTraversal/tap-ring");
            _demoHand = Block(stage, "Tay demo", Color.white);
            _demoHand.sprite = Resources.Load<Sprite>("Search/tap-hand");
            _demoHand.preserveAspect = true;
            HideDemoHand();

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

            _result = new LessonResultView(_ui, happy, encouraging, retry, harder, back);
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
            bool narrow = available.x * CanvasScale <= 650;
            // Undo the reference Canvas scale so the web-sized controls stay the same size at larger resolutions.
            float scale = Mathf.Min(1 / CanvasScale, Mathf.Min(available.x / 320, available.y / 400));
            _width = available.x / scale;
            _height = available.y / scale;
            bool shortScreen = _height <= 500;
            bool compactHeader = narrow || (shortScreen && demo);
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            ((RectTransform)_sound.transform.parent).localScale = Vector3.one * scale;
            _result.Layout();
            float margin = (_width - Mathf.Min(_width, 1440)) / 2 + (narrow ? 12 : 28);
            float buttonWidth = compactHeader ? 44 : 50;
            float buttonHeight = compactHeader ? 46 : 50;
            float headerY = shortScreen ? 6 : narrow ? 11 : 16;
            Box(RectOf(_back), margin, headerY, buttonWidth, buttonHeight);
            Box(RectOf(_gear), _width - margin - buttonWidth, headerY, buttonWidth, buttonHeight);
            float titleInset = margin + buttonWidth + 6;
            float titleWidth = _width - 2 * titleInset;
            _title.fontSize = compactHeader ? 23 : 32;
            float preferredTitleWidth = _title.GetPreferredValues(_title.text).x;
            _title.fontSize *= Mathf.Min(1, titleWidth / preferredTitleWidth);
            Box(_title.rectTransform, titleInset, headerY, titleWidth, buttonHeight);
            bool compact = narrow || shortScreen;
            float marksY = headerY + buttonHeight + (shortScreen ? 5 : 15);
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                _levelMarks[i].gameObject.SetActive(!demo);
                Box(_levelMarks[i].rectTransform, _width / 2 - 74 + i * 52, marksY, 44, 12);
            }
            _clock.fontSize = compact ? 13 : 16;
            Box(_clock.rectTransform, 0, marksY + 14, _width, 26);
            _clock.gameObject.SetActive(!demo);
            _notice.fontSize = compact ? 14 : 16;
            float noticeWidth = Mathf.Min(_width - 24, 580);
            float noticeY = demo ? headerY + buttonHeight : marksY + 40;
            const float noticeHeight = 38;
            Box(_notice.rectTransform, (_width - noticeWidth) / 2, noticeY, noticeWidth, noticeHeight);
            _footer.gameObject.SetActive(demo);
            if (!demo) HideDemoHand();
            float boardTop = noticeY + noticeHeight + 2;
            float boardBottom = _height - 22;
            if (demo)
            {
                float footerInset = shortScreen ? 118 : narrow ? 138 : 156;
                LayoutFooter(footerInset, compactHeader, shortScreen);
                boardBottom = _height - footerInset - 8;
            }

            // Enlarge the play area independently of the header and demo controls.
            _boardScale = Mathf.Lerp(1.12f, 1.30f, Mathf.InverseLerp(450, 720, Mathf.Min(_height, _width * 1.5f)));
            _trayLabel.fontSize = 15 * _boardScale;
            _callout.fontSizeMax = _queue ? (compact ? 20 : 24) : (compact ? 23 : 27);
            if (_queue) LayoutQueue(demo, narrow, shortScreen, boardTop, boardBottom);
            else LayoutStack(demo, narrow, shortScreen, boardTop, boardBottom);
        }

        private void LayoutFooter(float inset, bool compact, bool shortScreen)
        {
            float width = Mathf.Min(500, _width - 32);
            float playbackY = shortScreen ? 24 : compact ? 32 : 36;
            float playbackHeight = compact ? 44 : 50;
            float progressY = playbackY + playbackHeight + (shortScreen ? 4 : 8);
            Box(_footer, (_width - width) / 2, _height - inset, width, inset);
            _steps.fontSize = _complexity.fontSize = compact ? 11 : 14;
            Box(_steps.rectTransform, 0, 0, width / 2, 24);
            Box(_complexity.rectTransform, width / 2, 0, width / 2, 24);
            Box(RectOf(_previous), 0, playbackY, 44, playbackHeight);
            Box(RectOf(_play), 52, playbackY, width - 104, playbackHeight);
            Box(RectOf(_next), width - 44, playbackY, 44, playbackHeight);
            Label(_play).fontSize = compact ? 16 : 18;
            Box(_position.rectTransform, 0, progressY, 40, 44);
            Box(_track.rectTransform, 40, progressY + 16, width - 92, 12);
            Box(RectOf(_speed), width - 44, progressY, 44, 44);
            Label(_speed).fontSize = 15;
        }

        private void LayoutStack(bool demo, bool narrow, bool shortScreen, float boardTop, float boardBottom)
        {
            float tubeGap = shortScreen ? 5 : narrow ? 8 : 10;
            float trayGap = shortScreen ? 6 : narrow ? 8 : 14;
            float tubePadding = shortScreen ? 24 : narrow ? 25 : 31;
            float tubeSidePadding = shortScreen ? 24 : narrow ? 22 : 34;
            float trayPadding = narrow ? 20 : 36;
            float laneGap = narrow ? (_remove ? 23 : 16) : Mathf.Clamp(_width * .08f, 60, 120);
            float endLabelRoom = narrow ? 40 : 48;
            float cardLimit = shortScreen ? (_size == 4 ? 34 : 30) :
                narrow ? Mathf.Clamp(_width * .09f, 28, 54) : _size == 4 ? 64 : 54;
            float widthLimit = (_width - 16 - (3 * trayGap + trayPadding + laneGap + tubeSidePadding + endLabelRoom)) / 5;
            // Leave room above the tube for the traveling card and below it for the Bottom label.
            const float bottomLabelRoom = 27;
            float heightLimit = (boardBottom - boardTop - tubePadding - (_size - 1) * tubeGap - bottomLabelRoom) / (_size + 1.1f);
            _tile = Mathf.Min(cardLimit * _boardScale, Mathf.Min(widthLimit, heightLimit));
            _pitch = _tile + tubeGap;
            _trayPitch = _tile + trayGap;
            float tubeHeight = _size * _tile + (_size - 1) * tubeGap + tubePadding;
            float tubeWidth = _tile + tubeSidePadding;
            float railWidth = 4 * _tile + 3 * trayGap + trayPadding;
            float left = (_width - (railWidth + laneGap + tubeWidth + endLabelRoom)) / 2;
            _railX = left + railWidth / 2;
            _tubeX = left + railWidth + laneGap + tubeWidth / 2;
            float desiredCenter = _height / 2 + (demo ? (shortScreen ? -34 : -42) : (_remove ? 46 : 31) - (narrow ? 10 : 0));
            _tubeY = Mathf.Clamp(desiredCenter - tubeHeight / 2, boardTop + _tile * 1.1f, boardBottom - tubeHeight - bottomLabelRoom);
            _tubeBottom = _tubeY + tubeHeight;
            float wallX = _tubeX - tubeWidth / 2;
            Box(_tubeFill.rectTransform, wallX, _tubeY, tubeWidth, tubeHeight);
            float stroke = 3 * _boardScale;
            float lip = 4 * _boardScale;
            Box(_tubeLeft.rectTransform, wallX, _tubeY, stroke, tubeHeight);
            Box(_tubeRight.rectTransform, wallX + tubeWidth - stroke, _tubeY, stroke, tubeHeight);
            Box(_tubeBase.rectTransform, wallX, _tubeBottom - stroke, tubeWidth, stroke);
            Box(_tubeLipLeft.rectTransform, wallX - lip, _tubeY, stroke + 2 * lip, stroke);
            Box(_tubeLipRight.rectTransform, wallX + tubeWidth - stroke - lip, _tubeY, stroke + 2 * lip, stroke);
            Box(_bottom.rectTransform, _tubeX - 40, _tubeBottom + 4, 80, 22);
            _bottom.fontSize = _top.fontSize = (narrow || shortScreen ? 11 : 13) * _boardScale;
            _top.alignment = TextAlignmentOptions.Left;

            _railY = _tubeY + tubeHeight / 2 + (shortScreen || narrow ? 0 : 7);
            Box(_rail.rectTransform, _railX - railWidth / 2, _railY + 4, railWidth, stroke);
            float rowHeight = _tile + ((_size - 1) / 4) * _pitch;
            Box(_trayLabel.rectTransform, _railX - 80, _railY - rowHeight - 25, 160, 20);
            float actionY = Mathf.Min(_railY + (shortScreen ? 20 : narrow ? 26 : 36), boardBottom - ActionHeight);
            LayoutActions(_railX, actionY, (narrow || shortScreen ? 140 : 180) * _boardScale, railWidth, narrow || shortScreen);
        }

        private void LayoutActions(float center, float y, float singleWidth, float pairWidth, bool compact)
        {
            float gap = 12 * _boardScale;
            float availableWidth = 2 * (Mathf.Min(center, _width - center) - 8);
            float totalWidth = Mathf.Min(_remove ? pairWidth : singleWidth, availableWidth);
            float width = _remove ? (totalWidth - gap) / 2 : totalWidth;
            Box(RectOf(_mainAction), center - totalWidth / 2, y, width, ActionHeight);
            Label(_mainAction).fontSize = (compact ? 15 : 18) * _boardScale;
            if (!_remove) return;
            Box(RectOf(_remove), center + gap / 2, y, width, ActionHeight);
            Label(_remove).fontSize = Label(_mainAction).fontSize;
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
                float topX = _tubeRight.rectTransform.anchoredPosition.x + 9;
                Box(_top.rectTransform, topX, topY, _width - topX - 4, 22);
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
            int id = state.CardIndex(action);
            if (wrong)
            {
                _tiles[id].sprite = _retryTile;
                return;
            }

            var button = ActionControl(action);
            button.transform.localScale = Vector3.one * (1f - .07f * Mathf.Sin(Mathf.Min(1, progress * 4) * Mathf.PI));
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
            Vector2 point = _queue ? QueuePath(source, target, add, progress) : StackPath(source, target, progress);
            _ghost.gameObject.SetActive(true);
            PlaceCard(_ghost, _ghostNumber, point, value);
            ShowCallout(call, progress, target.x);
        }

        private Vector2 StackPath(Vector2 source, Vector2 target, float travel)
        {
            Vector2 outside = new Vector2(source.x, _tubeY - _tile * .6f);
            Vector2 inside = new Vector2(target.x, outside.y);
            return travel < .24f ? Ease(source, outside, travel / .24f) :
                travel < .68f ? Ease(outside, inside, (travel - .24f) / .44f) :
                Ease(inside, target, (travel - .68f) / .32f);
        }

        private void ShowCallout(string text, float progress, float cardX)
        {
            _callout.gameObject.SetActive(true);
            _callout.text = text;
            _callout.alpha = Mathf.Min(Mathf.InverseLerp(0, .16f, progress),
                1 - Mathf.InverseLerp(.75f, 1, progress));
            if (_queue)
            {
                _trayLabel.gameObject.SetActive(false);
                float width = Mathf.Min(220 * _boardScale, _width - 16);
                float height = 28 * _boardScale;
                var label = _trayLabel.rectTransform;
                float labelCenter = -label.anchoredPosition.y + label.rect.height / 2;
                Box(_callout.rectTransform, Mathf.Clamp(cardX - width / 2, 8, _width - width - 8),
                    labelCenter - height / 2, width, height);
            }
            else
            {
                float width = 162 * _boardScale, height = 34 * _boardScale;
                Box(_callout.rectTransform, Mathf.Min(_tubeX - width / 2, _width - width - 8),
                    _tubeY - height - 7 - 10 * progress, width, height);
            }
        }

        private void ClearMotion()
        {
            _ghost.gameObject.SetActive(false);
            _callout.gameObject.SetActive(false);
            _mainAction.transform.localScale = Vector3.one;
            _trayLabel.gameObject.SetActive(true);
            if (_remove) _remove.transform.localScale = Vector3.one;
        }

        private UnityEngine.UI.Button ActionControl(CollectionOperation action) => action == _lesson ? _mainAction : _remove;

        private Vector2 ActionPoint(CollectionOperation action)
        {
            var rect = RectOf(ActionControl(action));
            return new Vector2(rect.anchoredPosition.x + rect.rect.width / 2, -rect.anchoredPosition.y + rect.rect.height / 2);
        }

        internal void DemoHand(CollectionOperation action, CollectionOperation? previous, float approach, float tapTime)
        {
            Vector2 target = ActionPoint(action);
            float room = -_footer.anchoredPosition.y - target.y - 3;
            float height = Mathf.Min(_width <= 650 || _height <= 500 ? 52 : 65, room / .93f);
            var restOffset = new Vector2(18, Mathf.Clamp(room - height * .93f, 0, 22));
            Vector2 tip = tapTime < 0
                ? Ease(ActionPoint(previous ?? action) + restOffset, target, approach)
                : Ease(target, target + restOffset, Mathf.InverseLerp(.30f, .55f, tapTime));

            float press = Mathf.InverseLerp(0, .28f, tapTime);
            height *= 1 - .14f * Mathf.Sin(press * Mathf.PI);
            float width = height * 56 / 65;
            _demoHand.gameObject.SetActive(true);
            Box(_demoHand.rectTransform, tip.x - width * .38f, tip.y - height * .07f, width, height);

            bool ripple = tapTime >= 0 && tapTime < .32f;
            _demoRipple.gameObject.SetActive(ripple);
            if (!ripple) return;
            float progress = tapTime / .32f;
            float diameter = Mathf.Lerp(24, 52, progress);
            _demoRipple.color = new Color(1, 1, 1, 1 - progress);
            Box(_demoRipple.rectTransform, target.x - diameter / 2, target.y - diameter / 2, diameter, diameter);
        }

        internal void HideDemoHand()
        {
            _demoHand.gameObject.SetActive(false);
            _demoRipple.gameObject.SetActive(false);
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

        private Vector2 Tray(int index) => _queue ? new Vector2(QueueX(index), _railY - _tile / 2) :
            new Vector2(_railX + (index % 4 - 1.5f) * _trayPitch,
            _railY - _tile / 2 - index / 4 * _pitch);

        private Vector2 Tube(int index) => _queue ? new Vector2(QueueX(index), _queueCenterY) :
            new Vector2(_tubeX, _tubeBottom - 12 - _tile / 2 - index * _pitch);

        private static Vector2 Ease(Vector2 from, Vector2 to, float t) =>
            Vector2.Lerp(from, to, Mathf.SmoothStep(0, 1, t));

        private void PlaceCard(UnityEngine.UI.Image card, TextMeshProUGUI label, Vector2 center, int value)
        {
            Box(card.rectTransform, center.x - _tile / 2, center.y - _tile / 2, _tile, _tile);
            label.fontSize = Mathf.Clamp(_tile * .43f, 11 * _boardScale, 31 * _boardScale);
            label.SetText("{0}", value);
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Clock(int seconds)
        {
            _clock.text = $"Còn lại  <b><size=130%>{seconds / 60:00}:{seconds % 60:00}</size></b>";
            _clock.color = seconds <= 30 ? TimeWarning : Ink;
        }

        internal void RenderLevelMarks(int level)
        {
            for (int i = 0; i < _levelMarks.Length; i++)
                _levelMarks[i].sprite = i <= level ? _levelOn : _levelOff;
        }

        internal void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            SetStageInput();
        }
        internal void SoundLabel(bool enabled) => Label(_sound).text = enabled ? "Âm thanh bật" : "Âm thanh tắt";

        internal void DemoControls(int cursor, int total, int operations, bool playing, bool finished, bool waveDone, string speed)
        {
            _steps.text = DemoStepTotal(operations);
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
            var stats = _lesson switch
            {
                CollectionOperation.Peek => new[] { ("Đã PEEK", state.Reads.ToString()),
                    ("Đã POP", state.Removed.ToString()), ("Lần thử sai", state.Mistakes.ToString()) },
                CollectionOperation.PeekFront => new[] { ("Đã PEEK", state.Reads.ToString()),
                    ("Lần thử sai", state.Mistakes.ToString()) },
                _ => new[] { ($"Số thẻ đã {OperationName(_lesson)}", $"{state.Steps}/{state.Size}") }
            };
            if (stars == 0)
                _result.Show("Hết giờ!", elapsed, 0, false, note: "Thử lại để hoàn thành trong thời gian quy định.",
                    statistics: stats);
            else
                _result.Show("Hoàn thành " + OperationName(_lesson) + "!", elapsed, stars, harder,
                    $"{state.Score} điểm", statistics: stats);
            SetStageInput();
        }

        internal void HideResult()
        {
            _result.Hide();
            SetStageInput();
        }

        private void SetStageInput() =>
            _stageInput.interactable = _stageInput.blocksRaycasts = !SettingsOpen && !_result.IsOpen;

        internal void Sync(string text) => _result.Sync = text;
    }
}

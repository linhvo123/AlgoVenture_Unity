using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionLessonView
    {
        internal static readonly Color32 Ink = new Color32(34, 28, 54, 255);
        internal static readonly Color32 OperationCalloutColor = new Color32(255, 226, 106, 255);
        private static readonly Color32 TimeWarning = new Color32(92, 18, 38, 255);
        private static readonly Color32 TubeFill = new Color32(218, 210, 255, 80);
        private readonly BubbleLessonView _ui;
        internal int? VisibleTimeScore => _ui.VisibleTimeScore;
        private readonly Canvas _canvas;
        private readonly CollectionOperation _lesson;
        private readonly bool _queue;
        private readonly RectTransform _backdrop, _footer, _settings;
        private readonly LessonResultView _result;
        private readonly CanvasGroup _stageInput;
        internal void SetTitle(string title) => _title.text = title;

        private readonly TextMeshProUGUI _title, _notice, _clock, _top, _bottom, _trayLabel, _callout;
        private readonly TextMeshProUGUI _steps, _complexity, _position;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _mainAction, _previous, _play, _next, _speed;
        private readonly UnityEngine.UI.Button _remove;
        private readonly UnityEngine.UI.Image _rail;
        private readonly StackTube _stackTube;
        private readonly UnityEngine.UI.Image _track, _fill, _ghost, _nextIcon;
        private readonly UnityEngine.UI.Image _demoHand, _demoRipple;
        private readonly UnityEngine.UI.Image[] _levelMarks = new UnityEngine.UI.Image[1];
        private readonly UnityEngine.UI.Image[] _tiles = new UnityEngine.UI.Image[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly TextMeshProUGUI _ghostNumber;
        private readonly Sprite _normal, _active, _correct, _retryTile;
        private float _tile, _pitch, _trayPitch, _railX, _railY, _tubeX, _tubeY, _tubeBottom;
        private float _stackPassageX, _stackTrayRowPitch;
        private float _width, _height, _boardScale;
        private int _size;

        private float ActionHeight => 56 * _boardScale;
        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal float CanvasScale => _canvas.scaleFactor;

        internal CollectionLessonView(RectTransform root, ApplicationServices services, CollectionOperation lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action<CollectionOperation> act, Action<int> step, Action playback, Action speed,
            Action back, Action retry, Action harder)
        {
            _lesson = lesson;
            _queue = CollectionExercise.IsQueue(lesson);
            _canvas = root.GetComponentInParent<Canvas>().rootCanvas;
            string topic = _queue ? "Queue" : "Stack";
            _ui = new BubbleLessonView(root, heading, body, services.Audio, topic);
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
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => ShowSettings(true));
            _restart = _ui.HeaderButton("Restart round", "icon-replay", retry);
            _notice = _ui.Text(stage, "Lesson instruction", "", 16);
            _clock = _ui.Text(stage, "Remaining time", "", 16);
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                var mark = Rect(stage, $"Chặng {i + 1}").gameObject.AddComponent<UnityEngine.UI.Image>();
                mark.sprite = _ui.Sprite("fill");
                mark.raycastTarget = false;
                _levelMarks[i] = mark;
            }
            if (_queue)
            {
                _queueTube = Rect(stage, "Queue tube").gameObject.AddComponent<QueueTubeGraphic>();
                _queueTube.raycastTarget = false;
            }
            else _stackTube = new StackTube(stage);
            _rail = Block(stage, "Tray rail", Ink);
            _trayLabel = _ui.Text(stage, "Tray label", CollectionExercise.IsAddition(lesson) ? "Khay thẻ" : "Khay nhận", 15, true);
            _top = _ui.Text(stage, _queue ? "Front label" : "Top label", "", 14, true);
            _bottom = _ui.Text(stage, _queue ? "Rear label" : "Bottom label", _queue ? "" : "Bottom", 14, true);
            _mainAction = ActionButton(stage, name, () => act(lesson));
            if (CollectionExercise.IsPeek(lesson))
            {
                var removal = _queue ? CollectionOperation.Dequeue : CollectionOperation.Pop;
                _remove = ActionButton(stage, OperationName(removal), () => act(removal));
                Label(_mainAction).text = "Xem (Peek)";
                Label(_remove).text = _queue ? "Lấy ra (Dequeue)" : "Lấy ra (Pop)";
            }
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = _ui.Art(stage, topic + " card " + i, "tile");
                _numbers[i] = CardNumber(_tiles[i]);
            }
            _ghost = _ui.Art(stage, "Moving card", "tile");
            _ghostNumber = CardNumber(_ghost);
            _callout = CreateOperationCallout(_ui);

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

            _settings = _ui.CreateSettings(services, () => ShowSettings(false));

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

        internal static UnityEngine.UI.Image Block(Transform parent, string name, Color color)
        {
            var image = Rect(parent, name).gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal sealed class StackTube
        {
            private readonly RectTransform _fill, _left, _right, _base, _leftLip, _rightLip;
            internal float RightWallX => _right.anchoredPosition.x;

            internal StackTube(Transform parent)
            {
                _fill = Block(parent, "Tube fill", TubeFill).rectTransform;
                _left = Block(parent, "Tube left wall", Ink).rectTransform;
                _right = Block(parent, "Tube right wall", Ink).rectTransform;
                _base = Block(parent, "Tube base", Ink).rectTransform;
                _leftLip = Block(parent, "Tube left lip", Ink).rectTransform;
                _rightLip = Block(parent, "Tube right lip", Ink).rectTransform;
            }

            internal void Layout(Rect bounds, float stroke, float lip)
            {
                Box(_fill, bounds.x, bounds.y, bounds.width, bounds.height);
                Box(_left, bounds.x, bounds.y, stroke, bounds.height);
                Box(_right, bounds.xMax - stroke, bounds.y, stroke, bounds.height);
                Box(_base, bounds.x, bounds.yMax - stroke, bounds.width, stroke);
                Box(_leftLip, bounds.x - lip, bounds.y, stroke + 2 * lip, stroke);
                Box(_rightLip, bounds.xMax - stroke - lip, bounds.y, stroke + 2 * lip, stroke);
            }
        }

        internal void Layout(Vector2 available, int count, bool demo)
        {
            if (available.x <= 0 || available.y <= 0) return;
            _size = count;
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            // Undo the reference Canvas scale so the web-sized controls stay the same size at larger resolutions.
            float scale = _ui.FitWebStage(available, CanvasScale);
            _width = _ui.Stage.rect.width;
            _height = _ui.Stage.rect.height;
            bool narrow = touch ? _width < 480 : available.x * CanvasScale <= 650;
            bool shortScreen = _height <= 500;
            _result.Layout();
            bool compact = narrow || shortScreen;
            foreach (var mark in _levelMarks) mark.gameObject.SetActive(!demo);
            _clock.gameObject.SetActive(!demo);
            _footer.gameObject.SetActive(demo);
            if (_remove)
            {
                var colors = _mainAction.colors;
                colors.disabledColor = demo ? Color.white : UnityEngine.UI.ColorBlock.defaultColorBlock.disabledColor;
                _mainAction.colors = colors;
                _remove.colors = colors;
            }
            float boardTop;
            float boardBottom = _height - 22;
            if (demo)
            {
                float noticeY = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
                float noticeWidth = Mathf.Min(_width - 24, 680);
                float noticeHeight = _width <= 440 ? 58 : 44;
                boardTop = _ui.LayoutLessonCopy(_notice, (_width - noticeWidth) / 2, noticeY, noticeWidth, noticeHeight) + 2;
                _ui.LayoutDemoFooter(_footer, _steps, _complexity, _position, _track, _previous, _play, _next, _speed);
                boardBottom = -_footer.anchoredPosition.y - 8;
            }
            else
            {
                HideDemoHand();
                boardTop = _ui.LayoutChallengeHeader(available, CanvasScale, _title, _back, _restart, _gear,
                    _levelMarks, _clock, _notice, touchControls: true).InstructionBottom + 2;
                if (touch) boardBottom -= 48;
            }

            // Enlarge the play area independently of the header and demo controls.
            _boardScale = Mathf.Lerp(1.12f, 1.30f, Mathf.InverseLerp(450, 720, Mathf.Min(_height, _width * 1.5f)));
            _trayLabel.fontSize = 15 * _boardScale;
            _callout.fontSizeMax = _queue ? (compact ? 20 : 24) : (compact ? 23 : 27);
            if (_queue) LayoutQueue(demo, narrow, shortScreen, boardTop, boardBottom);
            else LayoutStack(demo, narrow, shortScreen, boardTop, boardBottom);
            if (touch && !demo)
                LayoutActions(_width / 2, _height - 64, Mathf.Min(_width - 24, 240), Mathf.Min(_width - 24, 420), 52, false);
        }

        private void LayoutStack(bool demo, bool narrow, bool shortScreen, float boardTop, float boardBottom)
        {
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            float tubeGap = shortScreen ? 5 : narrow ? 8 : 10;
            float trayGap = shortScreen ? 6 : narrow ? 8 : 14;
            float tubePadding = shortScreen ? 24 : narrow ? 25 : 31;
            float tubeSidePadding = shortScreen ? 24 : narrow ? 22 : 34;
            float trayPadding = narrow ? 20 : 36;
            const float lanePadding = 8;
            float endLabelRoom = narrow ? 40 : 48;
            float cardLimit = touch && !demo && _height > 460 ? 62 : shortScreen ? (_size == 4 ? 40 : 35) :
                narrow ? Mathf.Clamp(_width * .11f, 28, 62) : _size == 4 ? 78 : 64;
            if (touch && narrow)
            {
                trayPadding = 12;
                tubeSidePadding = 12;
                endLabelRoom = 30;
            }
            float widthLimit = (_width - 16 - (3 * trayGap + trayPadding + lanePadding + tubeSidePadding + endLabelRoom)) / 6;
            // Leave room above the tube for the traveling card and below it for the Bottom label.
            const float bottomLabelRoom = 27;
            float heightLimit = (boardBottom - boardTop - tubePadding - (_size - 1) * tubeGap - bottomLabelRoom) / (_size + 1.1f);
            int extraTrayRows = (_size - 1) / 4;
            float trayLimit = (boardBottom - boardTop - ActionHeight - 32 - extraTrayRows * 2 * trayGap) / (2 + 2 * extraTrayRows);
            _tile = Mathf.Max(1, Mathf.Min(cardLimit * _boardScale, widthLimit, heightLimit, trayLimit));
            _pitch = _tile + tubeGap;
            _trayPitch = _tile + trayGap;
            _stackTrayRowPitch = 2 * _trayPitch;
            float tubeHeight = _size * _tile + (_size - 1) * tubeGap + tubePadding;
            float tubeWidth = _tile + tubeSidePadding;
            float railWidth = 4 * _tile + 3 * trayGap + trayPadding;
            float laneGap = _tile + lanePadding;
            float left = (_width - (railWidth + laneGap + tubeWidth + endLabelRoom)) / 2;
            _railX = left + railWidth / 2;
            _stackPassageX = left + railWidth + laneGap / 2;
            _tubeX = left + railWidth + laneGap + tubeWidth / 2;
            float desiredCenter = _height / 2 + (demo ? (shortScreen ? -34 : -42) : (_remove ? 46 : 31) - (narrow ? 10 : 0));
            _tubeY = Mathf.Clamp(desiredCenter - tubeHeight / 2, boardTop + _tile * 1.1f, boardBottom - tubeHeight - bottomLabelRoom);
            _tubeBottom = _tubeY + tubeHeight;
            float wallX = _tubeX - tubeWidth / 2;
            float stroke = 3 * _boardScale;
            float lip = 4 * _boardScale;
            _stackTube.Layout(new Rect(wallX, _tubeY, tubeWidth, tubeHeight), stroke, lip);
            Box(_bottom.rectTransform, _tubeX - 40, _tubeBottom + 4, 80, 22);
            _bottom.fontSize = _top.fontSize = (narrow || shortScreen ? 11 : 13) * _boardScale;
            _top.alignment = TextAlignmentOptions.Left;
            _top.textWrappingMode = TextWrappingModes.NoWrap;
            _top.enableAutoSizing = true;
            _top.fontSizeMin = 8;
            _top.fontSizeMax = _bottom.fontSize;

            float rowHeight = _tile + extraTrayRows * _stackTrayRowPitch;
            _railY = Mathf.Clamp(_tubeY + tubeHeight / 2, boardTop + rowHeight + _tile + 4,
                boardBottom - ActionHeight - 28);
            Box(_rail.rectTransform, _railX - railWidth / 2, _railY + 4, railWidth, stroke);
            Box(_trayLabel.rectTransform, _railX - 80, _railY + 7, 160, 18);
            float actionY = _railY + 28;
            LayoutActions(_railX, actionY, (narrow || shortScreen ? 140 : 180) * _boardScale, railWidth,
                touch && demo ? Mathf.Min(ActionHeight, 48) : ActionHeight, narrow || shortScreen);
        }

        private void LayoutActions(float center, float y, float singleWidth, float pairWidth, float height, bool compact)
        {
            bool mobileDemo = UnityEngine.Device.Application.isMobilePlatform && _footer.gameObject.activeSelf;
            if (mobileDemo) height = Mathf.Max(48, height);
            float gap = 12 * _boardScale;
            float availableWidth = 2 * (Mathf.Min(center, _width - center) - 8);
            float totalWidth = Mathf.Min(_remove ? pairWidth : singleWidth, availableWidth);
            float width = _remove ? (totalWidth - gap) / 2 : totalWidth;
            Box(RectOf(_mainAction), center - totalWidth / 2, y, width, height);
            Label(_mainAction).fontSize = UnityEngine.Device.Application.isMobilePlatform ? 17 : (compact ? 15 : 18) * _boardScale;
            if (mobileDemo || _remove)
            {
                Label(_mainAction).enableAutoSizing = true;
                Label(_mainAction).fontSizeMin = 12;
                Label(_mainAction).fontSizeMax = Label(_mainAction).fontSize;
                Label(_mainAction).textWrappingMode = TextWrappingModes.NoWrap;
            }
            if (!_remove) return;
            Box(RectOf(_remove), center + gap / 2, y, width, height);
            Label(_remove).fontSize = Label(_mainAction).fontSize;
            Label(_remove).enableAutoSizing = true;
            Label(_remove).fontSizeMin = 12;
            Label(_remove).fontSizeMax = Label(_mainAction).fontSizeMax;
            Label(_remove).textWrappingMode = TextWrappingModes.NoWrap;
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
                bool inside = state.ContainsCard(id);
                bool hidden = CollectionExercise.IsPeek(_lesson) && inside && !(state.EndWasRead && id == state.ReadIndex);
                PlaceCard(tile, _numbers[id], inside ? Tube(id) : Tray(trayIndex), hidden ? (int?)null : deck[id]);
            }
            int visibleCount = state.Count - (removing ? 1 : 0);
            if (_queue) QueueEnds(visibleCount, state.FirstIndex + (removing ? 1 : 0), state.LastIndex);
            else
            {
                _top.text = visibleCount == 0 ? "Top ∅" : "Top";
                float topY = visibleCount == 0 ? _tubeY - 7 : Tube(visibleCount - 1).y - 10;
                float topX = _stackTube.RightWallX + 3 * _boardScale + 2;
                Box(_top.rectTransform, topX, topY, _width - topX - 4, 22);
            }
            _mainAction.gameObject.SetActive(!state.Finished);
            _mainAction.interactable = enabled && !state.EndWasRead;
            if (_remove)
            {
                _remove.gameObject.SetActive(!state.Finished);
                _remove.interactable = enabled && state.EndWasRead;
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
                Vector2 center = Tube(id);
                var tile = _tiles[id];
                var rect = tile.rectTransform;
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2(center.x, -center.y);
                float flip = Mathf.Clamp01(progress * 2);
                rect.localScale = new Vector3(Mathf.Lerp(.06f, 1, Mathf.Abs(2 * flip - 1)), 1, 1);
                if (flip >= .5f)
                {
                    tile.sprite = _active;
                    _numbers[id].SetText("{0}", value);
                }
                ShowCallout(flip >= .5f ? call + " → " + value : call, progress, center.x);
                return;
            }

            bool add = CollectionExercise.IsAddition(action);
            Vector2 source = add ? Tray(id) : Tube(id);
            Vector2 target = add ? Tube(id) : Tray(state.Removed);
            Vector2 point = _queue ? QueuePath(source, target, add, progress) : StackPath(source, target, add, progress);
            _ghost.gameObject.SetActive(true);
            PlaceCard(_ghost, _ghostNumber, point, value);
            ShowCallout(call, progress, target.x);
        }

        private Vector2 StackPath(Vector2 source, Vector2 target, bool add, float travel)
        {
            Vector2 tray = add ? source : target, tube = add ? target : source;
            float aboveRow = tray.y - _tile - 3;
            float aboveTube = _tubeY - _tile * .6f;
            float leg = (add ? travel : 1 - travel) * 5;
            var aboveTray = new Vector2(tray.x, aboveRow);
            var besideTray = new Vector2(_stackPassageX, aboveRow);
            var topOfPassage = new Vector2(_stackPassageX, aboveTube);
            var mouth = new Vector2(tube.x, aboveTube);
            return leg < 1 ? Ease(tray, aboveTray, leg) : leg < 2 ? Ease(aboveTray, besideTray, leg - 1) :
                leg < 3 ? Ease(besideTray, topOfPassage, leg - 2) : leg < 4 ? Ease(topOfPassage, mouth, leg - 3) : Ease(mouth, tube, leg - 4);
        }

        internal static TextMeshProUGUI CreateOperationCallout(BubbleLessonView ui)
        {
            var label = ui.Text(ui.Stage, "Operation feedback", "", 24, true);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 13;
            label.color = OperationCalloutColor;
            label.outlineColor = new Color32(32, 35, 38, 255);
            label.fontMaterial.EnableKeyword("OUTLINE_ON");
            label.outlineWidth = .36f;
            return label;
        }

        internal static float OperationCalloutAlpha(float progress) =>
            Mathf.Min(Mathf.InverseLerp(0, .16f, progress), 1 - Mathf.InverseLerp(.75f, 1, progress));

        private void ShowCallout(string text, float progress, float cardX)
        {
            _callout.gameObject.SetActive(true);
            _callout.text = text;
            _callout.alpha = OperationCalloutAlpha(progress);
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
            if (_queue && _remove && _height < 450 && UnityEngine.Device.Application.isMobilePlatform &&
                ActionControl(action) != _remove)
                room = Mathf.Min(room, -RectOf(_remove).anchoredPosition.y - target.y - 3);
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
            }
        }

        private Vector2 Tray(int index) => _queue ? new Vector2(QueueX(index), _railY - _tile / 2) :
            new Vector2(_railX + (index % 4 - 1.5f) * _trayPitch,
            _railY - _tile / 2 - index / 4 * _stackTrayRowPitch);

        private Vector2 Tube(int index) => _queue ? new Vector2(QueueX(index), _queueCenterY) :
            new Vector2(_tubeX, _tubeBottom - 12 - _tile / 2 - index * _pitch);

        private static Vector2 Ease(Vector2 from, Vector2 to, float t) =>
            Vector2.Lerp(from, to, Mathf.SmoothStep(0, 1, t));

        private void PlaceCard(UnityEngine.UI.Image card, TextMeshProUGUI label, Vector2 center, int? value)
        {
            Box(card.rectTransform, center.x - _tile / 2, center.y - _tile / 2, _tile, _tile);
            label.fontSize = Mathf.Clamp(_tile * .45f, 9, 44);
            if (value.HasValue) label.SetText("{0}", value.Value);
            else label.text = "?";
        }

        internal void Notice(string text) => _notice.text = text;
        internal void Clock(int seconds, float limit)
        {
            _ui.UpdateChallengeClock(_clock, seconds, limit);
            _clock.color = seconds <= 30 ? TimeWarning : Ink;
        }

        internal void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            SetStageInput();
        }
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
                    ("Đã DEQUEUE", state.Removed.ToString()), ("Lần thử sai", state.Mistakes.ToString()) },
                _ => new[] { ($"Số thẻ đã {OperationName(_lesson)}", $"{state.Steps}/{state.Size}"),
                    LessonResultView.MistakeStat(state.Mistakes) }
            };
            if (stars == 0)
                _result.Show("Hết giờ!", elapsed, 0, false, note: "Thử lại để hoàn thành trong thời gian quy định.",
                    statistics: stats);
            else
            {
                _result.SetChallenge();
                _result.Show("Hoàn thành " + OperationName(_lesson) + "!", elapsed, stars, harder,
                    $"{state.Score} điểm", statistics: stats);
            }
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

using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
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

        private readonly TextMeshProUGUI _title, _notice, _clock, _top, _bottom, _callout;
        private readonly TextMeshProUGUI _steps, _complexity, _position;
        private readonly UnityEngine.UI.Button _back, _restart, _gear, _mainAction, _previous, _play, _next, _speed;
        private readonly UnityEngine.UI.Button _remove;
        private readonly UnityEngine.UI.Button[] _queueChoices;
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
        private int _stackTrayColumns;
        private const float StackTopLabelHeight = 26;
        private float _width, _height, _boardScale;
        private int _size;

        // Keep the stack compact vertically while making each value wide enough to read.
        internal const float StackCardAspect = .78f;
        private float CardHeight => _queue ? _tile : _tile * StackCardAspect;
        private float ActionHeight => 52 * _boardScale;
        internal bool SettingsOpen => _settings.gameObject.activeSelf;
        internal bool ConfirmationOpen => _ui.ConfirmationOpen;
        internal float CanvasScale => _canvas.scaleFactor;
        internal bool QueueCardChallenge { get; set; }
        internal int? SelectedCard { get; set; }

        internal CollectionLessonView(RectTransform root, ApplicationServices services, CollectionOperation lesson, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action<CollectionOperation> act, Action<int> step, Action playback, Action speed,
            Action back, Action retry, Action harder, Action<int> selectQueueCard = null)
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
            if (lesson == CollectionOperation.Dequeue && selectQueueCard != null)
                _queueChoices = new UnityEngine.UI.Button[_tiles.Length];
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = _ui.Art(stage, topic + " card " + i, "tile");
                _numbers[i] = CardNumber(_tiles[i]);
                if (_queueChoices != null)
                {
                    int card = i;
                    var choice = _tiles[i].gameObject.AddComponent<UnityEngine.UI.Button>();
                    choice.targetGraphic = _tiles[i];
                    choice.transition = UnityEngine.UI.Selectable.Transition.None;
                    choice.onClick.AddListener(() => selectQueueCard(card));
                    _queueChoices[i] = choice;
                }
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
            _ui.FitWebStage(available, CanvasScale);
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

            float scaleFactor = Mathf.InverseLerp(450, 720, Mathf.Min(_height, _width * 1.5f));
            _boardScale = _queue ? Mathf.Lerp(1.20f, 1.48f, scaleFactor) : Mathf.Lerp(1f, 1.12f, scaleFactor);
            _callout.fontSizeMax = _queue ? (compact ? 20 : 24) : (compact ? 23 : 27);
            if (_queue) LayoutQueue(demo, narrow, shortScreen, boardTop, boardBottom);
            else LayoutStack(demo, narrow, shortScreen, boardTop, boardBottom);
            if (touch && !demo)
                LayoutActions(_width / 2, _height - 64, Mathf.Min(_width - 24, _queue ? 240 : 212),
                    Mathf.Min(_width - 24, 420), 52, false);
        }

        private void LayoutStack(bool demo, bool narrow, bool shortScreen, float boardTop, float boardBottom)
        {
            bool fixedActions = UnityEngine.Device.Application.isMobilePlatform && !demo;
            bool compact = narrow || shortScreen;
            int trayColumns = narrow && !shortScreen ? (_size > 6 ? 3 : 2) : 4;
            _stackTrayColumns = Mathf.Min(_size, trayColumns);
            int extraTrayRows = (_size - 1) / _stackTrayColumns;
            float tubeGap = compact ? 4 : 6;
            float trayGap = compact ? 8 : 12;
            float tubePadding = compact ? 22 : 24;
            float tubeSidePadding = compact ? 18 : 24;
            float trayPadding = compact ? 14 : 24;
            const float lanePadding = 8;
            float endLabelRoom = fixedActions && narrow ? 46 : narrow ? 76 : 96;
            float cardLimit = shortScreen ? 58 : narrow ? 62 : 82;
            float trayGaps = (_stackTrayColumns - 1) * trayGap;
            float widthLimit = (_width - 16 - trayGaps - trayPadding - lanePadding - tubeSidePadding - endLabelRoom)
                / (_stackTrayColumns + 2);

            const float bottomLabelRoom = 34;
            const float actionOffset = 40;
            float actionHeight = fixedActions ? 0 : ActionHeight;
            float boardHeight = boardBottom - boardTop;
            float heightLimit = (boardHeight - tubePadding - (_size - 1) * tubeGap - bottomLabelRoom)
                / (StackCardAspect * (_size + 1.1f));
            float trayLimit = (boardHeight - actionOffset - actionHeight - 4 - extraTrayRows * 2 * trayGap)
                / (StackCardAspect * (2 + 2 * extraTrayRows));
            _tile = Mathf.Max(1, Mathf.Min(cardLimit, widthLimit, heightLimit, trayLimit));
            _pitch = CardHeight + tubeGap;
            _trayPitch = _tile + trayGap;
            _stackTrayRowPitch = 2 * (CardHeight + trayGap);

            float tubeHeight = _size * CardHeight + (_size - 1) * tubeGap + tubePadding;
            float tubeWidth = _tile + tubeSidePadding;
            float railWidth = _stackTrayColumns * _tile + trayGaps + trayPadding;
            float laneGap = _tile + lanePadding;
            float left = (_width - (railWidth + laneGap + tubeWidth + endLabelRoom)) / 2;
            _railX = left + railWidth / 2;
            _stackPassageX = left + railWidth + laneGap / 2;
            _tubeX = left + railWidth + laneGap + tubeWidth / 2;
            float desiredCenter = (boardTop + boardBottom) / 2;
            _tubeY = Mathf.Clamp(desiredCenter - tubeHeight / 2, boardTop + 1.1f * CardHeight,
                boardBottom - tubeHeight - bottomLabelRoom);
            _tubeBottom = _tubeY + tubeHeight;
            float stroke = compact ? 2.5f : 3;
            float lip = compact ? 4 : 5;
            _stackTube.Layout(new Rect(_tubeX - tubeWidth / 2, _tubeY, tubeWidth, tubeHeight), stroke, lip);

            float bottomLabelWidth = Mathf.Max(100, tubeWidth);
            Box(_bottom.rectTransform, _tubeX - bottomLabelWidth / 2, _tubeBottom + 6, bottomLabelWidth, 24);
            _bottom.fontSize = compact ? 16 : 18;
            _bottom.textWrappingMode = TextWrappingModes.NoWrap;
            _top.fontSize = fixedActions && narrow ? 15 : compact ? 17 : 20;
            _top.alignment = TextAlignmentOptions.Left;
            _top.textWrappingMode = TextWrappingModes.NoWrap;

            float rowHeight = CardHeight + extraTrayRows * _stackTrayRowPitch;
            _railY = Mathf.Clamp(_tubeY + tubeHeight / 2 + CardHeight / 2, boardTop + rowHeight + CardHeight + 4,
                boardBottom - actionOffset - actionHeight);
            Box(_rail.rectTransform, _railX - railWidth / 2, _railY + 4, railWidth, stroke);
            if (!fixedActions)
                LayoutActions(_railX, _railY + actionOffset, compact ? 144 : 168,
                    Mathf.Max(railWidth, 152), ActionHeight, compact);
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
            float labelScale = _queue && _footer.gameObject.activeSelf ? 1 : _boardScale;
            Label(_mainAction).fontSize = UnityEngine.Device.Application.isMobilePlatform ? 17 : (compact ? 15 : 18) * labelScale;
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
            bool chooseCard = _queueChoices != null && QueueCardChallenge;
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
                if (_queueChoices != null)
                    _tiles[id].raycastTarget = _queueChoices[id].interactable = chooseCard && enabled && inside;
                bool hidden = CollectionExercise.IsPeek(_lesson) && inside && !(state.EndWasRead && id == state.ReadIndex);
                PlaceCard(tile, _numbers[id], inside ? Tube(id) : Tray(trayIndex), hidden ? (int?)null : deck[id]);
            }
            int visibleCount = state.Count - (removing ? 1 : 0);
            if (_queue) QueueEnds(visibleCount, state.FirstIndex + (removing ? 1 : 0), state.LastIndex);
            else
            {
                _top.text = visibleCount == 0 ? "Top ∅" : "Top";
                float topCenter = visibleCount == 0 ? _tubeY + 2 : Tube(visibleCount - 1).y;
                float topX = _stackTube.RightWallX + 10;
                Box(_top.rectTransform, topX, topCenter - StackTopLabelHeight / 2, _width - topX - 8, StackTopLabelHeight);
            }
            _mainAction.gameObject.SetActive(!state.Finished);
            _mainAction.interactable = enabled && !state.EndWasRead && !chooseCard;
            if (_queueChoices != null)
                Label(_mainAction).text = chooseCard
                    ? (GameLanguage.IsEnglish ? "Choose the front card" : "Chọn thẻ đầu hàng đợi")
                    : OperationName(_lesson);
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
                _tiles[SelectedCard ?? id].sprite = _retryTile;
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
                ShowCallout(flip >= .5f ? call + " → " + value : call, progress, false);
                return;
            }

            bool add = CollectionExercise.IsAddition(action);
            Vector2 source = add ? Tray(id) : Tube(id);
            Vector2 target = add ? Tube(id) : Tray(state.Removed);
            Vector2 point = _queue ? QueuePath(source, target, add, progress) : StackPath(source, target, add, progress);
            _ghost.gameObject.SetActive(true);
            PlaceCard(_ghost, _ghostNumber, point, value);
            ShowCallout(call, progress, add);
        }

        private Vector2 StackPath(Vector2 source, Vector2 target, bool add, float travel)
        {
            Vector2 tray = add ? source : target, tube = add ? target : source;
            float aboveRow = tray.y - CardHeight - 3;
            float aboveTube = _tubeY - CardHeight * .6f;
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

        internal static float QueueFeedbackSpace(float stageWidth) => Mathf.Min(160, stageWidth * .24f);
        internal const float QueueFeedbackRow = 34;
        internal static bool UsesQueueFeedbackRow(float stageWidth, bool demo) =>
            !demo && stageWidth < 540 && UnityEngine.Device.Application.isMobilePlatform;

        internal static void PlaceOperationCallout(TextMeshProUGUI label, Rect tube, float stageWidth,
            bool queue, bool rear, float progress, bool feedbackAbove)
        {
            const float inset = 6, height = 30;
            if (queue)
            {
                float room = rear ? stageWidth - tube.xMax : tube.xMin;
                float drift = 5 + 14 * progress;
                if (feedbackAbove)
                {
                    // Reserve a line above Front/Rear so the text can drift sideways on a narrow screen.
                    const float maxDrift = 19;
                    float edge = rear ? tube.xMax : tube.xMin;
                    float calloutWidth = Mathf.Min(176, stageWidth - 2 * (inset + maxDrift));
                    float start = Mathf.Clamp(edge - calloutWidth / 2, inset + maxDrift,
                        stageWidth - calloutWidth - inset - maxDrift);
                    float calloutLeft = start + (rear ? drift : -drift);
                    label.alignment = TextAlignmentOptions.Center;
                    Box(label.rectTransform, calloutLeft, tube.yMin - 33 - height, calloutWidth, height);
                    return;
                }
                float width = Mathf.Min(140, Mathf.Max(1, room - inset - 19));
                float x = rear ? tube.xMax + drift : tube.xMin - drift - width;
                label.alignment = rear ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
                Box(label.rectTransform, x, tube.center.y - height / 2, width, height);
                return;
            }

            float stackWidth = Mathf.Min(176, stageWidth - 2 * inset);
            float left = Mathf.Clamp(tube.center.x - stackWidth / 2, inset, stageWidth - stackWidth - inset);
            Box(label.rectTransform, left, Mathf.Max(0, tube.y - height - 5 - 13 * progress), stackWidth, height);
        }

        private void ShowCallout(string text, float progress, bool rear)
        {
            _callout.gameObject.SetActive(true);
            _callout.text = text;
            _callout.alpha = OperationCalloutAlpha(progress);
            float tubeHeight = _queue ? _queueTube.rectTransform.rect.height : 0;
            var bounds = _queue
                ? new Rect(_tubeX - _queueTubeWidth / 2, _queueCenterY - tubeHeight / 2, _queueTubeWidth, tubeHeight)
                : new Rect(_tubeX, _tubeY, 0, 0);
            bool feedbackAbove = _queue && UsesQueueFeedbackRow(_width, _footer.gameObject.activeSelf);
            PlaceOperationCallout(_callout, bounds, _width, _queue, rear, progress, feedbackAbove);
        }

        private void ClearMotion()
        {
            _ghost.gameObject.SetActive(false);
            _callout.gameObject.SetActive(false);
            _mainAction.transform.localScale = Vector3.one;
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

        internal void PointAtCollectionEnd(bool rear)
        {
            var label = rear && _bottom.gameObject.activeSelf ? _bottom : _top;
            var target = label.rectTransform;
            float height = _width <= 650 || _height <= 500 ? 40 : 52;
            float x = target.anchoredPosition.x + target.rect.width / 2;
            float y = -target.anchoredPosition.y + target.rect.height / 2;
            _demoRipple.gameObject.SetActive(false);
            _demoHand.gameObject.SetActive(true);
            Box(_demoHand.rectTransform, Mathf.Clamp(x + 4, 0, _width - height), y, height * 56 / 65, height);
        }

        internal const int DemoIntroCount = 4;

        internal static string DemoIntroduction(bool queue, int step) => (queue, step) switch
        {
            (false, 0) => "Stack giống chồng đĩa, với Top ở đỉnh và Bottom ở đáy.",
            (false, 1) => "PUSH đặt thẻ mới lên Top. Thẻ vừa thêm trở thành Top mới.",
            (false, 2) => "POP lấy thẻ ở Top. Thẻ vào sau ra trước (LIFO).",
            (false, _) => "PEEK đọc thẻ ở Top. Thẻ vẫn nằm trong Stack.",
            (true, 0) => "Queue giống hàng chờ, với Front ở đầu và Rear ở cuối.",
            (true, 1) => "ENQUEUE thêm thẻ ở Rear. Thẻ mới đứng sau các thẻ đang chờ.",
            (true, 2) => "DEQUEUE lấy thẻ ở Front. Thẻ vào trước ra trước (FIFO).",
            (true, _) => "PEEK đọc thẻ ở Front. Thẻ vẫn nằm trong Queue."
        };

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

        private Vector2 Tray(int index)
        {
            if (_queue) return new Vector2(QueueX(index), _railY - _tile / 2);
            int row = index / _stackTrayColumns;
            int columns = Mathf.Min(_stackTrayColumns, _size - row * _stackTrayColumns);
            float column = index % _stackTrayColumns - (columns - 1) / 2f;
            return new Vector2(_railX + column * _trayPitch, _railY - CardHeight / 2 - row * _stackTrayRowPitch);
        }

        private Vector2 Tube(int index) => _queue ? new Vector2(QueueX(index), _queueCenterY) :
            new Vector2(_tubeX, _tubeBottom - 12 - CardHeight / 2 - index * _pitch);

        private static Vector2 Ease(Vector2 from, Vector2 to, float t) =>
            Vector2.Lerp(from, to, Mathf.SmoothStep(0, 1, t));

        private void PlaceCard(UnityEngine.UI.Image card, TextMeshProUGUI label, Vector2 center, int? value)
        {
            Box(card.rectTransform, center.x - _tile / 2, center.y - CardHeight / 2, _tile, CardHeight);
            label.fontSize = Mathf.Clamp(CardHeight * .58f, 10, 58);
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
            Label(_play).text = finished && waveDone ? _ui.DemoChallengeLabel(TryLessonLabel) : playing ? "Tạm dừng" : cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _play.interactable = !finished || waveDone;
            _previous.interactable = cursor > 0;
            _nextIcon.sprite = _ui.Sprite(cursor == total ? "icon-replay" : "icon-next");
            Label(_speed).text = speed;
        }

        internal void ShowResult(CollectionExercise state, float elapsed, int stars, bool harder)
        {
            if (stars > 0) _result.SetChallenge();
            string title = stars > 0 ? "Hoàn thành " + OperationName(_lesson) + "!" : "Hết giờ!";
            _result.Show(title, elapsed, stars, stars > 0 && harder, state.Mistakes);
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

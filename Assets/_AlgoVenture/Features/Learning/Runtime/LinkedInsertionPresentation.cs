using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedInsertionLesson
    {
        private static readonly Color32 Ink = new Color32(32, 35, 38, 255);
        private static readonly Color32 Rose = new Color32(198, 74, 101, 255);
        private static readonly string[] Tones = { "", "-connected", "-error" };

        private sealed class Card
        {
            public RectTransform Root;
            public Image Art;
            public TextMeshProUGUI Value;
            public CanvasGroup Group;
        }

        private sealed class Node
        {
            public Card Card;
            public Button Body, Input, Output, Bypass;
            public CanvasGroup Group;
        }

        private readonly Dictionary<int, Node> _nodes = new();
        private readonly Dictionary<int, Card> _bank = new();
        private readonly Dictionary<int, Button> _supplies = new();
        private readonly Dictionary<int, Vector2> _positions = new(), _drawn = new();
        private readonly Button[] _gaps = new Button[8];
        private readonly Image[] _levels = new Image[3];
        private readonly Sprite[,] _skins = new Sprite[2, 3];
        private readonly Sprite[] _nullSkins = new Sprite[3];
        private Sprite _socket, _gap, _levelOn, _levelOff, _openHand, _closedHand;
        private RectTransform _board, _cards, _ports, _footer, _settings;
        private Button _back, _replay, _gear, _prev, _play, _next, _speedButton;
        private Button _head, _headInput, _null;
        private Image _nullArt, _hand, _track, _fill;
        private Card _ghost;
        private LinkedConstructionWire _links, _heldWire;
        private TextMeshProUGUI _title, _clock, _caption, _operations, _complexity, _position, _headLabel, _tailLabel, _newLabel;
        private Canvas _canvas;
        private Vector2 _size, _boardOrigin;
        private float _canvasScale, _width, _height, _boardScale, _boardWidth, _boardHeight;
        private bool _portrait, _boardMoving;

        private static Sprite SpriteFor(string name) => Resources.Load<Sprite>("LinkedInsertion/" + name);

        private static Image Picture(Transform parent, string name, Sprite sprite)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private TextMeshProUGUI Text(Transform parent, string name, string value, float size, bool bold = false)
        {
            var label = _ui.Text(parent, name, value, size, bold);
            label.color = Color.black;
            return label;
        }

        private Button Hit(Transform parent, string name, Action click, Func<PointerEventData, bool> begin = null)
        {
            var hit = Picture(parent, name, null);
            hit.color = Color.clear;
            hit.raycastTarget = true;
            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => click());
            if (begin != null)
            {
                var drag = hit.gameObject.AddComponent<LinkedInsertionDrag>();
                drag.Begin = begin;
                drag.Move = MoveDrag;
                drag.End = EndDrag;
            }
            return button;
        }

        private Button Socket(Transform parent, string name, Action click, Func<PointerEventData, bool> begin)
        {
            var button = Hit(parent, name, click, begin);
            Picture(button.transform, "Chấm tím", _socket);
            return button;
        }

        private LinkedConstructionWire Wires(string name, bool cable = true)
        {
            var wire = Rect(_board, name).gameObject.AddComponent<LinkedConstructionWire>();
            Stretch(wire.rectTransform);
            wire.raycastTarget = false;
            wire.CableStyle = cable;
            return wire;
        }

        private Card CreateCard(Transform parent, string name)
        {
            var root = Rect(parent, name);
            var art = Picture(root, "Khối nút", _skins[0, 0]);
            Stretch(art.rectTransform);
            var label = Text(root, "Data", "", 40, true);
            label.fontStyle = FontStyles.Bold;
            return new Card { Root = root, Art = art, Value = label };
        }

        private void Build(ApplicationServices services, Action back, Sprite happy, Sprite encouraging)
        {
            var stage = _ui.Stage;
            _canvas = stage.GetComponentInParent<Canvas>().rootCanvas;
            _title = Text(stage, "Tiêu đề", TitleFor(_lessonId), 28, true);
            _title.fontStyle = FontStyles.Bold;
            _title.characterSpacing = -7;
            _back = _ui.Action(stage, "Quay lại", null, "icon-back", back);
            _replay = _ui.Action(stage, "Chơi lại chặng", null, "icon-replay", () => Begin(Stage, _demo));
            _gear = _ui.Action(stage, "Cài đặt", null, "icon-settings", () => Settings(true));
            _clock = Text(stage, "Đồng hồ", "", 15);
            _caption = Text(stage, "Hướng dẫn", "", 19);
            _caption.fontWeight = FontWeight.SemiBold;
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            for (int i = 0; i < _levels.Length; i++) _levels[i] = Picture(stage, $"Chặng {i + 1}", _levelOff);

            for (int i = 0; i < Tones.Length; i++)
            {
                _skins[0, i] = SpriteFor("node-casual" + Tones[i]);
                _skins[1, i] = SpriteFor("node-casual-vertical" + Tones[i]);
                _nullSkins[i] = SpriteFor("null" + Tones[i]);
            }
            _socket = SpriteFor("socket");
            _gap = SpriteFor("gap");
            _openHand = Resources.Load<Sprite>("Search/tap-hand");
            _closedHand = SpriteFor("grab");

            _board = Rect(stage, "Danh sách liên kết");
            _links = Wires("Mũi tên next");
            _cards = Rect(_board, "Các nút");
            Stretch(_cards);
            _ports = Rect(_board, "Các điểm nối");
            Stretch(_ports);
            _heldWire = Wires("Dây đang kéo");
            _heldWire.StrokeColor = LinkedConstructionWire.HeldCable;
            if (IsReversal) BuildReversal();
            else if (!IsDeletion)
            {
                var slots = Rect(_board, "Các khe chèn");
                Stretch(slots);
                for (int i = 0; i < _gaps.Length; i++)
                {
                    int slot = i;
                    _gaps[i] = Hit(slots, $"Chèn vào vị trí {slot}", () =>
                    {
                        if (_pick == Pick.Node) Place(_selection, slot, BankPoint(_selection));
                    });
                    Picture(_gaps[i].transform, "Khe chèn", _gap);
                }
                _newLabel = Text(stage, "Nhãn nút mới", "Nút mới", 13, true);
            }
            if (!IsReversal)
            {
                _head = Socket(_ports, "Nối HEAD", () => Select(Pick.Link, LinkedInsertion.HeadSource),
                    data => BeginDrag(data, Pick.Link, LinkedInsertion.HeadSource));
                _headInput = Socket(_ports, "Điểm nối HEAD tạm", TapHeadSocket,
                    data => BeginDrag(data, Pick.Link, LinkedInsertion.HeadSource));
                _headLabel = Text(_ports, "HEAD", "HEAD", 17, true);
                _tailLabel = Text(_ports, "TAIL", "TAIL", 17, true);
                _null = Hit(_ports, "Nối tới NULL", () => TapTarget(null));
                _nullArt = Picture(_null.transform, "Thẻ NULL", _nullSkins[0]);
                Stretch(_nullArt.rectTransform);
                Stretch(Text(_null.transform, "NULL", "NULL", 21, true).rectTransform);

                _ghost = CreateCard(_board, "Nút đang kéo");
                Picture(_ghost.Root, "Chấm tím", _socket);
            }
            _hand = Picture(_board, "Tay demo", _openHand);
            if (IsDeletion) BuildDeletion();

            _footer = Rect(stage, "Điều khiển demo");
            _operations = Text(_footer, "Tổng số bước", "", 14);
            _operations.alignment = TextAlignmentOptions.MidlineLeft;
            _complexity = Text(_footer, "Độ phức tạp", IsReversal ? "Độ phức tạp: <b>O(n)</b>" : "Độ phức tạp: <b>O(1)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.MidlineRight;
            _position = Text(_footer, "Khung demo", "", 14, true);
            _position.alignment = TextAlignmentOptions.MidlineLeft;
            _prev = _ui.Action(_footer, "Bước trước", null, "icon-previous", () => Step(-1));
            _play = _ui.Action(_footer, "Phát demo", "Bắt đầu", "icon-play", TogglePlayback);
            _next = _ui.Action(_footer, "Bước tiếp", null, "icon-next", () => { if (DemoDone) Begin(Stage, true); else if (_step < DemoCount - 1) Step(1); });
            _speedButton = _ui.Action(_footer, "Tốc độ", "1x", null, () => { _speed = (_speed + 1) % Speeds.Length; Render(); });
            Label(_speedButton).textWrappingMode = TextWrappingModes.NoWrap;
            _track = _ui.Art(_footer, "Thanh tiến trình", "track", true);
            _fill = _ui.Art(_footer, "Đã xem", "fill", true);

            _settings = _ui.CreateSettings(services, () => Settings(false));
            _result = new LessonResultView(_ui, happy, encouraging, () => Begin(Stage), NextStage, back, "Màn tăng độ khó");
        }

        private void EnsureNodes()
        {
            foreach (int value in _round.Slots) EnsureNode(value);
            foreach (int value in _round.Supply)
            {
                EnsureNode(value);
                if (_bank.ContainsKey(value)) continue;
                var card = CreateCard(_ui.Stage, $"Nguồn {value}");
                card.Group = card.Root.gameObject.AddComponent<CanvasGroup>();
                Picture(card.Root, "Chấm tím", _socket);
                var button = Hit(card.Root, $"Nút mới {value}", () => Select(Pick.Node, value),
                    data => BeginDrag(data, Pick.Node, value));
                Stretch(RectOf(button));
                _bank.Add(value, card);
                _supplies.Add(value, button);
            }
        }

        private void EnsureNode(int value)
        {
            if (_nodes.ContainsKey(value)) return;
            var card = CreateCard(_cards, $"Khối {value}");
            var group = card.Root.gameObject.AddComponent<CanvasGroup>();
            var body = Hit(card.Root, $"Nút {value}", () => TapNode(value),
                IsDeletion ? data => BeginDrag(data, Pick.Node, value) : null);
            Stretch(RectOf(body));
            var node = new Node
            {
                Card = card, Group = group, Body = body,
                Input = Socket(_ports, $"Điểm nối vào nút {value}", () => TapTarget(value, Incoming(value)),
                    data => BeginDrag(data, Pick.Link, Incoming(value))),
                Output = Socket(_ports, $"Nối next của {value}", () => Select(Pick.Link, value),
                    data => BeginDrag(data, Pick.Link, value)),
                Bypass = Socket(_ports, $"Điểm nối riêng từ {value}", () => TapBypassSocket(value),
                    data => BeginDrag(data, Pick.Link, value))
            };
            if (IsDeletion) PreviewDeletionLink(node.Output, value);
            _nodes.Add(value, node);
        }

        private void Layout()
        {
            _size = ((RectTransform)transform).rect.size;
            _canvasScale = _canvas.scaleFactor;
            if (_size.x <= 0 || _size.y <= 0 || _canvasScale <= 0) return;
            _portrait = _size.x / _size.y < .92f;
            _width = _portrait ? Mathf.Clamp(_size.x * _canvasScale, 320, 500) : Mathf.Clamp(_size.x * _canvasScale, 660, 1440);
            float scale = Mathf.Min(_size.x / _width, _size.y / (_portrait ? 510 : 420));
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            if (touch)
            {
                scale = TouchStageScale(_canvasScale);
                _width = _size.x / scale;
            }
            _height = _size.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            float margin = _portrait ? 12 : 24, button = _portrait ? 44 : 50, gap = _portrait ? 8 : 12;
            Box(RectOf(_back), margin, 12, button, button);
            Box(RectOf(_gear), _width - margin - button, 12, button, button);
            Box(RectOf(_replay), _width - margin - button * 2 - gap, 12, button, button);
            foreach (var header in new[] { _back, _gear, _replay })
                Center((RectTransform)header.transform.Find("Icon"), 0, 2, _portrait ? 24 : 27, _portrait ? 24 : 27);
            float left = margin + button + gap;
            _title.fontSize = _portrait ? 17.5f : 28;
            Box(_title.rectTransform, left, 11, _width - 2 * left - button - gap, button + 2);
            float levelTop = _portrait ? 73 : 81;
            for (int i = 0; i < _levels.Length; i++) Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, levelTop, 44, 12);
            Box(_clock.rectTransform, 0, levelTop + 14, _width, 28);
            _caption.fontSize = _portrait ? (_demo ? 15.5f : IsReversal ? 13 : 14) : 19;
            if (IsReversal)
            {
                _caption.enableAutoSizing = true;
                _caption.fontSizeMin = _portrait ? 10.5f : 13;
                _caption.fontSizeMax = _caption.fontSize;
            }
            float captionTop = _demo ? (_portrait ? 66 : 76) : IsReversal && _portrait ? _height - 35 : levelTop + 36;
            Box(_caption.rectTransform, 12, captionTop,
                _width - 24, _demo ? (_portrait ? 65 : 56) : _portrait ? 32 : 42);
            if (touch)
            {
                if (_demo) _ui.LayoutWebDemoHeader(_title, _back, _replay, _gear, touchControls: true);
                else if (!IsDeletion && !(IsReversal && _portrait))
                    _ui.LayoutTouchChallengeHeader(_title, _back, _replay, _gear, _levels, _clock, _caption);
                else
                {
                    var captionPosition = _caption.rectTransform.anchoredPosition;
                    var captionSize = _caption.rectTransform.sizeDelta;
                    _ui.LayoutTouchChallengeHeader(_title, _back, _replay, _gear, _levels, _clock, _caption);
                    _caption.rectTransform.anchoredPosition = captionPosition;
                    _caption.rectTransform.sizeDelta = captionSize;
                }
                if (_demo) _ui.LayoutTouchDemoFooter(_footer, _operations, _complexity, _position, _track, _prev, _play, _next, _speedButton);
            }
            else LayoutFooter();
            _result.Layout();
            _positions.Clear();
            _boardScale = 0;
            _clockSeconds = -1;
            Render();
        }

        private void LayoutFooter()
        {
            float width = Mathf.Min(500, _width - 32);
            Box(_footer, (_width - width) / 2, _height - (_portrait ? 156 : CompactDeletionDemo ? 132 : 169), width, 150);
            _operations.fontSize = _complexity.fontSize = _portrait ? 11 : 14;
            float summary = _portrait ? 6 : CompactDeletionDemo ? 0 : -10;
            if (IsReversal) summary += _portrait ? 10 : 18;
            Box(_operations.rectTransform, 0, summary, width / 2, 24);
            Box(_complexity.rectTransform, width / 2, summary, width / 2, 24);
            const float arrow = 44;
            float row = _portrait ? 49 : CompactDeletionDemo ? 32 : 45;
            Box(RectOf(_prev), 0, row + 3, arrow, arrow);
            Box(RectOf(_play), arrow + 8, row, width - 2 * (arrow + 8), 48);
            Box(RectOf(_next), width - arrow, row + 3, arrow, arrow);
            Label(_play).fontSize = 16;
            _position.fontSize = _portrait ? 13 : 14;
            float timeline = CompactDeletionDemo ? 87 : 104;
            Box(_position.rectTransform, 0, timeline + 2, 52, 34);
            Box(_track.rectTransform, 52, timeline + 14, width - 106, 12);
            Box(RectOf(_speedButton), width - 44, timeline, 44, 39);
        }

        private void Render()
        {
            if (_width <= 0) return;
            _clock.gameObject.SetActive(!_demo);
            _replay.gameObject.SetActive(!_demo);
            _footer.gameObject.SetActive(_demo);
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i < Stage ? _levelOn : _levelOff;
            }
            _caption.text = _demo ? (IsReversal ? ReversalDemoCaption() : Frame.Note) : ChallengeObjective();
            _caption.color = Ink;
            _caption.gameObject.SetActive(_demo || !IsDeletion);

            if (_demo)
            {
                _operations.text = $"Tổng số bước: <b>{(IsReversal ? ShownReversalFrame.Steps : Frame.Operations)} bước</b>";
                _position.text = $"{_step + 1} / {DemoCount}";
                _prev.interactable = _step > 0;
                Label(_play).text = DemoDone ? "Tự mình thử" : _playing ? "Tạm dừng" : _step == 0 ? "Bắt đầu" : "Tiếp tục";
                var icon = _play.transform.Find("Icon").GetComponent<Image>();
                icon.sprite = _ui.Sprite(_playing ? "icon-pause" : "icon-play");
                CenterButtonContent(_play, icon, 18);
                _next.transform.Find("Icon").GetComponent<Image>().sprite = _ui.Sprite(DemoDone ? "icon-replay" : "icon-next");
                Label(_speedButton).text = _speed == 1 ? "1.5x" : Speeds[_speed] + "x";
                RenderDemoProgress(_track, _fill, (float)_step / (DemoCount - 1));
            }
            else RenderClock();
            RenderBoard(0);
        }

        private string ChallengeObjective()
        {
            if (IsDeletion) return "";
            if (IsReversal) return "Đảo ngược toàn bộ danh sách.";
            string nodes = string.Join(", ", _round.Supply);
            return _round.Supply.Count == 1 ? $"Chèn nút {nodes} và nối lại danh sách."
                : $"Chèn các nút {nodes} và nối lại danh sách.";
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(_timeLimit - _elapsed);
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _clock.fontSize = _portrait ? 13 : 15;
            _clock.text = $"Còn lại  <b><size={(_portrait ? 18 : 21)}>{seconds / 60:00}:{seconds % 60:00}</size></b>";
        }
    }
}

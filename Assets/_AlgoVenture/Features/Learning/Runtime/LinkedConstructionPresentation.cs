using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedConstructionLesson
    {
        private sealed class Target
        {
            public LinkedConcept Concept;
            public int Index;
            public Button Button;
            public TMP_Text Label;
            public Image Placeholder;
        }

        private sealed class Node
        {
            public Image Art, Highlight, Dot;
            public CanvasGroup Visibility;
            public Target Whole, Data, Next;
            public Vector2 Position;
        }

        private readonly List<Target> _targets = new();
        private readonly Node[] _nodes = new Node[6];
        private readonly Button[] _tags = new Button[5];
        private readonly Image[] _attachments = new Image[5];
        private readonly Image[] _levels = new Image[3];
        private readonly Target[] _markers = new Target[3];
        private Sprite _pair, _verticalPair, _tag, _levelOn, _levelOff;
        private Material _correctHighlight;
        private Button _back, _replay, _gear, _prev, _play, _next, _speedButton;
        private TMP_Text _title, _clock, _caption, _dragText, _demoRemovalLabel;
        private TextMeshProUGUI _position, _complexity;
        private RectTransform _board, _footer, _settings;
        private Image _dragBadge, _hand, _track, _fill;
        private LinkedConstructionWire _wires;
        private Vector2 _size, _nullPosition, _headPosition;
        private float _width, _height, _nodeWidth, _nodeHeight;
        private bool _portrait;

        private static Sprite SpriteFor(string name) => Resources.Load<Sprite>("LinkedConstruction/" + name);

        private Image ImageFor(Transform parent, string name, Sprite sprite)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private Target AddTarget(Transform parent, LinkedConcept concept, int index, string text = null)
        {
            bool plaque = concept is not (LinkedConcept.Data or LinkedConcept.Next);
            string id = concept + ":" + index;
            var button = plaque ? _ui.Action(parent, id, text ?? "", null, () => {})
                : ImageFor(parent, id, null).gameObject.AddComponent<Button>();
            var image = button.GetComponent<Image>();
            button.targetGraphic = image;
            image.raycastTarget = true;
            button.transition = Selectable.Transition.None;
            if (!plaque) image.color = Color.clear;
            var target = new Target { Concept = concept, Index = index, Button = button };
            target.Label = plaque ? Label(button) : null;
            if (concept is LinkedConcept.Node or LinkedConcept.Head or LinkedConcept.Tail or LinkedConcept.Null)
            {
                target.Label.textWrappingMode = TextWrappingModes.NoWrap;
                target.Label.enableAutoSizing = true;
                target.Label.fontSizeMin = 11;
                target.Label.fontSizeMax = 16;
            }
            if (concept is LinkedConcept.Head or LinkedConcept.Tail)
                target.Placeholder = ImageFor(button.transform, "Vị trí gắn thẻ", SpriteFor("marker"));
            button.onClick.AddListener(() => TapTarget(target));
            _targets.Add(target);
            return target;
        }

        private void Build(Action back, Sprite happy, Sprite encouraging)
        {
            var stage = _ui.Stage;
            _pair = SpriteFor("pair");
            _verticalPair = SpriteFor("pair-vertical");
            _correctHighlight = new Material(Resources.Load<Shader>("LinkedConstruction/CorrectHighlight"));
            _tag = SpriteFor("concept-tag");
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            _back = _ui.HeaderButton("Về bản đồ", "icon-back", back);
            _replay = _ui.HeaderButton("Chơi lại", "icon-replay", () => Begin(_round.Stage, _demo));
            _gear = _ui.HeaderButton("Cài đặt", "icon-settings", () => Settings(true));
            _title = _ui.Text(stage, "Title", "Linked List Construction", 32, true);
            _clock = _ui.Text(stage, "Thời gian còn lại", "", 16);
            _caption = _ui.Text(stage, "Hướng dẫn", "", 19);
            _caption.fontWeight = FontWeight.Regular;
            _board = Rect(stage, "Danh sách liên kết");
            Stretch(_board);
            _wires = Rect(_board, "Mũi tên liên kết").gameObject.AddComponent<LinkedConstructionWire>();
            _wires.raycastTarget = false;
            _wires.HighlightColor = LinkedConstructionWire.HeldCable;
            Stretch(_wires.rectTransform);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = ImageFor(stage, "Chặng " + (i + 1), _levelOff);
            for (int i = 0; i < _nodes.Length; i++)
            {
                var art = ImageFor(_board, "Nút " + (i + 1), _pair);
                var node = new Node { Art = art, Visibility = art.gameObject.AddComponent<CanvasGroup>() };
                node.Highlight = ImageFor(art.transform, "Node highlight", _pair);
                node.Highlight.type = Image.Type.Filled;
                Stretch(node.Highlight.rectTransform);
                node.Highlight.enabled = false;
                node.Data = AddTarget(art.transform, LinkedConcept.Data, i);
                node.Data.Label = _ui.Text(node.Data.Button.transform, "Data value", "", 37, true);
                Stretch(node.Data.Label.rectTransform);
                node.Next = AddTarget(art.transform, LinkedConcept.Next, i);
                node.Dot = ImageFor(node.Next.Button.transform, "Điểm next", SpriteFor("dot"));
                node.Whole = AddTarget(art.transform, LinkedConcept.Node, i, Names[(int)LinkedConcept.Node]);
                _nodes[i] = node;
            }
            _wires.transform.SetAsLastSibling();
            _markers[0] = AddTarget(_board, LinkedConcept.Head, 0, "HEAD");
            _markers[1] = AddTarget(_board, LinkedConcept.Tail, 0, "TAIL");
            _markers[2] = AddTarget(_board, LinkedConcept.Null, 0, "NULL");
            for (int i = 0; i < _tags.Length; i++)
            {
                LinkedConcept tag = (LinkedConcept)(i + 1);
                var button = _ui.Action(stage, "Thẻ " + Names[i + 1], Names[i + 1], null, () =>
                {
                    if (!Interactive || _round.Placement(tag) >= 0) return;
                    _selected = _selected == tag ? null : tag;
                    Render();
                });
                button.image.type = Image.Type.Simple;
                button.image.sprite = _tag;
                button.transition = Selectable.Transition.None;
                Label(button).fontSize = 12;
                Label(button).textWrappingMode = TextWrappingModes.NoWrap;
                var drag = button.gameObject.AddComponent<LinkedConstructionTagInput>();
                drag.Lesson = this;
                drag.Tag = tag;
                _tags[i] = button;
                _attachments[i] = ImageFor(_board, "Thẻ đã gắn " + Names[i + 1], _tag);
                Stretch(_ui.Text(_attachments[i].transform, "Label", Names[i + 1], 10, true).rectTransform);
            }

            _demoRemovalLabel = _ui.Text(_board, "Ghi chú nút đã tháo", "Nút 3 đã tháo", 15);
            _demoRemovalLabel.gameObject.SetActive(false);
            _hand = ImageFor(_board, "Tay hướng dẫn", Resources.Load<Sprite>("Search/tap-hand"));
            _hand.preserveAspect = true;
            _dragBadge = ImageFor(stage, "Thẻ đang kéo", _tag);
            _dragText = _ui.Text(_dragBadge.transform, "Label", "", 14, true);
            Stretch(_dragText.rectTransform);
            _footer = Rect(stage, "Điều khiển demo");
            _position = _ui.Text(_footer, "Tiến trình", "", 14, true);
            _complexity = _ui.Text(_footer, "Complexity", "Tìm nút O(n) · Đổi liên kết O(1)", 17);
            _prev = _ui.Action(_footer, "Bước trước", null, "icon-previous", () => Step(-1));
            _play = _ui.Action(_footer, "Phát demo", "", "icon-play", TogglePlayback);
            _next = _ui.Action(_footer, "Bước tiếp", null, "icon-next", () => { if (DemoDone) Begin(1, true); else Step(1); });
            _speedButton = _ui.Action(_footer, "Tốc độ", "", null, () => { _speed = (_speed + 1) % Speeds.Length; Render(); });
            _track = _ui.Art(_footer, "Thanh tiến trình", "track", true);
            _fill = _ui.Art(_footer, "Đã xem", "fill", true);

            _settings = _ui.CreateSettings(_services, () => Settings(false));
            _result = new LessonResultView(_ui, happy, encouraging, () => Begin(_round.Stage), NextStage, back, "Tăng độ khó");
        }

        private void Layout()
        {
            _size = ((RectTransform)transform).rect.size;
            if (_size.x <= 0 || _size.y <= 0) return;
            _portrait = _size.x / _size.y < .95f;
            _width = _portrait ? 390 : Mathf.Clamp(_size.x, 800, 1440);
            float scale = Mathf.Min(_size.x / _width, _size.y / (_portrait ? 620 : 460));
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            if (touch)
            {
                scale = TouchStageScale(GetComponentInParent<Canvas>().rootCanvas.scaleFactor);
                _width = _size.x / scale;
            }
            _height = _size.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;
            float header = !touch || _demo ? _ui.LayoutLessonHeader(_title, _back, _replay, _gear) : 0;
            float levelTop = Mathf.Max(header + 4, _portrait ? 73 : 87);
            for (int i = 0; i < 3; i++) Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, levelTop, 44, 12);
            Box(_clock.rectTransform, 0, levelTop + 13, _width, 27);
            float captionTop = _demo ? Mathf.Max(header + 4, levelTop + (_portrait ? 4 : -7)) : levelTop + 43;
            float captionBottom = _ui.LayoutLessonCopy(_caption, 12, captionTop, _width - 24, _demo ? 65 : 47);
            float tagWidth = _portrait ? 47 : 49;
            for (int i = 0; i < _tags.Length; i++)
                Box(RectOf(_tags[i]), (_width - 5 * tagWidth - 48) / 2 + i * (tagWidth + 12),
                    Mathf.Max(levelTop + 87, captionBottom + 4), tagWidth, tagWidth * 1.2f);
            if (_demo)
                _ui.LayoutDemoFooter(_footer, null, _complexity, _position, _track, _prev, _play, _next, _speedButton);
            else if (touch)
            {
                float bottom = _ui.LayoutTouchChallengeHeader(_title, _back, _replay, _gear, _levels, _clock, _caption);
                for (int i = 0; i < _tags.Length; i++)
                    Box(RectOf(_tags[i]), (_width - 5 * tagWidth - 48) / 2 + i * (tagWidth + 12),
                        bottom + 6, tagWidth, tagWidth * 1.2f);
            }
            _result.Layout();
            Render();
        }

        private void Render()
        {
            if (_width <= 0) return;
            _clock.gameObject.SetActive(!_demo);
            _footer.gameObject.SetActive(_demo);
            for (int i = 0; i < 3; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i < _round.Stage ? _levelOn : _levelOff;
            }
            _caption.text = _loadingChallenge ? "Đang tải lượt chơi…" : _demo ? DemoFrames[_step].Caption : _round.Explore
                ? $"Thu thập đủ thành phần của 1 linked list ({_round.Found}/6)"
                : _round.Stage == 3 ? "Theo mũi tên và kéo thẻ vào đúng thành phần." : "Kéo mỗi thẻ tới phần có cùng ý nghĩa trong hình.";
            _caption.color = Ink;

            if (_demo)
            {
                _position.text = $"{_step + 1}/{DemoFrames.Length}";
                _prev.interactable = _step > 0;
                Label(_play).text = DemoDone ? "Tự mình thử" : _auto ? "Tạm dừng" : _step == 0 ? "Bắt đầu" : "Tiếp tục";
                _play.transform.Find("Icon").GetComponent<Image>().sprite = _ui.Sprite(_auto ? "icon-pause" : "icon-play");
                CenterButtonContent(_play, _play.transform.Find("Icon").GetComponent<Image>(), DemoPlayIconSize);
                _next.transform.Find("Icon").GetComponent<Image>().sprite = _ui.Sprite(DemoDone ? "icon-replay" : "icon-next");
                Label(_speedButton).text = _speed == 1 ? "1.5x" : Speeds[_speed] + "x";
                RenderDemoProgress(_track, _fill, (float)_step / (DemoFrames.Length - 1));
            }
            else RenderClock();

            for (int i = 0; i < _tags.Length; i++)
            {
                var tag = (LinkedConcept)(i + 1);
                var button = _tags[i];
                button.gameObject.SetActive(!_demo && !_round.Explore && _round.Placement(tag) < 0);
                button.interactable = Interactive;
                button.image.color = _selected == tag ? new Color32(184, 255, 191, 255) : Color.white;
            }
            PositionBoard();
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _timeLimit, _round.Mistakes));
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _ui.UpdateChallengeClock(_clock, seconds, _timeLimit);
        }
    }
}

using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedTraversalLesson
    {
        private sealed class Node
        {
            public readonly Vector2[] Link = new Vector2[2], LitLink = new Vector2[2];
            public RectTransform Root, Motion;
            public Image Base, Face, Ring;
            public Button Button;
            public TextMeshProUGUI Value;
            public CanvasGroup Group;
        }

        private static readonly Color32 Ink = new Color32(32, 35, 38, 255);
        private static readonly string[] Tones = { "idle", "correct", "wrong" };
        private readonly Node[] _nodes = new Node[7];
        private readonly Image[] _levels = new Image[3];
        private readonly Sprite[] _bases = new Sprite[3];
        private readonly Sprite[,] _faces = new Sprite[2, 3];
        private RectTransform _board, _footer, _settings, _cursor;
        private LinkedConstructionWire _links;
        private Image _null, _hand, _ripple, _magnifier, _clickRing, _clickRays, _pulse, _track, _fill;
        private LinkedSearchPointer _searchPointer;
        private Sprite _levelOn, _levelOff, _nullIdle, _nullLit;
        private Button _back, _replay, _gear, _prev, _play, _next, _speedButton;
        private TextMeshProUGUI _title, _clock, _caption, _operations, _complexity, _position, _head, _tail, _nullLabel;
        private TextMeshProUGUI _demoTarget;
        private float _demoTargetTop;
        private Canvas _canvas;
        private Vector2 _size;
        private float _canvasScale, _width, _height;
        private bool _portrait;

        private static Sprite SpriteFor(string name) => Resources.Load<Sprite>("LinkedTraversal/" + name);

        private static Image ImageAt(Transform parent, string name, Sprite sprite)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        private TextMeshProUGUI Text(Transform parent, string name, string text, float size, bool bold = false)
        {
            var label = _ui.Text(parent, name, text, size, bold);
            label.color = Color.black;
            return label;
        }

        private void Build(ApplicationServices services, Action back, Sprite happy, Sprite encouraging)
        {
            var stage = _ui.Stage;
            _canvas = stage.GetComponentInParent<Canvas>().rootCanvas;
            _title = Text(stage, "Tiêu đề", TitleFor(_lessonId), 28, true);
            _title.fontStyle = FontStyles.Bold;
            _title.characterSpacing = -7;
            _back = _ui.HeaderButton("Quay lại", "icon-back", back);
            _replay = _ui.HeaderButton("Chơi lại chặng", "icon-replay", Replay);
            _gear = _ui.HeaderButton("Cài đặt", "icon-settings", () => Settings(true));
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            for (int i = 0; i < _levels.Length; i++) _levels[i] = ImageAt(stage, $"Chặng {i + 1}", _levelOff);
            _clock = Text(stage, "Đồng hồ", "", 15);
            _caption = Text(stage, "Hướng dẫn", "", 19);
            _caption.fontWeight = FontWeight.SemiBold;
            if (IsSearch) _demoTarget = Text(stage, "Số cần tìm", "", 17, true);

            _board = Rect(stage, "Danh sách");
            if (IsSearch)
            {
                _board.gameObject.AddComponent<Image>().color = Color.clear;
                _searchPointer = _board.gameObject.AddComponent<LinkedSearchPointer>();
            }
            _links = Rect(_board, "Mũi tên next").gameObject.AddComponent<LinkedConstructionWire>();
            Stretch(_links.rectTransform);
            _links.raycastTarget = false;
            _pulse = ImageAt(_board, "Tín hiệu next", SpriteFor("pulse"));

            for (int i = 0; i < Tones.Length; i++)
            {
                _bases[i] = SpriteFor("base-" + Tones[i]);
                _faces[0, i] = SpriteFor("face-" + Tones[i]);
                _faces[1, i] = SpriteFor("face-" + Tones[i] + "-vertical");
            }
            var ring = SpriteFor("node-ring");
            for (int i = 0; i < _nodes.Length; i++)
            {
                int index = i;
                var root = Rect(_board, "Nút " + (i + 1));
                var hit = root.gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                var button = root.gameObject.AddComponent<Button>();
                button.targetGraphic = hit;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => Visit(index));
                var motion = Rect(root, "Khối nút");
                Stretch(motion);
                var nodeBase = ImageAt(motion, "Đế", _bases[0]);
                Stretch(nodeBase.rectTransform);
                var face = ImageAt(motion, "Mặt", _faces[0, 0]);
                var value = Text(face.transform, "data", "?", 40, true);
                value.fontStyle = FontStyles.Bold;
                _nodes[i] = new Node
                {
                    Root = root, Motion = motion, Button = button, Base = nodeBase, Face = face, Value = value,
                    Ring = ImageAt(motion, "Viền đã duyệt", ring),
                    Group = IsSearch ? root.gameObject.AddComponent<CanvasGroup>() : null
                };
                Box(_nodes[i].Ring.rectTransform, -5, -5, 130, 114);
            }

            _head = Text(_board, "HEAD", "HEAD", 17, true);
            _tail = Text(_board, "TAIL", "TAIL", 17, true);
            _head.characterSpacing = _tail.characterSpacing = 5;
            _nullIdle = SpriteFor("null-idle");
            _nullLit = SpriteFor("null-lit");
            _null = ImageAt(_board, "Điểm cuối", _nullIdle);
            _nullLabel = Text(_board, "NULL", "NULL", 21, true);
            _cursor = ImageAt(_board, "Con trỏ current", SpriteFor("current")).rectTransform;
            Box(Text(_cursor, "current", "current", 19, true).rectTransform, 3, 0, 134, 38);
            if (IsSearch)
            {
                _magnifier = ImageAt(_board, "Kính lúp", Resources.Load<Sprite>("LinkedSearch/magnifier"));
                _clickRing = ImageAt(_board, "Vòng chạm kính lúp", Resources.Load<Sprite>("LinkedSearch/click-ring"));
                _clickRays = ImageAt(_board, "Tia chạm kính lúp", Resources.Load<Sprite>("LinkedSearch/click-rays"));
                BuildSearchIntro();
            }
            else
            {
                _ripple = ImageAt(_board, "Chạm nút", SpriteFor("tap-ring"));
                _hand = ImageAt(_board, "Tay minh họa", Resources.Load<Sprite>("Search/tap-hand"));
            }

            _footer = Rect(stage, "Điều khiển demo");
            _operations = Text(_footer, "Tổng số bước", "", 14);
            _operations.alignment = TextAlignmentOptions.MidlineLeft;
            _complexity = Text(_footer, "Độ phức tạp", "Độ phức tạp: <b>O(n)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.MidlineRight;
            _position = Text(_footer, "Khung demo", "", 14, true);
            _position.alignment = TextAlignmentOptions.MidlineLeft;
            _prev = _ui.Action(_footer, "Bước trước", null, "icon-previous", () => Step(-1));
            _play = _ui.Action(_footer, "Phát demo", "Bắt đầu", "icon-play", TogglePlayback);
            _next = _ui.Action(_footer, "Bước tiếp", null, "icon-next", () =>
            {
                if (!DemoDone) { Step(1); return; }
                Replay();
                Sound(_reset);
            });
            _speedButton = _ui.Action(_footer, "Tốc độ", "1x", null, () => { _speed = (_speed + 1) % Speeds.Length; Render(); });
            Label(_speedButton).textWrappingMode = TextWrappingModes.NoWrap;
            _track = _ui.Art(_footer, "Thanh tiến trình", "track", true);
            _fill = ImageAt(_footer, "Đã xem", SpriteFor("progress"));
            _fill.type = Image.Type.Sliced;
            _fill.pixelsPerUnitMultiplier = 12;

            _settings = _ui.CreateSettings(services, () => Settings(false));
            _result = new LessonResultView(_ui, happy, encouraging, Replay, NextStage, back, "Màn tăng độ khó");
        }

        private void Layout()
        {
            _size = ((RectTransform)transform).rect.size;
            _canvasScale = _canvas.scaleFactor;
            if (_size.x <= 0 || _size.y <= 0 || _canvasScale <= 0) return;
            _portrait = _size.x / _size.y < .92f;
            _width = _portrait ? Mathf.Clamp(_size.x * _canvasScale, 320, 500)
                : Mathf.Clamp(_size.x * _canvasScale, 660, 1440);
            float scale = Mathf.Min(_size.x / _width, _size.y / (_portrait ? 510 : 385));
            bool touch = UnityEngine.Device.Application.isMobilePlatform;
            if (touch)
            {
                scale = TouchStageScale(_canvasScale);
                _width = _size.x / scale;
            }
            _height = _size.y / scale;
            Center(_ui.Stage, 0, 0, _width, _height);
            _ui.Stage.localScale = Vector3.one * scale;

            float margin = _portrait ? 12 : 24;
            float header = !touch || _demo ? _ui.LayoutLessonHeader(_title, _back, _replay, _gear) : 0;
            float levelTop = _portrait ? 73 : 81;
            for (int i = 0; i < _levels.Length; i++) Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, levelTop, 44, 12);
            _clock.fontSize = _portrait ? 13 : 15;
            Box(_clock.rectTransform, 0, levelTop + 14, _width, 28);
            float captionTop = _demo ? Mathf.Max(header + 4, _portrait ? 68 : 76) : levelTop + 42;
            float captionBottom = _ui.LayoutLessonCopy(_caption, 12, captionTop, _width - 24, _demo && _portrait ? 70 : _demo ? 56 : 42);

            float touchHeader = 0;
            if (_demo)
                _ui.LayoutDemoFooter(_footer, _operations, _complexity, _position, _track, _prev, _play, _next, _speedButton);
            else if (touch)
                touchHeader = _ui.LayoutTouchChallengeHeader(_title, _back, _replay, _gear, _levels, _clock, _caption);

            int count = _round.Values.Count;
            float boardWidth = _portrait ? 360 : 240 + count * 210;
            float boardHeight = _portrait ? 174 + count * 154 : 330;
            float boardTop = Mathf.Max(captionBottom + 4, _demo ? (_portrait ? 148 : 140) : 132);
            float boardBottom = _demo ? -_footer.anchoredPosition.y - 6 : _height - (_portrait ? 24 : 20);
            if (touch)
            {
                boardTop = _demo ? captionBottom + 4 : touchHeader + 4;
            }
            if (_demo && IsSearch)
            {
                _demoTargetTop = captionBottom;
                boardTop = Mathf.Max(boardTop, _demoTargetTop + 30);
            }
            float boardScale = Mathf.Min(_portrait ? .555f : .975f, Mathf.Min((_width - 2 * margin - 16) / boardWidth,
                (boardBottom - boardTop) / boardHeight));
            Box(_board, (_width - boardWidth * boardScale) / 2,
                (boardTop + boardBottom - boardHeight * boardScale) / 2, boardWidth, boardHeight);
            _board.localScale = Vector3.one * boardScale;
            LayoutBoard();
            _result.Layout();
            Render();
        }

        private void Render()
        {
            if (_width <= 0) return;
            _clock.gameObject.SetActive(!_demo);
            _caption.color = Ink;
            _caption.text = _demo ? (DemoDone ? DemoComplexity.Text(_lessonId) : Frame.Note) : IsSearch
                ? "Duyệt từ HEAD rồi nhấn lại nút chứa số đã ghi nhớ."
                : "Duyệt từng nút từ HEAD đến hết danh sách.";
            _caption.gameObject.SetActive(_demo || !_timedOut);
            if (IsSearch) _searchPointer.SetAvailable(CanVisit);
            _footer.gameObject.SetActive(_demo);
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i < _round.Stage ? _levelOn : _levelOff;
            }


            if (_demo)
            {
                _operations.text = IsSearch
                    ? $"Đã so sánh: <b>{Frame.Operations / 2} nút</b>"
                    : $"Tổng số bước: <b>{Frame.Operations} bước</b>";
                _position.text = $"{_step + 1} / {_frames.Count}";
                _prev.interactable = _step > 0;
                Label(_play).text = DemoDone ? "Tự mình thử" : _playing ? "Tạm dừng" : _step == 0 ? "Bắt đầu" : "Tiếp tục";
                var icon = _play.transform.Find("Icon").GetComponent<Image>();
                icon.sprite = _ui.Sprite(_playing ? "icon-pause" : "icon-play");
                CenterButtonContent(_play, icon, DemoPlayIconSize);
                _next.transform.Find("Icon").GetComponent<Image>().sprite = _ui.Sprite(DemoDone ? "icon-replay" : "icon-next");
                Label(_speedButton).text = _speed == 1 ? "1.5x" : Speeds[_speed] + "x";
                RenderDemoProgress(_track, _fill, (float)_step / (_frames.Count - 1));
                if (_fill.gameObject.activeSelf)
                {
                    var track = _track.rectTransform;
                    Box(_fill.rectTransform, track.anchoredPosition.x + 2, -track.anchoredPosition.y + 2,
                        Mathf.Max(4, (track.rect.width - 4) * _step / (_frames.Count - 1)), track.rect.height - 4);
                }
            }
            else RenderClock();
            RenderBoard();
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

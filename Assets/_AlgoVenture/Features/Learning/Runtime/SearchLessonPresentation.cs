using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class SearchLesson
    {
        private static readonly Color32 Ink = new Color32(0, 0, 0, 255);
        private static readonly Color32 Red = new Color32(92, 18, 38, 255);
        private const int MaxCards = 11;
        private BubbleLessonView _view;
        private Sprite _happy, _encouraging, _covered, _face, _found, _missed, _badge, _badgeWrong, _levelOn, _levelOff;
        private RectTransform _board, _footer, _settings;
        private LessonResultView _result;
        private Button _mapBack, _gear, _restart, _previous, _play, _next, _speedButton, _sound;
        private TextMeshProUGUI _title, _clock, _objective, _message, _narration, _middle, _relation;
        private TextMeshProUGUI _stats, _complexity, _position;
        private Image _hand, _guide, _track, _fill, _ghost, _rememberBadge;
        private TextMeshProUGUI _ghostLabel;
        private readonly Image[] _levels = new Image[3];
        private readonly SearchCard[] _cards = new SearchCard[MaxCards];
        private readonly Button[] _bounds = new Button[2];
        private Vector2 _lastSize;
        private float _width, _height, _cardWidth, _cardHeight, _boundWidth, _boundHeight;
        private bool _compact;
        private float RememberHeight => _compact ? 33 : 46;

        private sealed class SearchCard
        {
            public RectTransform Root;
            public Button Button, Slot;
            public Image Art;
            public TextMeshProUGUI Value;
            public Image Check;
            public CanvasGroup Group;
            public Vector2 Position;
            public int FaceKey = -1;
            public string ShownValue;
            public float Flip;
        }

        private Sprite ArtSprite(string name) => Resources.Load<Sprite>("Search/" + name);

        private Image Art(Transform parent, string name, Sprite sprite, bool hit = false)
        {
            var image = Rect(parent, name).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = hit;
            return image;
        }

        private TextMeshProUGUI Text(Transform parent, string name, string content = "", float size = 16, bool bold = false)
        {
            var text = _view.Text(parent, name, content, size, bold);
            text.color = Ink;
            return text;
        }

        private void Build(string title)
        {
            var stage = _view.Stage;
            _covered = ArtSprite("card-back");
            _face = ArtSprite("card-face");
            _found = ArtSprite("card-found");
            _missed = ArtSprite("card-wrong");
            _badge = ArtSprite("bound");
            _badgeWrong = ArtSprite("bound-wrong");
            _levelOn = ArtSprite("level-on");
            _levelOff = ArtSprite("level-off");
            _title = Text(stage, "Title", title, 32, true);
            _mapBack = _view.Action(stage, "Về bản đồ", null, "icon-back", _back);
            _gear = _view.Action(stage, "Cài đặt", null, "icon-settings", ToggleSettings);
            _restart = _view.Action(stage, "Chơi lại", null, "icon-replay", () => StartChallenge(_level));
            _clock = Text(stage, "Thời gian còn lại");
            _objective = Text(stage, "Mục tiêu", "Hai vị trí giữa: chọn trái hoặc phải.");
            _message = Text(stage, "Phản hồi");
            _narration = Text(stage, "Lời dẫn", size: 20);
            for (int i = 0; i < _levels.Length; i++) _levels[i] = Art(stage, $"Chặng {i + 1}", _levelOff);

            _board = Rect(stage, "Bộ thẻ");
            Stretch(_board);
            Sprite drop = ArtSprite("drop-slot");
            Sprite check = ArtSprite("check");
            for (int i = 0; i < _cards.Length; i++)
            {
                int index = i;
                var root = Rect(_board, $"Thẻ {index + 1}");
                var card = new SearchCard { Root = root };
                card.Group = root.gameObject.AddComponent<CanvasGroup>();
                card.Art = Art(root, "Mặt thẻ", _covered, hit: true);
                card.Button = card.Art.gameObject.AddComponent<Button>();
                card.Button.transition = Selectable.Transition.None;
                card.Button.targetGraphic = card.Art;
                card.Button.onClick.AddListener(() => TapCard(index));
                Stretch(card.Art.rectTransform);
                card.Value = Text(card.Art.transform, "Số", size: 44, bold: true);
                Stretch(card.Value.rectTransform);
                card.Check = Art(card.Art.transform, "Đã tìm thấy", check);
                card.Check.color = Ink;
                var slot = Art(root, "Ô đặt biên", drop, hit: true);
                card.Slot = slot.gameObject.AddComponent<Button>();
                card.Slot.transition = Selectable.Transition.None;
                card.Slot.onClick.AddListener(() => { if (_bound.HasValue) MoveBoundary(_bound.Value, index); });
                _cards[i] = card;
            }
            if (!Linear)
            {
                for (int i = 0; i < _bounds.Length; i++)
                {
                    var bound = (SearchBound)i;
                    var art = Art(_board, BoundName(bound), _badge, hit: true);
                    var button = art.gameObject.AddComponent<Button>();
                    button.transition = Selectable.Transition.None;
                    button.targetGraphic = art;
                    button.onClick.AddListener(() => SelectBoundary(bound));
                    var label = Text(button.transform, "Label", BoundName(bound), 16, true);
                    Stretch(label.rectTransform);
                    var drag = button.gameObject.AddComponent<SearchBoundaryInput>();
                    drag.Initialize(this, bound);
                    _bounds[i] = button;
                }
            }
            _middle = Text(Art(_board, "Middle badge", _badge).transform, "Middle", "Middle", 16, true);
            Stretch(_middle.rectTransform);
            _middle.transform.parent.gameObject.SetActive(false);
            _relation = Text(_board, "So sánh", size: 24, bold: true);
            _guide = Art(_board, "Mũi tên hướng dẫn", ArtSprite("pointer"));
            _hand = Art(_board, "Tay hướng dẫn", ArtSprite("tap-hand"));
            _hand.preserveAspect = true;
            _rememberBadge = Art(_board, "Khung ghi nhớ", ArtSprite("remember-pill"));
            _rememberBadge.type = Image.Type.Sliced;
            var rememberLabel = Text(_rememberBadge.transform, "Ghi nhớ lá này", "Ghi nhớ lá này", 17, true);
            Stretch(rememberLabel.rectTransform);
            _ghost = Art(stage, "Biên đang kéo", _badge);
            _ghostLabel = Text(_ghost.transform, "Label", size: 16, bold: true);
            Stretch(_ghostLabel.rectTransform);
            HideGhost();
            BuildDemo();
            BuildModals();
        }

        private void BuildDemo()
        {
            _footer = Rect(_view.Stage, "Điều khiển demo");
            _stats = Text(_footer, "Tổng số bước");
            _stats.alignment = TextAlignmentOptions.MidlineLeft;
            _complexity = Text(_footer, "Độ phức tạp", Linear ? "Độ phức tạp: <b>O(n)</b>" : "Độ phức tạp: <b>O(log n)</b>");
            _complexity.alignment = TextAlignmentOptions.MidlineRight;
            _position = Text(_footer, "Tiến trình demo", size: 14, bold: true);
            _position.alignment = TextAlignmentOptions.MidlineLeft;
            _track = _view.Art(_footer, "Thanh tiến trình", "track", true);
            _fill = _view.Art(_footer, "Đã xem", "fill", true);
            _previous = _view.Action(_footer, "Bước trước", null, "icon-previous", () => StepDemo(-1));
            _play = _view.Action(_footer, "Phát demo", "", "icon-play", ToggleDemo);
            _next = _view.Action(_footer, "Bước tiếp", null, "icon-next", () => StepDemo(1));
            _speedButton = _view.Action(_footer, "Tốc độ demo", "", null, () =>
            {
                _speed = (_speed + 1) % Speeds.Length;
                RenderDemo();
            });
        }

        private RectTransform Modal(string name, out RectTransform overlay)
        {
            overlay = Rect(_view.Stage, name);
            Stretch(overlay);
            overlay.gameObject.AddComponent<Image>().color = new Color32(32, 35, 38, 145);
            overlay.gameObject.SetActive(false);
            return _view.Art(overlay, "Khung", "panel", true).rectTransform;
        }

        private void BuildModals()
        {
            var settingsPanel = Modal("Cài đặt trò chơi", out _settings);
            Center(settingsPanel, 0, 0, 300, 150);
            Box(Text(settingsPanel, "Cài đặt", "Cài đặt", 25, true).rectTransform, 20, 12, 214, 44);
            Box(RectOf(_view.Action(settingsPanel, "Đóng cài đặt", null, "icon-close", ToggleSettings)), 246, 12, 42, 42);
            _sound = _view.Action(settingsPanel, "Âm thanh", "", "icon-sound", ToggleSound);
            Box(RectOf(_sound), 20, 76, 260, 50);
            _view.AddLanguageSwitch(settingsPanel);
            CenterButtonContent(_sound, _sound.transform.Find("Icon").GetComponent<Image>(), 22);
            RenderSound();

            _result = new LessonResultView(_view, _happy, _encouraging,
                () => StartChallenge(_level), () => StartChallenge(_level + 1), _back);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            bool portrait = _lastSize.x / _lastSize.y < .95f;
            _width = portrait ? 390 : Mathf.Clamp(_lastSize.x, 740, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (portrait ? 565 : 440));
            _height = _lastSize.y / scale;
            _compact = portrait || _width < 760;
            _rememberBadge.pixelsPerUnitMultiplier = _rememberBadge.sprite.rect.height /
                (RememberHeight * _rememberBadge.pixelsPerUnit);
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;

            float top = _compact ? 11 : 16;
            float margin = _compact ? 12 : 28;
            float size = _compact ? 44 : 50;
            Box(RectOf(_mapBack), margin, top, size, size);
            Box(RectOf(_gear), _width - margin - size, top, size, size);
            Box(RectOf(_restart), _width - margin - size * 2 - 10, top, size, size);
            _title.fontSize = _compact ? (_demo ? 23 : 16) : 32;
            float titleInset = _compact && !_demo ? 56 : 72;
            Box(_title.rectTransform, titleInset, top, _width - titleInset * 2, size);
            if (_compact && !_demo) _title.rectTransform.anchoredPosition -= new Vector2(25, 0);
            float levelsTop = _compact ? 73 : 87;
            for (int i = 0; i < _levels.Length; i++) Box(_levels[i].rectTransform, _width / 2 - 74 + i * 52, levelsTop, 44, 12);
            Box(_clock.rectTransform, 0, levelsTop + 14, _width, 28);
            Box(_objective.rectTransform, 12, levelsTop + 42, _width - 24, 23);
            Box(_message.rectTransform, 16, levelsTop + 66, _width - 32, 42);
            _message.fontSize = _compact ? 14 : 17;
            Box(_narration.rectTransform, margin, _compact ? 89 : 87, _width - 2 * margin, _compact ? 55 : 66);
            _narration.fontSize = _compact ? 15 : 20;
            LayoutCards();
            LayoutFooter();
            _result.Layout();
        }

        private void LayoutCards()
        {
            int count = _round.Values.Count;
            int columns = _compact && !_demo
                ? Linear ? 4 : count > 7 ? 6 : count
                : count;
            int rows = (count + columns - 1) / columns;
            float margin = _demo ? (_compact ? (Linear ? 22 : 16) : 45) : _compact ? (Linear ? 12 : 10) : 28;
            float gap = Linear ? (_compact ? (_demo ? 10 : 8) : _demo ? 15 : 26)
                : (_compact ? (_demo ? 5 : 4) : count > 7 ? 8 : 14);
            float maxWidth = Linear ? (_demo ? 790 : 1150) : _demo ? 1100 : count > 7 ? 1240 : 1190;
            float maxCard = _demo ? 146 : Linear ? 115 : 158;
            float rowGap = Linear ? 16 : _compact && _height >= 700 ? 94 : 60;
            float boardLimit = Mathf.Min(maxWidth, _width - 2 * margin);
            if (!Linear && !_compact && _height < 600) boardLimit = Mathf.Min(boardLimit, _demo ? 650 : 710);
            _cardWidth = Mathf.Min(maxCard, (boardLimit - gap * (columns - 1)) / columns,
                (_height - (_demo ? 295 : 185) - (rows - 1) * rowGap) / (1.4f * rows));
            _cardHeight = _cardWidth * 1.4f;
            _boundWidth = _compact ? _demo ? 47 : count > 7 ? 28 : 33 : count > 7 ? 50 : 72;
            _boundHeight = _compact ? 37 : 43;
            float contentWidth = columns * _cardWidth + (columns - 1) * gap;
            float contentHeight = rows * _cardHeight + (rows - 1) * rowGap;
            float center = _height / 2 + (Linear ? _compact && !_demo ? -6 : _demo ? _compact ? 14 : 4 : 0
                : _compact ? 37 : _demo ? 26 : 55);
            float boardTop = Mathf.Clamp(center - contentHeight / 2, _demo ? 151 : Linear ? 128 : 174,
                Mathf.Max(_demo ? 151 : Linear ? 128 : 174, _height - contentHeight - (_demo ? 159 : 26)));
            for (int i = 0; i < _cards.Length; i++)
            {
                var card = _cards[i];
                card.Root.gameObject.SetActive(i < count);
                if (i >= count) continue;
                card.Position = new Vector2((_width - contentWidth) / 2 + (i % columns) * (_cardWidth + gap),
                    boardTop + (i / columns) * (_cardHeight + rowGap));
                Box(card.Root, card.Position.x, card.Position.y, _cardWidth, _cardHeight);
                card.Value.fontSize = Linear ? (_compact ? 24 : 46) : Mathf.Min(58, _cardWidth * .48f);
                float checkSize = Mathf.Min(22, _cardWidth * .3f);
                Box(card.Check.rectTransform, (_cardWidth - checkSize) / 2, _cardHeight * .76f, checkSize, checkSize);
                Box(RectOf(card.Slot), (_cardWidth - _boundWidth) / 2, -_boundHeight - 11, _boundWidth, _boundHeight);
            }
        }

        private void LayoutFooter()
        {
            float width = Mathf.Min(500, _width - 32);
            float top = _height - (_compact ? 131 : 138);
            Box(_footer, (_width - width) / 2, top, width, 130);
            _stats.fontSize = _complexity.fontSize = _compact ? 12 : 14;
            Box(_stats.rectTransform, 0, _compact ? -8 : -18, width / 2, 26);
            Box(_complexity.rectTransform, width / 2, _compact ? -8 : -18, width / 2, 26);
            Box(RectOf(_previous), 0, 23, 44, 44);
            Box(RectOf(_play), 52, 21, width - 104, 48);
            Box(RectOf(_next), width - 44, 23, 44, 44);
            Box(_position.rectTransform, 0, 84, 50, 29);
            Box(_track.rectTransform, 48, 93, width - 99, 12);
            Box(RectOf(_speedButton), width - 40, 79, 40, 40);
        }

        private void Render()
        {
            _restart.gameObject.SetActive(!_demo);
            _restart.interactable = !_round.Finished || _resultShown;
            _clock.gameObject.SetActive(!_demo);
            _footer.gameObject.SetActive(_demo);
            _narration.gameObject.SetActive(_demo);
            _objective.gameObject.SetActive(!_demo && !Linear && !Intro && !_round.Finished &&
                (_round.High - _round.Low + 1) % 2 == 0);
            _message.gameObject.SetActive(!_demo && !Intro && (_wrongCard >= 0 || _round.Missed >= 0));
            _message.text = _feedback;
            _message.color = _wrongCard >= 0 || _round.Missed >= 0 ? Red : Ink;
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i <= _level ? _levelOn : _levelOff;
            }
            RenderCards();
            RenderHand();
            if (_demo) RenderDemo();
            else RenderClock();
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (seconds == _clockSecond) return;
            _clockSecond = seconds;
            _clock.text = "Còn lại  <b><size=21>" + Clock(seconds) + "</size></b>";
            _clock.color = seconds <= 30 ? Red : Ink;
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private void RenderDemo()
        {
            _narration.text = $"Số cần tìm: <b>{_round.Target}</b>\n{Frame.Narration}";
            _stats.text = $"Tổng số bước: <b>{Frame.Operations}</b> bước";
            _position.text = $"{_frame + 1} / {_frames.Count}";
            _previous.interactable = _frame > 0 || _demoMotion > 0;
            _next.interactable = _demoMotion <= 0;
            Label(_play).text = DemoDone ? "Tự mình thử" : _auto ? "Tạm dừng" : _frame == 0 && _demoMotion <= 0 ? "Bắt đầu" : "Tiếp tục";
            var icon = _play.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = _view.Sprite(_auto ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, icon, 18);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(DemoDone ? "icon-replay" : "icon-next");
            Label(_speedButton).text = _speed == 1 ? "1.5x" : Speeds[_speed] + "x";
            RenderDemoProgress(_track, _fill, (float)_frame / (_frames.Count - 1));
        }

        private void RenderSound()
        {
            bool enabled = _services.Progress.SoundEnabled;
            Label(_sound).text = enabled ? "Âm thanh: Bật" : "Âm thanh: Tắt";
            var icon = _sound.transform.Find("Icon").GetComponent<Image>();
            icon.sprite = _view.Sprite(enabled ? "icon-sound" : "icon-mute");
            CenterButtonContent(_sound, icon, 22);
        }



        private void ShowResult()
        {
            _resultShown = true;
            _restart.interactable = true;
            bool won = _round.Found >= 0;
            RenderSync();
            if (_timeout)
            {
                _result.Show("Hết giờ!", _elapsed, 0, false, "0 điểm",
                    "Thử lại để tìm số trong thời gian quy định.");
                return;
            }
            if (!won)
            {
                _result.Show("Chưa đạt", _elapsed, 0, false, "0 điểm", null,
                    ("Số cần tìm", _round.Target.ToString()), ("Lần so sánh", _round.Comparisons.ToString()));
                return;
            }
            string title = _level == 2 ? "Hoàn thành " + _title.text + "!" :
                Linear ? "Tìm đúng lá rồi!" : "Tìm đúng số rồi!";
            int stars = _elapsed <= TimeLimit * .4f ? 3 : _elapsed <= TimeLimit * .8f ? 2 : 1;
            int score = Linear ? 100 : Mathf.Max(0, (_level + 1) * 100 - _round.Mistakes * 10);
            _result.Show(title, _elapsed, stars, _level < 2, $"{score} điểm", "Bạn đã tìm thấy số cần tìm!",
                ("Số đã tìm thấy", _round.Target.ToString()), ("Lần so sánh", _round.Comparisons.ToString()),
                Linear ? ("Màn hoàn thành", (_level + 1).ToString()) : ("Lần chọn sai", _round.Mistakes.ToString()));
        }

        private void RenderSync()
        {
            if (_result != null) _result.Sync = _saveError ? "Đã thắng màn. Chưa lưu được tiến độ."
                : _reportSync ? _account.SyncStatus ?? "" : "";
        }

        private static string BoundName(SearchBound bound) => bound == SearchBound.Left ? "Left" : "Right";
    }
}

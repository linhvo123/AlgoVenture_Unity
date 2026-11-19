using System;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed partial class CollectionMixedLesson : MonoBehaviour
    {
        private const float CardGap = 7, ButtonGap = 7, TrayChromeHeight = 40;
        private readonly Image[] _levels = new Image[3];
        private readonly Button[] _actions = new Button[3];
        private readonly Image[] _cards = new Image[6];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[6];
        private readonly Image[] _trayCards = new Image[3];
        private readonly TextMeshProUGUI[] _trayNumbers = new TextMeshProUGUI[3];
        private ApplicationServices _services;
        private CollectionMixedExercise _board;
        private GameplayTelemetry _telemetry;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private RectTransform _settings;
        private Canvas _canvas;
        private CanvasGroup _controls;
        private Button _back, _restart, _gear;
        private TextMeshProUGUI _title, _goal, _status, _supply, _feedback;
        private Sprite _levelOn, _levelOff;
        private Image _trayRail;
        private string _lesson, _assignment;
        private PreviewLessonConfiguration _preview;
        private Guid _attempt;
        private Vector2 _lastSize, _trayCenter;
        private float _elapsed, _scale, _trayTile;
        private int _level, _limit, _seconds, _minimum;
        private bool _queue, _demo, _ended, _won, _focused = true, _background;
        private bool IsMapChallenge => !_demo && _assignment == null && _preview == null;
        private bool CanAdvance => IsMapChallenge && _level < _levels.Length - 1;

        private bool Paused => _telemetry.LimitReached || _settings.gameObject.activeSelf || !_focused || _background
            || GetComponent<LessonChallengeLoader>().Loading;

        internal void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _lesson = launch.LessonId;
            _assignment = launch.AssignmentId;
            _preview = launch.Preview?.Configuration(_lesson);
            _queue = _lesson == "queue-mixed";
            _demo = launch.Mode == LearningMode.Demo;
            _minimum = services.Progress.LessonDifficulty(_lesson, 0);
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartRound(_level));
            _canvas = GetComponentInParent<Canvas>().rootCanvas;
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, _queue ? "Queue" : "Stack");
            var stage = _ui.Stage;
            _controls = stage.gameObject.AddComponent<CanvasGroup>();
            _title = _ui.Text(stage, "Lesson title", launch.Title, 26, true);
            _goal = _ui.Text(stage, "Round goal", "", 16, true);
            _goal.enableAutoSizing = true;
            _goal.fontSizeMin = 13;
            _goal.fontSizeMax = 16;
            _status = _ui.Text(stage, "Progress and time", "", 15);
            _status.enableAutoSizing = true;
            _status.fontSizeMin = 11;
            _status.fontSizeMax = 15;
            _status.textWrappingMode = TextWrappingModes.NoWrap;
            _supply = _ui.Text(stage, "Incoming cards", "", 15);
            _supply.fontWeight = FontWeight.SemiBold;
            _feedback = _ui.Text(stage, "Operation feedback", "", 16, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _restart = _ui.HeaderButton("Restart round", "icon-replay", () => StartRound(_level));
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => ShowSettings(true));
            BuildDifficultyMarks(stage);
            var operations = _queue
                ? new[] { CollectionOperation.Enqueue, CollectionOperation.Dequeue, CollectionOperation.PeekFront }
                : new[] { CollectionOperation.Push, CollectionOperation.Pop, CollectionOperation.Peek };
            for (int i = 0; i < operations.Length; i++)
            {
                var operation = operations[i];
                string label = Name(operation);
                var button = _actions[i] = _ui.Action(stage, label, label, null, () => Act(operation));
                var caption = Label(button);
                caption.enableAutoSizing = true;
                caption.fontSizeMin = 10;
                caption.fontSizeMax = 16;
                caption.textWrappingMode = TextWrappingModes.NoWrap;
            }
            BuildTray(stage);
            if (_queue) BuildQueue(stage);
            else BuildStack(stage);
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i] = _ui.Art(stage, "Card " + (i + 1), "tile");
                _numbers[i] = _ui.Text(_cards[i].transform, "Value", "", 24, true);
                Stretch(_numbers[i].rectTransform);
            }
            _settings = _ui.CreateSettings(services, () => ShowSettings(false));
            _result = new LessonResultView(_ui, happy, encouraging, () => StartRound(_level), Next, back,
                _demo ? "Tự mình thử" : "Tăng độ khó", fitContent: true);
            StartRound(_preview?.Level ?? _minimum);
        }

        private void Next()
        {
            if (!_won) return;
            if (_demo)
            {
                _demo = false;
                _result.SetNextLabel("Tăng độ khó");
                StartRound(_minimum);
            }
            else if (CanAdvance) StartRound(_level + 1);
        }

        private static string Name(CollectionOperation operation) => CollectionExercise.ActionName(operation).ToUpperInvariant();

        private void StartRound(int level)
        {
            _telemetry.End("abandoned", "restart");
            LessonChallengeLoader.Run(this, _services.Account, _lesson, level, _assignment, !_demo,
                challenge => Begin(level, challenge));
        }

        private void Begin(int requestedLevel, LessonChallenge challenge)
        {
            _level = _demo ? 0 : _preview?.Level ?? (challenge?.Difficulty switch
            {
                "easy" => 0, "medium" => 1, "hard" => 2, _ => requestedLevel
            });
            if (IsMapChallenge && _level > requestedLevel) _minimum = _level;
            _limit = _preview?.TimeLimitSeconds ?? (challenge?.TimeLimitSeconds > 0
                ? challenge.TimeLimitSeconds : _services.Progress.LessonTimeLimit(_lesson, 300, _level));
            int[] values = _demo ? new[] { 1, 2, 3, 4 } : _preview?.Input ?? challenge?.Input
                ?? CollectionLesson.CreateDeck(CollectionMixedExercise.InputSize(_level));
            _board = new CollectionMixedExercise(_queue, _level, values);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _telemetry.Begin(_lesson, _level, 1, _assignment, _attempt,
                new { input = values, difficulty = CollectionMixedExercise.Difficulty(_level) },
                demo: _demo, serverIssued: challenge != null);
            _elapsed = 0;
            _seconds = _limit;
            _ended = _won = false;
            _result.Hide();
            _result.Sync = "";
            _feedback.text = "";
            UpdateControls();
            Render();
            Layout();
        }

        private void Act(CollectionOperation operation)
        {
            if (_board == null || _ended || Paused) return;
            int index = _board.CardIndex(operation);
            bool accepted = _board.Apply(operation);
            if (!_demo) _telemetry.Action(CollectionExercise.ActionName(operation), index, null, accepted);
            _services.Audio.PlayTap();
            _feedback.text = accepted
                ? $"{Name(operation)}: {_board.Values[index]}"
                : "Thao tác này chưa đúng. Hãy xem lại yêu cầu.";
            if (accepted && _level == 2 && !CollectionExercise.IsPeek(operation))
                _feedback.text = $"{Name(operation)} ✓";
            Render();
            if (!_demo && LessonTiming.Expired(_elapsed, _limit, _board.Mistakes)) Finish(false);
            else if (_board.Finished) Finish(true);
        }

        private void Finish(bool won)
        {
            _ended = true;
            _won = won;
            if (won && !_demo)
            {
                try
                {
                    if (_services.Account?.IsSignedIn == true)
                        _services.Account.QueueCompletion(_attempt, _lesson, _assignment, actions: _board.CopyActions());
                    else if (_level == 2 && _assignment == null)
                        _services.Progress.CompleteLesson(_lesson, recordGuestPractice: true);
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"Could not save {_lesson} progress ({error.GetType().Name}).");
                    _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
                }
            }
            if (won) _telemetry.Complete(_elapsed, _ui.VisibleTimeScore);
            else _telemetry.End("timed_out", activeSeconds: _elapsed);
            int stars = LessonTiming.Stars(_elapsed, _limit, _board.Mistakes);
            _result.Show(won ? "Hoàn thành!" : "Hết giờ!", LessonTiming.Used(_elapsed, _limit, _board.Mistakes), won ? stars : 0,
                won && (_demo || CanAdvance), won ? $"{_board.Score} điểm" : null,
                note: won && _demo ? DemoComplexity.Text(_lesson) : null,
                statistics: new[] { ("Bước hợp lệ", _board.Steps.ToString()), ("Lần thử sai", _board.Mistakes.ToString()) });
            UpdateControls();
        }

        private void Render()
        {
            string peekEnd = _queue ? "đầu hàng" : "đỉnh";
            _goal.text = _level switch
            {
                0 when _board.Finished => "Hoàn thành ba thao tác.",
                0 => $"Bước {_board.Steps + 1}/3 · {Name(_board.Expected)}"
                    + (_board.Expected == _board.Add ? $" thẻ {_board.Values[_board.IncomingIndex]}."
                        : $" thẻ ở {peekEnd}."),
                1 => $"Xuất thẻ {_board.Values[_queue ? 0 : 3]} trước, rồi nhận thẻ {_board.Values[4]}. "
                    + $"Đọc bằng PEEK trước lần xuất kế tiếp. Kết thúc bằng cách nhận thẻ {_board.Values[5]}.",
                _ => $"Dùng PEEK ở {peekEnd} mỗi lượt. Số chẵn: {Name(_board.Remove)} rồi {Name(_board.Add)}. "
                    + $"Số lẻ: {Name(_board.Add)} rồi {Name(_board.Remove)}. "
                    + $"Kết thúc mỗi lượt bằng một lần {Name(_board.Remove)} nữa."
            };
            RenderTray();
            RenderStatus();
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].gameObject.SetActive(i < _board.Cards.Count);
                if (i >= _board.Cards.Count) continue;
                int id = _board.Cards[_queue ? i : _board.Cards.Count - i - 1];
                bool inspected = _board.InspectedIndex == id;
                _cards[i].sprite = _ui.Sprite(inspected ? "tile-active" : "tile");
                _numbers[i].text = _level == 2 && !inspected ? "?" : _board.Values[id].ToString();
            }
            for (int i = 0; i < _levels.Length; i++)
            {
                _levels[i].gameObject.SetActive(!_demo);
                _levels[i].sprite = i <= _level ? _levelOn : _levelOff;
            }
            LayoutCards();
        }

        private void RenderStatus()
        {
            string progress = $"{_board.Steps}/{_board.TotalSteps}";
            if (_demo)
            {
                _status.text = progress;
                return;
            }
            string detail = _level == 2 && _board.InspectedIndex is int id
                ? $"  ·  PEEK: {_board.Values[id]} ({(_board.Values[id] % 2 == 0 ? "chẵn" : "lẻ")})" : "";
            _ui.UpdateChallengeClock(_status, _seconds, _limit, progress + "  ·  ", detail);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _scale = _canvas.scaleFactor;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _ui.FitWebStage(_lastSize, _scale);
            var size = _ui.Stage.rect.size;
            float top = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
            float width = Mathf.Min(896, size.x - 24);
            float left = (size.x - width) / 2;
            if (!_demo)
            {
                for (int i = 0; i < _levels.Length; i++)
                    Box(_levels[i].rectTransform, size.x / 2 - 74 + i * 52, top + 4, 44, 12);
                top += 24;
            }
            float goalHeight = _level == 0 ? 32 : width < 560 ? 74 : 46;
            Box(_status.rectTransform, left, top, width, 24);
            Box(_goal.rectTransform, left, top + 24, width, goalHeight);
            top += goalHeight + 34;

            var area = new Rect(left, top, width, size.y - 16 - top);
            float buttonHeight = size.y < 450 ? 38 : 45;
            if (_queue) LayoutQueue(area, buttonHeight);
            else LayoutStack(area, buttonHeight);
            LayoutCards();
            _result.Layout();
        }

        private void LayoutCards()
        {
            if (_queue) LayoutQueueCards();
            else LayoutStackCards();
            LayoutTrayCards();
        }

        private void BuildDifficultyMarks(Transform stage)
        {
            _levelOn = Resources.Load<Sprite>("Search/level-on");
            _levelOff = Resources.Load<Sprite>("Search/level-off");
            for (int i = 0; i < _levels.Length; i++)
            {
                var mark = _levels[i] = CollectionLessonView.Block(stage, "Chặng " + (i + 1), Color.white);
                mark.sprite = _levelOff;
            }
        }

        private void BuildTray(Transform stage)
        {
            _trayRail = CollectionLessonView.Block(stage, "Tray rail", CollectionLessonView.Ink);
            for (int i = 0; i < _trayCards.Length; i++)
            {
                _trayCards[i] = _ui.Art(stage, "Incoming card " + (i + 1), "tile");
                _trayNumbers[i] = _ui.Text(_trayCards[i].transform, "Value", "", 22, true);
                Stretch(_trayNumbers[i].rectTransform);
            }
        }

        private void RenderTray()
        {
            int remaining = _board.Values.Count - _board.IncomingIndex;
            _supply.text = remaining == 0 ? "Khay trống" : "Khay thẻ";
            for (int i = 0; i < _trayCards.Length; i++)
            {
                _trayCards[i].gameObject.SetActive(i < remaining);
                if (i < remaining)
                    _trayNumbers[i].text = _level == 2 ? "?" : _board.Values[_board.IncomingIndex + i].ToString();
            }
        }

        private float TrayTile(float width, float boardTile)
            => Mathf.Min(58, boardTile, (width - (_trayCards.Length - 1) * CardGap) / _trayCards.Length);

        private float LayoutTray(float left, float top, float width, float tile)
        {
            Box(_supply.rectTransform, left, top, width, 22);
            _trayCenter = new Vector2(left + width / 2, top + 24);
            _trayTile = tile;
            Box(_trayRail.rectTransform, left, _trayCenter.y + tile + 3, width, 3);
            return top + tile + TrayChromeHeight;
        }

        private void LayoutTrayCards()
        {
            if (_trayTile <= 0) return;
            int incoming = _board.Values.Count - _board.IncomingIndex;
            float pitch = _trayTile + CardGap;
            float left = _trayCenter.x - (incoming * pitch - CardGap) / 2;
            for (int i = 0; i < incoming; i++)
            {
                Box(_trayCards[i].rectTransform, left + i * pitch, _trayCenter.y, _trayTile, _trayTile);
                _trayNumbers[i].fontSize = Mathf.Min(27, _trayTile * .5f);
            }
        }

        private void LayoutActions(float left, float top, float width, float buttonHeight, bool column = false)
        {
            float buttonWidth = column ? width : (width - (_actions.Length - 1) * ButtonGap) / _actions.Length;
            for (int i = 0; i < _actions.Length; i++)
                Box(RectOf(_actions[i]), column ? left : left + i * (buttonWidth + ButtonGap),
                    column ? top + i * (buttonHeight + ButtonGap) : top, buttonWidth, buttonHeight);
        }

        private void ShowSettings(bool open)
        {
            _settings.gameObject.SetActive(open);
            UpdateControls();
        }

        private void UpdateControls() => _controls.interactable = _controls.blocksRaycasts = !_result.IsOpen && !_settings.gameObject.activeSelf;

        private void Update()
        {
            if (_board == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _scale != _canvas.scaleFactor) Layout();
            if (_settings.gameObject.activeSelf && Keyboard.current?.escapeKey.wasPressedThisFrame == true) ShowSettings(false);
            if (_demo || _ended || Paused) return;
            _elapsed = Mathf.Min(_limit, _elapsed + Time.unscaledDeltaTime);
            int remaining = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _limit, _board.Mistakes));
            if (_seconds != remaining) { _seconds = remaining; RenderStatus(); }
            if (LessonTiming.Expired(_elapsed, _limit, _board.Mistakes)) Finish(false);
        }

        private void OnApplicationFocus(bool focused) => _focused = focused;
        private void OnApplicationPause(bool background) => _background = background;
    }
}

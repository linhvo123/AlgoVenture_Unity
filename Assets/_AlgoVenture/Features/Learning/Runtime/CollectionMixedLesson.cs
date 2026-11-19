using System;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class CollectionMixedLesson : MonoBehaviour
    {
        private static readonly string[] LevelLabels = { "Dễ", "Vừa", "Khó" };
        private readonly Button[] _levels = new Button[3], _actions = new Button[3];
        private readonly Image[] _cards = new Image[6];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[6];
        private ApplicationServices _services;
        private CollectionMixedExercise _board;
        private GameplayTelemetry _telemetry;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private RectTransform _settings;
        private Canvas _canvas;
        private CanvasGroup _controls;
        private Button _back, _restart, _gear;
        private TextMeshProUGUI _title, _goal, _status, _ends, _supply, _feedback;
        private string _lesson, _assignment;
        private PreviewLessonConfiguration _preview;
        private Guid _attempt;
        private Vector2 _lastSize;
        private Rect _cardArea;
        private float _elapsed, _scale;
        private int _level, _limit, _seconds, _minimum;
        private bool _queue, _demo, _ended, _focused = true, _background;
        private bool ChooseDifficulty => !_demo && _assignment == null && _preview == null;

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
            _ends = _ui.Text(stage, "Collection ends", _queue ? "Front  →  Rear" : "Top  ↓  Đáy", 15, true);
            _supply = _ui.Text(stage, "Incoming cards", "", 15);
            _feedback = _ui.Text(stage, "Operation feedback", "", 16, true);
            _back = _ui.HeaderButton("Back to map", "icon-back", back);
            _restart = _ui.HeaderButton("Restart round", "icon-replay", () => StartRound(_level));
            _gear = _ui.HeaderButton("Settings", "icon-settings", () => ShowSettings(true));
            for (int i = 0; i < _levels.Length; i++)
            {
                int level = i;
                _levels[i] = _ui.Action(stage, LevelLabels[i], LevelLabels[i], null, () => StartRound(level));
            }
            var operations = _queue
                ? new[] { CollectionOperation.Enqueue, CollectionOperation.Dequeue, CollectionOperation.PeekFront }
                : new[] { CollectionOperation.Push, CollectionOperation.Pop, CollectionOperation.Peek };
            for (int i = 0; i < operations.Length; i++)
            {
                var operation = operations[i];
                string label = Name(operation);
                _actions[i] = _ui.Action(stage, label, label, null, () => Act(operation));
            }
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
            if (_demo)
            {
                _demo = false;
                _result.SetNextLabel("Tăng độ khó");
                StartRound(_minimum);
            }
            else StartRound(Math.Min(_level + 1, 2));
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
            if (ChooseDifficulty && _level > requestedLevel) _minimum = _level;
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
            _ended = false;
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
            _telemetry.End(won ? "completed" : "timed_out", activeSeconds: _elapsed);
            int stars = LessonTiming.Stars(_elapsed, _limit, _board.Mistakes);
            _result.Show(won ? "Hoàn thành!" : "Hết giờ!", LessonTiming.Used(_elapsed, _limit, _board.Mistakes), won ? stars : 0,
                won && (_demo || ChooseDifficulty && _level < 2), won ? $"{_board.Score} điểm" : null,
                note: won && _demo ? DemoComplexity.Text(_lesson) : null,
                statistics: new[] { ("Bước hợp lệ", _board.Steps.ToString()), ("Lần thử sai", _board.Mistakes.ToString()) });
            UpdateControls();
        }

        private void Render()
        {
            string peekEnd = _queue ? "Front" : "Top";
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
            int remaining = _board.Values.Count - _board.IncomingIndex;
            _supply.text = remaining == 0 ? "Khay trống" : _level == 2 ? $"Khay còn {remaining} thẻ"
                : $"Khay  →  {string.Join("  ·  ", _board.Values.Skip(_board.IncomingIndex))}";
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
                _levels[i].gameObject.SetActive(ChooseDifficulty);
                _levels[i].interactable = i != _level && i >= _minimum;
                _levels[i].image.sprite = _ui.Sprite(i == _level ? "button-primary" : "button");
            }
            LayoutCards();
        }

        private void RenderStatus()
        {
            _status.text = $"{LevelLabels[_level]}  ·  {_board.Steps}/{_board.TotalSteps}"
                + (_demo ? "" : $"  ·  {_seconds / 60:00}:{_seconds % 60:00}");
            if (_level == 2 && _board.InspectedIndex is int id)
                _status.text += $"  ·  PEEK: {_board.Values[id]} ({(_board.Values[id] % 2 == 0 ? "chẵn" : "lẻ")})";
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _scale = _canvas.scaleFactor;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _ui.FitWebStage(_lastSize, _scale);
            var size = _ui.Stage.rect.size;
            float top = _ui.LayoutLessonHeader(_title, _back, _restart, _gear);
            float width = Mathf.Min(630, size.x - 24);
            float left = (size.x - width) / 2;
            bool wide = size.x >= 640 && size.y < 560;
            float goalWidth = wide ? width * .48f : width;
            float boardLeft = wide ? left + goalWidth + 16 : left;
            float boardWidth = wide ? width - goalWidth - 16 : width;
            float boardTop = top;
            if (ChooseDifficulty)
            {
                float tab = Mathf.Min(92, goalWidth / 3 - 8);
                for (int i = 0; i < 3; i++)
                    Box(RectOf(_levels[i]), left + goalWidth / 2 + (i - 1.5f) * (tab + 6), top, tab, 36);
                top += 40;
            }
            float goalHeight = goalWidth < 480 ? 78 : 56;
            Box(_goal.rectTransform, left, top, goalWidth, goalHeight);
            Box(_status.rectTransform, left, top + goalHeight, goalWidth, 24);
            if (!wide) boardTop = top + goalHeight + 26;
            Box(_ends.rectTransform, boardLeft, boardTop, boardWidth, 20);
            float supplyY = size.y - (wide ? 62 : 111);
            Box(_supply.rectTransform, boardLeft, supplyY, boardWidth, 24);
            _cardArea = new Rect(boardLeft, boardTop + 22, boardWidth, Mathf.Max(1, supplyY - boardTop - 26));
            Box(_feedback.rectTransform, left, size.y - 85, goalWidth, 26);
            float buttonWidth = (goalWidth - 16) / 3;
            for (int i = 0; i < _actions.Length; i++)
            {
                var button = _actions[i];
                Label(button).fontSize = buttonWidth < 98 ? 13 : 16;
                Box(RectOf(button), left + i * (buttonWidth + 8), size.y - 54, buttonWidth, 44);
            }
            LayoutCards();
            _result.Layout();
        }

        private void LayoutCards()
        {
            if (_cardArea.width <= 0) return;
            float space = _cardArea.height;
            float gap = 4;
            int count = _board.Cards.Count;
            if (count == 0) return;
            float tile = _queue ? Mathf.Min(64, (_cardArea.width - (count - 1) * gap) / count, space)
                : Mathf.Min(48, Mathf.Max(1, (space - (count - 1) * gap) / count));
            float span = count * (tile + gap) - gap;
            for (int i = 0; i < count; i++)
            {
                float x = _queue ? _cardArea.center.x - span / 2 + i * (tile + gap) : _cardArea.center.x - tile / 2;
                float y = _queue ? _cardArea.center.y - tile / 2 : _cardArea.center.y - span / 2 + i * (tile + gap);
                Box(_cards[i].rectTransform, x, y, tile, tile);
                _numbers[i].fontSize = Mathf.Min(24, tile * .54f);
            }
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

using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    internal sealed class BubbleLesson : MonoBehaviour
    {
        private const float TimeLimit = 300;
        private const float FlightDuration = .58f;
        private static readonly int[] DemoInput = { 8, 3, 6, 2, 5 };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private readonly Dictionary<string, AudioClip> _sounds = new Dictionary<string, AudioClip>();
        private readonly Image[] _tiles = new Image[8];
        private readonly TextMeshProUGUI[] _numbers = new TextMeshProUGUI[8];
        private readonly Image[] _levelMarks = new Image[3];
        private readonly Image[] _stars = new Image[3];
        private ApplicationServices _services;
        private BubbleLessonView _view;
        private AudioSource _audio;
        private RectTransform _host, _board, _guide, _footer, _settings, _result;
        private Button _back, _restart, _gear, _previous, _play, _next, _speed, _sound, _closeSettings;
        private Button _retry, _harder, _map;
        private TextMeshProUGUI _title, _narration, _clock, _stats, _complexity, _steps, _relation, _ghostNumber;
        private TextMeshProUGUI _instruction, _challengeStatus;
        private TextMeshProUGUI _resultTitle, _resultTime, _resultAccuracy, _resultStats, _resultValues, _resultNote;
        private Image _badge, _compareArrow, _swapUp, _swapDown, _track, _fill, _ghost, _fox, _playIcon, _soundIcon;
        private Image _focusCorners, _dropOutline;
        private BubbleSort _model;
        private BubbleAttempt _attempt;
        private IReadOnlyList<BubbleStep> _frames;
        private IReadOnlyList<BubbleItem> _items;
        private Vector2 _lastSize;
        private float _width, _height, _tile, _pitch, _boardWidth;
        private int _cursor, _speedIndex, _level, _clockSeconds;
        private float _elapsed, _nextFrame, _flight, _wave;
        private int _movingA = -1, _movingB = -1, _from, _to, _drag = -1, _hoveredTile = -1, _dropSlot = -1;
        private bool _demo, _demoWave, _playing, _motionPaused, _incorrect, _focused = true, _applicationPaused, _finished, _timedOut;
        private bool _waitingForChallenge, _requestingChallenge, _attemptPaused, _reportAccountWin;
        private int _waveSound;
        private Sprite _foxHappy, _foxEncouraging;

        internal bool CanMove => !_demo && !_waitingForChallenge && !_finished && !Paused && _movingA < 0 && !_model.Finished;
        private bool Paused => !_focused || _applicationPaused || _settings.gameObject.activeSelf;
        private int ElapsedMs => Mathf.Min((int)(TimeLimit * 1000) - 1, (int)(_elapsed * 1000));

        internal void Open(ApplicationServices services, LearningMode mode, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite foxHappy, Sprite foxEncouraging, Action back)
        {
            _services = services;
            _foxHappy = foxHappy;
            _foxEncouraging = foxEncouraging;
            _host = (RectTransform)transform;
            _view = new BubbleLessonView(_host, heading, body);
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            foreach (string cue in new[] { "tap", "bubble-swap", "retry", "scan", "keep", "correct", "finish", "bubble-wave", "ui-open", "ui-close" })
                _sounds.Add(cue, Resources.Load<AudioClip>("Bubble/sfx-" + cue));
            Build(back);
            _services.Progress.Changed += RenderLevelMarks;
            if (_services.Account != null) _services.Account.SyncChanged += RenderAccountResult;
            if (mode == LearningMode.Demo) StartDemo();
            else StartChallenge(services.Progress.NextBubbleLevel);
        }

        private void Build(Action back)
        {
            var stage = _view.Stage;
            _title = _view.Text(stage, "Title", "Bubble Sort", 32, true);
            _title.color = Color.black;
            _back = _view.Action(stage, "Back to map", null, "icon-back", () =>
            {
                EndPreviousChallenge("leave");
                Sound("tap");
                back();
            });
            _restart = _view.Action(stage, "Replay challenge", null, "icon-replay", () => StartChallenge(_level));
            _gear = _view.Action(stage, "Settings", null, "icon-settings", ShowSettings);
            _narration = _view.Text(stage, "Narration", "", 21);
            _clock = _view.Text(stage, "Remaining time", "", 16);
            _instruction = _view.Text(stage, "Challenge instruction", ChallengeInstruction, 16);
            _challengeStatus = _view.Text(stage, "Challenge server status", "", 20, true);
            _challengeStatus.gameObject.SetActive(false);
            for (int i = 0; i < _levelMarks.Length; i++) _levelMarks[i] = _view.Art(stage, "Difficulty " + (i + 1), "level");

            _board = Rect(stage, "Bubble board");
            _guide = Rect(_board, "Comparison guide");
            Stretch(_guide);
            _badge = _view.Art(_guide, "Comparison badge", "badge", true);
            _relation = _view.Text(_badge.transform, "Operands", "", 24, true);
            Stretch(_relation.rectTransform);
            _compareArrow = _view.Art(_guide, "Compare arrow", "compare");
            _swapUp = _view.Art(_guide, "Upper swap arc", "arrow");
            _swapDown = _view.Art(_guide, "Lower swap arc", "arrow");
            _swapDown.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = _view.Art(_board, "Bubble " + i, "tile");
                var input = _tiles[i].gameObject.AddComponent<BubbleTileInput>();
                input.Lesson = this;
                input.Id = i;
                _numbers[i] = _view.Text(_tiles[i].transform, "Value", "", 42, true);
                _numbers[i].color = Color.black;
                Stretch(_numbers[i].rectTransform);
            }
            _focusCorners = FocusCorners(_board, Resources.Load<Sprite>("Selection/focus-corners"), 14);
            _dropOutline = TileDecoration(_board, "Drop outline", Resources.Load<Sprite>("Selection/tile-outline"));
            _dropOutline.color = DropHighlight;
            _focusCorners.gameObject.SetActive(false);
            _dropOutline.gameObject.SetActive(false);
            _ghost = _view.Art(_board, "Drag preview", "tile");
            _ghostNumber = _view.Text(_ghost.transform, "Value", "", 42, true);
            _ghostNumber.color = Color.black;
            Stretch(_ghostNumber.rectTransform);
            _ghost.gameObject.SetActive(false);

            _footer = Rect(stage, "Demo controls");
            _stats = _view.Text(_footer, "Step count", "", 14);
            _stats.alignment = TextAlignmentOptions.Left;
            _complexity = _view.Text(_footer, "Complexity", "Độ phức tạp: <b>O(n²)</b>", 14);
            _complexity.alignment = TextAlignmentOptions.Right;
            _previous = _view.Action(_footer, "Previous step", null, "icon-previous", () => Step(-1));
            _play = _view.Action(_footer, "Play demo", "Bắt đầu", null, TogglePlayback);
            _playIcon = _view.Art(_play.transform, "Playback icon", "icon-play");
            _next = _view.Action(_footer, "Next step", null, "icon-next", () => Step(1));
            _steps = _view.Text(_footer, "Demo progress count", "", 14, true);
            _steps.alignment = TextAlignmentOptions.Left;
            _track = _view.Art(_footer, "Progress track", "track", true);
            _fill = _view.Art(_footer, "Progress fill", "fill", true);
            _speed = _view.Action(_footer, "Demo speed", "1x", null, () =>
            {
                _speedIndex = (_speedIndex + 1) % Speeds.Length;
                Label(_speed).text = Speeds[_speedIndex].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "x";
                Sound("tap");
            });

            _settings = Modal("Settings modal");
            var settingsPanel = _view.Art(_settings, "Settings panel", "panel", true).rectTransform;
            Center(settingsPanel, 0, 0, 300, 150);
            var settingsTitle = _view.Text(settingsPanel, "Settings title", "Cài đặt", 25, true);
            Box(settingsTitle.rectTransform, 15, 10, 220, 40);
            _closeSettings = _view.Action(settingsPanel, "Close settings", null, "icon-close", HideSettings);
            Box(RectOf(_closeSettings), 244, 12, 42, 42);
            _sound = _view.Action(settingsPanel, "Toggle sound", "Âm thanh bật", "icon-sound", ToggleSound);
            Label(_sound).fontSize = ActionLabelSize;
            _soundIcon = _sound.transform.Find("Icon").GetComponent<Image>();
            Box(RectOf(_sound), 20, 76, 260, 50);
            _settings.gameObject.SetActive(false);

            _result = Modal("Result modal");
            var panel = _view.Art(_result, "Result panel", "panel", true).rectTransform;
            _resultTitle = _view.Text(panel, "Result title", "", 27, true);
            _fox = Rect(panel, "Cáo").gameObject.AddComponent<Image>();
            _fox.preserveAspect = true;
            _fox.raycastTarget = false;
            for (int i = 0; i < _stars.Length; i++) _stars[i] = _view.Art(panel, "Star " + (i + 1), "icon-star");
            _resultTime = _view.Text(panel, "Time spent", "", 16, true);
            _resultAccuracy = _view.Text(panel, "Accuracy", "", 20, true);
            _resultStats = _view.Text(panel, "Result statistics", "Bước đã thực hiện\nBước đúng / sai\nCặp đã so sánh\nLượt so sánh", 14);
            _resultValues = _view.Text(panel, "Result values", "", 14, true);
            _resultNote = _view.Text(panel, "Result note", "", 14);
            _resultTime.alignment = _resultAccuracy.alignment = _resultStats.alignment = _resultNote.alignment = TextAlignmentOptions.Left;
            _resultValues.alignment = TextAlignmentOptions.Right;
            _resultStats.lineSpacing = _resultValues.lineSpacing = 9;
            _retry = _view.Action(panel, "Retry", "Chơi lại", null, () => StartChallenge(_level));
            _harder = _view.Action(panel, "Increase difficulty", "Tăng độ khó", null, () => StartChallenge(_level + 1));
            _map = _view.Action(panel, "Continue to map", "Đi tiếp cùng Cáo", null, () => { Sound("tap"); back(); });
            _map.image.sprite = _view.Sprite("button-hint");
            Label(_retry).fontSize = Label(_harder).fontSize = Label(_map).fontSize = ActionLabelSize;
            _result.gameObject.SetActive(false);
        }

        private RectTransform Modal(string name)
        {
            var rect = Rect(_view.Stage, name);
            Stretch(rect);
            var dim = rect.gameObject.AddComponent<Image>();
            dim.color = new Color32(33, 28, 59, 145);
            return rect;
        }

        private void StartDemo()
        {
            _demo = true;
            _frames = BubbleSort.Demonstrate(DemoInput);
            _cursor = 0;
            _playing = false;
            _motionPaused = false;
            _items = _frames[0].Items;
            ResetPresentation();
            RenderDemo();
        }

        private async void StartChallenge(int level)
        {
            if (_requestingChallenge) return;
            EndPreviousChallenge(level == _level ? "restart" : "harder");
            _demo = false;
            _level = level;
            _elapsed = 0;
            _reportAccountWin = false;
            var account = _services.Account;
            bool signedIn = account?.IsSignedIn == true;
            BubbleChallenge challenge = null;
            if (signedIn && level == 2)
            {
                _waitingForChallenge = _requestingChallenge = true;
                _items = Array.Empty<BubbleItem>();
                ResetPresentation();
                RenderLevelMarks();
                _challengeStatus.text = "Đang lấy đề Bubble Sort mức Khó…";
                _challengeStatus.gameObject.SetActive(true);
                _restart.interactable = false;
                try { challenge = await account.IssueBubbleChallengeAsync(destroyCancellationToken); }
                catch (OperationCanceledException) { return; }
                catch (GameServiceException error)
                {
                    if (this) _challengeStatus.text = error.Message + "\nBấm nút chơi lại để thử lại.";
                    return;
                }
                catch (Exception error)
                {
                    Debug.LogWarning("Could not load Bubble challenge (" + error.GetType().Name + ").");
                    if (this) _challengeStatus.text = "Chưa lấy được đề. Bấm nút chơi lại để thử lại.";
                    return;
                }
                finally
                {
                    if (this) { _requestingChallenge = false; _restart.interactable = true; }
                }
                if (!this) return;
            }
            _waitingForChallenge = false;
            _challengeStatus.gameObject.SetActive(false);
            int[] input = challenge?.Input ?? CreateInput(level);
            _model = BubbleSort.Challenge(input);
            _items = _model.Items;
            ResetPresentation();
            if (signedIn) _attempt = BubbleAttempt.Start(challenge?.ClientAttemptId, level, input);
            UpdateAttemptPause();
            RenderLevelMarks();
            Sound("tap");
            if (_model.Finished) Finish();
        }

        private static int[] CreateInput(int level)
        {
            var values = new int[19];
            for (int i = 0; i < values.Length; i++) values[i] = i + 1;
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
            var input = new int[level == 0 ? 5 : level == 1 ? 7 : 8];
            Array.Copy(values, input, input.Length);
            if (level == 2 && BubbleSort.Challenge(input).Finished)
                (input[0], input[1]) = (input[1], input[0]);
            return input;
        }

        private void ResetPresentation()
        {
            _audio.Stop();
            _movingA = _movingB = -1;
            _guide.gameObject.SetActive(false);
            _demoWave = false;
            _finished = _timedOut = false;
            _result.gameObject.SetActive(false);
            _settings.gameObject.SetActive(false);
            _hoveredTile = -1;
            CancelDrag();
            _lastSize = Vector2.zero;
            Layout();
            RenderTiles();
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != _host.rect.size) Layout();
            if (Paused || _waitingForChallenge) return;
            float delta = Time.unscaledDeltaTime;
            if (_demo)
            {
                if (_playing && _cursor < _frames.Count - 1)
                {
                    _nextFrame -= delta * Speeds[_speedIndex];
                    if (_nextFrame <= 0) ShowFrame(_cursor + 1, true);
                }
            }
            else if (!_finished && !_model.Finished)
            {
                _elapsed = Mathf.Min(TimeLimit, _elapsed + delta);
                if (_elapsed >= TimeLimit) Timeout();
                RenderClock();
            }
            if (!_demo || !_motionPaused) UpdateFlight(delta);
            if (_demoWave || (_finished && !_timedOut && !_result.gameObject.activeSelf)) UpdateWave(delta);
        }

        private void Layout()
        {
            _lastSize = _host.rect.size;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            bool compact = _lastSize.x / _lastSize.y < .9f;
            _width = compact ? 390 : Mathf.Clamp(Screen.width, 840, 1440);
            float scale = Mathf.Min(_lastSize.x / _width, _lastSize.y / (compact ? 565 : 410));
            _height = _lastSize.y / scale;
            Center(_view.Stage, 0, 0, _width, _height);
            _view.Stage.localScale = Vector3.one * scale;
            float button = compact ? 43 : _height < 620 ? 44 : 50;
            float margin = compact ? 12 : 28;
            float top = compact ? 11 : _height < 620 ? 6 : 16;
            Box(RectOf(_back), margin, top, button, button);
            Box(RectOf(_gear), _width - margin - button, top, button, button);
            Box(RectOf(_restart), _width - margin - button * 2 - 10, top, button, button);
            _restart.gameObject.SetActive(!_demo);
            _title.fontSize = compact ? (_demo ? 23 : 18) : _height < 620 ? 23 : 32;
            Box(_title.rectTransform, margin + button * 2, top, _width - 2 * (margin + button * 2), button - 2);
            Box(_narration.rectTransform, margin, top + button + (compact ? 30 : 18), _width - margin * 2, compact ? 53 : 48);
            _narration.fontSize = NarrationSize(compact, _height);
            _narration.gameObject.SetActive(_demo);
            bool showChallengeHeader = !_demo && !_waitingForChallenge;
            _clock.gameObject.SetActive(showChallengeHeader);
            Box(_clock.rectTransform, 0, top + button + 35, _width, 30);
            _instruction.gameObject.SetActive(showChallengeHeader);
            _instruction.fontSize = InstructionSize(compact);
            Box(_instruction.rectTransform, margin, top + button + 65, _width - 2 * margin, 24);
            Box(_challengeStatus.rectTransform, margin, _height / 2 - 50, _width - margin * 2, 100);
            _challengeStatus.fontSize = compact ? 15 : 20;
            _clock.fontSize = compact ? 13 : 16;
            _clockSeconds = -1;
            if (!_demo) RenderClock();
            for (int i = 0; i < _levelMarks.Length; i++)
            {
                _levelMarks[i].gameObject.SetActive(!_demo);
                Box(_levelMarks[i].rectTransform, _width / 2 - 74 + i * 52, top + button + 20, 44, 12);
            }

            int count = _items.Count;
            _tile = TileSize(_width, _height, count, compact, _demo, out float gap);
            _pitch = _tile + gap;
            _boardWidth = Mathf.Max(0, count * _pitch - gap);
            float tileHeight = _tile * 104 / 96;
            float boardCenter = _height / 2;
            float boardScale = 1;
            if (_demo)
            {
                float arc = Mathf.Clamp(_tile * .64f, 30, 64);
                float above = tileHeight / 2 + arc + (compact ? 34 : 46) + 15;
                float below = tileHeight / 2 + arc + 6;
                float ceiling = top + button + (compact ? 83 : 66);
                float floor = _height - DemoFooterInset - 4;
                boardScale = Mathf.Min(1, (floor - ceiling) / (above + below));
                boardCenter = Mathf.Clamp(_height * (compact ? .542f : .525f), ceiling + above * boardScale, floor - below * boardScale);
            }
            Center(_board, 0, _height / 2 - boardCenter, _boardWidth, tileHeight);
            _board.localScale = Vector3.one * boardScale;
            CancelDrag();
            _footer.gameObject.SetActive(_demo);
            if (_demo) _view.LayoutDemoFooter(_footer, compact, _stats, _complexity, _steps, _track, _previous, _play, _next, _speed);
            LayoutResult();
            RenderTiles();
            if (_demo) RenderDemo();
        }

        private void LayoutResult()
        {
            var panel = (RectTransform)_resultTitle.transform.parent;
            float width = Mathf.Min(620, _width - 26);
            float height = Mathf.Min(475, _height - 24);
            Center(panel, 0, 0, width, height);
            float unit = height / 475;
            Box(_resultTitle.rectTransform, 12, 16 * unit, width - 24, 45 * unit);
            _resultTitle.fontSize = width < 400 ? 22 : 27;
            for (int i = 0; i < _stars.Length; i++) Box(_stars[i].rectTransform, width / 2 - 102 + i * 72, 64 * unit, 60, 64 * unit);
            float foxWidth = width < 400 ? 76 : 96;
            float details = foxWidth + 40;
            Box(_fox.rectTransform, 21, 148 * unit, foxWidth, 130 * unit);
            Box(_resultTime.rectTransform, details, 141 * unit, width - details - 25, 28 * unit);
            Box(_resultAccuracy.rectTransform, details, 169 * unit, width - details - 25, 31 * unit);
            Box(_resultStats.rectTransform, details, 202 * unit, width - details - 25, 121 * unit);
            Box(_resultValues.rectTransform, details, 202 * unit, width - details - 25, 121 * unit);
            Box(_resultNote.rectTransform, details, 326 * unit, width - details - 25, 27 * unit);
            _resultNote.fontSize = width < 400 ? 12 : 14;
            _resultStats.fontSize = _resultValues.fontSize = width < 400 ? 13 : 14;
            float actionWidth = _harder.gameObject.activeSelf ? (width - 62) / 2 : width - 48;
            Box(RectOf(_retry), 24, 358 * unit, actionWidth, 49 * unit);
            Box(RectOf(_harder), width - 24 - actionWidth, 358 * unit, actionWidth, 49 * unit);
            Box(RectOf(_map), 24, 414 * unit, width - 48, 49 * unit);
        }

        private void RenderTiles()
        {
            if (_items == null || _tile <= 0) return;
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i].gameObject.SetActive(i < _items.Count);
                _tiles[i].raycastTarget = !_demo && i < _items.Count;
                _tiles[i].rectTransform.localScale = Vector3.one;
            }
            RenderTileHighlights();
            if (_items.Count == 0) return;
            int settled = _demo ? _frames[_cursor].SettledFrom : _model.SettledFrom;
            int pair = _demo ? _frames[_cursor].Pair : -1;
            for (int slot = 0; slot < _items.Count; slot++)
            {
                BubbleItem item = _items[slot];
                var tile = _tiles[item.Id];
                var number = _numbers[item.Id];
                string art = slot >= settled ? (_demo ? "tile-settled" : "tile-correct")
                    : pair >= 0 && (slot == pair || slot == pair + 1) ? "tile-active" : "tile";
                if (_incorrect && (item.Id == _movingA || item.Id == _movingB)) art = "tile-retry";
                tile.sprite = _view.Sprite(art);
                // Keep the GameObject active so it still receives the end-drag event.
                tile.enabled = number.enabled = item.Id != _drag;
                number.text = item.Value.ToString();
                number.fontSize = Mathf.Clamp(_tile * .43f, 16, _demo ? DemoNumberSize : 64);
                number.rectTransform.offsetMin = new Vector2(0, _tile * .08f);
                PlaceTile(tile, slot * _pitch, 0);
            }
            if (_movingA >= 0) AnimateFlight(_flight);
        }

        private void RenderTileHighlights()
        {
            Transform focusTile = null;
            Transform dropTile = null;
            if (CanMove)
            {
                if (_drag >= 0) focusTile = _ghost.transform;
                if (_drag < 0 && _hoveredTile >= 0)
                {
                    int slot = _model.IndexOf(_hoveredTile);
                    if (slot >= 0 && slot < _model.SettledFrom) focusTile = _tiles[_hoveredTile].transform;
                }
                if (_drag >= 0 && _dropSlot >= 0 && _dropSlot < _model.SettledFrom)
                {
                    int id = _items[_dropSlot].Id;
                    if (id != _drag) dropTile = _tiles[id].transform;
                }
            }
            float gap = _pitch - _tile;
            PlaceHighlight(_focusCorners, focusTile, Mathf.Min(8, gap * .4f));
            PlaceHighlight(_dropOutline, dropTile, Mathf.Min(5, gap * .33f));
        }

        private void RenderDemo()
        {
            var frame = _frames[_cursor];
            _narration.text = Narration(frame);
            _stats.text = "Tổng số bước: <b>" + (frame.Comparisons + frame.Swaps) + "</b> bước";
            _steps.text = (_cursor + 1) + " / " + _frames.Count;
            RenderDemoProgress(_track, _fill, _cursor / (float)(_frames.Count - 1));
            _previous.interactable = _cursor > 0;
            Label(_play).text = frame.Kind == BubbleStepKind.Finished ? "Thử ngay" :
                _playing ? "Tạm dừng" : _cursor == 0 ? "Bắt đầu" : "Tiếp tục";
            _playIcon.sprite = _view.Sprite(_playing ? "icon-pause" : "icon-play");
            CenterButtonContent(_play, _playIcon, 23);
            _next.transform.Find("Icon").GetComponent<Image>().sprite = _view.Sprite(frame.Kind == BubbleStepKind.Finished ? "icon-replay" : "icon-next");
            _guide.gameObject.SetActive(frame.Pair >= 0);
            if (frame.Pair < 0) return;
            bool swap = frame.Kind != BubbleStepKind.Compare && frame.Left > frame.Right;
            string sign = frame.Kind == BubbleStepKind.Compare ? "?" : frame.Left > frame.Right ? ">" : frame.Left < frame.Right ? "<" : "=";
            _relation.text = frame.Left + " " + sign + " " + frame.Right;
            float center = frame.Pair * _pitch + (_pitch + _tile) / 2;
            float arcHeight = Mathf.Clamp(_tile * .64f, 30, 64);
            float arcWidth = _pitch + 20;
            float badgeWidth = _width <= 390 ? 65 : 92;
            float badgeHeight = _width <= 390 ? 34 : 46;
            _relation.fontSize = _width <= 390 ? 17 : 24;
            Box(_badge.rectTransform, center - badgeWidth / 2, -arcHeight - badgeHeight - 15, badgeWidth, badgeHeight);
            Box(_compareArrow.rectTransform, center - arcWidth / 2, -arcHeight - 6, arcWidth, arcHeight);
            Box(_swapUp.rectTransform, center - arcWidth / 2, -arcHeight - 6, arcWidth, arcHeight);
            Center(_swapDown.rectTransform, center - _boardWidth / 2, -_board.rect.height / 2 - 6 - arcHeight / 2, arcWidth, arcHeight);
            _compareArrow.gameObject.SetActive(!swap);
            _swapUp.gameObject.SetActive(swap);
            _swapDown.gameObject.SetActive(swap);
        }

        private static string Narration(BubbleStep frame)
        {
            switch (frame.Kind)
            {
                case BubbleStepKind.Introduction: return "So sánh từng cặp số cạnh nhau, từ trái sang phải.";
                case BubbleStepKind.Compare: return "Hai số cạnh nhau đã đúng thứ tự chưa?";
                case BubbleStepKind.Explain:
                    if (frame.Left > frame.Right) return "Số lớn đứng trước. Đổi chỗ hai số nhé!";
                    return frame.Left == frame.Right ? "Hai số bằng nhau. Giữ nguyên vị trí nhé." : "Cặp này đúng thứ tự rồi. Giữ nguyên nhé.";
                case BubbleStepKind.Swap: return "Số lớn hơn vừa tiến thêm một ô về cuối.";
                case BubbleStepKind.Keep: return frame.SettledFrom == 0 ? "Các cặp đều đúng thứ tự. Dãy đã xếp xong!" : "Các ô đã chốt ở cuối có thể bỏ qua.";
                case BubbleStepKind.PassFinished: return "Hết một lượt! Chốt số lớn nhất vừa đi về cuối.";
                default: return frame.Early ? "Cả lượt không cần đổi chỗ. Dãy đã xếp xong!" :
                    "Xếp xong rồi! Trường hợp xấu nhất cần O(n²) bước.";
            }
        }

        private void TogglePlayback()
        {
            if (_cursor == _frames.Count - 1) { StartChallenge(_services.Progress.NextBubbleLevel); return; }
            _playing = !_playing;
            _motionPaused = !_playing;
            if (_playing && _cursor == 0) ShowFrame(1, true);
            else { Sound("tap"); RenderDemo(); }
        }

        private void Step(int delta)
        {
            _playing = false;
            _motionPaused = false;
            int next = _cursor == _frames.Count - 1 && delta > 0 ? 0 : Mathf.Clamp(_cursor + delta, 0, _frames.Count - 1);
            ShowFrame(next, next != 0);
        }

        private void ShowFrame(int index, bool animate)
        {
            var previous = _frames[_cursor];
            _cursor = index;
            var frame = _frames[index];
            _items = frame.Items;
            _movingA = _movingB = -1;
            int swapPair = frame.Kind == BubbleStepKind.Swap ? frame.Pair : previous.Kind == BubbleStepKind.Swap ? previous.Pair : -1;
            if (animate && swapPair >= 0 && previous.Items[swapPair].Id != frame.Items[swapPair].Id)
                StartFlight(previous.Items[swapPair].Id, previous.Items[swapPair + 1].Id, swapPair, swapPair + 1, false);
            _nextFrame = frame.Kind == BubbleStepKind.Compare ? 1.1f : frame.Kind == BubbleStepKind.Explain ? 1.2f : 1.3f;
            _demoWave = frame.Kind == BubbleStepKind.Finished;
            if (_demoWave)
            {
                _playing = false;
                ResetWave();
            }
            RenderTiles();
            RenderDemo();
            if (!_demoWave)
                Sound(frame.Kind == BubbleStepKind.Introduction ? "tap" : frame.Kind == BubbleStepKind.Swap ? "bubble-swap" :
                    frame.Kind == BubbleStepKind.Keep ? "keep" : frame.Kind == BubbleStepKind.PassFinished ? "correct" : "scan");
        }

        internal void Pick(int id)
        {
            if (CanMove && _model.IndexOf(id) >= 0) Sound("tap");
        }

        internal void SetHover(int id, bool hovered)
        {
            if (hovered) _hoveredTile = id;
            else if (_hoveredTile == id) _hoveredTile = -1;
            RenderTileHighlights();
        }

        internal void BeginDrag(int id, PointerEventData input)
        {
            if (!CanMove || _drag >= 0) return;
            _drag = id;
            _ghost.sprite = _tiles[id].sprite;
            _ghostNumber.text = _numbers[id].text;
            _ghostNumber.fontSize = _numbers[id].fontSize;
            _ghostNumber.rectTransform.offsetMin = _numbers[id].rectTransform.offsetMin;
            _ghost.gameObject.SetActive(true);
            _ghost.transform.SetAsLastSibling();
            RenderTiles();
            Drag(id, input);
        }

        internal void Drag(int id, PointerEventData input)
        {
            if (_drag != id || !CanMove) return;
            Vector2 point = Pointer(input);
            PlaceTile(_ghost, point.x - _tile / 2, point.y + _tile * 104 / 192);
            int slot = Target(point);
            bool overTile = slot >= 0 && point.y <= 0 && point.y >= -_board.rect.height &&
                Mathf.Abs(point.x - slot * _pitch - _tile / 2) <= _tile / 2;
            int dropSlot = overTile ? slot : -1;
            if (dropSlot == _dropSlot) return;
            _dropSlot = dropSlot;
            RenderTileHighlights();
        }

        internal void Drop(int id, PointerEventData input)
        {
            if (_drag != id) return;
            int target = Target(Pointer(input));
            CancelDrag();
            RenderTiles();
            string method = input is ExtendedPointerEventData extended
                ? extended.pointerType == UIPointerType.Touch ? "touch" : extended.device is Pen ? "pen" : "mouse"
                : "mouse";
            Move(id, target, method);
        }

        internal void MoveAdjacent(int id, int direction)
        {
            if (CanMove && _drag < 0) Move(id, _model.IndexOf(id) + direction, "keyboard");
        }

        private Vector2 Pointer(PointerEventData input)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, input.position, input.pressEventCamera, out var point);
            return point + new Vector2(_boardWidth / 2, -_board.rect.height / 2);
        }

        private int Target(Vector2 point)
        {
            if (point.x < 0 || point.x > _boardWidth || point.y > 60 || point.y < -_board.rect.height - 60) return -1;
            return Mathf.Clamp(Mathf.RoundToInt((point.x - _tile / 2) / _pitch), 0, _items.Count - 1);
        }

        private void CancelDrag()
        {
            _drag = _dropSlot = -1;
            _ghost.gameObject.SetActive(false);
        }

        private void Move(int id, int target, string inputMethod)
        {
            if (!CanMove || target < 0 || target >= _items.Count) return;
            int from = _model.IndexOf(id);
            int other = _items[target].Id;
            var outcome = _attempt?.Move(_model, id, target, inputMethod, ElapsedMs) ?? _model.Move(id, target);
            if (outcome == BubbleMoveResult.Ignored) return;
            bool wrong = outcome == BubbleMoveResult.Incorrect;
            StartFlight(id, other, from, target, wrong);
            RenderTiles();
            Sound(wrong ? "retry" : "bubble-swap");
        }

        private void StartFlight(int a, int b, int from, int to, bool incorrect)
        {
            _movingA = a;
            _movingB = b;
            _from = from;
            _to = to;
            _incorrect = incorrect;
            _flight = 0;
            AnimateFlight(0);
        }

        private void UpdateFlight(float delta)
        {
            if (_movingA < 0) return;
            _flight += delta * (_demo ? Speeds[_speedIndex] : 1);
            float duration = _incorrect ? 1.36f : FlightDuration;
            if (_flight < duration) { AnimateFlight(_flight); return; }
            _movingA = _movingB = -1;
            RenderTiles();
            if (!_demo && _model.Finished) Finish();
        }

        private void AnimateFlight(float time)
        {
            float progress = !_incorrect ? Mathf.Clamp01(time / FlightDuration) :
                time < .8f ? Mathf.Clamp01(time / FlightDuration) : 1 - Mathf.Clamp01((time - .8f) / .56f);
            ArraySwapPath.Sample(progress, Mathf.Abs(_to - _from), _tile, _board.rect.height, _height,
                out float eased, out float arc, out float scale);
            float direction = _to > _from ? 1 : -1;
            PlaceTile(_tiles[_movingA], Mathf.Lerp(_from, _to, eased) * _pitch, arc * direction, scale);
            PlaceTile(_tiles[_movingB], Mathf.Lerp(_to, _from, eased) * _pitch, -arc * direction, scale);
        }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            ResetWave();
            _resultNote.text = "Bạn đã sắp xếp xong dãy số!";
            bool serverWin = _level == 2 && _attempt != null;
            bool queued = EndAttempt("completed");
            if (serverWin)
            {
                _reportAccountWin = queued;
                if (queued) RenderAccountResult();
                else _resultNote.text = "Đã thắng màn. Chưa lưu được lượt chơi để đồng bộ.";
                return;
            }
            try { _services.Progress.CompleteBubbleLevel(_level, recordGuestPractice: _services.Account?.IsSignedIn != true); }
            catch (Exception error)
            {
                Debug.LogException(error);
                _resultNote.text = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
            RenderLevelMarks();
        }

        private void RenderAccountResult()
        {
            if (!_reportAccountWin) return;
            string status = _services.Account.SyncStatus;
            _resultNote.text = string.IsNullOrEmpty(status) && _services.Progress.IsBubbleLevelCompleted(2)
                ? "Đã đồng bộ tiến độ tài khoản."
                : status ?? "Chưa đồng bộ được tiến độ.";
        }

        private void EndPreviousChallenge(string reason)
        {
            if (!_demo && !_waitingForChallenge && !_finished && _model?.Finished == true) Finish();
            EndAttempt("abandoned", reason);
        }

        private bool EndAttempt(string kind, string reason = null)
        {
            var attempt = _attempt;
            _attempt = null;
            _attemptPaused = false;
            if (attempt == null) return false;
            attempt.RecordLifecycle(kind, kind == "timed_out" ? (int)(TimeLimit * 1000) : ElapsedMs, reason);
            try
            {
                _services.Account.Queue(attempt);
                _ = _services.Account.SyncAsync();
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not queue Bubble attempt (" + error.GetType().Name + ").");
                return false;
            }
        }

        private void UpdateAttemptPause()
        {
            if (_attempt == null || _attemptPaused == Paused) return;
            _attemptPaused = Paused;
            string reason = _attemptPaused ? !_focused || _applicationPaused ? "hidden" : "settings" : null;
            _attempt.RecordLifecycle(_attemptPaused ? "pause" : "resume", ElapsedMs, reason);
        }

        private void RenderLevelMarks()
        {
            for (int i = 0; i < _levelMarks.Length; i++)
                _levelMarks[i].sprite = _view.Sprite(_services.Progress.IsBubbleLevelCompleted(i) ? "fill" : "level");
        }

        private void ResetWave()
        {
            _wave = 0;
            _waveSound = -1;
        }

        private void UpdateWave(float delta)
        {
            _wave += delta;
            for (int slot = 0; slot < _items.Count; slot++)
            {
                float phase = Mathf.Clamp01((_wave - slot * .085f) / .29f);
                _tiles[_items[slot].Id].rectTransform.localScale = Vector3.one * (1 + .09f * Mathf.Sin(phase * Mathf.PI));
            }
            int sounding = Mathf.Min(_items.Count - 1, Mathf.FloorToInt(_wave / .085f));
            if (sounding > _waveSound) { _waveSound = sounding; Sound("bubble-wave"); }
            if (_wave < .31f + (_items.Count - 1) * .085f) return;
            RenderTiles();
            Sound("finish");
            _demoWave = false;
            if (!_demo) ShowResult();
        }

        private void Timeout()
        {
            EndAttempt("timed_out", "timeout");
            _finished = _timedOut = true;
            _movingA = _movingB = -1;
            CancelDrag();
            RenderTiles();
            _audio.Stop();
            Sound("retry");
            _resultNote.text = "Thử lại để hoàn thành dãy trong thời gian quy định.";
            ShowResult();
        }

        private void ShowResult()
        {
            _resultTitle.text = _timedOut ? "Hết thời gian!" : "Mảng đã được sắp xếp!";
            _fox.sprite = _timedOut && _foxEncouraging ? _foxEncouraging : _foxHappy;
            _fox.enabled = _fox.sprite;
            int stars = _timedOut ? 0 : _elapsed <= 120 ? 3 : _elapsed <= 240 ? 2 : 1;
            for (int i = 0; i < _stars.Length; i++) _stars[i].sprite = _view.Sprite(i < stars ? "icon-star" : "icon-star-empty");
            _resultTime.text = "Thời gian: " + Clock(Mathf.FloorToInt(_elapsed));
            _resultAccuracy.text = "Độ chính xác: " + (_model.Accuracy * 100).ToString("0.#") + "%";
            _resultValues.text = _model.Steps + "\n" + _model.Swaps + " / " + _model.Mistakes +
                "\n" + _model.Comparisons + "\n" + _model.PassesCompared;
            _harder.gameObject.SetActive(!_timedOut && _level < 2);
            _retry.image.sprite = _view.Sprite(_harder.gameObject.activeSelf ? "button-primary" : "button");
            LayoutResult();
            _result.gameObject.SetActive(true);
        }

        private void ShowSettings()
        {
            _playing = false;
            _hoveredTile = -1;
            CancelDrag();
            RenderTiles();
            if (_demo) RenderDemo();
            _audio.Stop();
            Sound("ui-open");
            UpdateSoundControl();
            _settings.gameObject.SetActive(true);
            UpdateAttemptPause();
        }

        private void HideSettings()
        {
            _settings.gameObject.SetActive(false);
            UpdateAttemptPause();
            Sound("ui-close");
        }

        private void ToggleSound()
        {
            try
            {
                _services.Progress.SetSoundEnabled(!_services.Progress.SoundEnabled);
                _services.Audio.Enabled = _services.Progress.SoundEnabled;
                if (_services.Progress.SoundEnabled) Sound("tap");
                else _audio.Stop();
                UpdateSoundControl();
            }
            catch (Exception error) { Debug.LogException(error); }
        }

        private void UpdateSoundControl()
        {
            bool sound = _services.Progress.SoundEnabled;
            Label(_sound).text = sound ? "Âm thanh bật" : "Âm thanh tắt";
            _soundIcon.sprite = _view.Sprite(sound ? "icon-sound" : "icon-mute");
            CenterButtonContent(_sound, _soundIcon, 22);
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            UpdateAttemptPause();
            if (!focused) PauseInput();
        }

        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            UpdateAttemptPause();
            if (paused) PauseInput();
        }

        private void PauseInput()
        {
            if (_view == null) return;
            _audio.Stop();
            _hoveredTile = -1;
            CancelDrag();
            RenderTiles();
        }

        private void OnDestroy()
        {
            if (_services == null) return;
            _services.Progress.Changed -= RenderLevelMarks;
            if (_services.Account != null) _services.Account.SyncChanged -= RenderAccountResult;
        }

        private void Sound(string cue)
        {
            if (_services.Progress.SoundEnabled && _sounds.TryGetValue(cue, out var clip) && clip) _audio.PlayOneShot(clip);
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(TimeLimit - _elapsed);
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _clock.text = "Còn lại  <b><size=130%>" + Clock(seconds) + "</size></b>";
        }

        private void PlaceTile(Image image, float x, float y, float scale = 1)
        {
            float height = _tile * 104 / 96;
            float inset = (1 - scale) / 2;
            var rect = image.rectTransform;
            rect.localScale = Vector3.one * scale;
            Box(rect, x + _tile * inset, -y + height * inset, _tile, height);
        }
        private static string Clock(int seconds) => (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
    }
}

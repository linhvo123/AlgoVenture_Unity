using System;
using System.Collections.Generic;
using System.Threading;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AlgoVenture.Features.Learning
{
    internal sealed class CollectionLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private const int DefaultTimeLimit = 300;
        private const float DemoApproachDuration = .36f;
        private const float DemoReadingPause = 1.6f;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedLabels = { "1x", "1.5x", "2x" };

        private ApplicationServices _services;
        private ProgressService _progress;
        private CollectionLessonView _view;
        private CollectionExercise _state;
        private CollectionOperation _lesson;
        private CollectionOperation? _action, _lastDemoAction;
        private AudioSource _audio;
        private AudioClip _moveClip, _peekClip, _errorClip, _waveClip, _finishClip, _enqueueClip, _dequeueClip;
        private Guid _attemptId;
        private string _assignmentId;
        private readonly List<GameplayAction> _actions = new List<GameplayAction>();
        private CancellationTokenSource _challengeRequest;
        private string _challengeStatus;
        private int[] _deck;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private int _level, _cursor, _speed, _clockSeconds, _waveSound, _timeLimit;
        private float _elapsed, _motion, _demoDelay, _wave = -1;
        private bool _demo, _playing, _motionPaused, _wrong, _ended, _syncQueued;
        private bool _focused = true, _background;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen;
        private bool Queue => CollectionExercise.IsQueue(_lesson);
        private float WaveDuration => .25f + (_state.Size - 1) * .075f;

        internal void Open(ApplicationServices services, CollectionOperation lesson, LearningMode mode,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back, string assignmentId, string title)
        {
            _services = services;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _progress = services.Progress;
            _lesson = lesson;
            _assignmentId = assignmentId;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _moveClip = Resources.Load<AudioClip>(Queue ? "Queue/sfx-queue-land" : "Bubble/sfx-bubble-swap");
            _peekClip = Resources.Load<AudioClip>(Queue ? "Queue/sfx-queue-peek" : "Bubble/sfx-correct");
            if (Queue)
            {
                _enqueueClip = Resources.Load<AudioClip>("Queue/sfx-queue-in");
                _dequeueClip = Resources.Load<AudioClip>("Queue/sfx-queue-out");
            }
            _errorClip = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _waveClip = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _finishClip = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _view = new CollectionLessonView((RectTransform)transform, services, lesson, heading, body, happy, encouraging,
                Act, Step, TogglePlayback, CycleSpeed, back, () => StartChallenge(_level),
                () => StartChallenge(_level + 1));
            _view.SetTitle(title);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;

            if (mode == LearningMode.Demo)
            {
                _demo = true;
                _deck = new[] { 1, 2, 3, 4 };
                _state = new CollectionExercise(lesson, _deck.Length);
                Layout();
            }
            else StartChallenge(services.Progress.LessonStartingDifficulty(CollectionExercise.LessonId(lesson), _progress.NextCollectionLevel(lesson)));
        }

        private async void StartChallenge(int level)
        {
            if (_challengeRequest != null) return;
            var account = _services.Account;
            if (_assignmentId == null && (account?.IsSignedIn != true || level != 2))
            {
                _challengeStatus = null;
                BeginChallenge(level, CreateDeck(4 + level * 2), Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _challengeRequest = request;
            _challengeStatus = "Đang lấy đề từ máy chủ…";
            BeginChallenge(level, CreateDeck(8), Guid.Empty);
            try
            {
                if (account?.IsSignedIn != true) throw new GameServiceException("Hãy đăng nhập để nhận đề được giao.");
                var challenge = await account.IssueCollectionChallengeAsync(_lesson, _assignmentId, request.Token);
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = null;
                int issuedLevel = challenge.Difficulty switch { "easy" => 0, "medium" => 1, _ => 2 };
                BeginChallenge(issuedLevel, challenge.Input, Guid.Parse(challenge.ClientAttemptId), challenge.TimeLimitSeconds, serverIssued: true);
            }
            catch (Exception exception)
            {
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = exception is GameServiceException ? exception.Message : "Chưa lấy được đề Stack/Queue.";
                _challengeStatus += " Nhấn Chơi lại để thử lại.";
                Notice();
            }
            finally
            {
                if (ReferenceEquals(_challengeRequest, request)) _challengeRequest = null;
            }
        }

        private void BeginChallenge(int level, int[] deck, Guid attemptId, int? timeLimit = null, bool serverIssued = false)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _ended = _syncQueued = false;
            _level = level;
            _timeLimit = timeLimit ?? _progress.LessonTimeLimit(CollectionExercise.LessonId(_lesson), DefaultTimeLimit);
            _attemptId = attemptId;
            _deck = deck;
            _telemetry.Begin(CollectionExercise.LessonId(_lesson), level, 1, _assignmentId, attemptId, new { input = deck }, serverIssued: serverIssued);
            _actions.Clear();
            _state = new CollectionExercise(_lesson, _deck.Length);
            _action = null;
            _elapsed = 0;
            _clockSeconds = -1;
            _wave = -1;
            _view.Sync("");
            _view.HideResult();
            Layout();
            RenderClock();
            _view.RenderLevelMarks(level);
            Notice();
        }

        private static int[] CreateDeck(int count)
        {
            var values = new int[19];
            for (int i = 0; i < values.Length; i++) values[i] = i + 1;
            for (int i = 0; i < count; i++)
            {
                int j = UnityEngine.Random.Range(i, values.Length);
                (values[i], values[j]) = (values[j], values[i]);
            }
            Array.Resize(ref values, count);
            return values;
        }

        private void Update()
        {
            if (_view == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size || _lastCanvasScale != _view.CanvasScale) Layout();
            if (_view.SettingsOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                _view.ShowSettings(false);
            if (_challengeStatus != null) return;
            if (Paused)
            {
                if (_audio.isPlaying) _audio.Stop();
                return;
            }

            float delta = Time.unscaledDeltaTime;
            if (!_demo && !_ended)
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + delta);
                RenderClock();
                if (_elapsed >= _timeLimit)
                {
                    _ended = true;
                    _telemetry.End("timed_out");
                    _action = null;
                    _audio.Stop();
                    Sound(_errorClip);
                    RenderBoard();
                    _view.ShowResult(_state, _elapsed, 0, false);
                    return;
                }
            }

            if (_demo)
            {
                if (_motionPaused) return;
                delta *= Speeds[_speed];
            }

            if (_action is CollectionOperation action)
            {
                bool approaching = _motion < 0;
                _motion = Mathf.Min(1, _motion + delta / MotionDuration(action));
                if (approaching && _motion >= 0)
                {
                    RenderBoard();
                    PlayActionSound(action);
                }
                if (_motion >= 1) Land(action);
                else
                {
                    if (_motion >= 0) _view.Motion(action, _state, _deck, _wrong, _motion);
                    if (_demo) RenderDemoHand();
                }
            }
            else if (_wave >= 0 && _wave < WaveDuration)
            {
                _wave = Mathf.Min(_wave + delta, WaveDuration);
                _view.Wave(_wave);
                int sounding = Mathf.Min(_state.Size - 1, Mathf.FloorToInt(_wave / .075f));
                if (sounding != _waveSound) { _waveSound = sounding; Sound(_waveClip); }
                if (_wave >= WaveDuration)
                {
                    Sound(_finishClip);
                    if (_demo) RenderDemo();
                    else _view.ShowResult(_state, _elapsed, _elapsed <= _timeLimit * .4f ? 3 : _elapsed <= _timeLimit * .8f ? 2 : 1,
                        _assignmentId == null && _level < 2);
                }
            }
            else if (_demo && _playing && (_demoDelay -= delta) <= 0)
                BeginDemoStep(_cursor + 1);
        }

        private void Act(CollectionOperation action)
        {
            if (_demo || _challengeStatus != null || _ended || Paused || _action.HasValue || !_state.CanAttempt(action)) return;
            BeginAction(action);
        }

        private void BeginAction(CollectionOperation action)
        {
            _action = action;
            _wrong = CollectionExercise.IsRemoval(action) && _state.RejectsRemoval;
            if (!_demo) _telemetry.Action(CollectionExercise.IsPeek(action) ? "peek" : action.ToString().ToLowerInvariant(), _state.CardIndex(action), null, !_wrong, new { repeatedRead = CollectionExercise.IsPeek(action) && _state.EndWasRead });
            _motion = _demo ? -DemoApproachDuration / MotionDuration(action) : 0;
            RenderBoard();
            if (_demo) return;
            _view.Motion(action, _state, _deck, _wrong, 0);
            PlayActionSound(action);
        }

        private void PlayActionSound(CollectionOperation action)
        {
            if (_wrong) return;
            if (!Queue) _services.Audio.PlayTap();
            else if (!CollectionExercise.IsPeek(action))
                Sound(action == CollectionOperation.Enqueue ? _enqueueClip : _dequeueClip);
        }

        private float MotionDuration(CollectionOperation action)
        {
            if (_wrong) return .28f;
            if (CollectionExercise.IsPeek(action)) return .65f;
            return Queue ? 1.1f : .72f;
        }

        private void Land(CollectionOperation action)
        {
            int steps = _state.Steps;
            int index = _state.CardIndex(action);
            _state.Apply(action);

            if (!_demo && _state.Steps > steps)
                _actions.Add(new GameplayAction { Action = CollectionExercise.IsPeek(action) ? "peek" : action.ToString().ToLowerInvariant(), Index = index });
            _action = null;
            RenderBoard();
            Sound(_wrong ? _errorClip : CollectionExercise.IsPeek(action) ? _peekClip : _moveClip);
            if (_state.Finished)
            {
                _playing = false;
                _wave = 0;
                _waveSound = -1;
                if (!_demo)
                {
                    _ended = true;
                    SaveWin();
                }
            }
            if (_demo)
            {
                _demoDelay = DemoReadingPause;
                _lastDemoAction = action;
                RenderDemo();
            }
        }

        private void SaveWin()
        {
            try
            {
                var account = _services.Account;
                bool signedIn = account?.IsSignedIn == true;
                if (signedIn && (_assignmentId != null || _level == 2))
                {
                    account.QueueCompletion(_attemptId, CollectionExercise.LessonId(_lesson), _assignmentId, actions: _actions.ToArray());
                    _syncQueued = true;
                    RenderSync();
                }
                else _progress.CompleteCollectionLevel(_lesson, _level, !signedIn);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save " + CollectionExercise.LessonId(_lesson) + " progress (" + error.GetType().Name + ").");
                _view.Sync("Đã thắng màn. Chưa lưu được tiến độ.");
            }
            finally
            {
                _telemetry.End("completed");
                if (_syncQueued) _ = _services.Account.SyncAsync();
            }
        }

        private void RenderSync()
        {
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ??
                ((_assignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attemptId) : _progress.IsCollectionLevelCompleted(_lesson, 2)) ? "Đã đồng bộ tiến độ." : "Đang chờ đồng bộ."));
        }

        private void TogglePlayback()
        {
            if (!_demo || Paused) return;
            if (_state.Finished)
            {
                if (_wave >= WaveDuration) StartChallenge(_progress.NextCollectionLevel(_lesson));
                return;
            }
            _playing = !_playing;
            _motionPaused = !_playing;
            if (_motionPaused) _audio.Stop();
            if (_playing && _cursor == 0) BeginDemoStep(1);
            else RenderDemo();
        }

        private void Step(int direction)
        {
            if (!_demo || Paused) return;
            _audio.Stop();
            _playing = _motionPaused = false;
            if (direction > 0 && _cursor < _state.TotalSteps)
                BeginDemoStep(_cursor + 1);
            else
            {
                _cursor = direction > 0 ? 0 : Mathf.Max(0, _cursor - 1);
                RestoreDemo(_cursor);
                RenderBoard();
                RenderDemo();
            }
        }

        private void BeginDemoStep(int target)
        {
            RestoreDemo(target - 1);
            _cursor = target;
            BeginAction(_state.NextDemoOperation);
            RenderDemo();
        }

        private void RestoreDemo(int step)
        {
            _action = null;
            _lastDemoAction = null;
            _wave = -1;
            _state = new CollectionExercise(_lesson, _deck.Length);
            for (int i = 0; i < step; i++)
            {
                var action = _state.NextDemoOperation;
                _state.Apply(action);
                _lastDemoAction = action;
            }
        }

        private void CycleSpeed()
        {
            if (!_demo || Paused) return;
            _speed = (_speed + 1) % Speeds.Length;
            _services.Audio.PlayTap();
            RenderDemo();
        }

        private void Notice()
        {
            if (_challengeStatus != null)
            {
                _view.Notice(_challengeStatus);
                return;
            }
            string rule = _lesson switch
            {
                CollectionOperation.Push => $"PUSH lần lượt {_state.Size} thẻ vào ngăn xếp.",
                CollectionOperation.Pop => $"POP lần lượt {_state.Size} thẻ từ Top về khay.",
                CollectionOperation.Enqueue => $"ENQUEUE lần lượt {_state.Size} thẻ vào Rear.",
                CollectionOperation.Dequeue => $"DEQUEUE lần lượt {_state.Size} thẻ từ Front về khay.",
                CollectionOperation.PeekFront => $"PEEK đủ {_state.Size} thẻ. Đọc Front trước khi DEQUEUE.",
                _ => $"PEEK đủ {_state.Size} thẻ. Đọc Top trước khi POP."
            };
            _view.Notice(rule);
        }

        private void Layout()
        {
            _lastSize = ((RectTransform)transform).rect.size;
            _lastCanvasScale = _view.CanvasScale;
            if (_lastSize.x <= 0 || _lastSize.y <= 0) return;
            _view.Layout(_lastSize, _state.Size, _demo);
            RenderBoard();
            if (_action.HasValue && _motion >= 0) _view.Motion(_action.Value, _state, _deck, _wrong, _motion);
            if (_wave >= 0) _view.Wave(_wave);
            if (_demo) RenderDemo();
        }

        private void RenderBoard() => _view.RenderBoard(_state, _deck, !_demo && _challengeStatus == null && !_ended && !_action.HasValue,
            _wrong || _motion < 0 ? null : _action);

        private void RenderDemo()
        {
            _view.Notice(DemoNarration());
            _view.DemoControls(_cursor, _state.TotalSteps, _state.Steps, _playing, _state.Finished, _wave >= WaveDuration, SpeedLabels[_speed]);
            RenderDemoHand();
        }

        private string DemoNarration()
        {
            if (_cursor == 0)
                return _lesson switch
                {
                    CollectionOperation.Push => "Stack giống chồng đĩa. PUSH đặt thẻ lên trên cùng, ở vị trí gọi là Top.",
                    CollectionOperation.Pop => "Stack chỉ lấy thẻ từ Top. Thẻ vào sau nằm trên cùng nên được lấy trước (LIFO).",
                    CollectionOperation.Enqueue => "Queue giống hàng chờ mua vé. ENQUEUE thêm thẻ vào cuối hàng, gọi là Rear.",
                    CollectionOperation.Dequeue => "Front là đầu hàng, nơi thẻ vào sớm nhất đang chờ. DEQUEUE luôn lấy thẻ từ đây.",
                    CollectionOperation.PeekFront => "Muốn biết thẻ nào sẽ ra tiếp theo, dùng PEEK để đọc thẻ ở Front.",
                    _ => "Muốn xem thẻ trên cùng mà vẫn giữ nguyên chồng thẻ, dùng PEEK ở Top."
                };

            if (_state.Finished)
                return _lesson switch
                {
                    CollectionOperation.Push => $"Thẻ {_deck[^1]} vào sau cùng nên nằm ở Top và sẽ ra trước. Đó là LIFO.",
                    CollectionOperation.Pop => $"Thẻ ra từ {_deck[^1]} đến {_deck[0]}, ngược thứ tự lúc vào. Stack đã rỗng.",
                    CollectionOperation.Enqueue => $"Front là {_deck[0]}, Rear là {_deck[^1]}. Thẻ {_deck[0]} vào trước nên sẽ ra trước. Đó là FIFO.",
                    CollectionOperation.Dequeue => $"Thẻ ra theo thứ tự {string.Join(" → ", _deck)}, đúng thứ tự lúc vào (FIFO). Queue đã rỗng.",
                    CollectionOperation.PeekFront => $"PEEK đọc được {_deck[_state.ReadIndex]}. Queue vẫn còn một thẻ vì PEEK chỉ đọc.",
                    _ => $"PEEK đọc được {_deck[_state.ReadIndex]}. Stack vẫn còn một thẻ vì PEEK chỉ đọc."
                };

            if (_action is not CollectionOperation action) return DemoResultNarration();

            int value = _deck[_state.CardIndex(action)];
            return action switch
            {
                CollectionOperation.Push when _state.Count == 0 => $"PUSH thẻ {value} vào Stack đang rỗng.",
                CollectionOperation.Push => $"Thẻ {value} vào sau nên nằm trên thẻ {_deck[_state.ReadIndex]}.",
                CollectionOperation.Pop when _lesson == CollectionOperation.Peek => $"Muốn xem thẻ bên dưới, trước hết phải POP thẻ {value}.",
                CollectionOperation.Pop => $"Thẻ {value} được lấy trước vì đang nằm trên cùng.",
                CollectionOperation.Enqueue when _state.Count == 0 => $"Thẻ {value} là thẻ đầu tiên vào hàng.",
                CollectionOperation.Enqueue => $"Thẻ {value} đến sau {_deck[_state.LastIndex]} nên xếp ngay sau thẻ đó.",
                CollectionOperation.Dequeue when _lesson == CollectionOperation.PeekFront => $"Muốn PEEK đọc thẻ kế tiếp, phải DEQUEUE thẻ {value} ở Front.",
                CollectionOperation.Dequeue => $"Thẻ {value} đã chờ lâu nhất nên được lấy khỏi Front trước.",
                CollectionOperation.PeekFront => $"PEEK đọc thẻ {value} ở Front. Thẻ này vẫn đứng đầu hàng.",
                _ => $"PEEK đọc thẻ {value} ở Top. Thẻ này vẫn nằm trên cùng."
            };
        }

        private string DemoResultNarration()
        {
            int end = _deck[_state.ReadIndex];
            return _lastDemoAction switch
            {
                CollectionOperation.Push => $"Top giờ là {end}. Đây là thẻ sẽ được POP trước.",
                CollectionOperation.Pop => $"Top chuyển sang {end}, thẻ ngay dưới thẻ vừa lấy ra.",
                CollectionOperation.Enqueue when _state.Count == 1 => $"Chỉ có thẻ {end}, nên nó vừa là Front (đầu hàng), vừa là Rear (cuối hàng).",
                CollectionOperation.Enqueue => $"Rear đổi thành {_deck[_state.LastIndex]}. Thẻ {end} vẫn ở Front vì đã vào trước.",
                CollectionOperation.Dequeue when _state.Count == 1 => $"Chỉ còn thẻ {end}, nên Front và Rear cùng chỉ thẻ này.",
                CollectionOperation.Dequeue => $"Front chuyển sang {end}, thẻ chờ lâu nhất còn lại. Rear giữ nguyên.",
                CollectionOperation.PeekFront => $"PEEK trả về {end}. Front giữ nguyên và Queue vẫn có {_state.Count} thẻ.",
                _ => $"PEEK trả về {end}. Top giữ nguyên và Stack vẫn có {_state.Count} thẻ."
            };
        }

        private void RenderDemoHand()
        {
            if (_state.Finished)
            {
                _view.HideDemoHand();
                return;
            }
            var action = _action ?? _state.NextDemoOperation;
            float time = _action.HasValue ? _motion * MotionDuration(action) : -DemoApproachDuration;
            _view.DemoHand(action, _lastDemoAction, Mathf.InverseLerp(-DemoApproachDuration, 0, time), time);
        }

        private void RenderClock()
        {
            int seconds = Mathf.CeilToInt(_timeLimit - _elapsed);
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _view.Clock(seconds);
        }

        private void Sound(AudioClip clip)
        {
            if (_progress.SoundEnabled && clip) _audio.PlayOneShot(clip);
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!focused && _audio) _audio.Stop();
        }

        private void OnApplicationPause(bool paused)
        {
            _background = paused;
            if (paused && _audio) _audio.Stop();
        }

        private void OnDestroy()
        {
            _challengeRequest?.Cancel();
            _challengeRequest = null;
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

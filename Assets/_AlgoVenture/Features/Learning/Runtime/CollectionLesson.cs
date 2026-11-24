using System;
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
        private CollectionExercise _motionStart;
        private CollectionOperation _lesson;
        private CollectionOperation? _action, _lastDemoAction;
        private AudioSource _audio;
        private AudioClip _moveClip, _peekClip, _errorClip, _waveClip, _finishClip, _enqueueClip, _dequeueClip;
        private Guid _attemptId;
        private string _assignmentId;
        private PreviewLessonConfiguration _preview;
        private int[] _deck;
        private Vector2 _lastSize;
        private float _lastCanvasScale;
        private int _cursor, _speed, _clockSeconds, _waveSound, _timeLimit;
        private float _elapsed, _motion, _demoDelay, _wave = -1;
        private bool _demo, _playing, _motionPaused, _wrong, _ended, _syncQueued;
        private bool _focused = true, _background;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen || _view.ConfirmationOpen;
        private bool Queue => CollectionExercise.IsQueue(_lesson);
        private float WaveDuration => .25f + (_state.Size - 1) * .075f;

        internal void Open(ApplicationServices services, CollectionOperation lesson, LearningMode mode,
            TMP_FontAsset heading, TMP_FontAsset body, Sprite happy, Sprite encouraging, Action back, string assignmentId, string title)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back);
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, StartChallenge);
            _progress = services.Progress;
            _lesson = lesson;
            _assignmentId = assignmentId;
            _preview = services.PendingLesson?.Preview?.Configuration(CollectionExercise.LessonId(lesson));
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
                Act, Step, TogglePlayback, CycleSpeed, back, Restart,
                StartChallenge);
            _view.SetTitle(title);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;

            if (mode == LearningMode.Demo)
            {
                _demo = true;
                _deck = new[] { 1, 2, 3, 4 };
                _state = new CollectionExercise(lesson, _deck.Length);
                Layout();
            }
            else StartChallenge();
        }

        private void Restart()
        {
            if (!_demo) { StartChallenge(); return; }
            _audio.Stop();
            _playing = _motionPaused = false;
            _cursor = 0;
            RestoreDemo(0);
            RenderBoard();
            RenderDemo();
        }

        private void StartChallenge()
            => LessonChallengeLoader.Run(this, _services.Account, CollectionExercise.LessonId(_lesson), 0, _assignmentId, true,
                BeginChallenge);

        private void BeginChallenge(LessonChallenge challenge)
        {
            _audio.Stop();
            _demo = _playing = _motionPaused = _ended = _syncQueued = false;
            _timeLimit = _preview?.TimeLimitSeconds ?? (challenge?.TimeLimitSeconds > 0
                ? challenge.TimeLimitSeconds : _progress.LessonTimeLimit(CollectionExercise.LessonId(_lesson), DefaultTimeLimit, 0));
            _attemptId = challenge?.AttemptId ?? Guid.NewGuid();
            _deck = _preview?.Input != null ? (int[])_preview.Input.Clone() : challenge?.Input ?? CreateDeck(4);
            _telemetry.Begin(CollectionExercise.LessonId(_lesson), 0, 1,
                _assignmentId, _attemptId, new { input = _deck, collectionRulesVersion = CollectionExercise.IsPeek(_lesson) ? CollectionExercise.DrainPeekRulesVersion : 1 },
                serverIssued: challenge != null);
            _state = new CollectionExercise(_lesson, _deck.Length);
            _action = null;
            _motionStart = null;
            _elapsed = 0;
            _clockSeconds = -1;
            _wave = -1;
            _view.Sync("");
            _view.HideResult();
            Layout();
            RenderClock();
            Notice();
        }

        internal static int[] CreateDeck(int count)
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
                if (LessonTiming.Expired(_elapsed, _timeLimit, _state.Mistakes))
                {
                    _ended = true;
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    _action = null;
                    _motionStart = null;
                    _audio.Stop();
                    Sound(_errorClip);
                    RenderBoard();
                    _view.ShowResult(_state, LessonTiming.Used(_elapsed, _timeLimit, _state.Mistakes), 0, false);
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
                    if (_motion >= 0) _view.Motion(action, _motionStart ?? _state, _deck, _wrong, _motion);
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
                    else _view.ShowResult(_state, LessonTiming.Used(_elapsed, _timeLimit, _state.Mistakes), LessonTiming.Stars(_elapsed, _timeLimit, _state.Mistakes),
                        false);
                }
            }
            else if (_demo && _playing && (_demoDelay -= delta) <= 0)
                BeginDemoStep(_cursor + 1);
        }

        private void Act(CollectionOperation action)
        {
            if (_demo || _ended || Paused || _action.HasValue || !_state.CanAttempt(action)) return;
            BeginAction(action);
        }

        private void BeginAction(CollectionOperation action)
        {
            _action = action;
            _wrong = CollectionExercise.IsRemoval(action) && _state.RejectsRemoval;
            if (!_demo)
            {
                _telemetry.Action(CollectionExercise.ActionName(action), _state.CardIndex(action), null, !_wrong);
                _motionStart = _state.Snapshot();
                ApplyAction(action);
            }
            _motion = _demo ? -DemoApproachDuration / MotionDuration(action) : 0;
            RenderBoard();
            if (_demo) return;
            _view.Motion(action, _motionStart, _deck, _wrong, 0);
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

        private void ApplyAction(CollectionOperation action)
        {
            _state.Apply(action);
            if (!_demo && !_ended && _state.Finished)
            {
                _ended = true;
                SaveWin();
            }
        }

        private void Land(CollectionOperation action)
        {
            if (_motionStart == null) ApplyAction(action);
            _motionStart = null;
            _action = null;
            RenderBoard();
            Sound(_wrong ? _errorClip : CollectionExercise.IsPeek(action) ? _peekClip : _moveClip);
            if (_state.Finished)
            {
                _wave = 0;
                _waveSound = -1;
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
                if (signedIn)
                {
                    account.QueueCompletion(_attemptId, CollectionExercise.LessonId(_lesson), _assignmentId, actions: _state.CopyActions());
                    _syncQueued = true;
                    RenderSync();
                }
                else if (_assignmentId == null) _progress.CompleteLesson(CollectionExercise.LessonId(_lesson), recordGuestPractice: true);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save " + CollectionExercise.LessonId(_lesson) + " progress (" + error.GetType().Name + ").");
                _view.Sync("Đã thắng màn. Chưa lưu được tiến độ.");
            }
            finally
            {
                _telemetry.Complete(_elapsed, _view.VisibleTimeScore);
                if (_syncQueued) _ = _services.Account.SyncAsync();
            }
        }

        private void RenderSync()
        {
            if (!_syncQueued) return;
            _view.Sync(_services.Account.SyncStatus ??
                ((_assignmentId != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attemptId) : _progress.IsCompleted(CollectionExercise.LessonId(_lesson))) ? null : "Đang chờ đồng bộ."));
        }

        private void TogglePlayback()
        {
            if (!_demo || Paused) return;
            if (_state.Finished)
            {
                if (_wave < WaveDuration) return;
                if (AtComplexity) StartChallenge();
                else BeginDemoStep(_state.TotalSteps + 1);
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
            if (direction > 0 && !AtComplexity)
            {
                if (_cursor < _state.TotalSteps || _wave >= WaveDuration)
                    BeginDemoStep(_cursor + 1);
            }
            else
            {
                _cursor = direction > 0 ? 0 : Mathf.Max(0, _cursor - 1);
                RestoreDemo(_cursor);
                if (_state.Finished) _wave = WaveDuration;
                RenderBoard();
                RenderDemo();
            }
        }

        private void BeginDemoStep(int target)
        {
            if (target > _state.TotalSteps)
            {
                _cursor = target;
                _playing = false;
                RenderDemo();
                return;
            }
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
            string rule = _lesson switch
            {
                CollectionOperation.Push => $"PUSH lần lượt {_state.Size} thẻ vào ngăn xếp.",
                CollectionOperation.Pop => $"POP lần lượt {_state.Size} thẻ từ Top về khay.",
                CollectionOperation.Enqueue => $"ENQUEUE lần lượt {_state.Size} thẻ vào Rear.",
                CollectionOperation.Dequeue => $"DEQUEUE lần lượt {_state.Size} thẻ từ Front về khay.",
                CollectionOperation.PeekFront => "PEEK để xem thẻ ở Front, rồi DEQUEUE để lấy ra. Lặp lại đến khi hàng đợi rỗng.",
                _ => "PEEK để xem thẻ ở Top, rồi POP để lấy ra. Lặp lại đến khi ngăn xếp rỗng."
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
            if (_action.HasValue && _motion >= 0) _view.Motion(_action.Value, _motionStart ?? _state, _deck, _wrong, _motion);
            if (_wave >= 0) _view.Wave(_wave);
            if (_demo) RenderDemo();
        }

        private void RenderBoard() => _view.RenderBoard(_motionStart ?? _state, _deck, !_demo && !_ended && !_action.HasValue,
            _wrong || _motion < 0 ? null : _action);

        private bool AtComplexity => _cursor > _state.TotalSteps;

        private void RenderDemo()
        {
            _view.Notice(AtComplexity ? DemoComplexity.Text(CollectionExercise.LessonId(_lesson)) : DemoNarration());
            _view.DemoControls(_cursor, _state.TotalSteps + 1, _state.Steps, _playing, AtComplexity, _wave >= WaveDuration, SpeedLabels[_speed]);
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
                    CollectionOperation.PeekFront => $"Đã PEEK và DEQUEUE đủ {_state.Size} thẻ từ Front. Hàng đợi đã rỗng.",
                    _ => $"Đã PEEK và POP đủ {_state.Size} thẻ từ Top. Ngăn xếp đã rỗng."
                };

            if (_action is not CollectionOperation action) return DemoResultNarration();

            int value = _deck[_state.CardIndex(action)];
            return action switch
            {
                CollectionOperation.Push when _state.Count == 0 => $"PUSH thẻ {value} vào Stack đang rỗng.",
                CollectionOperation.Push => $"Thẻ {value} vào sau nên nằm trên thẻ {_deck[_state.ReadIndex]}.",
                CollectionOperation.Pop when _lesson == CollectionOperation.Peek => $"POP lấy thẻ {value} vừa xem ra khỏi ngăn xếp.",
                CollectionOperation.Pop => $"Thẻ {value} được lấy trước vì đang nằm trên cùng.",
                CollectionOperation.Enqueue when _state.Count == 0 => $"Thẻ {value} là thẻ đầu tiên vào hàng.",
                CollectionOperation.Enqueue => $"Thẻ {value} đến sau {_deck[_state.LastIndex]} nên xếp ngay sau thẻ đó.",
                CollectionOperation.Dequeue when _lesson == CollectionOperation.PeekFront => $"DEQUEUE lấy thẻ {value} vừa xem ra khỏi hàng đợi.",
                CollectionOperation.Dequeue => $"Thẻ {value} đã chờ lâu nhất nên được lấy khỏi Front trước.",
                CollectionOperation.PeekFront => "PEEK lật thẻ ở Front. Thẻ này vẫn đứng đầu hàng.",
                _ => "PEEK lật thẻ ở Top. Thẻ này vẫn nằm trên cùng."
            };
        }

        private string DemoResultNarration()
        {
            int end = _deck[_state.ReadIndex];
            return _lastDemoAction switch
            {
                CollectionOperation.Push => $"Top giờ là {end}. Đây là thẻ sẽ được POP trước.",
                CollectionOperation.Pop when _lesson == CollectionOperation.Peek => "Thẻ kế tiếp đã ở Top. Dùng PEEK để xem giá trị.",
                CollectionOperation.Pop => $"Top chuyển sang {end}, thẻ ngay dưới thẻ vừa lấy ra.",
                CollectionOperation.Enqueue when _state.Count == 1 => $"Chỉ có thẻ {end}, nên nó vừa là Front (đầu hàng), vừa là Rear (cuối hàng).",
                CollectionOperation.Enqueue => $"Rear đổi thành {_deck[_state.LastIndex]}. Thẻ {end} vẫn ở Front vì đã vào trước.",
                CollectionOperation.Dequeue when _lesson == CollectionOperation.PeekFront => "Thẻ kế tiếp đã ở Front. Dùng PEEK để xem giá trị.",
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
            int seconds = Mathf.CeilToInt(LessonTiming.Remaining(_elapsed, _timeLimit, _state.Mistakes));
            if (_clockSeconds == seconds) return;
            _clockSeconds = seconds;
            _view.Clock(seconds, _timeLimit);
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
            if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync;
        }
    }
}

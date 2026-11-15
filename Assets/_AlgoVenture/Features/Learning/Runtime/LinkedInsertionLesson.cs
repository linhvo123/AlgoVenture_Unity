using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedInsertionLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private const float LossDuration = 3.3f, WaveGap = .15f, WavePulse = .52f;
        private float _timeLimit = 300;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private enum Pick { None, Node, Link, Pointer }

        private ProgressService _progress;
        private IAudioService _gameAudio;
        private IAccountGame _account;
        private string _lessonId, _assignment;
        private int _assignmentStage;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private LinkedInsertion _round;
        private IReadOnlyList<LinkedInsertion.DemoFrame> _frames;
        private Guid _attempt;
        private readonly LinkedStageChallenge _challenge = new();
        private AudioSource _audio;
        private AudioClip _pickSound, _placeSound, _wrongSound, _waveSound, _finishSound;
        private bool _demo, _playing, _demoPaused, _focused = true, _appPaused, _timedOut, _queued;
        private int _step, _speed, _mistakes, _clockSeconds, _waveNote;
        private float _elapsed, _frameTime, _waveTime, _lossTime;
        private LinkedInsertion.Edit _rejectedEdit;
        private int _lossSource;
        private int? _lossTarget;
        private Pick _pick;
        private int _selection, _dragPointer, _hoverGap = -1;
        private bool _dragging;
        private Vector2 _dragPoint;

        private bool Paused => _telemetry?.LimitReached == true || _challenge.Status != null || !_focused || _appPaused || _settings.gameObject.activeSelf;
        private bool IsDeletion => _lessonId == LinkedInsertion.DeletionLessonId;
        private bool IsReversal => _lessonId == LinkedReversal.LessonId;
        private int Stage => IsReversal ? _reversal.Values.Count - 2 : _round.Stage;
        private int LaunchStage => _assignment == null ? _progress.NextLinkedStage(_lessonId) : _assignmentStage;
        private bool StageAccepted => _assignment == null
            ? _progress.IsLinkedStageCompleted(_lessonId, Stage)
            : _queued && _account.IsAssignmentAttemptAccepted(_attempt);
        private bool Finished => IsReversal ? _reversal.Finished : _round.Finished;
        private bool Ready => _round != null || _reversal != null;
        private int DemoCount => IsReversal ? _reversalFrames.Count : _frames.Count;
        private bool DemoDone => _demo && _step == DemoCount - 1 && (!IsReversal || ReversalReleased);
        private bool CanEdit => !_demo && !Paused && !_timedOut && !Finished && _rejectedEdit.Lost == null && _reversalRejected == null;
        private LinkedInsertion.DemoFrame Frame => _frames[_step];
        private LinkedInsertion Shown => _demo ? Frame.State : _round;

        internal static string TitleFor(string lessonId) => lessonId switch
        {
            LinkedInsertion.DeletionLessonId => "Linked List Deletion",
            LinkedReversal.LessonId => "Linked List Reversal",
            _ => "Linked List Insertion"
        };

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _progress = services.Progress;
            _timeLimit = _progress.LessonTimeLimit(launch.LessonId, 300);
            _gameAudio = services.Audio;
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => Begin(Stage));
            _lessonId = launch.LessonId;
            _assignment = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _assignmentStage = launch.AssignmentStage;
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, TitleFor(_lessonId));
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _pickSound = Resources.Load<AudioClip>("Bubble/sfx-tap");
            _placeSound = Resources.Load<AudioClip>("LinkedTraversal/sfx-step");
            _wrongSound = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _waveSound = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _finishSound = Resources.Load<AudioClip>("Bubble/sfx-finish");
            Build(services, back, happy, encouraging);
            _title.text = launch.Title;
            _progress.Changed += SyncResult;
            if (_account != null) _account.SyncChanged += SyncResult;
            Begin(LaunchStage, launch.Mode == LearningMode.Demo);
        }

        private void Begin(int stage, bool demo = false) =>
            _challenge.Start(_account, _lessonId, stage, demo, _assignment, BeginRound, RenderClock);

        private void BeginRound(int stage, bool demo, Guid attempt)
        {
            _audio.Stop();
            _demo = demo;
            if (IsReversal) BeginReversal(stage);
            else
            {
                _round = new LinkedInsertion(stage, IsDeletion);
                _frames = demo ? LinkedInsertion.Demo(stage, IsDeletion) : null;
            }
            _attempt = attempt;
            object snapshot = IsReversal
                ? new { stage, values = _reversal.Values, head = _reversal.Head, links = _reversal.Values.ToDictionary(value => value, value => _reversal.Link(value)) }
                : new { stage, values = _round.Slots, head = _round.Head, supply = _round.Supply, removalTargets = _round.RemovalTargets, links = _round.Slots.ToDictionary(value => value, value => _round.Destination(value)) };
            _telemetry.Begin(_lessonId, stage - 1, stage, _assignment, attempt, snapshot, demo, serverIssued: true);
            _playing = _demoPaused = _timedOut = _queued = false;
            _step = _mistakes = _waveNote = 0;
            _elapsed = _frameTime = _waveTime = _lossTime = 0;
            _clockSeconds = -1;
            _rejectedEdit = default;
            ClearInput();
            if (IsDeletion) ResetDeletion();
            _result.Hide();
            _result.Sync = "";
            if (IsReversal) EnsureReversalNodes();
            else EnsureNodes();
            Layout();
        }

        private void Update()
        {
            if (!Ready) return;
            if (_size != ((RectTransform)transform).rect.size || _canvasScale != _canvas.scaleFactor)
            {
                ClearInput();
                Layout();
            }
            if (Paused || _result.IsOpen) return;

            float dt = Time.unscaledDeltaTime;
            if (_demo)
            {
                if (_demoPaused) return;
                float before = _frameTime;
                _frameTime += dt * Speeds[_speed];
                if (IsReversal && _step > 0 && before < ReversalRelease && ReversalReleased)
                {
                    Sound(_placeSound);
                    Render();
                }
                if (IsReversal && DemoDone)
                    AdvanceWave(_frameTime - ReversalRelease, _reversal.Values.Count);
                if (_playing && _step < DemoCount - 1 && _frameTime >= (IsReversal ? 2.2f : Frame.Seconds)) Step(1, true);
                RenderBoard(dt);
                return;
            }

            if (Finished)
            {
                _waveTime += dt;
                int count = IsReversal ? _reversal.Values.Count : _round.Slots.Count;
                AdvanceWave(_waveTime, count);
                float duration = IsReversal ? ReversalWaveDelay + count * ReversalWaveGap + .45f : count * WaveGap + WavePulse;
                if (_waveTime >= duration) ShowWin();
            }
            else
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + dt);
                RenderClock();
                if (_elapsed >= _timeLimit)
                {
                    _timedOut = true;
                    _telemetry.End("timed_out");
                    _rejectedEdit = default;
                    _reversalRejected = null;
                    ClearInput();
                    Sound(_wrongSound);
                    _result.Show("Hết giờ!", _elapsed, 0, false, note: "Thử lại để hoàn thành trong thời gian quy định.");
                    Render();
                    return;
                }
                if (_rejectedEdit.Lost != null && (_lossTime += dt) >= LossDuration)
                {
                    _rejectedEdit = default;
                    Render();
                }
                if (_reversalRejected != null && (_lossTime += dt) >= LossDuration)
                {
                    _reversalRejected = null;
                    Render();
                }
            }
            if (IsDeletion) AdvanceDiscard(dt);
            if (_boardMoving || _dragging || Finished || _rejectedEdit.Lost != null || _reversalRejected != null || DiscardAnimating)
                RenderBoard(dt);
        }

        private void Step(int direction, bool auto = false)
        {
            _step = Mathf.Clamp(_step + direction, 0, DemoCount - 1);
            _playing = auto && _step < DemoCount - 1;
            _demoPaused = false;
            _frameTime = 0;
            if (IsReversal) _waveNote = 0;
            Sound(!IsReversal && (Frame.Motion is LinkedInsertion.Gesture.DropLink or LinkedInsertion.Gesture.DropNode) ? _placeSound : _pickSound);
            Render();
        }

        private void AdvanceWave(float time, int count)
        {
            float delay = IsReversal ? ReversalWaveDelay : 0;
            float gap = IsReversal ? ReversalWaveGap : WaveGap;
            while (_waveNote <= count && time >= delay + _waveNote * gap)
            {
                Sound(_waveSound);
                _waveNote++;
            }
        }

        private void TogglePlayback()
        {
            if (DemoDone) { Begin(LaunchStage); return; }
            _playing = !_playing;
            _demoPaused = !_playing;
            Render();
        }

        private void Select(Pick kind, int value)
        {
            if (!CanEdit || _dragging) return;
            if (_pick != kind || _selection != value) Sound(_pickSound);
            _pick = kind;
            _selection = value;
            Render();
        }

        private void TapTarget(int? value, int? incoming = null)
        {
            if (!CanEdit) return;
            if (_pick == Pick.Link && (_selection != incoming || !incoming.HasValue))
                Connect(_selection, value);
            else if (incoming.HasValue)
                Select(Pick.Link, incoming.Value);
        }

        private void TapNode(int value)
        {
            if (IsDeletion && _pick != Pick.Link) Select(Pick.Node, value);
            else TapTarget(value);
        }

        private void Place(int value, int slot, Vector2 start)
        {
            if (!CanEdit) return;
            ClearInput();
            bool accepted = _round.Place(value, slot);
            _telemetry.Action("place", value, slot, accepted);
            if (!accepted)
            {
                Reject();
                return;
            }
            _challenge.Actions.Add(new GameplayAction { Action = "place", Index = value, Target = slot });
            _positions[value] = start;
            Sound(_placeSound);
            Render();
        }

        private void Connect(int source, int? value)
        {
            if (!CanEdit) return;
            ClearInput();
            var edit = _round.Connect(source, value);
            _telemetry.Action("connect", source, value ?? 0, edit.Changed, new { reason = edit.Error });
            if (edit.Error != null)
            {
                _rejectedEdit = edit;
                _lossSource = source;
                _lossTarget = value;
                _lossTime = 0;
                Reject();
                return;
            }
            if (edit.Changed)
            {
                _challenge.Actions.Add(new GameplayAction { Action = "connect", Index = source, Target = value ?? 0 });
                Sound(_placeSound);
            }
            Render();
        }

        private void Reject()
        {
            _mistakes++;
            Sound(_wrongSound);
            Render();
        }

        private bool BeginDrag(PointerEventData data, Pick kind, int? value)
        {
            if (!CanEdit || _dragging || !value.HasValue || data.button != PointerEventData.InputButton.Left) return false;
            _pick = kind;
            _selection = value.Value;
            _dragPointer = data.pointerId;
            _dragging = true;
            Sound(_pickSound);
            MoveDrag(data);
            return true;
        }

        private void MoveDrag(PointerEventData data)
        {
            if (!_dragging || _dragPointer != data.pointerId) return;
            if (!CanEdit) { ClearInput(); return; }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, data.position, data.pressEventCamera, out Vector2 local)) return;
            _dragPoint = new Vector2(local.x - _board.rect.xMin, _board.rect.yMax - local.y);
            _hoverGap = !IsDeletion && _pick == Pick.Node ? FindGap(_dragPoint) : -1;
            RenderBoard(0);
        }

        private void EndDrag(PointerEventData data)
        {
            if (!_dragging || _dragPointer != data.pointerId) return;
            MoveDrag(data);
            if (!CanEdit || !_dragging) return;

            if (IsReversal) EndReversalDrag();
            else if (_pick == Pick.Node)
            {
                if (IsDeletion) DropIntoBin();
                else if (_hoverGap >= 0) Place(_selection, _hoverGap, _dragPoint);
                else { _telemetry.Action("place", _selection, -1, false, new { reason = "outside-drop-zone" }); ClearInput(); Reject(); }
            }
            else if (FindLinkTarget(_dragPoint, out var value))
                Connect(_selection, value);
            else
            {
                _telemetry.Action("connect", _selection, null, false, new { reason = "outside-drop-zone" });
                ClearInput();
                Reject();
            }
        }

        private void ClearInput()
        {
            _pick = Pick.None;
            _dragging = false;
            _hoverGap = -1;
            _pressedLinkSource = null;
        }

        private GameplayAction[] CompletionActions()
        {
            if (!IsReversal) return _challenge.Actions.ToArray();
            var actions = new List<GameplayAction> { new GameplayAction { Action = "head", Index = _reversal.Head } };
            foreach (int value in _reversal.Values)
                actions.Add(new GameplayAction { Action = "link", Index = value, Target = _reversal.Link(value) ?? 0 });
            return actions.ToArray();
        }

        private void ShowWin()
        {
            _telemetry.End("completed");
            Sound(_finishSound);
            int stars = _elapsed <= _timeLimit * .4f ? 3 : _elapsed <= _timeLimit * .8f ? 2 : 1;
            var values = IsReversal ? _reversal.Values.Reverse() : _round.Slots;
            _result.Show(IsReversal ? "Danh sách đã đảo ngược!" : "Hoàn thành!", _elapsed, stars, Stage < 3,
                metric: string.Join(" → ", values) + " → NULL",
                note: IsReversal ? "HEAD và các liên kết next đã được cập nhật." : "Danh sách mới có đúng các nút và liên kết.",
                statistics: new[] { ("Lỗi cần sửa", _mistakes.ToString()) });
            try
            {
                if (_account?.IsSignedIn == true)
                {
                    _account.QueueCompletion(_attempt, _lessonId, _assignment, Stage, CompletionActions());
                    _queued = true;
                    _ = _account.SyncAsync();
                }
                else if (string.IsNullOrEmpty(_assignment)) _progress.CompleteGuestLinkedStage(_lessonId, Stage);
                else _result.Sync = "Đăng nhập lại để gửi kết quả bài được giao.";
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Could not save {_lessonId} progress ({error.GetType().Name}).");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }
            SyncResult();
        }

        private void NextStage()
        {
            if (Finished && !_timedOut && Stage < 3 && StageAccepted)
                Begin(Stage + 1);
        }

        private void SyncResult()
        {
            if (!Ready || _timedOut || !_result.IsOpen || !Finished) return;
            bool accepted = StageAccepted;
            _result.SetNextInteractable(accepted);
            if (_queued)
                _result.Sync = accepted ? "Đã đồng bộ tiến độ tài khoản." : _account.SyncStatus ?? "Đang chờ máy chủ xác nhận…";
        }

        private void Settings(bool open)
        {
            _settings.gameObject.SetActive(open);
            if (open) Suspend();
            Render();
        }

        private void Sound(AudioClip clip)
        {
            if (clip && _progress.SoundEnabled) _audio.PlayOneShot(clip);
        }

        private void Suspend()
        {
            ClearInput();
            if (_playing) { _playing = false; _demoPaused = true; }
            _audio.Stop();
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (!Ready) return;
            if (!focused) Suspend();
            Render();
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (!Ready) return;
            if (paused) Suspend();
            Render();
        }

        private void OnDestroy()
        {
            _challenge.Dispose();
            if (_progress != null) _progress.Changed -= SyncResult;
            if (_account != null) _account.SyncChanged -= SyncResult;
        }
    }

    internal sealed class LinkedInsertionDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        internal Func<PointerEventData, bool> Begin;
        internal Action<PointerEventData> Move, End;
        internal Action<PointerEventData> Press, Release;
        private bool _active;

        public void OnPointerDown(PointerEventData data) => Press?.Invoke(data);
        public void OnPointerUp(PointerEventData data) => Release?.Invoke(data);

        public void OnBeginDrag(PointerEventData data)
        {
            _active = Begin(data);
            if (_active) data.eligibleForClick = false;
        }

        public void OnDrag(PointerEventData data)
        {
            if (_active) Move(data);
        }

        public void OnEndDrag(PointerEventData data)
        {
            if (!_active) return;
            _active = false;
            End(data);
        }
    }
}

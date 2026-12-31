using System;
using System.Collections.Generic;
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
        private LessonRoundSession _session;
        private float _timeLimit => _session.TimeLimit;
        private float _elapsed { get => _session.Elapsed; set => _session.Elapsed = value; }
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private enum Pick { None, Node, Link, Pointer }

        private ProgressService _progress;
        private IAudioService _gameAudio;
        private IAccountGame _account;
        private string _lessonId, _assignment;
        private LinkedLessonProgress _stages;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private LinkedInsertion _round;
        private IReadOnlyList<LinkedInsertion.DemoFrame> _frames;
        private Guid _attempt;
        private AudioSource _audio;
        private AudioClip _pickSound, _placeSound, _wrongSound, _waveSound, _finishSound;
        private bool _demo, _playing, _demoPaused, _focused = true, _appPaused;
        private int _step, _speed, _clockSeconds, _waveNote;
        private float _frameTime, _waveTime, _lossTime;
        private LinkedInsertion.Edit _rejectedEdit;
        private int _lossSource;
        private int? _lossTarget;
        private Pick _pick;
        private int _selection, _dragPointer, _hoverGap = -1;
        private bool _dragging;
        private Vector2 _dragPoint;

        private bool _timedOut => _session?.TimedOut == true;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _appPaused || _settings.gameObject.activeSelf || _ui.ConfirmationOpen;
        private bool IsDeletion => _lessonId == LinkedInsertion.DeletionLessonId;
        private bool IsReversal => _lessonId == LinkedReversal.LessonId;
        private int Stage => IsReversal ? _reversal.Stage : _round.Stage;
        private int _mistakes => IsReversal ? _reversal.Mistakes : _round.Mistakes;
        private int LaunchStage => _stages.LaunchStage;
        private bool _queued => _stages.ResultFor(_session) == LinkedStageSave.Queued;
        private bool StageAccepted => _stages.Accepted(Stage, _queued, _attempt);
        private bool Finished => IsReversal ? _reversal.Finished : _round.Finished;
        private bool Ready => _round != null || _reversal != null;
        private int DemoCount => (IsReversal ? _reversalFrames.Count : _frames.Count) + 1;
        private bool DemoDone => _demo && _step == DemoCount - 1;
        private bool CanEdit => !_demo && !Paused && !_timedOut && !Finished && _rejectedEdit.Lost == null && _reversalRejected == null;
        private LinkedInsertion.DemoFrame Frame => _frames[Mathf.Min(_step, _frames.Count - 1)];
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
            LessonChallengeLoader.Configure(this, body, back, launch);
            _gameAudio = services.Audio;
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => Begin(Stage));
            _lessonId = launch.LessonId;
            _assignment = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _stages = new LinkedLessonProgress(_progress, _account, _lessonId, _assignment, launch);
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, TitleFor(_lessonId));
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

        private void Begin(int stage, bool demo = false)
            => LessonChallengeLoader.Run(this, _account, _lessonId, stage, _assignment, !demo,
                challenge => BeginRound(stage, demo, challenge));

        private void BeginRound(int stage, bool demo, LessonChallenge challenge)
        {
            _audio.Stop();
            _demo = demo;
            if (IsReversal) BeginReversal(stage, challenge?.Input);
            else
            {
                _round = new LinkedInsertion(stage, IsDeletion, challenge?.Input, challenge?.Supply);
                _frames = demo ? LinkedInsertion.Demo(stage, IsDeletion) : null;
            }
            int limit = LessonChallenge.TimeLimitOr(challenge, () => _progress.LessonTimeLimit(_lessonId, 300, stage - 1));
            _session = LessonRoundSession.ForBoard(limit, () => IsReversal ? _reversal : _round);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            object snapshot = IsReversal ? _reversal.InputSnapshot() : _round.InputSnapshot();
            _session.Elapsed = (challenge?.ElapsedSinceIssueMs ?? 0) / 1000f;
            if (_assignment != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
            _telemetry.Begin(_lessonId, stage - 1, stage, _assignment, _attempt, snapshot, demo, serverIssued: challenge != null,
                elapsedSinceIssueMs: challenge?.ElapsedSinceIssueMs ?? 0);
            _telemetry.Replay(e =>
            {
                if (IsReversal) _reversal = ClassroomReplay.Replay(_reversal, e);
                else ClassroomReplay.Replay(_round, e);
            });
            _playing = _demoPaused = false;
            _step = _waveNote = 0;
            _frameTime = _waveTime = _lossTime = 0;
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
                if (IsReversal && HasReversalOperation && before < ReversalRelease && ReversalReleased)
                {
                    Sound(_placeSound);
                    Render();
                }
                if (IsReversal && _step == DemoCount - 2 && ReversalReleased)
                    AdvanceWave(_frameTime - ReversalRelease, _reversal.Values.Count);
                if (_playing && !DemoDone && _frameTime >= (IsReversal ? ReversalFrame.Seconds : Frame.Seconds)) Step(1, true);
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
                bool expired = _session.Advance(dt);
                RenderClock();
                if (expired)
                {
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    _rejectedEdit = default;
                    _reversalRejected = null;
                    ClearInput();
                    Sound(_wrongSound);
                    _result.Show("Hết giờ!", _session.Used, 0, false, _mistakes);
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
            if (!DemoDone)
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
            if (DemoDone)
            {
                LearningSceneEntry.StartDemoChallenge(this, LaunchStage - 1, level => Begin(level + 1));
                return;
            }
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
            if (!_session.CanAcceptInput()) return;
            bool accepted = _round.Place(value, slot);
            _telemetry.Action("place", value, slot, accepted);
            if (!accepted)
            {
                Reject();
                return;
            }
            CommitWin();
            _positions[value] = start;
            Sound(_placeSound);
            Render();
        }

        private void Connect(int source, int? value)
        {
            if (!CanEdit) return;
            ClearInput();
            if (!_session.CanAcceptInput()) return;
            var edit = _round.Connect(source, value);
            if (edit.Changed || edit.Error != null)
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
                CommitWin();
                Sound(_placeSound);
            }
            Render();
        }

        private void Reject()
        {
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
            if (!CanEdit || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _board, data.position, data.pressEventCamera, out Vector2 local))
            {
                CancelDrop();
                return;
            }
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
                else CancelDrop();
            }
            else if (FindLinkTarget(_dragPoint, out var value))
                Connect(_selection, value);
            else CancelDrop();
        }

        private void CancelDrop()
        {
            ClearInput();
            Render();
        }

        private void ClearInput()
        {
            _pick = Pick.None;
            _dragging = false;
            _hoverGap = -1;
            _pressedLinkSource = null;
        }

        private void CommitWin() =>
            _telemetry.CompleteLinked(_stages, _session, Stage, _attempt, IsReversal ? _reversal.CopyActions : _round.CopyActions);

        private void ShowWin()
        {
            CommitWin();
            Sound(_finishSound);
            _result.ShowLinkedWin(IsReversal ? "Danh sách đã đảo ngược!" : "Hoàn thành!", _session,
                Stage, _mistakes, _stages.ResultFor(_session));
            SyncResult();
        }

        private void NextStage()
        {
            if (Finished && !_timedOut && _stages.CanAdvance(Stage) && StageAccepted)
                Begin(Stage + 1);
        }

        private void SyncResult()
        {
            if (!Ready || _timedOut || !_result.IsOpen || !Finished) return;
            bool accepted = StageAccepted;
            _result.SetNextInteractable(accepted);
            if (_queued)
                _result.Sync = accepted ? null : _account.SyncStatus ?? "Đang chờ máy chủ xác nhận…";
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

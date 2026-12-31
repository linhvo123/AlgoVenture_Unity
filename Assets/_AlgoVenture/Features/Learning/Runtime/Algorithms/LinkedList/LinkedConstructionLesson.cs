using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedConstructionLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private static readonly string[] Names = { "Node", "data", "next", "HEAD", "TAIL", "NULL" };
        private static readonly IReadOnlyList<(ConstructionDemoStep Step, string Caption)> DemoFrames = LinkedConstruction.DemoFrames;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly Color32 Ink = new Color32(32, 35, 38, 255);
        private LessonRoundSession _session;
        private float _timeLimit => _session.TimeLimit;
        private float _elapsed { get => _session.Elapsed; set => _session.Elapsed = value; }
        private ApplicationServices _services;
        private IAccountGame _account;
        private string _assignmentId;
        private LinkedLessonProgress _stages;
        private int LaunchStage => _stages.LaunchStage;
        private bool _queued => _stages.ResultFor(_session) == LinkedStageSave.Queued;
        private bool StageAccepted => _stages.Accepted(_round.Stage, _queued, _attempt);
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private LinkedConstruction _round;
        private Guid _attempt;
        private CancellationTokenSource _challengeCancellation;
        private bool _loadingChallenge, _challengeFailed;
        private FoxLoadingScreen.LessonLoading _loadingScreen;
        private bool _demo, _auto, _demoPaused, _focused = true;
        private int _step, _speed, _clockSeconds, _dragPointer = int.MinValue;
        private float _beat, _feedbackFor, _celebration;
        private LinkedConcept? _selected, _dragged;
        private Target _highlight, _wrong;
        private AudioSource _audio;
        private AudioClip _tap, _correct, _retry, _wave;

        private bool _timeout => _challengeFailed || _session?.TimedOut == true;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _settings.gameObject.activeSelf || _ui.ConfirmationOpen;
        private bool Interactive => !_demo && !_loadingChallenge && !Paused && !_timeout && !_round.Finished;
        private bool DemoDone => _step == DemoFrames.Count - 1;
        private ConstructionDemoStep DemoStep => DemoFrames[_step].Step;
        private float DemoReadingTime => Mathf.Clamp(3 + DemoFrames[_step].Caption.Length * .025f, 4.5f, 7);
        private bool DemoBypassesSecond => _demo && DemoStep is ConstructionDemoStep.Bypass or
            ConstructionDemoStep.Removed or ConstructionDemoStep.PrepareInsert;

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => Begin(_round.Stage));
            _account = services.Account;
            _launch = launch;
            _assignmentId = launch.AssignmentId;
            _stages = new LinkedLessonProgress(_services.Progress, _account, "linked-list", _assignmentId, launch);
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Linked List");
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _tap = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _correct = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _retry = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _wave = Resources.Load<AudioClip>("Bubble/sfx-finish");
            Build(back, happy, encouraging);
            _title.text = launch.Title;
            if (_account != null) _account.SyncChanged += SyncResult;
            _services.Progress.Changed += SyncResult;
            Begin(launch.Mode == LearningMode.Demo && !launch.ProgressionDemo ? 1 : LaunchStage,
                launch.Mode == LearningMode.Demo);
        }

        private void Begin(int stage, bool demo = false)
        {
            CancelChallenge(keepOverlay: !demo && _account?.IsSignedIn == true);
            _telemetry.End("abandoned", "restart");
            _demo = demo;
            _round = new LinkedConstruction(stage);
            _loadingChallenge = !_demo && _account?.IsSignedIn == true;
            _attempt = _loadingChallenge ? Guid.Empty : Guid.NewGuid();
            if (!_loadingChallenge) BeginTelemetry(_round, serverIssued: false);
            _auto = _demoPaused = _challengeFailed = false;
            _step = 0;
            _session = LessonRoundSession.ForBoard(_services.Progress.LessonTimeLimit("linked-list", 300, stage - 1), () => _round);
            _beat = _celebration = _feedbackFor = 0;
            _clockSeconds = -1;
            _selected = null;
            _highlight = _wrong = null;
            CancelDrag();
            _result.Hide();
            _result.Sync = "";
            Layout();
            if (_loadingChallenge)
            {
                _loadingScreen ??= new FoxLoadingScreen.LessonLoading(transform, () => _back.onClick.Invoke());
                _loadingScreen.Show(FoxLoadingScreen.LessonMessage);
                _challengeCancellation = new CancellationTokenSource();
                _ = LoadChallengeAsync(_round, _challengeCancellation.Token);
            }
        }

        private void BeginTelemetry(LinkedConstruction round, bool serverIssued, int elapsedSinceIssueMs = 0)
            => _telemetry.Begin("linked-list", round.Stage - 1, round.Stage, _assignmentId, _attempt,
                round.InputSnapshot(), _demo, serverIssued, elapsedSinceIssueMs);

        private LessonLaunch _launch;

        private async Task LoadChallengeAsync(LinkedConstruction round, CancellationToken cancellation)
        {
            try
            {
                var recommended = LessonChallengeLoader.RecommendedRequest(_launch, _account, "linked-list", round.Stage, _assignmentId);
                var challenge = await (recommended?.Invoke(cancellation)
                    ?? _account.IssueLessonChallengeAsync("linked-list", round.Stage, _assignmentId, cancellation));
                if (cancellation.IsCancellationRequested || !this || !ReferenceEquals(_round, round)) return;
                _round = new LinkedConstruction(round.Stage, challenge.Input);
                _attempt = challenge.AttemptId;
                if (challenge.TimeLimitSeconds > 0) _session.StartStage(challenge.TimeLimitSeconds, resetAttempt: true);
                _session.Elapsed = challenge.ElapsedSinceIssueMs / 1000f;
                if (_assignmentId != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
                RenderClock();
                _loadingChallenge = false;
                BeginTelemetry(_round, serverIssued: true, elapsedSinceIssueMs: challenge.ElapsedSinceIssueMs);
                _telemetry.Replay(e => ClassroomReplay.Replay(_round, e));
                Render();
                _loadingScreen.Hide();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested || !this) return;
                _loadingChallenge = false;
                _challengeFailed = true;
                Render();
                string message = error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.";
                if (_loadingScreen.UsesSceneTransition)
                    _loadingScreen.ShowError(message, _assignmentId == null ? () => Begin(round.Stage) : null);
                else
                {
                    _result.ShowLoadError("Chưa tải được lượt chơi", message);
                    _loadingScreen.Hide();
                }
            }
        }

        private void CancelChallenge(bool keepOverlay = false)
        {
            _challengeCancellation?.Cancel();
            _challengeCancellation?.Dispose();
            _challengeCancellation = null;
            if (!keepOverlay) _loadingScreen?.Hide();
        }

        private void Update()
        {
            if (_round == null) return;
            if (_size != ((RectTransform)transform).rect.size) Layout();
            if (Paused || _result.IsOpen || _loadingChallenge) return;
            float dt = Time.unscaledDeltaTime;
            if (_demo)
            {
                TickDemo(dt);
                return;
            }

            AdvanceAttachments(dt);
            if (_round.Finished)
            {
                _celebration += dt;
                if (_celebration >= .65f) ShowWin();
                return;
            }

            bool expired = _session.Advance(dt);
            RenderClock();
            if (_feedbackFor > 0 && (_feedbackFor -= dt) <= 0)
            {
                _highlight = _wrong = null;
                Render();
            }
            if (!expired) return;
            _telemetry.End("timed_out", activeSeconds: _elapsed);
            CancelDrag();
            Sound(_retry);
            _result.Show("Hết giờ!", _session.Used, 0, false, _round.Mistakes);
            Render();
        }

        private void TickDemo(float delta)
        {
            if (_demoPaused || !_auto && _beat >= DemoReadingTime) return;
            _beat = Mathf.Min(DemoReadingTime, _beat + delta * Speeds[_speed]);
            if (_auto && _beat >= DemoReadingTime) Step(1, true);
            if (_step > 0 && !DemoDone) PositionBoard();
        }

        private void Step(int delta, bool keepPlaying = false)
        {
            _auto = keepPlaying;
            _demoPaused = false;
            _step = Mathf.Clamp(_step + delta, 0, DemoFrames.Count - 1);
            _beat = 0;
            if (DemoDone) _auto = false;
            if (_step > 0 && !DemoDone) Sound(_tap);
            Render();
        }

        private void TogglePlayback()
        {
            if (DemoDone)
            {
                LearningSceneEntry.StartDemoChallenge(this, LaunchStage - 1, level => Begin(level + 1));
                return;
            }
            _auto = !_auto;
            _demoPaused = !_auto;
            if (_auto && _step == 0) Step(1, true);
            Render();
        }

        private void TapTarget(Target target)
        {
            if (!Interactive || _dragged.HasValue || !_session.CanAcceptInput()) return;
            if (_round.Explore)
            {
                bool discovered = _round.Discover(target.Concept);
                _telemetry.Action("discover", (int)target.Concept, null, discovered);
                if (discovered) CommitWin();
                _highlight = target;
                _feedbackFor = 1.1f;
                Sound(_tap);
                Render();
            }
            else if (_selected is LinkedConcept tag) Place(tag, target);
        }

        private void Place(LinkedConcept tag, Target target)
        {
            if (!Interactive || !_session.CanAcceptInput()) return;
            _selected = null;
            bool correct = _round.Place(tag, target.Concept, target.Index);
            _telemetry.Action("label", (int)tag, target.Index, correct, new { concept = (int)target.Concept });
            if (correct)
            {
                StartAttachment(tag);
                CommitWin();
            }
            _wrong = correct ? null : target;
            _highlight = correct ? target : null;
            _feedbackFor = .65f;
            Sound(correct ? _correct : _retry);
            Render();
        }

        internal bool BeginDrag(LinkedConcept tag, PointerEventData data)
        {
            if (!Interactive || _round.Explore || _dragged.HasValue || _round.Placement(tag) >= 0) return false;
            _dragged = tag;
            _selected = null;
            _dragPointer = data.pointerId;
            _dragText.text = Names[(int)tag];
            _dragBadge.gameObject.SetActive(true);
            Drag(data);
            return true;
        }

        internal void Drag(PointerEventData data)
        {
            if (data.pointerId != _dragPointer || !_dragged.HasValue) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_ui.Stage, data.position, data.pressEventCamera, out var local)) return;
            Box(_dragBadge.rectTransform, local.x - _ui.Stage.rect.xMin - 29, _ui.Stage.rect.yMax - local.y - 35, 58, 70);
        }

        internal void EndDrag(PointerEventData data)
        {
            if (data.pointerId != _dragPointer || !_dragged.HasValue) return;
            var tag = _dragged.Value;
            var hit = _targets.LastOrDefault(target => target.Button.gameObject.activeInHierarchy &&
                target.Button.interactable && RectTransformUtility.RectangleContainsScreenPoint(
                    RectOf(target.Button), data.position, data.pressEventCamera));
            if (hit != null)
            {
                Drag(data);
                Place(tag, hit);
            }
            else Render();
            CancelDrag();
        }

        private void CancelDrag()
        {
            _dragged = null;
            _dragPointer = int.MinValue;
            if (_dragBadge) _dragBadge.gameObject.SetActive(false);
        }

        private void CommitWin() =>
            _telemetry.CompleteLinked(_stages, _session, _round.Stage, _attempt, _round.CopyActions);

        private void ShowWin()
        {
            CommitWin();
            Sound(_wave);
            _result.ShowLinkedWin(_round.Explore ? "Đã khám phá cấu trúc!" : "Bạn đã hiểu cấu trúc!", _session,
                _round.Stage, _round.Mistakes, _stages.ResultFor(_session));
            SyncResult();
        }

        private void NextStage()
        {
            if (_stages.CanAdvance(_round.Stage) && StageAccepted)
                Begin(_round.Stage + 1);
        }

        private void SyncResult()
        {
            if (_round == null || !_result.IsOpen || !_round.Finished) return;
            bool accepted = StageAccepted;
            _result.SetNextInteractable(accepted);
            if (_queued)
                _result.Sync = accepted ? null :
                    _account.SyncStatus ?? "Đang chờ xác nhận chặng từ máy chủ…";
        }

        private void Settings(bool open)
        {
            _settings.gameObject.SetActive(open);
            if (open) { CancelDrag(); _audio.Stop(); }
            Render();
        }

        private void Sound(AudioClip clip)
        {
            if (clip && _services.Progress.SoundEnabled) _audio.PlayOneShot(clip);
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (_round == null) return;
            if (!focused) { CancelDrag(); _audio.Stop(); }
            Render();
        }

        private void OnDestroy()
        {
            CancelChallenge();
            if (_correctHighlight) Destroy(_correctHighlight);
            if (_services == null) return;
            if (_account != null) _account.SyncChanged -= SyncResult;
            _services.Progress.Changed -= SyncResult;
        }
    }

    internal sealed class LinkedConstructionTagInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal LinkedConstructionLesson Lesson;
        internal LinkedConcept Tag;
        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left) Lesson.BeginDrag(Tag, data);
        }
        public void OnDrag(PointerEventData data) => Lesson.Drag(data);
        public void OnEndDrag(PointerEventData data) => Lesson.EndDrag(data);
    }
}

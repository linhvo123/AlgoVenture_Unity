using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace AlgoVenture.Features.Learning
{
    public sealed class MatrixLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private ApplicationServices _services;
        private MatrixLessonView _view;
        private MatrixLessonCourse _course;
        private MatrixExercise _round => _course?.Board;
        private IMapCourseAccount _courseAccount;
        private int? _requestedMapStage;
        private int _mapStage => _course.Stages.MapStage;
        private MatrixAlgorithm _algorithm;
        private MatrixDemoFrame[] _demoFrames = Array.Empty<MatrixDemoFrame>();
        private AudioSource _audio;
        private AudioClip _correct, _retry, _finish, _waveSound;
        private Guid _attempt;
        private string _assignment, _lessonId;
        private Vector2 _size;
        private float _canvasScale, _demoDelay, _feedbackTime, _teachingTime;
        private int _selected = -1, _wrong = -1, _recent = -1, _hover = -1, _demoCursor;
        private int _dragPointer;
        private PointerEventData _dragInput;
        private int _speed;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly string[] SpeedLabels = { "1x", "1.5x", "2x" };
        private float _timeLimit => _session?.TimeLimit ?? 300;
        private const float DemoTapDuration = .43f;
        private const float PlaceDuration = .24f;
        private const float RetryDelay = .14f;
        private const float ReturnDelay = .36f;
        private const float ReturnDuration = .30f;
        private bool _demo, _playing, _demoSequence, _dragging, _focused = true, _background, _saved, _queued;
        private bool _demoPaused;
        private float _flight = -1;
        private int _flyingCard = -1, _landingCell = -1;
        private bool _retryReturn;
        private Vector2 _flightFrom, _flightTo;
        private IReadOnlyList<int> _walkBefore;
        private int _walkCell, _demoTapCell;
        private float _walkDuration;
        private bool _walkBacktracking;
        private float _walkTime = -1, _demoTapTime = -1, _completionTime = -1;
        private int[] _waveCells = Array.Empty<int>();
        private int _lastWaveSound = -1;
        private LessonRoundSession _session => _course?.Session;
        private int _previousMistakes => _round.PreviousMistakes;
        private float _elapsed { get => _session?.Elapsed ?? 0; set => _session.Elapsed = value; }
        private float _previousElapsed => _session.ElapsedBeforeStage;
        private int StageMistakes => _round.StageMistakes;
        private bool IsMapCourse => _course?.Stages.IsMapCourse == true;
        private AttemptSyncState? StageReceipt => _courseAccount?.SyncStateFor(_attempt);
        private bool CourseStageAccepted => LessonCourseStages.Accepted(StageReceipt);
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _background || _view.SettingsOpen || _view.ConfirmationOpen;
        private bool Animating => _flight >= 0 || _walkTime >= 0 || _demoTapTime >= 0;
        private bool CanAct => _round != null && !_demo && !Paused && !Animating && _session.CanAcceptInput();
        private MatrixDemoFrame DemoFrame => _demoFrames[_demoCursor];
        private float WaveDuration => MatrixLessonView.WaveDuration(_waveCells.Length);
        private bool WavePending => _round.PhaseComplete && _completionTime < WaveDuration;
        private bool DemoFinished => _demo && _demoCursor == _demoFrames.Length - 1 && !Animating && !_demoSequence &&
            !WavePending && _round.CompletedActions == DemoFrame.Actions;
        private float ReadingTime => Mathf.Clamp(1.6f + DemoFrame.Caption.Length * .018f,
            DemoFrame.Teaching ? 3f : 1.8f, 4.5f);

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _lessonId = launch.LessonId;
            LessonChallengeLoader.Configure(this, body, back, launch);
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => ResetLesson(false));
            MatrixExercise.TryGetAlgorithm(launch.LessonId, out _algorithm);
            _assignment = services.Account?.IsSignedIn == true ? launch.AssignmentId : null;
            _courseAccount = LessonCourseStages.AccountFor(launch, services.Account);
            _requestedMapStage = LessonCourseStages.RequestedMapStage(_courseAccount, launch);
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _correct = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _retry = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _finish = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _waveSound = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _view = new MatrixLessonView((RectTransform)transform, services, this, _lessonId, heading, body, happy, encouraging, back);
            _view.SetTitle(launch.Title);
            if (services.Account != null) services.Account.SyncChanged += RenderSync;
            ResetLesson(launch.Mode == LearningMode.Demo);
        }

        private void ResetLesson(bool demo)
        {
            _telemetry.End("abandoned", "restart");
            LessonChallengeLoader.Run(this, _services.Account, _lessonId, _requestedMapStage.GetValueOrDefault(1) - 1, _assignment, !demo,
                challenge => LoadRound(demo, challenge),
                _courseAccount?.CanResumeMapCourse(_lessonId) == true
                    ? token => _courseAccount.IssueMapCourseChallengeAsync(_lessonId, token, _requestedMapStage) : null);
        }

        private void LoadRound(bool demo, LessonChallenge challenge)
        {
            _course = new MatrixLessonCourse(_algorithm, challenge, demo, _services.Progress.LessonTimeLimit(_lessonId, 300),
                _services.PendingLesson?.PreviewCourseStage ?? 0);
            if (IsMapCourse) _requestedMapStage = _mapStage;
            CancelDrag();
            ClearFlight();
            _walkTime = _demoTapTime = -1;
            _walkBefore = null;
            ResetWave();
            _demo = demo;
            _playing = _demoPaused = _demoSequence = _saved = _queued = false;
            _demoDelay = _feedbackTime = _teachingTime = 0;
            _demoCursor = 0;
            _speed = 0;
            _course.Session.Elapsed = (challenge?.ElapsedSinceIssueMs ?? 0) / 1000f;
            _attempt = _telemetry.Begin(_round.Id, 0, _course.Stages.AttemptStage, _assignment, challenge?.AttemptId ?? Guid.NewGuid(),
                _round.InputSnapshot(), demo, serverIssued: challenge != null,
                elapsedSinceIssueMs: challenge?.ElapsedSinceIssueMs ?? 0);
            if (_telemetry.Replay(e => ClassroomReplay.Replay(_course, e)))
                _session.Elapsed = Math.Max(0, challenge.ElapsedSinceIssueMs / 1000f - _previousElapsed);
            _course.Moved += _telemetry.Action;
            if (_assignment != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
            _view.SetRemainingTime(_session.Remaining, _timeLimit, _session.TimeScore);
            _demoFrames = demo ? MatrixDemo.Create(_algorithm, _round.Graph) : Array.Empty<MatrixDemoFrame>();
            if (demo) _demoDelay = ReadingTime;
            _selected = _wrong = _recent = _hover = -1;
            _view.HideResult();
            _view.Sync("");
            Layout();
            Render();
            if (_assignment != null && _session.Won)
            {
                if (_round.Finished) SaveCompletion();
                ShowCompletionResult();
            }
        }

        internal void Restart() => ResetLesson(_demo);
        internal void Challenge()
        {
            if (_courseAccount?.CanResumeMapCourse(_lessonId) != true)
            {
                if (!LearningSceneEntry.StartProgressionChallenge(this)) ResetLesson(false);
                return;
            }
            int currentStage = _requestedMapStage ?? Mathf.Min(3, _services.Progress.ClearedMapCourseStages(_lessonId) + 1);
            LearningSceneEntry.StartDemoChallenge(this, currentStage - 1, level =>
            {
                _requestedMapStage = level + 1;
                ResetLesson(false);
            });
        }
        internal void Continue()
        {
            if (!_view.ResultOpen) return;
            switch (_course.Next(StageReceipt))
            {
                case LessonStageChange.AdvanceLocally: AdvanceStage(); break;
                case LessonStageChange.RequestNextStage:
                    _requestedMapStage = _mapStage + 1;
                    ResetLesson(false);
                    break;
            }
        }

        private void AdvanceStage()
        {
            if (!_course.Advance()) return;
            _view.SetRemainingTime(_session.Remaining, _timeLimit, _session.TimeScore);
            _telemetry.Stage(_round.InputSnapshot(), _previousElapsed);
            ResetWave();
            _view.HideResult();
            _feedbackTime = 0;
            _selected = _wrong = _recent = _hover = -1;
            Layout();
            Render();
        }

        internal void SelectCard(int card)
        {
            if (!CanAct || _dragging || _round.Phase != MatrixPhase.Place || _round.IsCardPlaced(card)) return;
            if (_algorithm == MatrixAlgorithm.RowTraversal) _view.TapCard(card);
            _selected = card;
            _services.Audio.PlayTap();
            Render();
        }

        internal void HoverCell(int cell, bool entered)
        {
            if (!CanAct || !_dragging) return;
            if (entered) _hover = cell;
            else if (_hover == cell) _hover = -1;
            Render();
        }

        internal void SelectCell(int cell)
        {
            if (!CanAct || _dragging) return;
            if (_algorithm is MatrixAlgorithm.RowTraversal or MatrixAlgorithm.Spiral) _view.TapCell(cell);
            if (_round.Phase == MatrixPhase.Place)
            {
                if (_selected < 0) return;
                PlaceCard(_selected, cell, _view.CardPosition(_selected));
                return;
            }
            VisitCell(cell);
        }

        internal void SelectFrontier(int slot)
        {
            if (!CanAct || _round.Algorithm != MatrixAlgorithm.DepthFirst || _round.UsesBranchStack) return;
            int index = _round.Frontier.Count - 1 - slot;
            if (index >= 0 && index < _round.Frontier.Count) SelectCell(_round.Frontier[index]);
        }

        internal void Backtrack()
        {
            if (CanAct) BacktrackBranch();
        }

        private void BacktrackBranch()
        {
            int from = _round.DepthCurrent;
            var before = _round.Frontier;
            if (!_course.Backtrack()) return;
            StartWalkMotion(before, from, backtracking: true);
            Feedback(true, _round.DepthCurrent);
            Render();
            SaveCompletion();
        }

        private void VisitCell(int cell)
        {
            var before = _round.Frontier;
            bool correct = _course.Select(cell);
            if (correct && _round.IsWalk)
                StartWalkMotion(before, cell);
            else if (correct && _demo)
            {
                _demoTapCell = cell;
                _demoTapTime = 0;
            }
            Feedback(correct, cell);
            Render();
            SaveCompletion();
        }

        private void StartWalkMotion(IReadOnlyList<int> before, int cell, bool backtracking = false)
        {
            _walkBefore = before;
            _walkCell = cell;
            _walkBacktracking = backtracking;
            _walkDuration = _view.WalkMotionDuration(_round, before, backtracking);
            _walkTime = 0;
        }

        private void Feedback(bool correct, int cell)
        {
            _wrong = correct ? -1 : cell;
            _recent = correct ? cell : -1;
            _feedbackTime = .65f;
            Play(correct ? _correct : _retry);
        }

        private void PlaceCard(int card, int cell, Vector2 from)
        {
            bool correct = _course.Place(card, cell);
            if (!correct && _round.IsTranspose)
            {
                ReturnCard(card, from, cell);
                return;
            }

            Feedback(correct, cell);
            if (correct)
            {
                _flight = 0;
                _flyingCard = card;
                _landingCell = cell;
                _flightFrom = from;
                _flightTo = _view.CellPosition(cell);
                _view.ShowGhost(_round.CardValue(card), from);
                _selected = -1;
                Render();
                SaveCompletion();
            }
            else { _view.HideGhost(); Render(); }
        }

        private void ReturnCard(int card, Vector2 from, int rejectedCell = -1)
        {
            _flyingCard = card;
            _flight = 0;
            _flightFrom = from;
            _retryReturn = rejectedCell >= 0;
            if (_retryReturn) _flightTo = _view.CellPosition(rejectedCell);
            _view.ShowGhost(_round.CardValue(card), from);
            Render();
        }

        internal bool BeginDrag(int card, PointerEventData input)
        {
            if (!CanAct || _dragging || _round.Phase != MatrixPhase.Place || _round.IsCardPlaced(card)) return false;
            _dragging = true;
            _dragPointer = input.pointerId;
            _dragInput = input;
            _selected = card;
            _hover = _view.HitCell(input, _round.CellCount);
            _wrong = -1;
            _view.ShowGhost(_round.CardValue(card), _view.PointerPosition(input));
            Render();
            return true;
        }

        internal void Drag(PointerEventData input)
        {
            if (!_dragging || input.pointerId != _dragPointer) return;
            _dragInput = input;
            _view.MoveGhost(_view.PointerPosition(input));
            int cell = _view.HitCell(input, _round.CellCount);
            if (cell == _hover) return;
            _hover = cell;
            Render();
        }

        internal void Drop(PointerEventData input)
        {
            if (!_dragging || input.pointerId != _dragPointer) return;
            int card = _selected;
            int cell = _view.HitCell(input, _round.CellCount);
            _dragging = false;
            _dragInput = null;
            _hover = -1;
            _view.ClearDropHighlights();
            if (!CanAct || (cell < 0 && !_round.IsTranspose)) { _view.HideGhost(); Render(); return; }
            Vector2 position = _view.PointerPosition(input);
            if (cell < 0)
            {
                _selected = -1;
                ReturnCard(card, position);
            }
            else PlaceCard(card, cell, position);
        }

        private void CancelDrag()
        {
            _dragging = false;
            _dragInput = null;
            _hover = -1;
            _view?.ClearDropHighlights();
            if (_flight < 0) _view?.HideGhost();
        }

        internal void Settings(bool open)
        {
            CancelDrag();
            if (open) _view.ClearTileTaps();
            _view.Settings(open);
            Render();
        }

        private void Update()
        {
            if (_view == null || _round == null) return;
            if (_size != ((RectTransform)transform).rect.size || _canvasScale != _view.CanvasScale)
            {
                CancelDrag();
                ClearFlight();
                Layout();
                Render();
            }
            if (!_view.ConfirmationOpen && !_view.ResultOpen && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                Settings(!_view.SettingsOpen);
            if (Paused) return;
            Tick(Time.unscaledDeltaTime);
        }

        private void Tick(float delta)
        {
            if (_demo && _demoPaused) return;
            if (!_demo && !_session.Ended)
            {
                bool expired = _session.Advance(delta);
                _view.SetRemainingTime(_session.Remaining, _timeLimit, _session.TimeScore);
                if (expired)
                {
                    Timeout();
                    return;
                }
            }
            float motionDelta = _demo ? delta * Speeds[_speed] : delta;
            if (_dragging && _round.IsTranspose && _view.ScrollDuringDrag(_dragInput, delta))
                Drag(_dragInput);
            if (_flight >= 0) UpdateFlight(motionDelta);
            if (_walkTime >= 0)
            {
                _walkTime += motionDelta;
                if (_walkTime >= _walkDuration)
                {
                    _walkTime = -1;
                    _walkBefore = null;
                    Render();
                }
                else _view.AnimateWalk(_round, _walkBefore, _walkCell, _walkTime, _walkBacktracking);
            }
            if (_demoTapTime >= 0)
            {
                _demoTapTime += motionDelta;
                if (_demoTapTime >= DemoTapDuration) { _demoTapTime = -1; Render(); }
                else _view.DemoTap(_demoTapCell, _demoTapTime / DemoTapDuration);
            }
            if (_feedbackTime > 0)
            {
                _feedbackTime -= delta;
                if (_feedbackTime <= 0) { _wrong = _recent = -1; Render(); }
            }
            _view.UpdateTileTaps(delta);
            if (Animating) return;
            if (WavePending)
            {
                if (_view.HasTileTaps) return;
                UpdateCompletionWave(motionDelta);
                return;
            }
            if (_demo)
            {
                _teachingTime += motionDelta;
                _view.UpdateDemoLift(_round, DemoFrame, _teachingTime);
                TickDemo(motionDelta);
            }
        }

        private void Timeout()
        {
            _telemetry.End("timed_out", activeSeconds: _previousElapsed + _elapsed);
            CancelDrag();
            ClearFlight();
            _walkBefore = null;
            _walkTime = -1;
            _selected = _wrong = _recent = -1;
            _feedbackTime = 0;
            Render();
            _view.ShowResult("Hết giờ!", _session.Used, 0, StageMistakes);
        }

        private void UpdateFlight(float delta)
        {
            float previous = _flight;
            _flight += delta;
            float progress;
            Vector2 destination;
            if (_landingCell < 0)
            {
                if (_retryReturn && previous < RetryDelay)
                {
                    // Đưa thẻ từ điểm thả đến tâm ô trước khi báo sai và bay về vị trí cũ.
                    _view.MoveGhost(Vector2.Lerp(_flightFrom, _flightTo, Mathf.SmoothStep(0, 1, _flight / RetryDelay)));
                    if (_flight < RetryDelay) return;
                    _flightFrom = _flightTo;
                    _view.SetGhostRetry();
                    Play(_retry);
                }
                float delay = _retryReturn ? ReturnDelay : 0;
                if (_flight < delay) return;
                progress = (_flight - delay) / ReturnDuration;
                destination = _view.CardPosition(_flyingCard);
            }
            else
            {
                progress = _flight / PlaceDuration;
                destination = _flightTo;
            }
            _view.MoveGhost(Vector2.Lerp(_flightFrom, destination, Mathf.SmoothStep(0, 1, progress)));
            if (progress < 1) return;
            ClearFlight();
            Render();
        }

        private void ClearFlight()
        {
            _flight = -1;
            _flyingCard = _landingCell = -1;
            _retryReturn = false;
            _view.HideGhost();
        }

        internal void PlayDemo()
        {
            if (!_demo || Paused) return;
            if (DemoFinished) SeekDemo(0);
            _demoPaused = _playing || (!_demoPaused && (_demoSequence || WavePending));
            _playing = !_demoPaused;
            Render();
        }

        internal void CycleSpeed()
        {
            _speed = (_speed + 1) % Speeds.Length;
            Render();
        }

        internal void StepDemo(int direction)
        {
            if (!_demo || Paused) return;
            if (direction < 0)
            {
                SeekDemo(Mathf.Max(0, _demoCursor - 1));
                return;
            }
            if (Animating || _demoSequence || WavePending) return;
            _playing = _demoPaused = false;
            BeginNextDemoFrame();
        }

        private void BeginNextDemoFrame()
        {
            if (_round.CompletedActions == DemoFrame.Actions)
            {
                if (_demoCursor == _demoFrames.Length - 1) return;
                _demoCursor++;
            }
            _teachingTime = 0;
            _demoSequence = _round.CompletedActions < DemoFrame.Actions;
            _demoDelay = _demoSequence ? (DemoFrame.Teaching ? .48f : .25f) : ReadingTime;
            Render();
        }

        private void TickDemo(float delta)
        {
            if (_demoSequence && _round.CompletedActions == DemoFrame.Actions)
            {
                _demoSequence = false;
                _demoDelay = ReadingTime;
                Render();
                return;
            }
            if (!_demoSequence && (!_playing || DemoFinished)) return;
            _demoDelay -= delta;
            if (_demoDelay > 0) return;
            if (!_demoSequence)
            {
                BeginNextDemoFrame();
                return;
            }
            _view.RestoreDemoLift();
            _demoDelay = .30f;
            if (_round.IsTranspose)
            {
                int card = MatrixDemo.Card(_round);
                PlaceCard(card, _round.CardCell(card), _view.CardPosition(card));
            }
            else if (_round.RequiresBacktrack) BacktrackBranch();
            else VisitCell(_round.ExpectedCell);
        }

        private void SeekDemo(int cursor)
        {
            CancelDrag();
            ClearFlight();
            _walkTime = _demoTapTime = -1;
            _walkBefore = null;
            _feedbackTime = _teachingTime = 0;
            ResetWave();
            _recent = _wrong = _selected = -1;
            _demoCursor = cursor;
            _playing = _demoPaused = _demoSequence = false;
            _demoDelay = ReadingTime;
            _course.SeekDemo(DemoFrame.Actions);
            if (_round.PhaseComplete)
            {
                _waveCells = CompletedCells();
                _completionTime = WaveDuration;
            }
            Layout();
            Render();
        }

        private int[] CompletedCells() => _round.Phase == MatrixPhase.Traverse ? _round.VisitedCells().ToArray() :
            Enumerable.Range(0, _round.CellCount).Where(cell => _round.Phase == MatrixPhase.Place || _round.IsDone(cell)).ToArray();

        private void ResetWave()
        {
            _completionTime = -1;
            _waveCells = Array.Empty<int>();
            _lastWaveSound = -1;
        }

        private void UpdateCompletionWave(float delta)
        {
            if (_completionTime < 0)
            {
                _waveCells = CompletedCells();
                _completionTime = 0;
            }
            _completionTime = Mathf.Min(_completionTime + delta, WaveDuration);
            _view.Wave(_waveCells, _completionTime);
            int sounding = MatrixLessonView.WaveCellAt(_waveCells.Length, _completionTime);
            if (sounding > _lastWaveSound)
            {
                _lastWaveSound = sounding;
                Play(_waveSound);
            }
            if (WavePending) return;
            Play(_finish);
            if (_demo)
            {
                _demoSequence = false;
                _demoDelay = ReadingTime;
                Render();
            }
            else ShowCompletionResult();
        }

        private void ShowCompletionResult()
        {
            bool final = _round.Finished;
            float elapsed = _session.Used;
            int stars = _session.Stars;
            string title = final ? $"Hoàn thành bài {_round.Title}!" : $"Hoàn thành chặng {_round.Stage + 1}!";
            _view.ShowResult(title, elapsed, stars, StageMistakes, !final, _round.Stage);
            if (IsMapCourse) RenderSync();
        }

        private void SaveCompletion()
        {
            if (_demo || !_session.Won || _saved) return;
            _view.SetRemainingTime(_session.Remaining, _timeLimit, _session.TimeScore);
            if (!LessonCompletion.EndsCourseAttempt(_round.Finished, _mapStage))
            {
                _telemetry.CompleteStage(_session.TotalElapsed, _session.TimeScore);
                return;
            }
            _saved = true;
            var proof = _mapStage == 0 && _services.IsSignedIn ? _round.CopyActions() : null;
            _telemetry.Complete(_session.TotalElapsed, _session.TimeScore, actions: proof, mapStage: _mapStage);
            try
            {
                _queued = LessonCompletion.SaveCourse(_services, _attempt, _round.Id, _assignment,
                    _mapStage, _courseAccount, proof, _course.Stages.AttemptStage);
                if (_queued)
                {
                    RenderSync();
                    _ = _services.Account.SyncAsync();
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Matrix progress (" + error.GetType().Name + ").");
                _view.Sync("Đã hoàn thành. Chưa lưu được tiến độ.");
            }
        }

        private void RenderSync()
        {
            if (IsMapCourse)
            {
                _view.SetNextInteractable(CourseStageAccepted);
                return;
            }
            if (_queued) _view.Sync(_services.Account.SyncStatus ??
                ((_assignment != null
                    ? _services.Account.IsAssignmentAttemptAccepted(_attempt) : _services.Progress.IsCompleted(_round.Id)) ? null : "Đang chờ đồng bộ."));
        }

        private void Render()
        {
            if (_round == null) return;
            if (DemoFinished) _playing = false;
            int selected = _demo && _flyingCard >= 0 ? _flyingCard : _selected;
            int cleared = IsMapCourse ? 0 : _round.Stage + (_session.Won &&
                (!_round.Finished || !_services.IsSignedIn) ? 1 : 0);
            _view.RenderProgress(_demo, _round.Stage, cleared);
            _view.Render(_round, _demo, selected, _wrong, _recent, _dragging ? _hover : -1,
                _demoCursor, !_demoPaused && (_playing || _demoSequence), SpeedLabels[_speed], _demoFrames.Length - 1,
                Animating || _demoSequence || WavePending, _landingCell, _demo ? DemoFrame : default);
            if (_flyingCard >= 0) _view.HideCard(_flyingCard);
            else if (_dragging && _selected >= 0) _view.HideCard(_selected);
            if (_walkTime >= 0) _view.AnimateWalk(_round, _walkBefore, _walkCell, _walkTime, _walkBacktracking);
            _view.DemoTap(_demoTapTime >= 0 ? _demoTapCell : -1, _demoTapTime / DemoTapDuration);
            if (_completionTime >= 0) _view.Wave(_waveCells, _completionTime);
            _view.UpdateTileTaps(0);
            if (_demo && !Animating && !WavePending) _view.UpdateDemoLift(_round, DemoFrame, _teachingTime);
        }

        private void Layout()
        {
            _size = ((RectTransform)transform).rect.size;
            _canvasScale = _view.CanvasScale;
            _view.Layout(_size, _round, _demo);
        }

        private void Play(AudioClip clip)
        {
            if (clip && _services.Progress.SoundEnabled) _audio.PlayOneShot(clip, .5f);
        }

        private void OnApplicationFocus(bool focus) { _focused = focus; if (!focus) { CancelDrag(); if (_view != null) Render(); } }
        private void OnApplicationPause(bool pause) { _background = pause; if (pause) CancelDrag(); }
        private void OnDisable()
        {
            CancelDrag();
            _view?.RestoreDemoLift();
            _view?.ClearTileTaps();
            if (_audio) _audio.Stop();
        }
        private void OnDestroy() { if (_services?.Account != null) _services.Account.SyncChanged -= RenderSync; }
    }
}

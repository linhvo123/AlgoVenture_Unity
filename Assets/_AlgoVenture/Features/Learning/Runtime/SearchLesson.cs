using System;
using System.Collections.Generic;
using System.Threading;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class SearchLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private const float IntroDuration = 6.6f;
        private const float LiftEnd = .55f, TurnDuration = .3f, CoverStart = 2.05f, ReturnEnd = 2.75f;
        private const float GatherEnd = 3.45f, CutEnd = 4.35f, ShuffleEnd = 5.45f;
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private ApplicationServices _services;
        private IAccountGame _account;
        private string _assignmentId;
        private float _timeLimit = 300;
        private SearchKind _kind;
        private SearchRound _round;
        private IReadOnlyList<SearchDemoFrame> _frames;
        private Guid _attempt;
        private readonly List<GameplayAction> _actions = new List<GameplayAction>();
        private CancellationTokenSource _challengeRequest;
        private bool _challengeLoading;
        private string _challengeStatus;
        private AudioSource _audio, _introAudio;
        private AudioClip _scan, _correct, _wrong, _keep, _finish, _wave;
        private AudioClip _cardPlace, _cardSlide, _cardCut, _cardShuffle;
        private float _introCueStart = -1;
        private bool _demo, _focused = true, _auto, _timeout, _resultShown, _reportSync, _saveError;
        private int _level, _frame, _speed, _wrongCard = -1, _lastWave = -1, _clockSecond;
        private float _elapsed, _intro, _revealFor, _wrongFor, _outcome, _demoElapsed, _demoMotion;
        private SearchBound? _bound, _wrongBound;
        private string _feedback;
        private Action _back;

        private bool Linear => _kind == SearchKind.Linear;
        private bool Intro => !_demo && _intro < IntroDuration;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _settings.gameObject.activeSelf;
        private bool CanTap => !_demo && _challengeStatus == null && !Paused && !Intro && !_timeout && !_round.Finished && !_wrongBound.HasValue;
        private bool CanMove => CanTap && _round.HasBoundaryMove;
        private SearchDemoFrame Frame => _frames[_frame];
        private bool DemoDone => _demo && _frame == _frames.Count - 1;

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => StartChallenge(_level));
            _account = services.Account;
            _assignmentId = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _kind = launch.LessonId == "linear" ? SearchKind.Linear : SearchKind.Binary;
            _back = back;
            _view = new BubbleLessonView((RectTransform)transform, heading, body, "Search");
            _happy = happy;
            _encouraging = encouraging;
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _introAudio = gameObject.AddComponent<AudioSource>();
            _introAudio.playOnAwake = false;
            _cardPlace = Resources.Load<AudioClip>("Search/card-place-1");
            _cardSlide = Resources.Load<AudioClip>("Search/card-slide-2");
            _cardCut = Resources.Load<AudioClip>("Search/card-fan-1");
            _cardShuffle = Resources.Load<AudioClip>("Search/card-shuffle");
            _scan = Resources.Load<AudioClip>("Bubble/sfx-scan");
            _correct = Resources.Load<AudioClip>("Bubble/sfx-correct");
            _wrong = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _keep = Resources.Load<AudioClip>("Bubble/sfx-keep");
            _finish = Resources.Load<AudioClip>("Bubble/sfx-finish");
            _wave = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _timeLimit = services.Progress.LessonTimeLimit(launch.LessonId, 300);
            Build(launch.Title);
            _result.SetStarThresholds(services.Progress.LessonStarThresholds(launch.LessonId));
            if (_account != null) _account.SyncChanged += RenderSync;
            if (launch.Mode == LearningMode.Demo) StartDemo();
            else StartChallenge(services.Progress.LessonStartingDifficulty(launch.LessonId, _services.Progress.NextSearchLevel(_kind)));
        }

        private void StartDemo()
        {
            _challengeRequest?.Cancel();
            _challengeRequest = null;
            _challengeLoading = false;
            _challengeStatus = null;
            _demo = true;
            _frames ??= SearchDemoFrame.Create(_kind);
            _frame = 0;
            _round = Frame.Round;
            _auto = _motionPaused = false;
            ResetCardMotion();
            StopIntroAudio();
            _demoElapsed = _demoMotion = 0;
            Layout();
            Render();
        }

        private async void StartChallenge(int level)
        {
            if (_challengeLoading) return;
            var localRound = SearchRound.Create(_kind, level, UnityEngine.Random.Range);
            if (_account?.IsSignedIn != true || level != 2)
            {
                _challengeStatus = null;
                BeginChallenge(level, localRound, Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _challengeRequest = request;
            _challengeLoading = true;
            _challengeStatus = "Đang lấy đề từ máy chủ…";
            BeginChallenge(level, localRound, Guid.Empty);
            try
            {
                var challenge = await _account.IssueSearchChallengeAsync(_kind, _assignmentId, request.Token);
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeLoading = false;
                _challengeStatus = null;
                BeginChallenge(level, new SearchRound(_kind, challenge.Input, challenge.Target), Guid.Parse(challenge.ClientAttemptId));
            }
            catch (Exception exception)
            {
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeLoading = false;
                _challengeStatus = exception is GameServiceException ? exception.Message : "Chưa lấy được đề tìm kiếm.";
                _challengeStatus += " Nhấn Chơi lại để thử lại.";
                Render();
            }
            finally
            {
                if (ReferenceEquals(_challengeRequest, request)) _challengeRequest = null;
            }
        }

        private void BeginChallenge(int level, SearchRound round, Guid attempt)
        {
            _demo = _auto = _timeout = _resultShown = _reportSync = _saveError = false;
            _level = level;
            _round = round;
            _telemetry.Begin(round.LessonId, level, 1, _assignmentId, attempt, new { values = round.Values, target = round.Target }, serverIssued: _account?.IsSignedIn == true && level == 2);
            _attempt = attempt;
            _actions.Clear();
            _clockSecond = -1;
            _lastWave = _wrongCard = -1;
            _intro = _elapsed = _outcome = _wrongFor = _revealFor = 0;
            _bound = _wrongBound = null;
            _feedback = "";
            ResetCardMotion();
            _cards[_round.TargetIndex].Root.SetAsLastSibling();
            _rememberBadge.transform.SetAsLastSibling();
            _result.Hide();
            HideGhost();
            _audio.Stop();
            StopIntroAudio();
            Layout();
            Render();
        }

        private void Update()
        {
            if (_round == null) return;
            if (_lastSize != ((RectTransform)transform).rect.size) { Layout(); Render(); }
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true && _settings.gameObject.activeSelf) ToggleSettings();
            if (Paused || _challengeStatus != null) return;
            float dt = Time.unscaledDeltaTime;
            if (_demo)
            {
                TickDemo(dt);
                return;
            }

            if (Intro)
            {
                _intro = Mathf.Min(IntroDuration, _intro + dt);
                SyncIntroAudio();
                Render();
                return;
            }

            if (_round.Finished)
            {
                if (!_resultShown) TickOutcome(dt);
                return;
            }
            if (_timeout) return;
            _elapsed = Mathf.Min(_timeLimit, _elapsed + dt);
            RenderClock();
            if (_elapsed >= _timeLimit)
            {
                _timeout = true;
                _telemetry.End("timed_out");
                HideGhost();
                Play(_wrong);
                ShowResult();
                Render();
                return;
            }
            if (_revealFor > 0 && (_revealFor -= dt) <= 0)
            {
                _round.Cover();
                RenderCards();
            }
            if (_wrongFor > 0 && (_wrongFor -= dt) <= 0)
            {
                _wrongCard = -1;
                _wrongBound = null;
                Render();
            }
            AnimateCards(dt);
        }

        private void TickOutcome(float dt)
        {
            _outcome += dt;
            bool won = _round.Found >= 0;
            float waveStart = Linear ? .78f : .2f;
            if (won && _outcome >= waveStart)
            {
                int waveIndex = Mathf.Min(_round.Found, Mathf.FloorToInt((_outcome - waveStart) / .09f));
                if (waveIndex > _lastWave)
                {
                    _lastWave = waveIndex;
                    Play(_wave);
                }
            }
            float duration = won ? waveStart + .09f * _round.Found + .35f : 2.15f;
            RenderCards();
            AnimateCards(dt);
            if (_outcome < duration) return;
            if (won)
            {
                SaveWin();
                Play(_finish);
            }
            ShowResult();
        }

        private void TapCard(int index)
        {
            if (!CanTap || _dragBound.HasValue) return;
            if (_bound is SearchBound bound)
            {
                MoveBoundary(bound, index);
                return;
            }

            int previousCursor = _round.Cursor;
            var outcome = _round.Tap(index);
            string action = outcome == SearchAction.Reveal && (!Linear || previousCursor == _round.Cursor) ? "reveal"
                : Linear ? index == previousCursor && outcome is SearchAction.Found or SearchAction.Missed ? "claim" : "scan" : "choose-middle";
            if (outcome != SearchAction.Ignored) _telemetry.Action(action, index, null,
                outcome is SearchAction.Reveal or SearchAction.Compare or SearchAction.Found, new { outcome = outcome.ToString() });
            switch (outcome)
            {
                case SearchAction.Reveal:
                    if (Linear && previousCursor != _round.Cursor) RecordAction("scan", index);
                    _revealFor = 2;
                    _wrongCard = -1;
                    Play(_scan);
                    break;
                case SearchAction.Wrong:
                    _wrongCard = index;
                    _wrongFor = .55f;
                    _feedback = Linear
                        ? index < _round.Cursor ? "Lá này đã được dò qua." : "Lá này chưa đến lượt được dò."
                        : "Hãy chọn thẻ ở giữa khoảng Left–Right.";
                    Play(_wrong);
                    break;
                case SearchAction.Compare:
                    RecordAction("choose-middle", index);
                    _wrongCard = -1;
                    Play(_scan);
                    break;
                case SearchAction.Found:
                    RecordAction(Linear ? "claim" : "choose-middle", index);
                    _wrongCard = -1;
                    Play(_correct);
                    break;
                case SearchAction.Missed:
                    _wrongCard = -1;
                    _feedback = index == _round.Missed ? "Lá đã chọn không mang số cần tìm." : "Bạn đã đi qua số cần tìm.";
                    Play(_wrong);
                    break;
                default:
                    return;
            }
            Render();
        }

        private void SelectBoundary(SearchBound bound)
        {
            if (!CanMove || _dragBound.HasValue) return;
            _bound = _bound == bound ? null : bound;
            Render();
        }

        private void MoveBoundary(SearchBound bound, int index)
        {
            if (!CanMove) return;
            var outcome = _round.Move(bound, index);
            if (outcome != SearchAction.Ignored) _telemetry.Action(bound == SearchBound.Left ? "move-left" : "move-right", index, null, outcome == SearchAction.Move);
            switch (outcome)
            {
                case SearchAction.Move:
                    RecordAction(bound == SearchBound.Left ? "move-left" : "move-right", index);
                    _bound = _wrongBound = null;
                    _wrongCard = -1;
                    Play(_keep);
                    break;
                case SearchAction.Wrong:
                    _wrongCard = index;
                    _wrongBound = bound;
                    _wrongFor = .9f;
                    int value = _round.Values[_round.Middle];
                    _feedback = value < _round.Target ? $"{value} < {_round.Target}. Đặt Left ngay sau Middle."
                        : $"{value} > {_round.Target}. Đặt Right ngay trước Middle.";
                    Play(_wrong);
                    break;
                default:
                    return;
            }
            Render();
        }

        private void RecordAction(string action, int index) => _actions.Add(new GameplayAction { Action = action, Index = index });

        private void SaveWin()
        {
            _telemetry.End("completed");
            bool signedIn = _account?.IsSignedIn == true;
            try
            {
                if (signedIn && _level == 2)
                {
                    _account.QueueCompletion(_attempt, _round.LessonId, _assignmentId, actions: _actions.ToArray());
                    _reportSync = true;
                    _ = _account.SyncAsync();
                }
                else _services.Progress.CompleteSearchLevel(_kind, _level, !signedIn);
            }
            catch (Exception exception)
            {
                _saveError = true;
                Debug.LogWarning("Could not save search progress (" + exception.GetType().Name + ").");
            }
        }

        private void TickDemo(float dt)
        {
            AnimateCards(dt);
            if (_demoMotion > 0)
            {
                if (_auto || !_motionPaused)
                {
                    _demoMotion -= dt * Speeds[_speed];
                    if (_demoMotion <= 0) AdvanceDemo();
                    else RenderHand();
                }
                return;
            }
            if (!_auto || DemoDone) return;
            _demoElapsed += dt * Speeds[_speed];
            if (_demoElapsed >= Frame.Duration) NextDemoFrame();
        }

        private bool _motionPaused;
        private const float DemoContact = .52f;

        private void ToggleDemo()
        {
            if (DemoDone) { StartChallenge(0); return; }
            _auto = !_auto;
            _motionPaused = !_auto;
            if (_auto && _frame == 0 && _demoMotion <= 0) NextDemoFrame();
            RenderDemo();
        }

        private void StepDemo(int direction)
        {
            _auto = _motionPaused = false;
            if (direction > 0 && DemoDone) { StartDemo(); return; }
            if (direction > 0)
            {
                if (_demoMotion <= 0) NextDemoFrame();
            }
            else
            {
                _demoMotion = _demoElapsed = 0;
                _frame = Mathf.Max(0, _frame - 1);
                _round = Frame.Round;
            }
            Render();
        }

        private void NextDemoFrame()
        {
            if (DemoDone) return;
            var next = _frames[_frame + 1];
            if (next.Step is SearchDemoStep.Reveal or SearchDemoStep.Confirm or SearchDemoStep.Found or SearchDemoStep.Move)
            {
                _demoMotion = DemoContact;
                RenderDemo();
                RenderHand();
            }
            else AdvanceDemo();
        }

        private void AdvanceDemo()
        {
            _frame++;
            _round = Frame.Round;
            _demoElapsed = _demoMotion = 0;
            Play(Frame.Step == SearchDemoStep.Found ? _correct : Frame.Step == SearchDemoStep.Move ? _keep : _scan);
            if (DemoDone) _auto = false;
            Render();
        }

        private void ToggleSettings()
        {
            bool open = !_settings.gameObject.activeSelf;
            _settings.gameObject.SetActive(open);
            if (open)
            {
                HideGhost();
                _audio.Stop();
            }
            SyncIntroAudio();
            Render();
        }

        private void Play(AudioClip clip)
        {
            if (clip && _services.Progress.SoundEnabled) _audio.PlayOneShot(clip);
        }

        private void SyncIntroAudio()
        {
            if (!Intro || Paused || !_services.Progress.SoundEnabled || _intro < CoverStart)
            {
                StopIntroAudio();
                return;
            }

            var (start, clip) = _intro switch
            {
                < ReturnEnd => (CoverStart, _cardPlace),
                < GatherEnd => (ReturnEnd, _cardSlide),
                < CutEnd => (GatherEnd, _cardCut),
                < ShuffleEnd => (CutEnd, _cardShuffle),
                _ => (ShuffleEnd, _cardSlide)
            };
            if (_introCueStart == start) return;
            StopIntroAudio();
            _introCueStart = start;
            float offset = _intro - start;
            if (!clip || offset >= clip.length) return;
            _introAudio.clip = clip;
            _introAudio.volume = clip == _cardShuffle ? .24f : .18f;
            _introAudio.time = offset;
            _introAudio.Play();
        }

        private void StopIntroAudio()
        {
            if (_introCueStart < 0) return;
            _introAudio.Stop();
            _introCueStart = -1;
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (_round == null) return;
            if (!focused) { _audio.Stop(); HideGhost(); }
            SyncIntroAudio();
            Render();
        }

        private void OnDestroy()
        {
            _challengeRequest?.Cancel();
            _challengeRequest = null;
            if (_account != null) _account.SyncChanged -= RenderSync;
        }
    }
}

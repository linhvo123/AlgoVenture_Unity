using System;
using System.Collections.Generic;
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
        private LessonRoundSession _session;
        private float _timeLimit => _session.TimeLimit;
        private float _elapsed { get => _session.Elapsed; set => _session.Elapsed = value; }
        private SearchKind _kind;
        private SearchRound _round;
        private readonly System.Random _random = new();
        private IReadOnlyList<SearchDemoFrame> _frames;
        private Guid _attempt;
        private AudioSource _audio, _introAudio;
        private AudioClip _scan, _correct, _wrong, _keep, _finish, _wave;
        private AudioClip _cardPlace, _cardSlide, _cardCut, _cardShuffle;
        private float _introCueStart = -1;
        private bool _demo, _focused = true, _auto, _resultShown, _reportSync, _saveError;
        private int _level, _frame, _speed, _wrongCard = -1, _lastWave = -1, _clockSecond;
        private float _intro, _wrongFor, _outcome, _demoElapsed, _demoMotion;
        private SearchBound? _bound, _wrongBound;
        private Action _back;

        private bool Linear => _kind == SearchKind.Linear;
        private bool Intro => !_demo && _intro < IntroDuration;
        private bool _timeout => _session?.TimedOut == true;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _settings.gameObject.activeSelf || _view.ConfirmationOpen;
        private bool CanTap => !_demo && !Paused && !Intro && !_timeout && !_round.Finished && !_wrongBound.HasValue;
        private bool CanMove => CanTap && _round.HasBoundaryMove;
        private SearchDemoFrame Frame => _frames[_frame];
        private bool DemoDone => _demo && _frame == _frames.Count - 1;

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            LessonChallengeLoader.Configure(this, body, back, launch);
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => StartChallenge(_level));
            _account = services.Account;
            _assignmentId = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _kind = launch.LessonId == "linear" ? SearchKind.Linear : SearchKind.Binary;
            _back = back;
            _view = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, "Search");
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
            Build(launch.Title);
            if (_account != null) _account.SyncChanged += RenderSync;
            if (launch.Mode == LearningMode.Demo) StartDemo();
            else StartChallenge(launch.DifficultyLevel ?? services.Progress.LessonStartingDifficulty(launch.LessonId, _services.Progress.NextSearchLevel(_kind)));
        }

        private void StartDemo()
        {
            _demo = true;
            _frames ??= DemoComplexity.Append(SearchDemoFrame.Create(_kind));
            _frame = 0;
            _round = Frame.Round;
            _auto = _motionPaused = false;
            ResetCardMotion();
            StopIntroAudio();
            _demoElapsed = _demoMotion = 0;
            Layout();
            Render();
        }

        private void Restart()
        {
            if (_demo) StartDemo();
            else StartChallenge(_level);
        }

        private void StartChallenge(int level)
            => LessonChallengeLoader.Run(this, _account, Linear ? "linear" : "binary", level, _assignmentId, true,
                challenge => BeginChallenge(level, challenge));

        private void BeginChallenge(int level, LessonChallenge challenge)
        {
            _demo = _auto = _resultShown = _reportSync = _saveError = false;
            _level = LessonChallenge.LevelOr(challenge, level);
            _round = SearchRound.FromChallenge(_kind, _level, challenge, _random.Next);
            int limit = LessonChallenge.TimeLimitOr(challenge, () => _services.Progress.LessonTimeLimit(_round.LessonId, 300, _level));
            _session = _round.StartSession(limit);
            int elapsedSinceIssueMs = challenge?.ElapsedSinceIssueMs ?? 0;
            _session.Elapsed = elapsedSinceIssueMs / 1000f;
            if (_assignmentId != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _telemetry.Begin(_round.LessonId, _level, 1, _assignmentId, _attempt,
                _round.InputSnapshot(), serverIssued: challenge != null, elapsedSinceIssueMs: elapsedSinceIssueMs);
            _telemetry.Replay(e => ClassroomReplay.Replay(_round, e));
            _clockSecond = -1;
            _lastWave = _wrongCard = -1;
            _intro = _outcome = _wrongFor = 0;
            _bound = _wrongBound = null;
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
            if (Paused) return;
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
            bool expired = _session.Advance(dt);
            RenderClock();
            if (expired)
            {
                _telemetry.End("timed_out", activeSeconds: _elapsed);
                HideGhost();
                Play(_wrong);
                ShowResult();
                Render();
                return;
            }
            if (_round.AdvanceReveal(dt)) RenderCards();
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
            bool won = _session.Won;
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
            if (won) Play(_finish);
            ShowResult();
        }

        private void TapCard(int index)
        {
            if (!CanTap || _dragBound.HasValue || !_session.CanAcceptInput()) return;
            if (_bound is SearchBound bound)
            {
                MoveBoundary(bound, index);
                return;
            }

            var outcome = _round.Tap(index, out string action);
            if (outcome != SearchAction.Ignored)
                _telemetry.Action(action, index, null, SearchRound.Accepted(outcome), new { outcome = outcome.ToString() });
            switch (outcome)
            {
                case SearchAction.Reveal:
                    _wrongCard = -1;
                    Play(_scan);
                    break;
                case SearchAction.Wrong:
                    _wrongCard = index;
                    _wrongFor = .55f;
                    Play(_wrong);
                    break;
                case SearchAction.Compare:
                    _wrongCard = -1;
                    Play(_scan);
                    break;
                case SearchAction.Found:
                    _wrongCard = -1;
                    SaveWin();
                    Play(_correct);
                    break;
                case SearchAction.Missed:
                    _wrongCard = -1;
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
            if (!CanMove || !_session.CanAcceptInput()) return;
            var outcome = _round.Move(bound, index, out string action);
            if (outcome != SearchAction.Ignored) _telemetry.Action(action, index, null, SearchRound.Accepted(outcome));
            switch (outcome)
            {
                case SearchAction.Move:
                    _bound = _wrongBound = null;
                    _wrongCard = -1;
                    Play(_keep);
                    break;
                case SearchAction.Wrong:
                    _wrongCard = index;
                    _wrongBound = bound;
                    _wrongFor = .9f;
                    Play(_wrong);
                    break;
                default:
                    return;
            }
            Render();
        }


        private void SaveWin()
        {
            bool expectOfficialResult = ChallengeProgression.ExpectsOfficialResult(_level, _assignmentId);
            var proof = expectOfficialResult ? _round.CopyActions() : null;
            _telemetry.Complete(_elapsed, _session.TimeScore, expectOfficialResult, proof);
            try
            {
                _reportSync = ChallengeProgression.SaveDifficultyWin(_level, _round.LessonId, _assignmentId, _attempt,
                    _account, proof, (level, guest) => _services.Progress.CompleteSearchLevel(_kind, level, guest));
                if (_reportSync) _ = _account.SyncAsync();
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
            if (DemoDone) { LearningSceneEntry.StartDemoChallenge(this, 0, StartChallenge); return; }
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
            if (_frame + 1 < _frames.Count - 1 &&
                next.Step is SearchDemoStep.Reveal or SearchDemoStep.Confirm or SearchDemoStep.Found or SearchDemoStep.Move)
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
            if (!DemoDone) Play(Frame.Step == SearchDemoStep.Found ? _correct : Frame.Step == SearchDemoStep.Move ? _keep : _scan);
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
            if (_account != null) _account.SyncChanged -= RenderSync;
        }
    }
}

using System;
using System.Collections.Generic;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.Features.Learning.BubbleLessonView;

namespace AlgoVenture.Features.Learning
{
    public sealed partial class LinkedTraversalLesson : MonoBehaviour
    {
        private GameplayTelemetry _telemetry;
        private const float FlipDuration = .32f, RevealTime = .12f, HideWrongAt = .9f, FinishDelay = .38f;
        private const float WaveGap = .15f, WavePulse = .52f;
        private LessonRoundSession _session;
        private float _timeLimit => _session.TimeLimit;
        private float _elapsed { get => _session.Elapsed; set => _session.Elapsed = value; }
        private static readonly float[] Speeds = { 1, 1.5f, 2 };

        private ProgressService _progress;
        private IAudioService _gameAudio;
        private IAccountGame _account;
        private string _lessonId, _assignmentId;
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private LinkedTraversal _round;
        private IReadOnlyList<(TraversalPhase Phase, int Cursor, int Revealed, int Operations, string Note)> _frames;
        private Guid _attempt;
        private bool _demo, _playing, _demoMotionPaused, _focused = true, _appPaused;
        private int _step, _speed, _clockSeconds, _turning, _wrong, _waveTone;
        private float _frameTime, _turnTime, _pulseTime, _waveTime;
        private float _cursorFrom;
        private AudioSource _audio;
        private AudioClip _visit, _retry, _wave, _finish, _reset;

        private bool _timedOut => _session?.TimedOut == true;
        private bool Paused => _telemetry?.LimitReached == true || !_focused || _appPaused || _settings.gameObject.activeSelf || _ui.ConfirmationOpen;
        private bool CanVisit => !_demo && !IntroActive && !Paused && !_timedOut && !_round.Finished;
        private bool Interactive => CanVisit && _turning < 0;
        private bool DemoDone => _demo && _step == _frames.Count - 1;
        private bool IsSearch => _lessonId == LinkedTraversal.SearchLessonId;
        private LinkedLessonProgress _stages;
        private int LaunchStage => _stages.LaunchStage;
        private bool _queued => _stages.ResultFor(_session) == LinkedStageSave.Queued;
        private bool StageAccepted => _stages.Accepted(_round.Stage, _queued, _attempt);
        private float WaveDuration => _round.Endpoint * WaveGap + WavePulse;
        private (TraversalPhase Phase, int Cursor, int Revealed, int Operations, string Note) Frame => _frames[_step];
        private float DemoSeconds => Frame.Phase switch
        {
            TraversalPhase.Intro or TraversalPhase.SkipPreview or TraversalPhase.Null or TraversalPhase.Found => 4,
            TraversalPhase.Reveal or TraversalPhase.Compare or TraversalPhase.Next when Frame.Cursor == 0 => 3.5f,
            TraversalPhase.Compare or TraversalPhase.Next => 2,
            _ => 1.5f
        };

        internal static string TitleFor(string lessonId) => lessonId == LinkedTraversal.SearchLessonId
            ? "Linked List Search" : "Linked List Traversal";

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _progress = services.Progress;
            LessonChallengeLoader.Configure(this, body, back, launch);
            _gameAudio = services.Audio;
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services, () => Paused, () => Begin(_round.Stage));
            _lessonId = launch.LessonId;
            _assignmentId = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _stages = new LinkedLessonProgress(_progress, _account, _lessonId, _assignmentId, launch);
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, services.Audio, TitleFor(_lessonId));
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _visit = Resources.Load<AudioClip>("LinkedTraversal/sfx-step");
            _reset = Resources.Load<AudioClip>("LinkedTraversal/sfx-reset");
            _retry = Resources.Load<AudioClip>("Bubble/sfx-retry");
            _wave = Resources.Load<AudioClip>("Bubble/sfx-bubble-wave");
            _finish = Resources.Load<AudioClip>("Bubble/sfx-finish");
            Build(services, back, happy, encouraging);
            _title.text = launch.Title;
            _progress.Changed += SyncResult;
            if (_account != null) _account.SyncChanged += SyncResult;
            Begin(LaunchStage, launch.Mode == LearningMode.Demo);
        }

        private void Begin(int stage, bool demo = false)
            => LessonChallengeLoader.Run(this, _account, _lessonId, stage, _assignmentId, !demo,
                challenge => BeginRound(stage, demo, challenge));

        private void BeginRound(int stage, bool demo, LessonChallenge challenge)
        {
            _audio.Stop();
            _demo = demo;
            _round = LinkedTraversal.FromChallenge(stage, IsSearch, challenge);
            _frames = demo ? DemoComplexity.Append(_round.Demo()) : null;
            int limit = LessonChallenge.TimeLimitOr(challenge, () => _progress.LessonTimeLimit(_lessonId, 300, stage - 1));
            _session = LessonRoundSession.ForBoard(limit, () => _round);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _session.Elapsed = (challenge?.ElapsedSinceIssueMs ?? 0) / 1000f;
            if (_assignmentId != null) _telemetry.TrackAssignmentTime(_session, challenge?.AttemptId ?? Guid.Empty);
            _telemetry.Begin(_lessonId, stage - 1, stage, _assignmentId, _attempt,
                _round.InputSnapshot(),
                demo, serverIssued: challenge != null,
                elapsedSinceIssueMs: challenge?.ElapsedSinceIssueMs ?? 0);
            _telemetry.Replay(e => ClassroomReplay.Replay(_round, e));
            _playing = _demoMotionPaused = false;
            _step = _waveTone = 0;
            _turning = _wrong = _clockSeconds = -1;
            _frameTime = _turnTime = _pulseTime = _waveTime = _cursorFrom = 0;
            _introTime = IsSearch && !demo ? 0 : IntroDuration;
            _result.Hide();
            _result.Sync = "";
            Layout();
        }

        private void Replay() => Begin(_round.Stage, _demo);

        private void Update()
        {
            if (_round == null) return;
            if (_size != ((RectTransform)transform).rect.size || _canvasScale != _canvas.scaleFactor) Layout();
            if (Paused || _result.IsOpen || _demo && _demoMotionPaused) return;
            float dt = Time.unscaledDeltaTime;
            if (IntroActive)
            {
                AdvanceSearchIntro(dt);
                return;
            }
            _pulseTime += dt;
            if (_demo)
            {
                _frameTime += dt * Speeds[_speed];
                if (_playing && _frameTime >= DemoSeconds) Step(1, true);
                if (DemoDone) AdvanceWave(dt);
                RenderBoard();
                return;
            }

            if (!_round.Finished)
            {
                bool expired = _session.Advance(dt);
                RenderClock();
                if (expired)
                {
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    _turning = _wrong = -1;
                    Sound(_retry);
                    _result.Show("Hết giờ!", _session.Used, 0, false, _round.Mistakes);
                    Render();
                    return;
                }
            }

            _turnTime += dt;
            if (_wrong >= 0)
            {
                if (_turnTime >= HideWrongAt + FlipDuration)
                {
                    _wrong = _turning = -1;
                    Render();
                }
            }
            else if (_turnTime >= FlipDuration) _turning = -1;

            if (_round.Finished && (IsSearch || _turnTime >= FinishDelay))
            {
                AdvanceWave(dt);
                if (_waveTime >= WaveDuration) ShowWin();
            }
            RenderBoard();
        }

        private void Visit(int index)
        {
            if (!Interactive || !_session.CanAcceptInput()) return;
            var visit = _round.Visit(index, out string action);
            if (visit == TraversalVisit.Ignored) return;
            _telemetry.Action(action, index, null, LinkedTraversal.Accepted(visit), new { outcome = visit.ToString() });
            if (LinkedTraversal.Accepted(visit)) CommitWin();
            if (visit == TraversalVisit.Confirmed)
            {
                Render();
                return;
            }

            _turning = index;
            _turnTime = _pulseTime = 0;
            _wrong = visit == TraversalVisit.Revealed ? -1 : index;
            Sound(_wrong >= 0 ? _retry : _visit);
            Render();
        }

        private void AdvanceWave(float dt)
        {
            if (_waveTime >= WaveDuration) return;
            _waveTime = Mathf.Min(_waveTime + dt, WaveDuration);
            while (_waveTone <= _round.Endpoint && _waveTime >= _waveTone * WaveGap)
            {
                Sound(_wave);
                _waveTone++;
            }
            if (DemoDone && _waveTime >= WaveDuration) Sound(_finish);
        }

        private void Step(int direction, bool auto = false)
        {
            _playing = auto;
            _demoMotionPaused = false;
            _cursorFrom = DemoCursor;
            _step = Mathf.Clamp(_step + direction, 0, _frames.Count - 1);
            _frameTime = _pulseTime = _waveTime = 0;
            _waveTone = 0;
            if (DemoDone) _playing = false;
            Sound(_step == 0 ? _reset : _visit);
            Render();
        }

        private void TogglePlayback()
        {
            if (DemoDone)
            {
                LearningSceneEntry.StartDemoChallenge(this, LaunchStage - 1, level => Begin(level + 1));
                return;
            }
            _playing = !_playing;
            _demoMotionPaused = !_playing;
            Render();
        }

        private void CommitWin() =>
            _telemetry.CompleteLinked(_stages, _session, _round.Stage, _attempt, _round.CopyActions);

        private void ShowWin()
        {
            CommitWin();
            Sound(_finish);
            _result.ShowLinkedWin(IsSearch ? "Đã tìm thấy!" : "Đường đi đã sáng!", _session,
                _round.Stage, _round.Mistakes, _stages.ResultFor(_session));
            SyncResult();
        }

        private void NextStage()
        {
            if (_round.Finished && !_timedOut && _stages.CanAdvance(_round.Stage) && StageAccepted)
                Begin(_round.Stage + 1);
        }

        private void SyncResult()
        {
            if (_round == null || _timedOut || !_result.IsOpen || !_round.Finished) return;
            string status = _account?.SyncStatus;
            bool accepted = StageAccepted;
            _result.SetNextInteractable(accepted);
            if (_queued)
                _result.Sync = accepted ? null :
                    status ?? "Đang chờ xác nhận chặng từ máy chủ…";
        }

        private void Settings(bool open)
        {
            _settings.gameObject.SetActive(open);
            if (open) Suspend();
            Render();
        }

        private void Sound(AudioClip clip, float volume = 1)
        {
            if (clip && _progress.SoundEnabled) _audio.PlayOneShot(clip, volume);
        }

        private void Suspend()
        {
            if (_demo && _playing)
            {
                _playing = false;
                _demoMotionPaused = true;
            }
            _audio.Stop();
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            if (_round == null) return;
            if (!focused) Suspend();
            Render();
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (_round == null) return;
            if (paused) Suspend();
            Render();
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= SyncResult;
            if (_account != null) _account.SyncChanged -= SyncResult;
        }
    }
}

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
        private float _timeLimit = 300;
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
        private bool _demo, _playing, _demoMotionPaused, _focused = true, _appPaused, _timedOut, _queued;
        private int _step, _speed, _clockSeconds, _turning, _wrong, _waveTone;
        private float _elapsed, _frameTime, _turnTime, _pulseTime, _waveTime;
        private float _cursorFrom;
        private AudioSource _audio;
        private AudioClip _visit, _retry, _wave, _finish, _reset;

        private bool Paused => _telemetry?.LimitReached == true || !_focused || _appPaused || _settings.gameObject.activeSelf || _ui.ConfirmationOpen;
        private bool CanVisit => !_demo && !IntroActive && !Paused && !_timedOut && !_round.Finished;
        private bool Interactive => CanVisit && _turning < 0;
        private bool DemoDone => _demo && _step == _frames.Count - 1;
        private bool IsSearch => _lessonId == LinkedTraversal.SearchLessonId;
        private int _assignmentStage;
        private int LaunchStage => _assignmentId == null ? _progress.NextLinkedStage(_lessonId) : _assignmentStage;
        private bool StageAccepted => _assignmentId == null
            ? _progress.IsLinkedStageCompleted(_lessonId, _round.Stage)
            : _queued && _account.IsAssignmentAttemptAccepted(_attempt);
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
            LessonChallengeLoader.Configure(this, body, back);
            _timeLimit = _progress.LessonTimeLimit(launch.LessonId, 300);
            _gameAudio = services.Audio;
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => Begin(_round.Stage));
            _lessonId = launch.LessonId;
            _assignmentId = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _assignmentStage = launch.AssignmentStage;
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
            _round = challenge != null
                ? new LinkedTraversal(stage, challenge.Input, IsSearch ? challenge.Target : null)
                : new LinkedTraversal(stage, IsSearch);
            _frames = demo ? DemoComplexity.Append(_round.Demo()) : null;
            _timeLimit = challenge?.TimeLimitSeconds > 0 ? challenge.TimeLimitSeconds :
                _progress.LessonTimeLimit(_lessonId, 300, stage - 1);
            _attempt = challenge?.AttemptId ?? Guid.NewGuid();
            _telemetry.Begin(_lessonId, stage - 1, stage, _assignmentId, _attempt,
                new { stage, values = _round.Values, target = _round.Target },
                demo, serverIssued: challenge != null);
            _playing = _demoMotionPaused = _timedOut = _queued = false;
            _step = _waveTone = 0;
            _turning = _wrong = _clockSeconds = -1;
            _elapsed = _frameTime = _turnTime = _pulseTime = _waveTime = _cursorFrom = 0;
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
                _elapsed = Mathf.Min(_timeLimit, _elapsed + dt);
                RenderClock();
                if (LessonTiming.Expired(_elapsed, _timeLimit, _round.Mistakes))
                {
                    _timedOut = true;
                    _telemetry.End("timed_out", activeSeconds: _elapsed);
                    _turning = _wrong = -1;
                    Sound(_retry);
                    _result.Show("Hết giờ!", LessonTiming.Used(_elapsed, _timeLimit, _round.Mistakes), 0, false,
                        note: "Thử lại để hoàn thành trong thời gian quy định.", statistics: new[] { LessonResultView.MistakeStat(_round.Mistakes) });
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
            if (!Interactive) return;
            bool claiming = IsSearch && index < _round.Visited;
            var visit = _round.Visit(index);
            if (visit != TraversalVisit.Ignored) _telemetry.Action(claiming ? "claim" : "visit", index, null, visit is TraversalVisit.Revealed or TraversalVisit.Confirmed, new { outcome = visit.ToString() });
            if (visit == TraversalVisit.Ignored) return;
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
            if (DemoDone) { Begin(LaunchStage); return; }
            _playing = !_playing;
            _demoMotionPaused = !_playing;
            Render();
        }

        private void ShowWin()
        {
            _telemetry.Complete(_elapsed, _ui.VisibleTimeScore);
            Sound(_finish);
            string route = string.Join(" → ", _round.Values) + " → NULL";
            int stars = LessonTiming.Stars(_elapsed, _timeLimit, _round.Mistakes);
            _result.SetChallenge(_round.Stage - 1);
            _result.Show(IsSearch ? "Đã tìm thấy!" : "Đường đi đã sáng!", LessonTiming.Used(_elapsed, _timeLimit, _round.Mistakes), stars, _round.Stage < 3, metric: route,
                note: IsSearch ? $"Kính lúp đã đi từ HEAD tới số {_round.Target}, ở chỉ số {_round.Endpoint}."
                    : $"Đã duyệt đủ {_round.Values.Count} nút từ HEAD theo next.",
                statistics: new[] { ("Lỗi cần sửa", _round.Mistakes.ToString()) });

            try
            {
                if (_account?.IsSignedIn == true)
                {
                    _account.QueueCompletion(_attempt, _lessonId, _assignmentId, _round.Stage, _round.CopyActions());
                    _queued = true;
                    _ = _account.SyncAsync();
                }
                else if (string.IsNullOrEmpty(_assignmentId)) _progress.CompleteGuestLinkedStage(_lessonId, _round.Stage);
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
            if (_round.Finished && !_timedOut && _round.Stage < 3 && StageAccepted)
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

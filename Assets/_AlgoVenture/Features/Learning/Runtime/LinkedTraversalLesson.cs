using System;
using System.Collections.Generic;
using System.Threading;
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
        private const float WaveGap = .15f, WavePulse = .52f, DemoInterval = .9f;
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
        private CancellationTokenSource _challengeRequest;
        private string _challengeStatus;
        private readonly List<GameplayAction> _actions = new();
        private bool _demo, _playing, _demoMotionPaused, _focused = true, _appPaused, _timedOut, _queued;
        private int _step, _speed, _clockSeconds, _turning, _wrong, _waveTone;
        private float _elapsed, _frameTime, _autoTime, _turnTime, _pulseTime, _waveTime;
        private float _cursorFrom;
        private AudioSource _audio;
        private AudioClip _visit, _retry, _wave, _finish, _reset;

        private bool Paused => _telemetry?.LimitReached == true || _challengeStatus != null || !_focused || _appPaused || _settings.gameObject.activeSelf;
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

        internal static string TitleFor(string lessonId) => lessonId == LinkedTraversal.SearchLessonId
            ? "Linked List Search" : "Linked List Traversal";

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _progress = services.Progress;
            _timeLimit = _progress.LessonTimeLimit(launch.LessonId, 300);
            _gameAudio = services.Audio;
            _account = services.Account;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => Begin(_round.Stage));
            _lessonId = launch.LessonId;
            _assignmentId = _account?.IsSignedIn == true ? launch.AssignmentId : null;
            _assignmentStage = launch.AssignmentStage;
            _ui = new BubbleLessonView((RectTransform)transform, heading, body, TitleFor(_lessonId));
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

        private async void Begin(int stage, bool demo = false)
        {
            if (_challengeRequest != null) return;
            if (demo || _account?.IsSignedIn != true)
            {
                _challengeStatus = null;
                BeginRound(stage, demo, Guid.NewGuid());
                return;
            }

            using var request = new CancellationTokenSource();
            _challengeRequest = request;
            _challengeStatus = "Đang lấy đề từ máy chủ…";
            BeginRound(stage, false, Guid.Empty);
            try
            {
                var attempt = await _account.IssueLinkedRouteChallengeAsync(_lessonId, stage, _assignmentId, request.Token);
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = null;
                BeginRound(stage, false, attempt);
            }
            catch (Exception error)
            {
                if (this == null || !ReferenceEquals(_challengeRequest, request)) return;
                _challengeStatus = (error is GameServiceException ? error.Message : "Chưa lấy được đề danh sách liên kết.")
                    + " Nhấn Chơi lại để thử lại.";
                RenderClock();
            }
            finally
            {
                if (ReferenceEquals(_challengeRequest, request)) _challengeRequest = null;
            }
        }

        private void BeginRound(int stage, bool demo, Guid attempt)
        {
            _audio.Stop();
            _demo = demo;
            _round = new LinkedTraversal(stage, IsSearch);
            _telemetry.Begin(_lessonId, stage - 1, stage, _assignmentId, attempt, new { stage, values = _round.Values, target = IsSearch ? (int?)LinkedTraversal.SearchTarget : null }, demo, serverIssued: true);
            _frames = demo ? _round.Demo() : null;
            _attempt = attempt;
            _actions.Clear();
            _playing = _demoMotionPaused = _timedOut = _queued = false;
            _step = _waveTone = 0;
            _turning = _wrong = _clockSeconds = -1;
            _elapsed = _frameTime = _autoTime = _turnTime = _pulseTime = _waveTime = _cursorFrom = 0;
            _introTime = IsSearch && !demo ? 0 : IntroDuration;
            _result.Hide();
            _result.Sync = "";
            Layout();
        }

        private void Replay()
        {
            Begin(_round.Stage, _demo);
            Sound(_reset);
        }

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
                if (_playing && (_autoTime += dt * Speeds[_speed]) >= DemoInterval) Step(1, true);
                if (DemoDone) AdvanceWave(dt);
                RenderBoard();
                return;
            }

            if (!_round.Finished || !IsSearch && _waveTime == 0)
            {
                _elapsed = Mathf.Min(_timeLimit, _elapsed + dt);
                RenderClock();
                if (_elapsed >= _timeLimit)
                {
                    _timedOut = true;
                    _telemetry.End("timed_out");
                    _turning = _wrong = -1;
                    Sound(_retry);
                    _result.Show("Hết giờ!", _elapsed, 0, false, note: "Thử lại để hoàn thành trong thời gian quy định.");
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
            if (visit == TraversalVisit.Revealed)
                _actions.Add(new GameplayAction { Action = "visit", Index = index });
            if (visit == TraversalVisit.Confirmed)
            {
                _actions.Add(new GameplayAction { Action = "claim", Index = index });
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
            _cursorFrom = IsSearch ? Mathf.Max(0, Frame.Cursor) : DemoCursor;
            _step = Mathf.Clamp(_step + direction, 0, _frames.Count - 1);
            _frameTime = _autoTime = _pulseTime = _waveTime = 0;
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
            _telemetry.End("completed");
            Sound(_finish);
            string route = string.Join(" → ", _round.Values) + " → NULL";
            int stars = _elapsed <= _timeLimit * .4f ? 3 : _elapsed <= _timeLimit * .8f ? 2 : 1;
            _result.Show(IsSearch ? "Đã tìm thấy!" : "Đường đi đã sáng!", _elapsed, stars, _round.Stage < 3, metric: route,
                note: IsSearch ? $"Kính lúp đã đi từ HEAD tới số {LinkedTraversal.SearchTarget}, ở chỉ số {_round.Endpoint}."
                    : $"Đã duyệt đủ {_round.Values.Count} nút từ HEAD theo next.",
                statistics: new[] { ("Lỗi cần sửa", _round.Mistakes.ToString()) });

            try
            {
                if (_account?.IsSignedIn == true)
                {
                    _account.QueueCompletion(_attempt, _lessonId, _assignmentId, _round.Stage, _actions.ToArray());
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
                _result.Sync = accepted ? "Đã đồng bộ tiến độ tài khoản." :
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
            var request = _challengeRequest;
            _challengeRequest = null;
            request?.Cancel();
            if (_progress != null) _progress.Changed -= SyncResult;
            if (_account != null) _account.SyncChanged -= SyncResult;
        }
    }
}

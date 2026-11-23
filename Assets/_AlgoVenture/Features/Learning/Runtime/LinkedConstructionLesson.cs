using System;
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
        private enum ConstructionDemoStep
        {
            Overview, Node, Data, Next, Head, Tail, Null, Storage,
            AccessHead, AccessNext, AccessTarget, BeforeRemoval, Bypass, Removed,
            PrepareInsert, Inserted, MemoryCost, Summary
        }

        private static readonly (ConstructionDemoStep Step, string Caption)[] DemoFrames =
        {
            (ConstructionDemoStep.Overview, "Danh sách liên kết đơn gồm các nút nối qua next. Các liên kết xác định thứ tự của danh sách."),
            (ConstructionDemoStep.Node, "Mỗi nút chứa data và next. next lưu địa chỉ của nút kế tiếp."),
            (ConstructionDemoStep.Data, "Data lưu giá trị của nút. Nút đầu trong ví dụ này có data bằng 8."),
            (ConstructionDemoStep.Next, "next của nút 8 trỏ tới nút 3. Vì vậy, nút 3 đứng sau nút 8 trong danh sách."),
            (ConstructionDemoStep.Head, "HEAD trỏ tới nút đầu. Ta bắt đầu tại HEAD rồi duyệt lần lượt theo next."),
            (ConstructionDemoStep.Tail, "Ở đây, TAIL trỏ tới nút cuối. Giữ TAIL giúp xác định ngay nơi nối thêm nút ở cuối danh sách."),
            (ConstructionDemoStep.Null, "next của nút cuối bằng NULL, cho biết danh sách đã kết thúc."),
            (ConstructionDemoStep.Storage, "Các nút có thể nằm ở những vùng nhớ khác nhau. Thứ tự 8, 3, 6, 1 vẫn do các liên kết next xác định."),
            (ConstructionDemoStep.AccessHead, "Muốn tìm nút có giá trị 6, bắt đầu tại HEAD. Danh sách liên kết đơn cần duyệt lần lượt qua next."),
            (ConstructionDemoStep.AccessNext, "Sau nút 8, duyệt nút 3 theo liên kết next. Mỗi lần duyệt chỉ biết nút kế tiếp qua liên kết này."),
            (ConstructionDemoStep.AccessTarget, "Theo 3.next để đến nút 6. Tìm một vị trí có thể cần duyệt tối đa n nút, tức O(n)."),
            (ConstructionDemoStep.BeforeRemoval, "Để xóa nút 3, cần biết nút đứng trước là 8. Nút kế tiếp của 3 là 6."),
            (ConstructionDemoStep.Bypass, "Cập nhật 8.next = 6 để danh sách bỏ qua nút 3. Các giá trị data được giữ nguyên."),
            (ConstructionDemoStep.Removed, "Sau khi tháo nút 3, các nút 6 và 1 giữ nguyên vị trí. Mảng lưu liền thường phải dồn phần tử để lấp chỗ trống."),
            (ConstructionDemoStep.PrepareInsert, "Chèn lại nút 3 giữa 8 và 6. Trước hết gán 3.next = 6 để giữ liên kết với phần sau."),
            (ConstructionDemoStep.Inserted, "Gán 8.next = 3 để nối lại nút 3. Khi đã biết nút đứng trước, cập nhật liên kết để chèn hoặc xóa tốn O(1)."),
            (ConstructionDemoStep.MemoryCost, "Mỗi nút cần thêm bộ nhớ cho next. Khi chèn nút mới, ta cấp phát thêm một nút và cập nhật liên kết."),
            (ConstructionDemoStep.Summary, DemoComplexity.Text("linked-list"))
        };
        private static readonly float[] Speeds = { 1, 1.5f, 2 };
        private static readonly Color32 Ink = new Color32(32, 35, 38, 255);
        private float _timeLimit = 300;
        private ApplicationServices _services;
        private IAccountGame _account;
        private string _assignmentId;
        private int _assignmentStage;
        private int LaunchStage => _assignmentId == null ? _services.Progress.NextLinkedConstructionStage : _assignmentStage;
        private bool StageAccepted => _assignmentId == null
            ? _services.Progress.IsLinkedConstructionStageCompleted(_round.Stage)
            : _queued && _account.IsAssignmentAttemptAccepted(_attempt);
        private BubbleLessonView _ui;
        private LessonResultView _result;
        private LinkedConstruction _round;
        private Guid _attempt;
        private CancellationTokenSource _challengeCancellation;
        private bool _loadingChallenge;
        private FoxLoadingScreen _loadingScreen;
        private bool _demo, _auto, _demoPaused, _focused = true, _timeout, _queued;
        private int _step, _speed, _clockSeconds, _dragPointer = int.MinValue;
        private float _elapsed, _beat, _feedbackFor, _celebration;
        private LinkedConcept? _selected, _dragged;
        private Target _highlight, _wrong;
        private AudioSource _audio;
        private AudioClip _tap, _correct, _retry, _wave;

        private bool Paused => _telemetry?.LimitReached == true || !_focused || _settings.gameObject.activeSelf || _ui.ConfirmationOpen;
        private bool Interactive => !_demo && !_loadingChallenge && !Paused && !_timeout && !_round.Finished;
        private bool DemoDone => _step == DemoFrames.Length - 1;
        private ConstructionDemoStep DemoStep => DemoFrames[_step].Step;
        private float DemoReadingTime => Mathf.Clamp(3 + DemoFrames[_step].Caption.Length * .025f, 4.5f, 7);
        private bool DemoBypassesSecond => _demo && DemoStep is ConstructionDemoStep.Bypass or
            ConstructionDemoStep.Removed or ConstructionDemoStep.PrepareInsert;

        public void Open(ApplicationServices services, LessonLaunch launch, TMP_FontAsset heading, TMP_FontAsset body,
            Sprite happy, Sprite encouraging, Action back)
        {
            _services = services;
            _telemetry = GameplayTelemetry.Attach(gameObject, services.Account, () => Paused, () => Begin(_round.Stage));
            _timeLimit = services.Progress.LessonTimeLimit(launch.LessonId, 300);
            _account = services.Account;
            _assignmentId = launch.AssignmentId;
            _assignmentStage = launch.AssignmentStage;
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
            Begin(launch.Mode == LearningMode.Demo ? 1 : LaunchStage,
                launch.Mode == LearningMode.Demo);
        }

        private void Begin(int stage, bool demo = false)
        {
            CancelChallenge();
            _telemetry.End("abandoned", "restart");
            _demo = demo;
            _round = new LinkedConstruction(stage);
            _loadingChallenge = !_demo && _account?.IsSignedIn == true;
            _attempt = _loadingChallenge ? Guid.Empty : Guid.NewGuid();
            if (!_loadingChallenge) BeginTelemetry(_round, serverIssued: false);
            _auto = _demoPaused = _timeout = _queued = false;
            _step = 0;
            _timeLimit = _services.Progress.LessonTimeLimit("linked-list", 300, stage - 1);
            _elapsed = _beat = _celebration = _feedbackFor = 0;
            _clockSeconds = -1;
            _selected = null;
            _highlight = _wrong = null;
            CancelDrag();
            _result.Hide();
            _result.Sync = "";
            Layout();
            if (_loadingChallenge)
            {
                if (!_loadingScreen) _loadingScreen = FoxLoadingScreen.Create(transform, () => _back.onClick.Invoke());
                _loadingScreen.Show(FoxLoadingScreen.LessonMessage);
                _challengeCancellation = new CancellationTokenSource();
                _ = LoadChallengeAsync(_round, _challengeCancellation.Token);
            }
        }

        private void BeginTelemetry(LinkedConstruction round, bool serverIssued)
            => _telemetry.Begin("linked-list", round.Stage - 1, round.Stage, _assignmentId, _attempt,
                new { stage = round.Stage, values = round.Values }, _demo, serverIssued);

        private async Task LoadChallengeAsync(LinkedConstruction round, CancellationToken cancellation)
        {
            try
            {
                var challenge = await _account.IssueLessonChallengeAsync("linked-list", round.Stage,
                    _assignmentId, cancellation);
                if (cancellation.IsCancellationRequested || !this || !ReferenceEquals(_round, round)) return;
                _round = new LinkedConstruction(round.Stage, challenge.Input);
                _attempt = challenge.AttemptId;
                if (challenge.TimeLimitSeconds > 0) _timeLimit = challenge.TimeLimitSeconds;
                RenderClock();
                _loadingChallenge = false;
                BeginTelemetry(_round, serverIssued: true);
                Render();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested || !this) return;
                _loadingChallenge = false;
                _timeout = true;
                _result.Show("Chưa tải được lượt chơi", 0, 0, false,
                    note: error is GameServiceException ? error.Message : "Hãy chọn Chơi lại để thử kết nối lại.");
                Render();
            }
            finally
            {
                if (!cancellation.IsCancellationRequested && this && _loadingScreen)
                    _loadingScreen.Hide();
            }
        }

        private void CancelChallenge()
        {
            _challengeCancellation?.Cancel();
            _challengeCancellation?.Dispose();
            _challengeCancellation = null;
            if (_loadingScreen) _loadingScreen.Hide();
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

            if (_round.Finished)
            {
                _celebration += dt;
                if (_celebration >= .65f) ShowWin();
                return;
            }

            _elapsed = Mathf.Min(_timeLimit, _elapsed + dt);
            RenderClock();
            if (_feedbackFor > 0 && (_feedbackFor -= dt) <= 0)
            {
                _highlight = _wrong = null;
                Render();
            }
            if (!LessonTiming.Expired(_elapsed, _timeLimit, _round.Mistakes)) return;
            _timeout = true;
            _telemetry.End("timed_out", activeSeconds: _elapsed);
            CancelDrag();
            Sound(_retry);
            _result.Show("Hết giờ!", LessonTiming.Used(_elapsed, _timeLimit, _round.Mistakes), 0, false,
                note: "Thử lại để hoàn thành trong thời gian quy định.", statistics: new[] { LessonResultView.MistakeStat(_round.Mistakes) });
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
            _step = Mathf.Clamp(_step + delta, 0, DemoFrames.Length - 1);
            _beat = 0;
            if (DemoDone) _auto = false;
            if (_step > 0 && !DemoDone) Sound(_tap);
            Render();
        }

        private void TogglePlayback()
        {
            if (DemoDone) { Begin(LaunchStage); return; }
            _auto = !_auto;
            _demoPaused = !_auto;
            if (_auto && _step == 0) Step(1, true);
            Render();
        }

        private void TapTarget(Target target)
        {
            if (!Interactive || _dragged.HasValue) return;
            if (_round.Explore)
            {
                bool discovered = _round.Discover(target.Concept);
                _telemetry.Action("discover", (int)target.Concept, null, discovered);
                _highlight = target;
                _feedbackFor = 1.1f;
                Sound(_tap);
                Render();
            }
            else if (_selected is LinkedConcept tag) Place(tag, target);
        }

        private void Place(LinkedConcept tag, Target target)
        {
            if (!Interactive) return;
            _selected = null;
            bool correct = _round.Place(tag, target.Concept, target.Index);
            _telemetry.Action("label", (int)tag, target.Index, correct, new { concept = (int)target.Concept });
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
            CancelDrag();
            if (hit != null) Place(tag, hit);
            else Render();
        }

        private void CancelDrag()
        {
            _dragged = null;
            _dragPointer = int.MinValue;
            if (_dragBadge) _dragBadge.gameObject.SetActive(false);
        }

        private void ShowWin()
        {
            _telemetry.Complete(_elapsed, _ui.VisibleTimeScore);
            Sound(_wave);
            try
            {
                if (_account?.IsSignedIn == true)
                {
                    _account.QueueCompletion(_attempt, "linked-list", _assignmentId, _round.Stage, _round.CopyActions());
                    _queued = true;
                    _ = _account.SyncAsync();
                }
                else _services.Progress.CompleteGuestLinkedConstructionStage(_round.Stage);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Could not save Linked List progress (" + error.GetType().Name + ").");
                _result.Sync = "Đã thắng màn. Chưa lưu được tiến độ.";
            }

            int stars = LessonTiming.Stars(_elapsed, _timeLimit, _round.Mistakes);
            _result.SetChallenge(_round.Stage - 1);
            _result.Show(_round.Explore ? "Đã khám phá cấu trúc!" : "Bạn đã hiểu cấu trúc!",
                LessonTiming.Used(_elapsed, _timeLimit, _round.Mistakes), stars, _round.Stage < 3,
                note: string.Join(" → ", _round.Values) + " → NULL",
                statistics: new[] { (_round.Explore ? "Thành phần đã khám phá" : "Thẻ đúng", _round.Found.ToString()),
                    ("Lỗi cần sửa", _round.Mistakes.ToString()) });
            SyncResult();
        }

        private void NextStage()
        {
            if (_round.Stage < 3 && StageAccepted)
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

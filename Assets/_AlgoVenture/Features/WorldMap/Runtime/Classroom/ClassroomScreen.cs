using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using static AlgoVenture.Features.WorldMap.ClassroomView;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class ClassroomScreen : MonoBehaviour
    {
        private enum Screen { Classes, Join, Classroom, Challenge, Quiz, Attempt, Leave }
        private enum Confirmation { None, Submit, Discard }
        private const int PageSize = 8;
        private const string LockedNotice = "Lớp đang tạm khóa để xử lý sự cố. Lượt đang làm được bảo lưu. Hạn nộp không tự thay đổi.";
        private static readonly Color32 Amber = new(126, 77, 12, 255);

        private ApplicationServices _services;
        private ClassroomView _view;
        private ClassroomQuizView _quizView;
        private Action _close;
        private Dictionary<string, LessonDefinition> _lessons;
        private Screen _screen;
        private LearnerClassroom[] _classes;
        private LearnerClassroom _classroom;
        private ClassroomAssignment[] _assignments;
        private ClassroomAssignment _assignment;
        private ChallengeSetFeedback _challengeFeedback;
        private ClassroomQuizResult[] _history;
        private string _reviewedReceipt;
        private ClassroomQuizAttempt _attempt;
        private ClassroomQuizResult _submitted;
        private Confirmation _confirmation;
        private int _question, _page;
        private bool _quizzes, _busy, _quizBlocked, _error;
        private bool _pollingAvailability;
        private bool _checkingLock;
        private float _nextAvailabilityRefresh;
        private int _classroomRevision;
        private int _receiptRevision;
        private int Revision => (Account as IAccountRevisions)?.ClassroomRevision ?? 0;
        private string _code = "", _notice;
        private TMP_InputField _inviteField;
        private IInstructorPreview _previewApi;
        private AssignmentPreview _quizPreview;

        private IAccountGame Account => _services.Account;
        private RectTransform Content => _view.Content;
        private bool IsPreview => _previewApi != null;

        internal static ClassroomScreen Create(Transform parent, ApplicationServices services, CurriculumCatalog catalog,
            TMP_FontAsset heading, TMP_FontAsset body, Action close, bool parentAlreadyInset)
        {
            var host = Plain(parent, "Classroom", Ground);
            host.raycastTarget = true;
            Fill(host.rectTransform);
            var screen = host.gameObject.AddComponent<ClassroomScreen>();
            screen._services = services;
            if (services.Account is IInstructorPreview { CanPreviewAssignments: true } preview)
                screen._previewApi = preview;
            screen._lessons = catalog.topics.SelectMany(topic => topic.lessons)
                .Where(lesson => lesson.hasPlayableContent).ToDictionary(lesson => lesson.id);
            screen._close = close;
            screen._view = new ClassroomView(host.rectTransform, heading, body, parentAlreadyInset);
            screen._quizView = new ClassroomQuizView(screen._view);
            _ = screen.LoadClassesAsync(services.TakeClassroomReturn());
            return screen;
        }

        private void OnEnable() => GameLanguage.Changed += LanguageChanged;
        private void OnDisable() => GameLanguage.Changed -= LanguageChanged;

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
            {
                _nextAvailabilityRefresh = _nextDeadlineCheck = _nextDraftWrite = 0;
                return;
            }
            // While a history request is in flight the previous review can still be on screen.
            if (_screen != Screen.Quiz) return;
            _review = null;
            if (_view != null) Render(_view.ScrollPosition);
        }

        private void LanguageChanged()
        {
            if (_view != null) Render(_view.ScrollPosition);
        }

        private void Update()
        {
            if (_screen == Screen.Attempt && Time.unscaledTime >= _nextDeadlineCheck)
            {
                _nextDeadlineCheck = Time.unscaledTime + .5f;
                RefreshQuizDeadline();
                SessionTick();
            }
            if (!_busy && !_pollingAvailability && Account?.IsSignedIn == true && !_services.MaintenanceActive &&
                (Account as IAccountRevisions)?.InForeground != false && _screen != Screen.Join &&
                (_classroomRevision != Revision || Time.unscaledTime >= _nextAvailabilityRefresh))
                _ = PollAvailabilityAsync();
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true && _inviteField?.isFocused != true)
                Back();
        }

        private async Task PollAvailabilityAsync()
        {
            _pollingAvailability = true;
            int revision = Revision;
            // A poll started before a receipt cannot overwrite it, even if the screen was reopened.
            int receiptRevision = _receiptRevision;
            var progress = _services.Progress;
            var screen = _screen;
            var room = _classroom;
            var expectedRoom = room;
            bool Current() => this && !_busy && screen == _screen && Account?.IsSignedIn == true &&
                receiptRevision == _receiptRevision && ReferenceEquals(expectedRoom, _classroom) &&
                ReferenceEquals(progress, _services.Progress);
            try
            {
                var classes = await FetchClassesAsync();
                if (!Current()) return;
                var current = room == null ? null : classes.FirstOrDefault(item => item.Id == room.Id);
                if (screen == Screen.Classes || room != null && current == null)
                {
                    await RefreshDepartedAsync(classes);
                    if (!Current()) return;
                }
                if (room != null && screen != Screen.Classes && current == null)
                {
                    _notice = "Bạn không còn trong lớp này.";
                    _classroom = null;
                    _assignments = null;
                    _assignment = null;
                    _history = null;
                    _review = null;
                    Switch(Screen.Classes, keepNotice: true);
                }
                else if (current != null && screen != Screen.Classes)
                {
                    var assignments = IsPreview
                        ? await _previewApi.LoadPreviewAssignmentsAsync(current.Id, destroyCancellationToken)
                        : await Account.LoadClassroomAssignmentsAsync(current.Id, destroyCancellationToken);
                    if (!Current()) return;
                    SetAssignments(assignments, current.Id);
                    _classroom = expectedRoom = current;
                    _checkingLock = false;
                    if (screen == Screen.Leave && !current.CanLeave)
                    {
                        Switch(Screen.Classroom);
                        return;
                    }
                    if (_assignment != null && screen is Screen.Quiz or Screen.Challenge or Screen.Attempt)
                    {
                        var updated = _assignments.FirstOrDefault(item => item.Id == _assignment.Id);
                        if (updated != null)
                        {
                            _assignment = updated;
                            if (updated.IsCanceled) _challengeFeedback = null;
                            if (screen == Screen.Attempt && (ClosedForPlay(updated) || ReplacedQuizAttempt(updated)))
                            {
                                if (!IsPreview && _attempt != null)
                                    (Account as IClassroomQuizDrafts)?.AcknowledgeQuizDraft(_attempt.ClientAttemptId, long.MaxValue);
                                _history = null;
                                _review = null;
                                Switch(Screen.Quiz);
                                if (!IsPreview) _ = LoadHistoryAsync();
                                return;
                            }
                            if (screen == Screen.Quiz && !IsPreview)
                            {
                                // Apply revocations before an optional history request can time out or fail.
                                if (updated.IsCanceled || !updated.AnswersPublished && _review != null)
                                {
                                    _review = null;
                                    _reviewedReceipt = null;
                                    _history = null;
                                    Render(_view.ScrollPosition);
                                }
                                await ReadQuizHistoryAsync(Current);
                                if (!Current() || _assignment?.Id != updated.Id) return;
                            }
                            else if (screen == Screen.Attempt)
                                ObserveExpiry(Due(updated.QuizExpiresAt) ?? (updated.DurationMinutes.HasValue ? null : Due(updated.DueAt)));
                        }
                        else if (screen == Screen.Attempt)
                        {
                            _notice = "Bài trắc nghiệm không còn trong lớp này.";
                            Switch(Screen.Classroom, keepNotice: true);
                        }
                        else Switch(Screen.Classroom, keepNotice: true);
                    }
                    if (room.ArchivedAt != current.ArchivedAt)
                        _notice = current.ArchivedAt == null ? "Lớp học đã được khôi phục."
                            : "Lớp học đã được lưu trữ. Lịch sử và tiến độ vẫn được giữ nguyên.";
                }
                _classes = classes;
                if (screen == Screen.Attempt && _confirmation == Confirmation.Submit && QuizUnavailable)
                    _confirmation = Confirmation.None;
                _classroomRevision = revision;
                _nextAvailabilityRefresh = _screen == Screen.Classes ? NextHistoryRefresh :
                    screen == Screen.Attempt ? Time.unscaledTime + 6f :
                    screen is Screen.Quiz or Screen.Challenge or Screen.Classroom || current?.IsLocked == true
                        ? Time.unscaledTime + 20f : float.PositiveInfinity;
                Render(_view.ScrollPosition);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException)
            {
                if (!Current()) return;
                _classroomRevision = revision;
                if (screen == Screen.Quiz)
                {
                    _review = null;
                    Render(_view.ScrollPosition);
                }
                _nextAvailabilityRefresh = Time.unscaledTime + (screen == Screen.Attempt ? 6f : 20f);
            }
            finally { _pollingAvailability = false; }
        }

        private void LateUpdate()
        {
            if (_view != null && _view.Resize(out float position)) Render(position);
        }

        private void Render(float scrollPosition = 1)
        {
            _inviteField = null;
            bool showBack = _screen != Screen.Classes || !UnityEngine.Device.Application.isMobilePlatform;
            _view.Begin(showBack ? Back : null, _busy,
                (_screen is Screen.Classes or Screen.Classroom || ((_screen is Screen.Quiz or Screen.Challenge) && !IsPreview)) ? Refresh : null);
            if (_classroom?.ArchivedAt != null && _screen is Screen.Attempt or Screen.Quiz or Screen.Challenge)
                _view.Notice(Content, "Lớp học đã được lưu trữ. Lịch sử và tiến độ vẫn được giữ nguyên; không thể bắt đầu hoặc nộp bài mới.", false);
            if (_classroom?.IsLocked == true && _screen is Screen.Attempt or Screen.Quiz or Screen.Challenge)
                _view.Notice(Content, LockedNotice, false);
            if (IsPreview) _view.Notice(Content, "Xem thử bài giao · Không lưu kết quả", false);
            switch (_screen)
            {
                case Screen.Classes: DrawClasses(); break;
                case Screen.Join: DrawJoin(); break;
                case Screen.Classroom: DrawClassroom(); break;
                case Screen.Challenge: DrawChallenge(); break;
                case Screen.Quiz: DrawQuiz(); break;
                case Screen.Attempt: DrawAttempt(); break;
                case Screen.Leave: DrawLeave(); break;
            }
            _view.End(scrollPosition);
        }

        private void DrawClasses()
        {
            if (!_busy || _classes != null) DrawNotice(Content);
            if (_classes == null)
            {
                var state = Centered(Content, "Classroom loading", 540);
                _view.State(state, _busy ? ClassroomSymbol.Refresh : ClassroomSymbol.Info,
                    _busy ? "Đang tải lớp học…" : "Chưa tải được lớp học", _busy ? null : "Dùng nút làm mới để thử lại.");
                if (!_busy && !IsPreview) DrawOpenJoin(state);
                return;
            }
            if (_classes.Length == 0)
            {
                if (_departed.Length == 0 && !_historyUnavailable) _view.CenterBody();
                var empty = Centered(Content, "Empty classroom", 580, _view.Short ? 5 : 10);
                _view.StudyIllustration(empty);
                _view.Label(empty, "Chưa có lớp học nào", _view.Narrow ? 29 : 35, true, Dark,
                    align: TextAlignmentOptions.Center);
                if (!IsPreview)
                {
                    _view.Label(empty, "Nhập mã mời từ giảng viên.", 21, false, Muted, align: TextAlignmentOptions.Center);
                    var actions = Rect(empty, "Empty classroom actions");
                    Horizontal(actions, 0).childAlignment = TextAnchor.MiddleCenter;
                    Width(DrawOpenJoin(actions).transform, _view.Narrow ? 208 : 232);
                }
                DrawDeparted();
                return;
            }

            var heading = Rect(Content, "Class list heading");
            if (_view.Narrow) Vertical(heading, 12);
            else Horizontal(heading, 16).childAlignment = TextAnchor.MiddleLeft;
            Flex(_view.Label(heading, "Lớp của tôi", _view.Narrow ? 29 : 34, true, Dark).transform);
            if (!IsPreview)
            {
                var actionsRow = Rect(heading, "Class list actions");
                Horizontal(actionsRow, 0).childAlignment = TextAnchor.MiddleLeft;
                Width(DrawOpenJoin(actionsRow).transform, 206);
            }

            var page = Page(_classes).ToArray();
            if (_view.Narrow)
            {
                foreach (var classroom in page) DrawClassCard(Content, classroom);
                DrawDeparted();
                return;
            }
            for (int i = 0; i < page.Length; i += 2)
            {
                var row = Rect(Content, "Classroom card row");
                Horizontal(row, 20);
                Flex(DrawClassCard(row, page[i]));
                if (i + 1 < page.Length) Flex(DrawClassCard(row, page[i + 1]));
                else Flex(Rect(row, "Classroom card space"));
            }
            DrawDeparted();
        }

        private UnityEngine.UI.Button DrawOpenJoin(Transform parent) =>
            ActionButton(parent, "Open join", "Tham gia lớp", ClassroomSymbol.Plus, () => Switch(Screen.Join), Sunshine);

        private RectTransform DrawClassCard(Transform parent, LearnerClassroom classroom)
        {
            var card = Plate(parent, "Classroom card", Paper, Dark, 20, raised: true);
            Vertical(card, 11, _view.Narrow ? 17 : 24);
            var icon = Rect(card, "Classroom card icon");
            Horizontal(icon, 0);
            Badge(icon, ClassroomSymbol.Book, Tint, Dark, _view.Narrow ? 46 : 58);
            _view.Label(card, classroom.Title, _view.Narrow ? 28 : 32, true, Dark, localize: false);
            if (!string.IsNullOrWhiteSpace(classroom.InstructorName))
                _view.IconText(card, classroom.InstructorName, ClassroomSymbol.People, Muted, localize: false);
            if (!IsPreview && Due(classroom.JoinedAt) is DateTimeOffset joined)
                _view.IconText(card, (GameLanguage.IsEnglish ? "Joined " : "Tham gia lúc ") +
                    FormatDate(VietnamTime.FromInstant(joined)) + " (UTC+7)", ClassroomSymbol.Clock, Muted, 18, localize: false);
            if (classroom.IsLocked)
                _view.IconText(card, "Đang tạm khóa", ClassroomSymbol.Lock, Amber, 18);
            if (classroom.ArchivedAt != null)
                _view.IconText(card, "Đã lưu trữ", ClassroomSymbol.Lock, Muted, 18);
            ActionButton(card, "Enter classroom", "Vào lớp", ClassroomSymbol.Next,
                () => _ = OpenClassroomAsync(classroom), Sunshine);
            return card;
        }

        private void DrawJoin()
        {
            _view.CenterBody();
            var parent = Centered(Content, "Classroom join form", 540);
            var card = Plate(parent, "Join a classroom", Paper, Dark, 24, raised: true);
            Vertical(card, 14, _view.Narrow ? 18 : 24);
            var title = Rect(card, "Join heading");
            Horizontal(title, 11).childAlignment = TextAnchor.MiddleLeft;
            Badge(title, ClassroomSymbol.Key, Sunshine, Dark, 50);
            Flex(_view.Label(title, "Tham gia lớp", 29, true, Dark).transform);
            _view.Label(card, "Nhập mã mời từ giảng viên.", 20, false, Muted);
            _inviteField = _view.InviteField(card, _code, value => _code = value, Join);
            _inviteField.interactable = !_busy;
            ActionButton(card, "Join classroom", "Tham gia lớp", ClassroomSymbol.Next, Join, Sunshine);
            DrawNotice(card);
        }

        private void DrawClassroom()
        {
            var chapter = _view.Chapter(Content, null, _classroom.Title, _classroom.InstructorName, ClassroomSymbol.Book, authoredTitle: true);
            if (!IsPreview && _classroom.CanLeave && _assignments != null)
            {
                bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                var actions = Rect(chapter, "Classroom membership actions");
                Vertical(actions, 0);
                Width(actions, mobile ? LessonIconButton.TouchSize : _view.Narrow ? 126 : 155);
                actions.GetComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1;
                ActionButton(actions, "Leave classroom", mobile ? null : "Rời lớp", ClassroomSymbol.Exit,
                    () => _ = RunAsync("Đang kiểm tra các bài đang làm…", () => ReviewLeaveAsync(false)), Paper, Berry);
            }
            DrawNotice(Content);
            if (_classroom.IsLocked) _view.Notice(Content, LockedNotice, false);
            if (_classroom.ArchivedAt != null)
                _view.Notice(Content, "Lớp đã lưu trữ. Bạn vẫn có thể xem kết quả đã lưu.", false);
            if (_assignments == null)
            {
                _view.State(Content, _busy ? ClassroomSymbol.Refresh : ClassroomSymbol.Info,
                    _busy ? "Đang tải bài được giao…" : "Chưa tải được bài giao", _busy ? null : "Dùng nút làm mới để thử lại.");
                return;
            }
            var tabs = Rect(Content, "Classroom tabs");
            Horizontal(tabs, 10);
            Tab(tabs, "Bộ thử thách", ClassroomSymbol.Layers, false);
            Tab(tabs, "Trắc nghiệm", ClassroomSymbol.Quiz, true);

            string kind = _quizzes ? "quiz" : "challenge";
            var items = _assignments.Where(item => item.Kind == kind)
                .OrderBy(item => IsArchived(item) || IsOverdue(item))
                .ThenBy(item => Due(item.DueAt) ?? DateTimeOffset.MaxValue)
                .ThenBy(item => item.Title, StringComparer.CurrentCulture).ToArray();
            if (items.Length == 0)
                _view.State(Content, _quizzes ? ClassroomSymbol.Quiz : ClassroomSymbol.Layers,
                    _quizzes ? "Chưa có bài trắc nghiệm" : "Chưa có bộ thử thách",
                    IsPreview ? null : "Bài sẽ xuất hiện ở đây khi giảng viên giao cho bạn.");
            foreach (var item in Page(items))
            {
                bool quiz = item.Kind == "quiz";
                var copy = _view.Record(Content, "Assignment card", quiz ? ClassroomSymbol.Quiz : ClassroomSymbol.Layers,
                    quiz ? Honey : Tint, quiz ? Amber : Purple, item.Title, () => OpenAssignment(item), interactable: !_busy);
                _view.IconText(copy, Deadline(item), ClassroomSymbol.Clock, IsOverdue(item) ? Berry : Muted);
                if (quiz)
                {
                    _view.Label(copy, AssignmentStatus(item) ?? $"{QuestionCount(item)} câu hỏi", 19, true,
                        ReadOnly(item) ? Muted : Purple);
                }
                else if (IsPreview)
                {
                    _view.Label(copy, $"{LessonIds(item).Length} màn chơi", 19, true, Purple);
                    if (AssignmentStatus(item) is string status)
                        _view.Label(copy, status, 19, true, Muted);
                }
                else DrawChallengeProgress(copy, item);
                DrawMakeup(copy, item, false);
                if (!IsPreview) DrawOfficialResult(copy, item);
            }
        }

        private void Tab(Transform parent, string label, ClassroomSymbol icon, bool quizzes)
        {
            bool active = _quizzes == quizzes;
            var button = ActionButton(parent, quizzes ? "Quiz tab" : "Challenge tab", label, icon, () =>
            {
                _quizzes = quizzes;
                _page = 0;
                ClearNotice();
                Render();
            }, active ? Sunshine : Paper, Dark);
            Flex(button.transform);
        }

        private void DrawChallenge()
        {
            DrawAssignmentIntro(ClassroomSymbol.Layers, "Bộ thử thách", _assignment);
            if (!IsPreview && !_assignment.IsCanceled) DrawChallengeFeedback();
            var ids = LessonIds(_assignment);
            if (ids.Length == 0)
                _view.State(Content, ClassroomSymbol.Layers, "Bộ thử thách chưa có màn chơi", null);
            foreach (var id in ids)
            {
                _lessons.TryGetValue(id, out var lesson);
                var stages = _assignment.StagesFor(id);
                var progress = _assignment.LessonProgress(id);
                bool completed = progress.total > 0 && progress.passed == progress.total;
                bool maintenance = lesson != null && !_services.Progress.LessonPublished(id);
                bool canPlay = lesson != null && !maintenance && !ReadOnly(_assignment) &&
                    (IsPreview || stages.Any(stage => _assignment.StageUnlocked(id, stage.Stage)));
                var copy = _view.Record(Content, "Assigned lesson", completed ? ClassroomSymbol.Check :
                    canPlay ? ClassroomSymbol.Play : ClassroomSymbol.Lock, completed ? Leaf : Tint,
                    completed ? Forest : Purple, _services.Progress.LessonName(id, lesson?.title ?? id),
                    canPlay && stages.Length == 1 ? () => _ = OpenLessonAsync(lesson, stages[0]) : null, interactable: !_busy);
                if (lesson == null)
                {
                    _view.Label(copy, "Màn chơi chưa có trong phiên bản này.", 19, false, Muted);
                    continue;
                }
                if (maintenance)
                    _view.IconText(copy, LessonRule.MaintenanceNotice, ClassroomSymbol.Info, Muted, 18);
                if (!IsPreview && progress.total > 1)
                    _view.Label(copy, $"{progress.passed}/{progress.total} chặng", 19, true, completed ? Forest : Purple);
                foreach (var stage in stages)
                {
                    bool unlocked = IsPreview || _assignment.StageUnlocked(id, stage.Stage);
                    bool done = completed || _assignment.Passed(id, stage.Stage);
                    string label = StageLabel(id, stage, done);
                    if (!unlocked && !ReadOnly(_assignment))
                        label += GameLanguage.IsEnglish ? " · Pass the previous stage first" : " · Cần qua chặng trước";
                    if (stages.Length == 1 && unlocked)
                        _view.Label(copy, label, 19, false, completed ? Forest : Muted, localize: false);
                    else if (!canPlay || !unlocked)
                        _view.IconText(copy, label, unlocked && done ? ClassroomSymbol.Check : ClassroomSymbol.Lock, Muted, 18, localize: false);
                    else
                        ActionButton(copy, "Open assigned stage", label, done ? ClassroomSymbol.Refresh : ClassroomSymbol.Play,
                            () => _ = OpenLessonAsync(lesson, stage), done ? Leaf : Sunshine);
                }
            }
        }

        private string StageLabel(string lessonId, AssignedStage stage, bool done)
        {
            var config = _assignment.LessonConfigs?.GetValueOrDefault(lessonId);
            bool en = GameLanguage.IsEnglish;
            var kind = ChallengeProgression.ForLesson(lessonId);
            string label = config?.Input?.Length > 0 ? en ? "Custom input" : "Dãy giảng viên nhập"
                : kind == ChallengeProgression.Kind.SelectableDifficulties
                    ? GameLanguage.Text(BubbleNextAction.DifficultyName(BubbleNextAction.DifficultyKey(config?.Stages?.Length > 0 ? stage.Stage - 1 : config?.Level ?? 2)))
                    : (en ? "Stage " : "Chặng ") + stage.Stage;
            if (done) label += ReadOnly(_assignment) ? en ? " · Completed" : " · Đã qua" : en ? " · Replay" : " · Chơi lại";
            if (!IsPreview && !_assignment.IsCanceled && _assignment.BestScore(lessonId, stage.Stage) is double best)
                label += " · " + ClassroomAssignment.FormatScore(best);
            return label + $" · {stage.TimeLimitSeconds}s";
        }

        private void DrawChallengeFeedback()
        {
            // Feedback can predate a withdrawn makeup. Only the current gradebook proves completion.
            var progress = _assignment.ContentProgress();
            if (_assignment.Completed == true && !_assignment.MissingScore && progress.lessons > 0 &&
                progress.completed == progress.lessons)
                _view.IconText(Content, "Chúc mừng! Bạn đã hoàn thành bộ thử thách.", ClassroomSymbol.Trophy, Forest, 22);

            var feedback = _challengeFeedback;
            if (feedback == null) return;

            foreach (var row in feedback.Lessons ?? Array.Empty<ChallengeLessonFeedback>())
            {
                if (!row.NeedsReview || !_lessons.TryGetValue(row.LessonId, out var lesson)) continue;
                string title = _services.Progress.LessonName(lesson.id, lesson.title);
                var panel = _view.Panel(Content, "Challenge feedback");
                _view.Label(panel, title, 23, true, Dark, localize: false);
                var config = _assignment.LessonConfigs?.GetValueOrDefault(row.LessonId);
                if (config?.Input?.Length > 0)
                    _view.Label(panel, GameLanguage.IsEnglish ? "Custom input" : "Dãy giảng viên nhập", 18, false, Muted, localize: false);
                else if (config?.Stages?.Length is not > 1 &&
                    ChallengeProgression.ForLesson(row.LessonId) == ChallengeProgression.Kind.SelectableDifficulties &&
                    row.Difficulty is "easy" or "medium" or "hard")
                    _view.Label(panel, $"Độ khó được giao: {BubbleNextAction.DifficultyName(row.Difficulty)}", 18, false, Muted);
                if (row.IncorrectFirstResponses > 0)
                {
                    _view.Label(panel, $"Sai ở {row.IncorrectFirstResponses} thao tác đầu tiên.", 19, false, Dark);
                    _view.Label(panel, lesson.id == "bubble" ? "Ôn cách chọn cặp cần đổi chỗ." : "Xem demo để ôn lại thứ tự thao tác.",
                        19, false, Muted);
                }
                else if (row.CorrectFirstResponses > 0)
                    _view.Label(panel, "Các thao tác đã ghi nhận đều đúng. Luyện thêm để cải thiện tốc độ.", 19, false, Dark);
                else
                    _view.Label(panel, GameLanguage.IsEnglish ? "Time expired for this attempt." : "Lượt chơi đã hết giờ.",
                        19, false, Dark, localize: false);
                if (!_services.Progress.LessonPublished(lesson.id)) continue;
                var actions = ActionRail(panel);
                ActionButton(actions, "Review challenge demo", "Xem demo", ClassroomSymbol.Play,
                    () => _ = OpenChallengeDemoAsync(lesson), Paper);
            }
        }

        private void DrawChallengeProgress(Transform parent, ClassroomAssignment assignment)
        {
            var (complete, lessons, passed, stages) = assignment.ContentProgress();
            bool all = lessons > 0 && complete == lessons;
            if (AssignmentStatus(assignment) is string status)
                _view.IconText(parent, status, ClassroomSymbol.Lock, Muted, 18);
            _view.Label(parent, lessons > 0 ? $"{complete}/{lessons} màn hoàn thành" : "—", 19, true, all ? Forest : Purple);
            if (stages > 0)
                _view.Label(parent, $"{passed}/{stages} chặng", 18, false, Muted);
            if (lessons > 0) Meter(parent, (float)complete / lessons);
        }

        private void DrawQuiz()
        {
            if (!IsPreview && _quizOverviewPending)
            {
                _view.Chapter(Content, "Trắc nghiệm", _assignment.Title, null, ClassroomSymbol.Quiz, authoredTitle: true);
                DrawNotice(Content);
                if (!_busy)
                    _view.State(Content, ClassroomSymbol.Info, "Chưa tải được lịch sử làm bài", "Dùng nút làm mới để thử lại.");
                return;
            }
            var intro = DrawAssignmentIntro(ClassroomSymbol.Quiz, "Trắc nghiệm", _assignment);
            if (CanStartQuiz(_assignment))
            {
                string label = IsPreview ? "Làm thử" : _assignment.QuizStarted ? "Tiếp tục làm bài" : "Làm bài";
                var start = ActionButton(ActionRail(intro), "Start quiz", label, ClassroomSymbol.Play,
                    () => _ = StartQuizAsync(), Sunshine);
                if (!_view.Narrow) Width(start.transform, 220);
            }
            if (IsPreview) return;
            if (_history?.Length > 0 && !CanStartQuiz(_assignment))
                _view.Label(intro, "Bạn đã nộp bài trắc nghiệm.", 20, false, Muted);
            if (_assignment.AnswersPublished && !_assignment.IsCanceled && _review != null)
            {
                _view.Label(Content, "Đáp án đã công bố", 24, true, Dark);
                _quizView.DrawReview(_review.Questions, DrawReceiptSelector());
            }
            _view.Label(Content, "Lịch sử làm bài", _view.Narrow ? 27 : 31, true, Dark);
            if (_history == null)
            {
                _view.State(Content, _busy ? ClassroomSymbol.Refresh : ClassroomSymbol.Info,
                    _busy ? "Đang tải kết quả…" : "Chưa tải được lịch sử làm bài", _busy ? null : "Dùng nút làm mới để thử lại.");
                return;
            }
            if (_history.Length == 0)
            {
                if (_assignment.Completed == true || _assignment.Reason is "VERIFYING" or "LOST_RESULT" or "MAKEUP_PENDING" || _assignment.IsCanceled)
                    _view.State(Content, ClassroomSymbol.History, GameLanguage.IsEnglish
                        ? "No submission details available" : "Chưa có chi tiết lượt nộp", null);
                else
                    _view.State(Content, ClassroomSymbol.History, "Chưa có lượt nộp",
                        CanStartQuiz(_assignment) ? "Điểm của bạn sẽ xuất hiện ở đây sau khi nộp bài." : null);
                return;
            }
            if (_history.Length > 1 && _assignment.Score == null && !_assignment.IsCanceled && !PendingQuizResult(_assignment))
                _view.IconText(Content, $"Điểm cao nhất: {_history.Max(item => item.Points):0.##}/100", ClassroomSymbol.Trophy, Forest, 21);
            foreach (var result in Page(_history))
                _quizView.DrawScore(result, Due(result.SubmittedAt) is DateTimeOffset submitted
                    ? FormatDate(VietnamTime.FromInstant(submitted)) : null, _assignment.IsCanceled);
        }

        // Each assignment has its own review, even when the official score also includes a makeup.
        // The service orders receipts newest first. Remember a manual selection by ID across polls.
        private ClassroomQuizResult DrawReceiptSelector()
        {
            if (_history == null || _history.Length == 0) return null;
            if (_history.Length == 1) return _history[0];
            int best = 0;
            for (int i = 1; i < _history.Length; i++)
                if (_history[i].Points > _history[best].Points) best = i;
            int index = _reviewedReceipt == null ? -1 : Array.FindIndex(_history, item => item.Id == _reviewedReceipt);
            if (index < 0) index = best;
            var current = _history[index];
            bool en = GameLanguage.IsEnglish;
            string label = (en ? "Attempt " : "Lượt ") + $"{_history.Length - index}/{_history.Length} · {current.DisplayScore}";
            if (current.Points == _history[best].Points) label += en ? " · Best for this quiz" : " · Cao nhất của đợt";
            if (Due(current.SubmittedAt) is DateTimeOffset submitted)
                label += " · " + FormatDate(VietnamTime.FromInstant(submitted));
            var box = _view.Panel(Content, "Review attempts", 15, 8, Tint);
            _view.Label(box, label, 20, true, Purple, localize: false);
            var actions = ActionRail(box);
            void Select(string id)
            {
                if (_screen != Screen.Quiz || _review == null || !_assignment.AnswersPublished || _assignment.IsCanceled) return;
                _reviewedReceipt = id;
                Render(_view.ScrollPosition);
            }
            if (index + 1 < _history.Length)
            {
                string previous = _history[index + 1].Id;
                ActionButton(actions, "Older quiz receipt", en ? "Previous attempt" : "Lượt trước",
                    ClassroomSymbol.History, () => Select(previous), Paper, Purple);
            }
            if (index > 0)
            {
                string next = _history[index - 1].Id;
                ActionButton(actions, "Newer quiz receipt", en ? "Next attempt" : "Lượt sau",
                    ClassroomSymbol.History, () => Select(next), Paper, Purple);
            }
            return current;
        }

        private RectTransform DrawAssignmentIntro(ClassroomSymbol icon, string section, ClassroomAssignment assignment)
        {
            _view.Chapter(Content, section, assignment.Title, null, icon, authoredTitle: true);
            DrawNotice(Content);
            var overview = _view.Panel(Content, "Assignment overview");
            DrawMakeup(overview, assignment, !IsPreview);
            _view.IconText(overview, Deadline(assignment), ClassroomSymbol.Clock, IsOverdue(assignment) ? Berry : Muted, 21);
            if (!string.IsNullOrWhiteSpace(assignment.Description))
                _view.Label(overview, assignment.Description, 22, false, Dark, localize: false);
            if (!IsPreview) DrawOfficialResult(overview, assignment);
            bool lockedMakeup = false;
            if (assignment.Kind == "challenge")
            {
                if (IsPreview && AssignmentStatus(assignment) is string previewStatus)
                    _view.IconText(overview, previewStatus, ClassroomSymbol.Info, Muted);
                if (!IsPreview)
                {
                    DrawChallengeProgress(overview, assignment);
                    if (assignment.IsMakeup && assignment.LockedStages?.Count > 0 &&
                        !ClosedForPlay(assignment) && !IsOverdue(assignment))
                    {
                        var lessons = LessonIds(assignment);
                        lockedMakeup = lessons.Length > 0 && !lessons.Any(id =>
                            assignment.StagesFor(id).Any(stage => assignment.StageUnlocked(id, stage.Stage)));
                    }
                    if (lockedMakeup)
                        _view.Label(overview, GameLanguage.IsEnglish
                            ? "All makeup stages are locked because an earlier stage is missing. Contact your instructor."
                            : "Các chặng làm bù đang khóa vì thiếu kết quả chặng trước. Hãy liên hệ giảng viên.",
                            20, true, Berry, localize: false);
                    else if (!ReadOnly(assignment))
                    {
                        if (assignment.AssignedStages?.Count > 0 &&
                            assignment.ContentProgress().stages > LessonIds(assignment).Sum(id => assignment.StagesFor(id).Length))
                            _view.Label(overview, GameLanguage.IsEnglish
                                ? "You can replay the stages listed below. Progress includes the whole assignment."
                                : "Bạn được làm lại các chặng bên dưới. Tiến độ tính trên toàn bộ bài đã giao.",
                                20, false, Muted, localize: false);
                        else
                            _view.Label(overview, GameLanguage.IsEnglish
                                ? "Unlimited replays to improve each stage until the deadline or until your instructor closes the assignment."
                                : "Không giới hạn lượt chơi. Bạn có thể nâng điểm từng chặng đến khi hết hạn hoặc giảng viên đóng bài.",
                                20, false, Muted, localize: false);
                        if (assignment.LessonIds?.Any(id => assignment.StagesFor(id).Length > 1) == true)
                            _view.Label(overview, GameLanguage.IsEnglish
                                ? "Pass each assigned stage to unlock the next one. Other algorithms unlock independently."
                                : "Qua chặng trước để mở chặng tiếp theo trong cùng thuật toán. Các thuật toán khác mở độc lập.",
                                19, false, Muted, localize: false);
                    }
                }
            }
            else
            {
                _view.IconText(overview, $"{QuestionCount(assignment)} câu hỏi", ClassroomSymbol.Quiz, Purple);
                if (!IsPreview)
                    _view.Label(overview, GameLanguage.IsEnglish ? "1 attempt · 100 points" : "1 lượt làm · Thang điểm 100",
                        20, true, Purple, localize: false);
                if (assignment.DurationMinutes is int minutes && minutes > 0)
                    _view.Label(overview, $"Thời lượng: {minutes} phút", 20, true, Purple);
                if (AssignmentStatus(assignment) is string status)
                    _view.IconText(overview, status, ClassroomSymbol.Lock, Berry);
            }
            if (!IsPreview && !lockedMakeup && !ReadOnly(assignment))
                _view.Label(overview, GameLanguage.IsEnglish
                    ? "Use the same device throughout. Continuing on another device submits your recorded work immediately and ends access on both devices."
                    : "Hãy dùng cùng một thiết bị đến hết bài. Nếu bạn làm tiếp trên thiết bị khác, hệ thống sẽ nộp bài ngay với phần đã ghi nhận. Bạn sẽ không thể làm tiếp trên cả hai thiết bị.",
                    19, false, Berry, localize: false);
            return overview;
        }

        // Danh sách bài vừa đồng bộ có thể thay đổi quyền khi bản nháp vẫn giữ đề ban đầu.
        private bool _deadlineShown;
        private float _nextDeadlineCheck;
        // The server can return a receipt for a previously accepted submission even after the cutoff.
        private bool QuizExpired => !IsPreview && !_classroom.IsLocked && _attempt?.Submission == null && Cutoff is DateTimeOffset cutoff &&
            cutoff <= AccountRefreshPolicy.NowFor(Account);
        private bool QuizUnavailable => _quizBlocked || _checkingLock || _classroom.IsLocked || ClosedForPlay(_assignment) ||
            !IsPreview && _assignment.CanPlay == false && _attempt?.Submission == null || QuizExpired;

        private void RefreshQuizDeadline()
        {
            if (_screen != Screen.Attempt || _submitted != null || _attempt.Submission != null) return;
            if (QuizExpired != _deadlineShown) Render(_view.ScrollPosition);
        }
        private bool NeedsDiscardConfirmation => _submitted == null &&
            (!IsPreview || _attempt.Submission != null || _attempt.AnsweredCount > 0);

        private void CloseAttempt()
        {
            if (_classes != null && !_classes.Any(room => room.Id == _classroom.Id))
                Switch(Screen.Classes, keepNotice: true);
            else if (_assignments != null && !_assignments.Any(item => item.Id == _assignment.Id))
                Switch(Screen.Classroom, keepNotice: true);
            else if (!IsPreview && _submitted == null && (_attempt.Submission != null || QuizUnavailable))
            {
                // Máy chủ có thể đã lưu bài dù thiết bị không nhận được phản hồi.
                _history = null;
                Switch(Screen.Quiz);
                _ = LoadHistoryAsync();
            }
            else
                Switch(Screen.Quiz);
        }

        private void DrawAttempt()
        {
            var quiz = _attempt.Assignment;
            _deadlineShown = QuizExpired;
            if (QuizUnavailable && _confirmation == Confirmation.Submit) _confirmation = Confirmation.None;
            if (_submitted != null)
            {
                var summary = _quizView.DrawResult(_submitted, IsPreview, CountedQuizScore(),
                    !IsPreview && (_assignment.IsMakeup || PendingQuizResult(_assignment)));
                var actions = ActionRail(summary);
                var back = ActionButton(actions, "Return to quiz", "Về bài trắc nghiệm", ClassroomSymbol.Back,
                    CloseAttempt, Sunshine);
                if (!_view.Narrow) Width(back.transform, 245);
                return;
            }
            DrawSessionLabels();
            if (_confirmation != Confirmation.None)
            {
                DrawQuizConfirmation();
                return;
            }
            if (_assignment.ArchivedAt != null)
                _view.IconText(Content, "Đã lưu trữ", ClassroomSymbol.Lock, Berry);
            else if (_deadlineShown) _view.IconText(Content, "Đã quá hạn", ClassroomSymbol.Clock, Berry);
            if (_attempt.Submission != null)
            {
                _view.Chapter(Content, "Trắc nghiệm", quiz.Title, null, ClassroomSymbol.Quiz, authoredTitle: true);
                DrawNotice(Content);
                if (!_busy && !QuizUnavailable)
                    ActionButton(Content, "Retry quiz submission", IsPreview ? "Chấm thử lại" : "Thử nộp lại", ClassroomSymbol.Send,
                        () => _ = SubmitQuizAsync(), Sunshine);
                return;
            }

            DrawNotice(Content);
            if (!IsPreview && QuizUnavailable)
            {
                // The receipt can arrive later. Keep the local snapshot for recovery, never the visible paper.
                if (_deadlineShown || _assignment.CanPlay == false)
                    _view.Label(Content, GameLanguage.IsEnglish ? "Waiting for the server to confirm your result."
                        : "Đang chờ máy chủ xác nhận kết quả.", 20, false, Muted, localize: false);
                return;
            }
            _quizView.DrawQuestion(_attempt, _question, !_busy && !QuizUnavailable, SelectOption);

            bool multipleQuestions = quiz.Questions.Length > 1;
            bool inlineActions = UnityEngine.Device.Application.isMobilePlatform || _view.Narrow || _view.Short;
            var submitParent = Content;
            if (multipleQuestions || !inlineActions)
            {
                var navigation = _view.NavigationRow(multipleQuestions ? $"{_question + 1}/{quiz.Questions.Length}" : null,
                    _question > 0 ? () => MoveQuestion(-1) : null,
                    _question + 1 < quiz.Questions.Length ? () => MoveQuestion(1) : null, inlineActions);
                if (!inlineActions) submitParent = navigation;
            }
            var submit = ActionButton(submitParent, "Submit quiz", IsPreview ? "Chấm thử" : "Nộp bài", ClassroomSymbol.Send,
                () => { _confirmation = Confirmation.Submit; Render(); }, Sunshine);
            submit.interactable = !_busy && !QuizUnavailable;
            if (!inlineActions) Width(submit.transform, 178);
        }

        private void SelectOption(int index)
        {
            if (_busy || _attempt.Submission != null || QuizUnavailable) return;
            Tap();
            _attempt.Select(_question, index);
            KeepDraft();
            _nextDraftWrite = 0;
            SessionTick();
            Render(_view.ScrollPosition);
        }

        private void DrawQuizConfirmation()
        {
            bool submit = _confirmation == Confirmation.Submit;
            bool leavingOnly = !submit && (QuizUnavailable || _attempt.Submission != null);
            _quizView.DrawConfirmation(submit, IsPreview, _attempt.Assignment.Questions.Length - _attempt.AnsweredCount, leavingOnly);
            ActionButton(Content, "Confirm quiz action", submit ? (IsPreview ? "Chấm thử" : "Xác nhận nộp") : leavingOnly || IsPreview ? "Quay lại" : "Bỏ lượt làm",
                submit ? ClassroomSymbol.Send : ClassroomSymbol.Exit, () =>
                {
                    if (submit || !IsPreview && !leavingOnly) _ = SubmitQuizAsync(abandon: !submit);
                    else CloseAttempt();
                }, submit ? Sunshine : Rose, submit ? Dark : Berry);
            ActionButton(Content, "Continue quiz", leavingOnly ? (GameLanguage.IsEnglish ? "Stay here" : "Ở lại") : "Quay lại làm bài", ClassroomSymbol.Back,
                () => { _confirmation = Confirmation.None; Render(); }, Paper, Purple);
        }

        private void DrawLeave()
        {
            _view.Chapter(Content, null, _classroom.Title, _classroom.InstructorName, ClassroomSymbol.People, authoredTitle: true);
            DrawNotice(Content);
            _view.State(Content, ClassroomSymbol.Exit, "Rời lớp học?",
                "Bạn sẽ mất quyền truy cập lớp này. Nếu muốn tham gia lại, bạn cần trao đổi trực tiếp với giảng viên. Giảng viên có thể từ chối.");
            var confirmation = _leave;
            bool submitting = confirmation.Work.Count > 0;
            if (submitting)
            {
                _view.Notice(Content, "Các bài dưới đây sẽ được nộp ngay theo dữ liệu máy chủ đã nhận. Bài đã nộp sẽ không mở lại khi bạn trở về lớp.", false);
                foreach (var work in confirmation.Work)
                {
                    _view.Label(Content, "• " + work.Title, 20, true, Berry, localize: false);
                    if (work.Completed)
                        _view.Label(Content, "Lượt làm lại sẽ dừng. Hệ thống giữ điểm cao nhất đã ghi nhận.", 18, false, Muted);
                }
            }
            var actions = Rect(Content, "Leave confirmation actions");
            if (_view.Narrow) Vertical(actions, 12);
            else Horizontal(actions, 12);
            var stay = ActionButton(actions, "Cancel leaving", "Ở lại lớp", ClassroomSymbol.Back,
                () => Switch(Screen.Classroom), Paper, Purple);
            var leave = ActionButton(actions, "Confirm leave", submitting ? "Nộp bài và rời lớp" : "Rời lớp", ClassroomSymbol.Exit,
                () => _ = LeaveAsync(confirmation), Rose, Berry);
            if (!_view.Narrow)
            {
                Flex(stay.transform);
                Flex(leave.transform);
            }
        }

        private async Task LoadClassesAsync((string ClassroomId, string AssignmentId) resume = default)
        {
            _screen = Screen.Classes;
            _classroomRevision = Revision;
            await RunAsync("Đang tải lớp học…", async () =>
            {
                if (!IsPreview && resume.AssignmentId != null) await Account.SyncAsync();
                if (!this) return;
                var classes = await FetchClassesAsync();
                if (!this) return;
                _classes = classes;
                await RefreshDepartedAsync(classes);
                if (!this) return;
                if (resume.ClassroomId != null)
                {
                    var classroom = _classes.FirstOrDefault(item => item.Id == resume.ClassroomId);
                    if (classroom != null) await ReadAssignmentsAsync(classroom, true, resume.AssignmentId);
                    else _notice = "Bạn không còn trong lớp này.";
                }
            });
            _nextAvailabilityRefresh = _error ? Time.unscaledTime + 60f :
                _screen == Screen.Classes ? NextHistoryRefresh : Time.unscaledTime + 20f;
        }

        private Task OpenClassroomAsync(LearnerClassroom classroom) =>
            RunAsync("Đang tải bài được giao…", () => ReadAssignmentsAsync(classroom, true));

        private async Task<LearnerClassroom[]> FetchClassesAsync()
        {
            var classes = IsPreview
                ? await _previewApi.LoadPreviewClassesAsync(destroyCancellationToken)
                : await Account.LoadClassroomsAsync(destroyCancellationToken);
            return classes.OrderBy(item => item.ArchivedAt != null)
                .ThenBy(item => item.Title, StringComparer.CurrentCulture).ToArray();
        }

        private Task RefreshClassroomAsync() => RunAsync("Đang tải bài được giao…", async () =>
        {
            var classes = await FetchClassesAsync();
            if (!this) return;
            _classes = classes;
            var classroom = classes.FirstOrDefault(item => item.Id == _classroom.Id);
            if (classroom != null) await ReadAssignmentsAsync(classroom, false);
            else
            {
                Switch(Screen.Classes, keepNotice: true);
                _notice = "Bạn không còn trong lớp này.";
            }
        });

        private async Task ReadAssignmentsAsync(LearnerClassroom classroom, bool entering, string resumeAssignment = null)
        {
            _classroom = classroom;
            _nextAvailabilityRefresh = Time.unscaledTime + 20f;
            if (entering)
            {
                _assignments = null;
                Switch(Screen.Classroom, keepNotice: true);
            }
            var assignments = IsPreview
                ? await _previewApi.LoadPreviewAssignmentsAsync(classroom.Id, destroyCancellationToken)
                : await Account.LoadClassroomAssignmentsAsync(classroom.Id, destroyCancellationToken);
            if (!this) return;
            SetAssignments(assignments, classroom.Id);
            if (entering)
                _quizzes = !_assignments.Any(item => item.Kind == "challenge") && _assignments.Any(item => item.Kind == "quiz");
            if (resumeAssignment != null)
            {
                _assignment = _assignments.FirstOrDefault(item => item.Id == resumeAssignment);
                if (_assignment != null)
                {
                    _quizzes = _assignment.Kind == "quiz";
                    _history = null;
                    _review = null;
                    Switch(_quizzes ? Screen.Quiz : Screen.Challenge, keepNotice: true);
                    if (!IsPreview && _quizzes) await ReadQuizHistoryAsync();
                    else if (!IsPreview) await ReadChallengeFeedbackAsync();
                }
                else _notice = "Bài giao không còn trong lớp này.";
            }
        }

        private void Join()
        {
            if (IsPreview || _busy || _screen != Screen.Join) return;
            string code = _code.Trim();
            if (code.Length != 8 || !code.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z'))
            {
                Feedback("Mã lớp phải gồm 8 chữ cái hoặc chữ số.");
                return;
            }
            _ = RunAsync("Đang tham gia lớp…", async () =>
            {
                var classroom = await Account.JoinClassroomAsync(code.ToUpperInvariant(), destroyCancellationToken);
                if (!this) return;
                _code = "";
                _classes = null;
                await ReadAssignmentsAsync(classroom, true);
            }, "Chưa xác nhận được việc tham gia lớp. Vui lòng làm mới danh sách lớp.");
        }

        private ClassroomLeaveConfirmation _leave;

        private async Task ReviewLeaveAsync(bool changed)
        {
            var id = _classroom.Id;
            // Re-read both membership and work. A stale or failed assignment load is not an empty list.
            _assignments = null;
            if (changed) Switch(Screen.Classroom);
            var classes = await FetchClassesAsync();
            if (!this) return;
            _classes = classes;
            var current = classes.FirstOrDefault(room => room.Id == id);
            if (current == null)
            {
                Switch(Screen.Classes);
                await RefreshDepartedAsync(classes);
                _notice = "Bạn không còn trong lớp này.";
                return;
            }
            _classroom = current;
            if (!current.CanLeave)
            {
                await ReadAssignmentsAsync(current, false);
                return;
            }
            var assignments = await Account.LoadClassroomAssignmentsAsync(id, destroyCancellationToken);
            if (!this) return;
            _leave = new ClassroomLeaveConfirmation(current, assignments);
            _assignments = assignments;
            Switch(Screen.Leave);
            if (changed) _notice = "Danh sách bài đã thay đổi. Hãy kiểm tra lại trước khi xác nhận rời lớp.";
        }

        private Task LeaveAsync(ClassroomLeaveConfirmation confirmation) => RunAsync("Đang rời lớp…", async () =>
        {
            if (IsPreview || _screen != Screen.Leave || !_classroom.CanLeave || confirmation != _leave) return;
            try
            {
                await Account.LeaveClassroomAsync(confirmation, destroyCancellationToken);
            }
            catch (GameServiceException error) when (error.StatusCode is 404 or 409)
            {
                // The server rejected this snapshot. Do not retry the DELETE without fresh consent.
                if (this) await ReviewLeaveAsync(true);
                return;
            }
            catch
            {
                if (this) Switch(Screen.Classroom);
                throw;
            }
            if (!this) return;
            _classes = _classes?.Where(item => item.Id != _classroom.Id).ToArray();
            Switch(Screen.Classes, keepNotice: true);
            _classes = await FetchClassesAsync();
            if (!this) return;
            await RefreshDepartedAsync(_classes);
            _notice = "Bạn đã rời lớp.";
        });

        private void SetAssignments(ClassroomAssignment[] assignments, string roomId)
        {
            _assignments = assignments.Where(item => item != null && item.ClassroomId == roomId).ToArray();
            _pendingOriginalId = null;
            _quizOverviewPending = false;
        }

        private void OpenAssignment(ClassroomAssignment item)
        {
            if (_busy) return;
            _assignment = item;
            _history = null;
            _review = null;
            _reviewedReceipt = null;
            _nextAvailabilityRefresh = Time.unscaledTime + 15f;
            _challengeFeedback = null;
            _quizOverviewPending = item.Kind == "quiz" && !IsPreview;
            Switch(item.Kind == "quiz" ? Screen.Quiz : Screen.Challenge);
            if (item.Kind == "quiz" && !IsPreview) _ = LoadHistoryAsync();
            if (item.Kind == "challenge" && !IsPreview) _ = RefreshChallengeFeedbackAsync();
        }

        private Task RefreshChallengeFeedbackAsync() => RunAsync("Đang tải phản hồi…", async () =>
        {
            await Account.SyncAsync();
            var latest = await Account.LoadClassroomAssignmentsAsync(_classroom.Id, destroyCancellationToken);
            if (!this) return;
            SetAssignments(latest, _classroom.Id);
            var updated = _assignments.FirstOrDefault(item => item.Id == _assignment.Id);
            if (updated != null) _assignment = updated;
            await ReadChallengeFeedbackAsync();
        });

        private async Task ReadChallengeFeedbackAsync()
        {
            _challengeFeedback = null;
            if (_assignment.IsCanceled || Account is not IChallengeFeedbackAccount feedbackAccount) return;
            string assignmentId = _assignment.Id;
            try { _challengeFeedback = await feedbackAccount.LoadChallengeFeedbackAsync(assignmentId, destroyCancellationToken); }
            catch (GameServiceException error) when (error.StatusCode == 404) { _challengeFeedback = null; }
        }

        private Task OpenChallengeDemoAsync(LessonDefinition lesson) =>
            RunAsync("Đang mở bài ôn…", async () =>
            {
                var progress = _services.Progress;
                if (Account.Settings.Maintenance) throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                await Account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(progress, _services.Progress)) return;
                if (!progress.LessonPublished(lesson.id))
                    throw new GameServiceException(LessonRule.MaintenanceNotice);
                _services.SelectLesson(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Demo);
                _services.SetClassroomReturn(_classroom.Id, _assignment.Id);
                try { await _services.Navigation.NavigateAsync(AppScene.Learning); }
                catch { _services.TakeClassroomReturn(); throw; }
            });

        private Task LoadHistoryAsync()
        {
            // Discard older polls, including those started before a deliberate refresh.
            _receiptRevision++;
            _quizOverviewPending = true;
            return RunAsync("Đang tải kết quả…", () => ReadQuizHistoryAsync());
        }

        private Task StartQuizAsync() => RunAsync("Đang mở bài trắc nghiệm…", async () =>
        {
            _quizPreview = IsPreview
                ? await _previewApi.LoadAssignmentPreviewAsync(_assignment.Id, destroyCancellationToken) : null;
            ClassroomQuizSession session = null;
            ClassroomAssignment quiz;
            if (IsPreview) quiz = _quizPreview.Assignment;
            else if (Account is IClassroomQuizSessions sessions)
            {
                session = await sessions.StartClassroomQuizAsync(_assignment.Id, destroyCancellationToken);
                if (!this) return;
                if (session.Submission != null)
                {
                    (Account as IClassroomQuizDrafts)?.AcknowledgeQuizDraft(session.ClientAttemptId, long.MaxValue);
                    ShowReceipt(session.Submission);
                    return;
                }
                // Keep the question payload separate from the read-only list. Do not cache it in the class card.
                quiz = new ClassroomAssignment
                {
                    Id = _assignment.Id, ClassroomId = _classroom.Id, Kind = "quiz", Title = _assignment.Title,
                    DueAt = _assignment.DueAt, DurationMinutes = _assignment.DurationMinutes, Questions = session.Questions
                };
                _assignment.QuizStarted = true;
            }
            else quiz = await Account.LoadClassroomQuizAsync(_classroom.Id, _assignment.Id, destroyCancellationToken);
            if (!this) return;
            if (quiz?.ClassroomId != _classroom.Id || quiz.Id != _assignment.Id)
                throw new GameServiceException("Bài trắc nghiệm không còn trong lớp này.");
            if (!IsPreview && (ReadOnly(_assignment) || !CanStartQuiz(_assignment)))
                throw new GameServiceException("Bài trắc nghiệm chưa mở hoặc đã đóng.");
            _submitted = null;
            bool needsReview = false;
            _attempt = session != null && Account is IClassroomQuizDrafts drafts
                ? drafts.RestoreQuizDraft(quiz, session, out needsReview) ?? new ClassroomQuizAttempt(quiz, session)
                : new ClassroomQuizAttempt(quiz, session);
            StartSessionClock(session);
            _nextAvailabilityRefresh = Time.unscaledTime + 6f;
            _question = 0;
            _checkingLock = _quizBlocked = false;
            Switch(Screen.Attempt);
            if (needsReview)
                _notice = "Bản nháp trên máy chủ đã thay đổi. Hãy kiểm tra lại câu trả lời trước khi xác nhận nộp.";
        });

        private Task SubmitQuizAsync(bool abandon = false)
        {
            RefreshQuizDeadline();
            if (_busy || QuizUnavailable || _submitted != null) return Task.CompletedTask;
            var submission = _attempt.PrepareSubmission(abandon);
            KeepDraft();
            _confirmation = Confirmation.None;
            if (IsPreview)
            {
                return RunAsync("Đang chấm thử…", () =>
                {
                    _submitted = _quizPreview.GradeQuiz(submission);
                    return Task.CompletedTask;
                });
            }
            return RunAsync("Đang nộp bài…", async () =>
            {
                try
                {
                    var result = await Account.SubmitClassroomQuizAsync(_attempt.Assignment.Id, submission, destroyCancellationToken);
                    if (!this) return;
                    ShowReceipt(result);
                }
                catch (GameServiceException error)
                {
                    if (ClassLockChanged(error)) return;
                    // Giữ nguyên dữ liệu đã chốt khi gặp lỗi chưa rõ kết quả, để lần thử lại không tạo ra lượt làm thứ hai.
                    _quizBlocked = error.StatusCode is >= 400 and < 500 and not 408 and not 429;
                    throw;
                }
            }, "Không xác nhận được kết quả nộp bài. Vui lòng thử lại.");
        }

        private Task OpenLessonAsync(LessonDefinition lesson, AssignedStage stage) => RunAsync("Đang mở màn chơi…", async () =>
        {
            var progress = _services.Progress;
            if (Account.Settings.Maintenance) throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
            string title = progress.LessonName(lesson.id, lesson.title);
            if (IsPreview)
            {
                var preview = await _previewApi.LoadStagePreviewAsync(_assignment.Id, lesson.id, stage.Stage, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading) return;
                if (preview.Assignment?.ClassroomId != _classroom.Id)
                    throw new GameServiceException("Bài giao không còn trong lớp này.");
                _services.SelectPreviewLesson(preview, lesson.id, title, stage.Stage);
            }
            else
            {
                if (ReadOnly(_assignment) || !_assignment.StageUnlocked(lesson.id, stage.Stage))
                    throw new GameServiceException(GameLanguage.IsEnglish ? "This stage is locked." : "Chặng này đang khóa.");
                var launch = new LessonLaunch(lesson.id, title, LearningMode.Challenge,
                    _assignment.Id, assignmentStage: stage.Stage);
                await Account.CheckAssignmentLessonAccessAsync(launch, destroyCancellationToken);
                await Account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress)) return;
                if (!progress.LessonPublished(lesson.id)) throw new GameServiceException(LessonRule.MaintenanceNotice);
                var selected = _assignment.LessonConfigs?.GetValueOrDefault(lesson.id);
                int? level = ChallengeProgression.ForLesson(lesson.id) == ChallengeProgression.Kind.SelectableDifficulties &&
                    !(selected?.Input?.Length > 0)
                    ? selected?.Stages?.Length > 0 ? stage.Stage - 1 : selected?.Level : (int?)null;
                _services.SelectLesson(launch.LessonId, launch.Title, launch.Mode, launch.AssignmentId, launch.AssignmentStage,
                    bubbleLevel: level, assignmentDeadline: launch.AssignmentDeadline ?? Due(_assignment.DueAt), assignment: _assignment);
            }
            _services.SetClassroomReturn(_classroom.Id, _assignment.Id);
            try { await _services.Navigation.NavigateAsync(AppScene.Learning); }
            catch { _services.TakeClassroomReturn(); throw; }
        }, "Chưa mở được màn chơi. Vui lòng thử lại.");

        private void Refresh()
        {
            if (_busy) return;
            Tap();
            if (_screen is Screen.Challenge or Screen.Quiz) _nextAvailabilityRefresh = 0;
            switch (_screen)
            {
                case Screen.Classes: _ = LoadClassesAsync(); break;
                case Screen.Classroom: _ = RefreshClassroomAsync(); break;
                case Screen.Challenge when !IsPreview: _ = RefreshChallengeFeedbackAsync(); break;
                case Screen.Quiz when !IsPreview: _ = LoadHistoryAsync(); break;
            }
        }

        internal bool CanLeaveBottomTab()
        {
            if (_busy || _services.Navigation.IsLoading) return false;
            if (_screen != Screen.Attempt || !NeedsDiscardConfirmation) return true;
            _confirmation = Confirmation.Discard;
            Render();
            return false;
        }

        private void Back()
        {
            if (_busy || _services.Navigation.IsLoading) return;
            switch (_screen)
            {
                case Screen.Classes:
                    _close();
                    break;
                case Screen.Join:
                    Switch(Screen.Classes);
                    break;
                case Screen.Classroom:
                    if (_classes == null) _ = LoadClassesAsync();
                    else Switch(Screen.Classes);
                    break;
                case Screen.Challenge:
                case Screen.Quiz:
                case Screen.Leave:
                    Switch(Screen.Classroom);
                    break;
                case Screen.Attempt:
                    if (!NeedsDiscardConfirmation) CloseAttempt();
                    else
                    {
                        _confirmation = _confirmation == Confirmation.None ? Confirmation.Discard : Confirmation.None;
                        Render();
                    }
                    break;
            }
        }

        private void Switch(Screen screen, bool keepNotice = false)
        {
            // The leave prompt suspends periodic refresh. A deadline may pass without a revision change.
            if (_screen == Screen.Leave && screen == Screen.Classroom) _nextAvailabilityRefresh = 0;
            _screen = screen;
            if (screen == Screen.Classes) _nextAvailabilityRefresh = NextHistoryRefresh;
            if (screen != Screen.Leave) _leave = null;
            _page = 0;
            _confirmation = Confirmation.None;
            if (screen != Screen.Attempt) { _attempt = null; _submitted = null; }
            if (!keepNotice) ClearNotice();
            Render();
        }

        private IEnumerable<T> Page<T>(T[] items)
        {
            int pages = (items.Length + PageSize - 1) / PageSize;
            _page = Mathf.Clamp(_page, 0, Mathf.Max(0, pages - 1));
            if (pages > 1)
                _view.NavigationRow($"{_page + 1}/{pages}", _page > 0 && !_busy ? () => MovePage(-1) : null,
                    _page + 1 < pages && !_busy ? () => MovePage(1) : null);
            return items.Skip(_page * PageSize).Take(PageSize);
        }

        private void MovePage(int delta)
        {
            if (_busy) return;
            Tap();
            _page += delta;
            Render();
        }

        private void MoveQuestion(int delta)
        {
            if (_busy || _screen != Screen.Attempt || _attempt?.Submission != null || _submitted != null) return;
            RefreshQuizDeadline();
            if (QuizUnavailable) return;
            Tap();
            _question += delta;
            Render();
        }

        private async Task RunAsync(string loading, Func<Task> operation,
            string fallback = "Chưa tải được dữ liệu lớp học. Vui lòng thử lại.")
        {
            if (_busy) return;
            _busy = true;
            _error = false;
            _notice = loading;
            Render();
            try
            {
                await operation();
                if (_notice == loading) ClearNotice();
            }
            catch (OperationCanceledException) { ClearNotice(); }
            catch (GameServiceException error) { _notice = error.Message; _error = true; }
            catch (Exception error)
            {
                Debug.LogException(error);
                _notice = fallback;
                _error = true;
            }
            finally
            {
                _busy = false;
                if (this) Render();
            }
        }

        private void Tap() => _services.Audio.PlayTap();
        private void ClearNotice() { _notice = null; _error = false; }
        private void DrawNotice(Transform parent)
        {
            if (!string.IsNullOrWhiteSpace(_notice)) _view.Notice(parent, _notice, _error);
        }

        private void Feedback(string message)
        {
            _notice = message;
            _error = true;
            Render(_view.ScrollPosition);
        }

        private Transform ActionRail(Transform parent)
        {
            if (_view.Narrow) return parent;
            var row = Rect(parent, "Classroom action row");
            Horizontal(row, 10);
            return row;
        }

        private UnityEngine.UI.Button ActionButton(Transform parent, string name, string label, ClassroomSymbol icon, Action action,
            Color fill, Color? ink = null)
        {
            var button = _view.Control(parent, name, label, icon, () =>
            {
                if (_busy) return;
                Tap();
                action();
            }, fill, ink ?? Dark, _view.Narrow ? 19 : 21);
            button.interactable = !_busy;
            return button;
        }

        private bool CanStartQuiz(ClassroomAssignment assignment)
        {
            return !ReadOnly(assignment) && (IsPreview || (assignment.CanPlay ?? _history?.Length == 0));
        }

        private bool IsArchived(ClassroomAssignment assignment) =>
            _classroom.ArchivedAt != null || assignment.ArchivedAt != null;
        // A closed or canceled delivery can still be previewed locally by its instructor.
        private bool ClosedForPlay(ClassroomAssignment assignment) => IsArchived(assignment) ||
            !IsPreview && (assignment.IsClosed || assignment.IsCanceled);
        private bool ReadOnly(ClassroomAssignment assignment) => _classroom.IsLocked || ClosedForPlay(assignment) ||
            !IsPreview && (assignment.CanPlay == false || IsOverdue(assignment));
        private static int QuestionCount(ClassroomAssignment item) =>
            item.QuestionCount > 0 ? item.QuestionCount : item.Questions?.Length ?? 0;
        private string AssignmentStatus(ClassroomAssignment item) =>
            item.IsCanceled ? "Đã hủy" : item.IsClosed ? "Đã đóng" : IsArchived(item) ? "Đã lưu trữ" :
                _classroom.IsLocked ? "Đang tạm khóa" : IsOverdue(item) ? "Đã quá hạn" : null;

        private void DrawOfficialResult(Transform parent, ClassroomAssignment assignment)
        {
            if (assignment.Completed is bool done)
                _view.Label(parent, done ? "Đã hoàn thành" : "Chưa hoàn thành", 19, true, done ? Forest : Muted);
            if (assignment.Id != _pendingOriginalId && assignment.Score is double score)
            {
                string label = assignment.IsMakeup ? GameLanguage.IsEnglish ? "Makeup score " : "Điểm đợt bù " : "";
                _view.Label(parent, label + ClassroomAssignment.FormatScore(score), 21, true, Forest, localize: false);
            }
            string incident = assignment.IsCanceled ? null : assignment.IncidentStatus;
            bool pending = incident is "CONFIRMED" or "VERIFYING";
            if (!(pending && assignment.Reason == "VERIFYING") && ClassroomQuizView.Reason(assignment.Reason) is string reason)
                _view.Label(parent, reason, 18, false, Muted, localize: false);
            if (!assignment.IsCanceled && assignment.QuizOutcome != assignment.Reason &&
                assignment.QuizOutcome is "BLANK_PAPER" or "NO_CORRECT_ANSWER")
                _view.Label(parent, ClassroomQuizView.Reason(assignment.QuizOutcome), 18, false, Muted, localize: false);
            if (pending)
                _view.Label(parent, ClassroomQuizView.Reason(incident), 18, false, Muted, localize: false);
            if (assignment.MissingScore && !assignment.IsCanceled && !pending &&
                assignment.Reason is not ("MISSING_SCORE" or "VERIFYING" or "LOST_RESULT" or "MAKEUP_PENDING"))
                _view.Label(parent, ClassroomQuizView.Reason("MISSING_SCORE"), 18, false, Muted, localize: false);
        }

        private void DrawMakeup(Transform parent, ClassroomAssignment assignment, bool detail)
        {
            if (!assignment.IsMakeup) return;
            var source = _assignments?.FirstOrDefault(item => item.Id == assignment.ParentId);
            string original = string.IsNullOrWhiteSpace(assignment.ParentTitle)
                ? source?.Title ?? assignment.ParentId : assignment.ParentTitle;
            bool en = GameLanguage.IsEnglish;
            _view.Label(parent, (en ? "Makeup for " : "Đợt bù cho ") + original, 20, true, Purple, localize: false);
            if (!detail || assignment.IsCanceled) return;
            if (!ReadOnly(assignment) && assignment.Completed != true)
                _view.Label(parent, en ? "Makeup required due to a system error." : "Lỗi hệ thống, cần làm bù.",
                    19, true, Amber, localize: false);
            string rule = assignment.Kind == "quiz"
                ? en ? "Only the highest valid quiz score counts toward the original assignment."
                     : "Bài gốc chỉ tính một lần, lấy điểm quiz hợp lệ cao nhất."
                : en ? "The original assignment counts once, using the highest valid score for each stage."
                     : "Bài gốc chỉ tính một lần, lấy điểm hợp lệ cao nhất của từng chặng.";
            _view.Label(parent, rule, 18, false, Muted, localize: false);
            if (OfficialParentScore(assignment, source) is double score)
                _view.Label(parent, (en ? "Official score on the original assignment " : "Điểm chính thức của bài gốc ") +
                    ClassroomAssignment.FormatScore(score), 19, true, Forest, localize: false);
        }
        private bool IsOverdue(ClassroomAssignment assignment) =>
            Due(assignment.DueAt) is DateTimeOffset due && due <= AccountRefreshPolicy.NowFor(Account);
        private static DateTimeOffset? Due(string value) =>
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        private static string Deadline(ClassroomAssignment assignment) =>
            Due(assignment.DueAt) is DateTimeOffset due
                ? $"Hạn nộp: {FormatDeadline(assignment, due)}"
                : "Không có hạn nộp";
        private static string FormatDeadline(ClassroomAssignment assignment, DateTimeOffset cutoff) =>
            assignment.PreciseDeadline || VietnamTime.FromInstant(cutoff).TimeOfDay != TimeSpan.Zero
                ? FormatDate(VietnamTime.FromInstant(cutoff)) + " (UTC+7)"
                : (GameLanguage.IsEnglish ? "End of " : "Hết ngày ") +
                  VietnamTime.FromInstant(cutoff.AddTicks(-1)).ToString(GameLanguage.IsEnglish ? "d" : "dd/MM/yyyy", GameLanguage.Culture) +
                  " (UTC+7)";

        private static string FormatDate(DateTimeOffset date) =>
            date.ToString(GameLanguage.IsEnglish ? "g" : "dd/MM/yyyy HH:mm", GameLanguage.Culture);
        private static string[] LessonIds(ClassroomAssignment assignment) =>
            (assignment.LessonIds ?? Array.Empty<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
    }
}

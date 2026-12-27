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
    internal sealed class ClassroomScreen : MonoBehaviour
    {
        private enum Screen { Classes, Join, Classroom, Challenge, Quiz, Attempt, Leave }
        private enum Confirmation { None, Submit, Discard }
        private const int PageSize = 8;
        private static readonly Color32 Amber = new(126, 77, 12, 255);

        private ApplicationServices _services;
        private ClassroomView _view;
        private Action _close;
        private Dictionary<string, LessonDefinition> _lessons;
        private Screen _screen;
        private LearnerClassroom[] _classes;
        private LearnerClassroom _classroom;
        private ClassroomAssignment[] _assignments;
        private ClassroomAssignment _assignment;
        private ChallengeSetFeedback _challengeFeedback;
        private ClassroomQuizResult[] _history;
        private ClassroomQuizAttempt _attempt;
        private ClassroomQuizResult _submitted;
        private Confirmation _confirmation;
        private int _question, _page;
        private bool _quizzes, _busy, _quizBlocked, _error;
        private bool _pollingAvailability;
        private float _nextAvailabilityRefresh;
        private int _classroomRevision;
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
            _ = screen.LoadClassesAsync(services.TakeClassroomReturn());
            return screen;
        }

        private void OnEnable() => GameLanguage.Changed += LanguageChanged;
        private void OnDisable() => GameLanguage.Changed -= LanguageChanged;

        private void LanguageChanged()
        {
            if (_view != null) Render(_view.ScrollPosition);
        }

        private void Update()
        {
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
            var progress = _services.Progress;
            var screen = _screen;
            var room = _classroom;
            bool Current() => this && !_busy && screen == _screen && Account?.IsSignedIn == true &&
                ReferenceEquals(room, _classroom) && ReferenceEquals(progress, _services.Progress);
            try
            {
                var classes = await FetchClassesAsync();
                if (!Current()) return;
                var current = room == null ? null : classes.FirstOrDefault(item => item.Id == room.Id);
                if (room != null && screen != Screen.Classes && current == null)
                {
                    _notice = "Bạn không còn trong lớp này.";
                    if (screen == Screen.Attempt) _quizBlocked = true; // Keep the draft until the learner exits.
                    else Switch(Screen.Classes, keepNotice: true);
                }
                else if (current != null && screen != Screen.Classes)
                {
                    var assignments = IsPreview
                        ? await _previewApi.LoadPreviewAssignmentsAsync(current.Id, destroyCancellationToken)
                        : await Account.LoadClassroomAssignmentsAsync(current.Id, destroyCancellationToken);
                    if (!Current()) return;
                    _classroom = current;
                    _assignments = assignments.Where(item => item != null && item.ClassroomId == current.Id).ToArray();
                    if (_assignment != null && screen is Screen.Quiz or Screen.Challenge or Screen.Attempt)
                    {
                        var updated = _assignments.FirstOrDefault(item => item.Id == _assignment.Id);
                        if (updated != null) _assignment = updated;
                        else if (screen == Screen.Attempt) _quizBlocked = true;
                        else Switch(Screen.Classroom, keepNotice: true);
                    }
                    if (room.ArchivedAt != current.ArchivedAt)
                        _notice = current.ArchivedAt == null ? "Lớp học đã được khôi phục."
                            : "Lớp học đã được lưu trữ. Lịch sử và tiến độ vẫn được giữ nguyên.";
                }
                _classes = classes;
                _classroomRevision = revision;
                _nextAvailabilityRefresh = float.PositiveInfinity;
                Render(_view.ScrollPosition);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException)
            {
                _classroomRevision = revision;
                _nextAvailabilityRefresh = Time.unscaledTime + 60f;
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
                _view.CenterBody();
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
            if (!IsPreview && _classroom.ArchivedAt == null)
            {
                bool mobile = UnityEngine.Device.Application.isMobilePlatform;
                var actions = Rect(chapter, "Classroom membership actions");
                Vertical(actions, 0);
                Width(actions, mobile ? LessonIconButton.TouchSize : _view.Narrow ? 126 : 155);
                actions.GetComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1;
                ActionButton(actions, "Leave classroom", mobile ? null : "Rời lớp", ClassroomSymbol.Exit,
                    () => Switch(Screen.Leave), Paper, Berry);
            }
            DrawNotice(Content);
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
                    _view.Label(copy, IsArchived(item) ? "Đã lưu trữ" :
                        IsOverdue(item) ? "Đã quá hạn" : $"{item.Questions?.Length ?? 0} câu hỏi", 19, true,
                        ReadOnly(item) ? Muted : Purple);
                }
                else if (IsPreview) _view.Label(copy, $"{LessonIds(item).Length} màn chơi", 19, true, Purple);
                else DrawChallengeProgress(copy, item);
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
            if (!IsPreview) DrawChallengeFeedback();
            var ids = LessonIds(_assignment);
            if (ids.Length == 0)
                _view.State(Content, ClassroomSymbol.Layers, "Bộ thử thách chưa có màn chơi", null);
            foreach (var id in ids)
            {
                _lessons.TryGetValue(id, out var lesson);
                bool completed = _challengeFeedback?.CompletedLessonIds?.Contains(id) ?? Completed(_assignment, id);
                bool used = !IsPreview && HasUsedAttempt(_assignment, id);
                bool canPlay = lesson != null && !ReadOnly(_assignment) && (IsPreview || !completed && !used);
                var copy = _view.Record(Content, "Assigned lesson", completed ? ClassroomSymbol.Check :
                    canPlay ? ClassroomSymbol.Play : ClassroomSymbol.Lock, completed ? Leaf : Tint,
                    completed ? Forest : Purple, _services.Progress.LessonName(id, lesson?.title ?? id),
                    canPlay ? () => _ = OpenLessonAsync(lesson) : null, interactable: !_busy);
                string status;
                if (completed) status = "Đã hoàn thành";
                else if (ReadOnly(_assignment)) status = "Chỉ xem";
                else if (lesson == null) status = "Màn chơi chưa có trong phiên bản này.";
                else if (IsPreview) status = "Chơi thử";
                else if (used) status = GameLanguage.IsEnglish ? "Attempt used" : "Đã dùng lượt chơi";
                else if (id.StartsWith("linked-", StringComparison.Ordinal))
                    status = $"Chơi chặng {_assignment.NextLinkedStage(id)}/3";
                else status = "Vào màn chơi";
                _view.Label(copy, status, 20, false, completed ? Forest : Muted, localize: !used || completed || ReadOnly(_assignment));
            }
        }

        private void DrawChallengeFeedback()
        {
            var feedback = _challengeFeedback;
            if (feedback == null) return;
            if (feedback.TotalLessons > 0 && feedback.CompletedLessons == feedback.TotalLessons)
                _view.IconText(Content, "Chúc mừng! Bạn đã hoàn thành bộ thử thách.", ClassroomSymbol.Trophy, Forest, 22);

            foreach (var row in feedback.Lessons ?? Array.Empty<ChallengeLessonFeedback>())
            {
                if (!row.NeedsReview || !_lessons.TryGetValue(row.LessonId, out var lesson)) continue;
                string title = _services.Progress.LessonName(lesson.id, lesson.title);
                var panel = _view.Panel(Content, "Challenge feedback");
                _view.Label(panel, title, 23, true, Dark, localize: false);
                if (row.Difficulty is "easy" or "medium" or "hard")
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
            var ids = LessonIds(assignment);
            int complete = _screen == Screen.Challenge && _challengeFeedback != null
                ? _challengeFeedback.CompletedLessons : ids.Count(id => Completed(assignment, id));
            bool all = ids.Length > 0 && complete == ids.Length;
            if (IsArchived(assignment) || IsOverdue(assignment))
                _view.IconText(parent, IsArchived(assignment) ? "Đã lưu trữ" : "Đã quá hạn", ClassroomSymbol.Lock, Muted, 18);
            _view.Label(parent, $"{complete}/{ids.Length} màn hoàn thành", 19, true, all ? Forest : Purple);
            if (ids.Length != 0) Meter(parent, (float)complete / ids.Length);
        }

        private void DrawQuiz()
        {
            var intro = DrawAssignmentIntro(ClassroomSymbol.Quiz, "Trắc nghiệm", _assignment);
            if (CanStartQuiz(_assignment))
            {
                string label = IsPreview ? "Làm thử" : "Làm bài";
                var start = ActionButton(ActionRail(intro), "Start quiz", label, ClassroomSymbol.Play,
                    () => _ = StartQuizAsync(), Sunshine);
                if (!_view.Narrow) Width(start.transform, 220);
            }
            if (IsPreview) return;
            if (_history?.Length > 0)
                _view.Label(intro, "Bạn đã nộp bài trắc nghiệm.", 20, false, Muted);
            _view.Label(Content, "Lịch sử làm bài", _view.Narrow ? 27 : 31, true, Dark);
            if (_history == null)
            {
                _view.State(Content, _busy ? ClassroomSymbol.Refresh : ClassroomSymbol.Info,
                    _busy ? "Đang tải kết quả…" : "Chưa tải được lịch sử làm bài", _busy ? null : "Dùng nút làm mới để thử lại.");
                return;
            }
            if (_history.Length == 0)
            {
                _view.State(Content, ClassroomSymbol.History, "Chưa có lượt nộp", "Điểm của bạn sẽ xuất hiện ở đây sau khi nộp bài.");
                return;
            }
            int best = _history.Max(item => item.ScorePercent);
            _view.IconText(Content, $"Điểm cao nhất: {best}%", ClassroomSymbol.Trophy, Forest, 21);
            foreach (var result in Page(_history)) DrawScore(result);
        }

        private RectTransform DrawAssignmentIntro(ClassroomSymbol icon, string section, ClassroomAssignment assignment)
        {
            _view.Chapter(Content, section, assignment.Title, null, icon, authoredTitle: true);
            DrawNotice(Content);
            var overview = _view.Panel(Content, "Assignment overview");
            _view.IconText(overview, Deadline(assignment), ClassroomSymbol.Clock, IsOverdue(assignment) ? Berry : Muted, 21);
            if (!string.IsNullOrWhiteSpace(assignment.Description))
                _view.Label(overview, assignment.Description, 22, false, Dark, localize: false);
            if (assignment.Kind == "challenge")
            {
                if (!IsPreview)
                {
                    DrawChallengeProgress(overview, assignment);
                    if (!ReadOnly(assignment) && LessonIds(assignment).Any(id =>
                        !Completed(assignment, id) && !HasUsedAttempt(assignment, id)))
                        _view.Label(overview, "Mỗi màn hoặc chặng chỉ có một lượt. Rời giữa chừng vẫn tính lượt.",
                            20, false, Muted);
                }
            }
            else
            {
                _view.IconText(overview, $"{assignment.Questions?.Length ?? 0} câu hỏi", ClassroomSymbol.Quiz, Purple);
                if (ReadOnly(assignment))
                    _view.IconText(overview, IsArchived(assignment) ? "Đã lưu trữ" : "Đã quá hạn", ClassroomSymbol.Lock, Berry);
            }
            return overview;
        }

        private void DrawAttempt()
        {
            var quiz = _attempt.Assignment;
            if (_submitted != null)
            {
                _view.CenterBody();
                var summary = Centered(Content, "Quiz result summary", 630);
                _view.Chapter(summary, "Kết quả trắc nghiệm", IsPreview ? "Kết quả xem thử" : "Đã nộp bài!", null, ClassroomSymbol.Trophy);
                var score = _view.Panel(summary, "Submitted score", _view.Narrow ? 18 : 24, 4, Honey);
                _view.Label(score, $"{_submitted.ScorePercent}%", _view.Narrow ? 55 : 62, true, Dark,
                    localize: false, align: TextAlignmentOptions.Center);
                _view.Label(score, $"Đúng {_submitted.CorrectCount}/{_submitted.Total} câu", 23, true, Purple,
                    align: TextAlignmentOptions.Center);
                var actions = ActionRail(summary);
                var back = ActionButton(actions, "Return to quiz", "Về bài trắc nghiệm", ClassroomSymbol.Back,
                    () => Switch(Screen.Quiz), Sunshine);
                if (!_view.Narrow) Width(back.transform, 245);
                return;
            }
            if (_confirmation != Confirmation.None)
            {
                DrawQuizConfirmation();
                return;
            }
            if (_attempt.Submission != null)
            {
                _view.Chapter(Content, "Trắc nghiệm", quiz.Title, null, ClassroomSymbol.Quiz, authoredTitle: true);
                DrawNotice(Content);
                if (!_busy && !_quizBlocked && !IsArchived(quiz))
                    ActionButton(Content, "Retry quiz submission", IsPreview ? "Chấm thử lại" : "Thử nộp lại", ClassroomSymbol.Send,
                        () => _ = SubmitQuizAsync(), Sunshine);
                return;
            }

            DrawNotice(Content);
            var header = _view.Panel(Content, "Quiz progress", _view.Narrow ? 14 : 18, 7, Tint);
            _view.Label(header, quiz.Title, _view.Narrow ? 27 : 32, true, Dark, localize: false);
            _view.Label(header, $"Đã trả lời {_attempt.AnsweredCount}/{quiz.Questions.Length} câu", 21, false, Purple);
            Meter(header, (float)_attempt.AnsweredCount / quiz.Questions.Length);
            var question = quiz.Questions[_question];
            var card = _view.Panel(Content, "Quiz question", _view.Narrow ? 16 : 22, 7);
            _view.IconText(card, $"Câu {_question + 1}/{quiz.Questions.Length}", ClassroomSymbol.Quiz, Purple);
            _view.Label(card, question.Prompt, _view.Narrow ? 25 : 28, true, Dark, localize: false);
            for (int i = 0; i < question.Options.Length; i++) DrawOption(question.Options[i], i);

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
            if (!inlineActions) Width(submit.transform, 178);
        }

        private void DrawOption(string option, int index)
        {
            bool selected = _attempt.SelectedIndex(_question) == index;
            var face = Plate(Content, "Quiz option", selected ? Honey : Paper, selected ? Dark : Edge, 15, raised: true);
            var row = Horizontal(face.transform, 13, 11);
            row.childAlignment = TextAnchor.MiddleLeft;
            var letter = Outline(face, "Option letter", selected ? Sunshine : Tint, Dark, 1.5f, radius: 10);
            Width(letter.transform, 40);
            Height(letter.transform, 40);
            var letterLabel = _view.Label(letter.transform, ((char)('A' + index)).ToString(), 22, true,
                Dark, false, TextAlignmentOptions.Center);
            Fill(letterLabel.rectTransform);
            Flex(_view.Label(face.transform, option, 23, false, Dark, localize: false).transform);
            if (selected)
            {
                var check = ClassroomGlyph.Add(face.transform, ClassroomSymbol.Check, Purple);
                Width(check, 23);
                Height(check, 23);
            }
            var button = Clickable(face, () =>
            {
                if (_busy || _attempt.Submission != null || IsArchived(_attempt.Assignment)) return;
                Tap();
                _attempt.Select(_question, index);
                Render(_view.ScrollPosition);
            });
            button.interactable = !_busy && !IsArchived(_attempt.Assignment);
        }

        private void DrawQuizConfirmation()
        {
            bool submit = _confirmation == Confirmation.Submit;
            var quiz = _attempt.Assignment;
            int remaining = quiz.Questions.Length - _attempt.AnsweredCount;
            string title = submit ? (IsPreview ? "Chấm thử bài trắc nghiệm?" : "Xác nhận nộp bài trắc nghiệm?") : "Rời bài đang làm?";
            _view.State(Content, submit ? ClassroomSymbol.Send : ClassroomSymbol.Exit,
                title,
                submit ? (remaining == 0 ? "Bạn đã trả lời tất cả câu hỏi." :
                    $"Còn {remaining} câu chưa trả lời. Các câu này sẽ được tính sai.") :
                    "Các câu trả lời chưa nộp sẽ bị bỏ.");
            if (submit && !IsPreview)
                _view.Label(Content, "Bạn chỉ có thể nộp bài này một lần.", 20, false, Muted);
            ActionButton(Content, "Confirm quiz action", submit ? (IsPreview ? "Chấm thử" : "Xác nhận nộp") : "Bỏ lượt làm",
                submit ? ClassroomSymbol.Send : ClassroomSymbol.Exit, () =>
                {
                    if (submit) _ = SubmitQuizAsync();
                    else Switch(Screen.Quiz);
                }, submit ? Sunshine : Rose, submit ? Dark : Berry);
            ActionButton(Content, "Continue quiz", "Quay lại làm bài", ClassroomSymbol.Back,
                () => { _confirmation = Confirmation.None; Render(); }, Paper, Purple);
        }

        private void DrawScore(ClassroomQuizResult result)
        {
            var copy = _view.Record(Content, "Quiz score", ClassroomSymbol.Trophy, Leaf, Forest,
                $"{result.ScorePercent}%", authored: false);
            _view.Label(copy, $"Đúng {result.CorrectCount}/{result.Total} câu", 22, true, Forest);
            if (Due(result.SubmittedAt) is DateTimeOffset submitted)
                _view.IconText(copy, $"Đã nộp: {FormatDate(VietnamTime.FromInstant(submitted))}", ClassroomSymbol.Clock, Muted);
        }

        private void DrawLeave()
        {
            _view.Chapter(Content, null, _classroom.Title, _classroom.InstructorName, ClassroomSymbol.People, authoredTitle: true);
            DrawNotice(Content);
            _view.State(Content, ClassroomSymbol.Exit, "Rời lớp học?",
                "Bạn sẽ cần mã mời để vào lại lớp và xem bài được giao.");
            var actions = Rect(Content, "Leave confirmation actions");
            if (_view.Narrow) Vertical(actions, 12);
            else Horizontal(actions, 12);
            var stay = ActionButton(actions, "Cancel leaving", "Ở lại lớp", ClassroomSymbol.Back,
                () => Switch(Screen.Classroom), Paper, Purple);
            var leave = ActionButton(actions, "Confirm leave", "Rời lớp", ClassroomSymbol.Exit,
                () => _ = LeaveAsync(), Rose, Berry);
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
                if (resume.ClassroomId != null)
                {
                    var classroom = _classes.FirstOrDefault(item => item.Id == resume.ClassroomId);
                    if (classroom != null) await ReadAssignmentsAsync(classroom, true, resume.AssignmentId);
                    else _notice = "Bạn không còn trong lớp này.";
                }
            });
            _nextAvailabilityRefresh = _error ? Time.unscaledTime + 60f : float.PositiveInfinity;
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
            if (entering)
            {
                _assignments = null;
                Switch(Screen.Classroom, keepNotice: true);
            }
            var assignments = IsPreview
                ? await _previewApi.LoadPreviewAssignmentsAsync(classroom.Id, destroyCancellationToken)
                : await Account.LoadClassroomAssignmentsAsync(classroom.Id, destroyCancellationToken);
            if (!this) return;
            _assignments = assignments.Where(item => item != null && item.ClassroomId == classroom.Id).ToArray();
            if (entering)
                _quizzes = !_assignments.Any(item => item.Kind == "challenge") && _assignments.Any(item => item.Kind == "quiz");
            if (resumeAssignment != null)
            {
                _assignment = _assignments.FirstOrDefault(item => item.Id == resumeAssignment && item.Kind == "challenge");
                if (_assignment != null)
                {
                    Switch(Screen.Challenge, keepNotice: true);
                    if (!IsPreview) await ReadChallengeFeedbackAsync();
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

        private Task LeaveAsync() => RunAsync("Đang rời lớp…", async () =>
        {
            await Account.LeaveClassroomAsync(_classroom.Id, destroyCancellationToken);
            if (!this) return;
            _classes = _classes?.Where(item => item.Id != _classroom.Id).ToArray();
            Switch(Screen.Classes, keepNotice: true);
            _classes = await FetchClassesAsync();
            _notice = "Bạn đã rời lớp.";
        });

        private void OpenAssignment(ClassroomAssignment item)
        {
            if (_busy) return;
            _assignment = item;
            _history = null;
            _challengeFeedback = null;
            Switch(item.Kind == "quiz" ? Screen.Quiz : Screen.Challenge);
            if (item.Kind == "quiz" && !IsPreview) _ = LoadHistoryAsync();
            if (item.Kind == "challenge" && !IsPreview) _ = RefreshChallengeFeedbackAsync();
        }

        private Task RefreshChallengeFeedbackAsync() => RunAsync("Đang tải phản hồi…", async () =>
        {
            await Account.SyncAsync();
            var latest = await Account.LoadClassroomAssignmentsAsync(_classroom.Id, destroyCancellationToken);
            if (!this) return;
            _assignments = latest.Where(item => item != null && item.ClassroomId == _classroom.Id).ToArray();
            var updated = _assignments.FirstOrDefault(item => item.Id == _assignment.Id);
            if (updated != null) _assignment = updated;
            await ReadChallengeFeedbackAsync();
        });

        private async Task ReadChallengeFeedbackAsync()
        {
            if (Account is not IChallengeFeedbackAccount feedbackAccount) return;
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
                    throw new GameServiceException("Bài ôn hiện chưa được mở.");
                _services.SelectLesson(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Demo);
                _services.SetClassroomReturn(_classroom.Id, _assignment.Id);
                try { await _services.Navigation.NavigateAsync(AppScene.Learning); }
                catch { _services.TakeClassroomReturn(); throw; }
            });

        private Task LoadHistoryAsync() => RunAsync("Đang tải kết quả…", async () =>
        {
            _history = await Account.LoadClassroomQuizAttemptsAsync(_assignment.Id, destroyCancellationToken);
        });

        private Task StartQuizAsync() => RunAsync("Đang mở bài trắc nghiệm…", async () =>
        {
            _quizPreview = IsPreview
                ? await _previewApi.LoadAssignmentPreviewAsync(_assignment.Id, destroyCancellationToken) : null;
            var quiz = IsPreview ? _quizPreview.Assignment
                : await Account.LoadClassroomQuizAsync(_classroom.Id, _assignment.Id, destroyCancellationToken);
            if (!this) return;
            if (quiz?.ClassroomId != _classroom.Id || quiz.Id != _assignment.Id)
                throw new GameServiceException("Bài trắc nghiệm không còn trong lớp này.");
            _assignment = quiz;
            if (ReadOnly(quiz)) throw new GameServiceException("Bài giao đã quá hạn.");
            if (!CanStartQuiz(quiz)) throw new GameServiceException("No quiz attempts remaining.");
            _submitted = null;
            _attempt = new ClassroomQuizAttempt(quiz);
            _question = 0;
            _quizBlocked = false;
            Switch(Screen.Attempt);
        });

        private Task SubmitQuizAsync()
        {
            if (_busy || _quizBlocked || _submitted != null || IsArchived(_attempt.Assignment)) return Task.CompletedTask;
            var submission = _attempt.PrepareSubmission();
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
                    _submitted = result;
                    _history = new[] { result }.Concat((_history ?? Array.Empty<ClassroomQuizResult>())
                        .Where(item => item.Id != result.Id)).ToArray();
                }
                catch (GameServiceException error)
                {
                    // Giữ nguyên dữ liệu đã chốt khi gặp lỗi chưa rõ kết quả, để lần thử lại không tạo ra lượt làm thứ hai.
                    _quizBlocked = error.StatusCode is >= 400 and < 500 and not 408 and not 429;
                    throw;
                }
            }, "Không xác nhận được kết quả nộp bài. Vui lòng thử lại.");
        }

        private Task OpenLessonAsync(LessonDefinition lesson) => RunAsync("Đang mở màn chơi…", async () =>
        {
            var progress = _services.Progress;
            if (Account.Settings.Maintenance) throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
            string title = progress.LessonName(lesson.id, lesson.title);
            if (IsPreview)
            {
                var preview = await _previewApi.LoadAssignmentPreviewAsync(_assignment.Id, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading) return;
                if (preview.Assignment?.ClassroomId != _classroom.Id)
                    throw new GameServiceException("Bài giao không còn trong lớp này.");
                _services.SelectPreviewLesson(preview, lesson.id, title);
            }
            else
            {
                var launch = new LessonLaunch(lesson.id, title, LearningMode.Challenge,
                    _assignment.Id, assignmentStage: _assignment.NextLinkedStage(lesson.id));
                await Account.CheckAssignmentLessonAccessAsync(launch, destroyCancellationToken);
                await Account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress)) return;
                if (!progress.LessonPublished(lesson.id)) throw new GameServiceException("Bài học hiện chưa được mở.");
                _services.SelectLesson(launch.LessonId, launch.Title, launch.Mode, launch.AssignmentId, launch.AssignmentStage,
                    assignmentDeadline: Due(_assignment.DueAt));
            }
            _services.SetClassroomReturn(_classroom.Id, _assignment.Id);
            try { await _services.Navigation.NavigateAsync(AppScene.Learning); }
            catch { _services.TakeClassroomReturn(); throw; }
        }, "Chưa mở được màn chơi. Vui lòng thử lại.");

        private void Refresh()
        {
            if (_busy) return;
            Tap();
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
            if (_screen != Screen.Attempt || _attempt.Submission != null || _attempt.AnsweredCount == 0) return true;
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
                    if (_attempt.Submission != null || _attempt.AnsweredCount == 0) Switch(Screen.Quiz);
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
            _screen = screen;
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
            if (_busy) return;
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

        private bool HasUsedAttempt(ClassroomAssignment assignment, string lessonId) =>
            assignment.HasStartedCurrentLessonStage(lessonId) && !(lessonId == "bubble" &&
                Account is IPendingBubbleChallenge pending && pending.HasPendingBubbleChallenge(assignment.Id));

        private bool CanStartQuiz(ClassroomAssignment assignment)
        {
            return !ReadOnly(assignment) && (IsPreview || _history?.Length == 0);
        }

        private bool IsArchived(ClassroomAssignment assignment) =>
            _classroom.ArchivedAt != null || assignment.ArchivedAt != null;
        private bool ReadOnly(ClassroomAssignment assignment) => IsArchived(assignment) || (!IsPreview && IsOverdue(assignment));
        private static bool IsOverdue(ClassroomAssignment assignment) =>
            Due(assignment.DueAt) is DateTimeOffset due && due <= DateTimeOffset.UtcNow;
        private static DateTimeOffset? Due(string value) =>
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        private static string Deadline(ClassroomAssignment assignment) =>
            Due(assignment.DueAt) is DateTimeOffset due
                ? $"Hạn nộp: {FormatDeadline(assignment, due)}"
                : "Không có hạn nộp";
        private static string FormatDeadline(ClassroomAssignment assignment, DateTimeOffset cutoff) =>
            assignment.PreciseDeadline
                ? FormatDate(VietnamTime.FromInstant(cutoff)) + " (UTC+7)"
                : FormatDate(VietnamTime.FromInstant(cutoff.AddTicks(-1)));

        private static string FormatDate(DateTimeOffset date) =>
            date.ToString(GameLanguage.IsEnglish ? "g" : "dd/MM/yyyy HH:mm", GameLanguage.Culture);
        private static string[] LessonIds(ClassroomAssignment assignment) =>
            (assignment.LessonIds ?? Array.Empty<string>()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
        private static bool Completed(ClassroomAssignment assignment, string id) =>
            assignment.CompletedLessonIds?.Contains(id) == true ||
            (assignment.LinkedLevels?.TryGetValue(id, out var levels) == true && levels != null &&
             levels.Contains(1) && levels.Contains(2) && levels.Contains(3));
    }
}

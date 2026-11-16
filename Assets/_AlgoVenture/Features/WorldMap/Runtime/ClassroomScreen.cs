using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using AlgoVenture.UI;
using static AlgoVenture.UI.ProfileUi;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed class ClassroomScreen : MonoBehaviour
    {
        private ApplicationServices _services;
        private CurriculumCatalog _catalog;
        private TMP_FontAsset _body;
        private Action _close;
        private RectTransform _rows;
        private ScrollRect _scroll;
        private TMP_Text _message;
        private LearnerClassroom _classroom;
        private bool _busy;
        private Action[] _pageRows = Array.Empty<Action>();
        private int _page;
        private Button _previous, _next;
        private TMP_Text _pageLabel;
        private Button _refreshButton;
        private RectTransform _joinControls, _paging;
        private TMP_InputField _inviteCode;
        private Button _joinButton;
        private ClassroomQuizAttempt _quiz;
        private ClassroomQuizResult _quizResult;
        private int _question;
        private bool _confirmQuiz, _quizBlocked;

        internal static ClassroomScreen Create(Transform parent, ApplicationServices services, CurriculumCatalog catalog,
            TMP_FontAsset heading, TMP_FontAsset body, Action close)
        {
            var host = Surface(parent, "Classroom", Lilac);
            host.raycastTarget = true;
            Fill(host.rectTransform);
            var screen = host.gameObject.AddComponent<ClassroomScreen>();
            screen._services = services;
            screen._catalog = catalog;
            screen._body = body;
            screen._close = close;
            screen.Build(heading);
            screen.Refresh();
            return screen;
        }

        private void Build(TMP_FontAsset heading)
        {
            var panel = Rect(transform, "Classroom content");
            Fill(panel, 28);
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;

            var title = Text(panel, heading, "Lớp học", 28);
            title.gameObject.AddComponent<LayoutElement>().minHeight = 36;
            var toolbar = ControlRow(panel, "Classroom toolbar");
            AddButton(toolbar, "Trở về", Back, Pale).GetComponent<LayoutElement>().preferredWidth = 120;
            _refreshButton = AddButton(toolbar, "Làm mới", Refresh, Pale);
            _refreshButton.GetComponent<LayoutElement>().preferredWidth = 120;
            BuildJoinControls(panel);
            _message = Text(panel, _body, "", 17);
            _message.richText = false;
            _message.gameObject.AddComponent<LayoutElement>().minHeight = 26;

            var viewport = Rect(panel, "Assignments viewport");
            viewport.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            _rows = Rect(viewport, "Classroom rows");
            _rows.anchorMin = new Vector2(0, 1);
            _rows.anchorMax = Vector2.one;
            _rows.pivot = new Vector2(.5f, 1);
            _rows.sizeDelta = Vector2.zero;
            var rows = _rows.gameObject.AddComponent<VerticalLayoutGroup>();
            rows.spacing = 8;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandHeight = false;
            _rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _rows;
            _scroll.horizontal = false;
            _paging = ControlRow(panel, "Page controls");
            _previous = AddButton(_paging, "Trước", () => MovePage(-1), Pale);
            _previous.GetComponent<LayoutElement>().preferredWidth = 110;
            _pageLabel = Text(_paging, _body, "", 17);
            _pageLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _next = AddButton(_paging, "Sau", () => MovePage(1), Pale);
            _next.GetComponent<LayoutElement>().preferredWidth = 110;
        }

        private static RectTransform ControlRow(Transform parent, string name)
        {
            var row = Rect(parent, name);
            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = 44;
            size.flexibleHeight = 0;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            return row;
        }

        private void BuildJoinControls(Transform parent)
        {
            _joinControls = ControlRow(parent, "Join classroom controls");
            var field = Outline(_joinControls, "Classroom invite code", Color.white, Plum, 2, radius: 9);
            field.raycastTarget = true;
            field.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var viewport = Rect(field.transform, "Text viewport");
            Fill(viewport, 10);
            viewport.gameObject.AddComponent<RectMask2D>();
            var inputText = Text(viewport, _body, "", 17, TextAlignmentOptions.MidlineLeft, localize: false);
            inputText.richText = false;
            Fill(inputText.rectTransform);
            var placeholder = Text(viewport, _body, "Mã lớp (8 ký tự)", 16, TextAlignmentOptions.MidlineLeft);
            placeholder.color = Plum;
            Fill(placeholder.rectTransform);

            _inviteCode = field.gameObject.AddComponent<TMP_InputField>();
            _inviteCode.targetGraphic = field;
            _inviteCode.textViewport = viewport;
            _inviteCode.textComponent = inputText;
            _inviteCode.placeholder = placeholder;
            _inviteCode.lineType = TMP_InputField.LineType.SingleLine;
            _inviteCode.richText = false;
            _inviteCode.characterLimit = 32;
            _inviteCode.onSubmit.AddListener(value => _ = JoinClassroomAsync());
            _joinButton = AddButton(_joinControls, "Tham gia lớp", () => _ = JoinClassroomAsync(), Gold);
            _joinButton.GetComponent<LayoutElement>().preferredWidth = 150;
        }

        private async Task JoinClassroomAsync()
        {
            if (_busy || _classroom != null) return;
            string code = _inviteCode.text.Trim();
            if (code.Length != 8 || !code.All(value => value is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z'))
            {
                _message.text = "Mã lớp phải gồm 8 chữ cái hoặc chữ số.";
                return;
            }

            _busy = true;
            UpdateClassroomControls();
            _message.text = "Đang tham gia lớp…";
            LearnerClassroom classroom;
            try
            {
                classroom = await _services.Account.JoinClassroomAsync(code, destroyCancellationToken);
            }
            catch (OperationCanceledException) { return; }
            catch (GameServiceException error)
            {
                if (this) _message.text = error.Message;
                return;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this) _message.text = "Chưa xác nhận được việc tham gia lớp. Vui lòng làm mới danh sách lớp.";
                return;
            }
            finally
            {
                _busy = false;
                if (this) UpdateClassroomControls();
            }
            if (!this) return;
            _inviteCode.SetTextWithoutNotify("");
            await ShowAssignmentsAsync(classroom);
        }

        private void UpdateClassroomControls()
        {
            _joinControls.gameObject.SetActive(_classroom == null);
            _joinButton.interactable = _inviteCode.interactable = !_busy;
            _refreshButton.interactable = !_busy;
        }

        private Button AddButton(Transform parent, string label, Action run, Color color)
        {
            var button = ProfileUi.Action(parent, "Classroom action", color, run, raised: false);
            button.gameObject.AddComponent<LayoutElement>().minHeight = 44;
            var text = Text(button.transform, _body, label, 17);
            text.richText = false;
            text.enableAutoSizing = true;
            text.fontSizeMin = 11;
            text.fontSizeMax = 18;
            Fill(text.rectTransform, 4);
            return button;
        }

        private void ClearRows()
        {
            for (int i = _rows.childCount - 1; i >= 0; i--)
            {
                var row = _rows.GetChild(i).gameObject;
                row.SetActive(false);
                Destroy(row);
            }
            _scroll.verticalNormalizedPosition = 1;
        }

        private void Back()
        {
            if (_services.Navigation.IsLoading) return;
            if (_quiz != null)
            {
                if (_busy) return;
                _quiz = null;
                _quizResult = null;
                _refreshButton.gameObject.SetActive(true);
                _ = ShowAssignmentsAsync(_classroom);
            }
            else if (_classroom == null) _close();
            else if (!_busy) _ = ShowClassroomsAsync();
        }

        private void Refresh()
        {
            if (_busy || _quiz != null) return;
            if (_classroom == null) _ = ShowClassroomsAsync();
            else _ = ShowAssignmentsAsync(_classroom);
        }

        private async Task ShowClassroomsAsync()
        {
            _classroom = null;
            await LoadAsync(async () =>
            {
                var classrooms = await _services.Account.LoadClassroomsAsync(destroyCancellationToken);
                if (!this) return;
                _message.text = classrooms.Length == 0 ? "Bạn chưa tham gia lớp học nào." : "Chọn lớp học";
                SetRows(classrooms.Select<LearnerClassroom, Action>(classroom => () =>
                {
                    bool active = classroom.ArchivedAt == null;
                    var button = AddButton(_rows, active ? classroom.Title : classroom.Title + " (đã lưu trữ)",
                        () => { if (!_busy) _ = ShowAssignmentsAsync(classroom); }, Pale);
                    button.interactable = active;
                }));
            });
        }

        private async Task ShowAssignmentsAsync(LearnerClassroom classroom)
        {
            _classroom = classroom;
            await LoadAsync(async () =>
            {
                var assignments = await _services.Account.LoadClassroomAssignmentsAsync(classroom.Id, destroyCancellationToken);
                if (assignments.Any(assignment => assignment.Kind == "challenge" && assignment.ArchivedAt == null))
                    await _services.Account.RefreshLessonRulesAsync(_services.Progress, destroyCancellationToken);
                if (!this) return;
                var rows = new List<Action>();
                var lessons = _catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent)
                    .ToDictionary(lesson => lesson.id);
                foreach (var assignment in assignments)
                {
                    if (assignment.IsUnarchivedQuiz)
                    {
                        rows.Add(() => AddButton(_rows, $"{GameLanguage.Text("Trắc nghiệm")}: {assignment.Title}",
                            () => { if (!_busy) _ = OpenQuizAsync(classroom, assignment.Id); }, Pale));
                        continue;
                    }
                    if (assignment.Kind != "challenge" || assignment.ArchivedAt != null || assignment.LessonIds == null) continue;
                    foreach (var id in assignment.LessonIds)
                    {
                        if (!lessons.TryGetValue(id, out var lesson)) continue;
                        bool playable = _services.Progress.LessonPublished(id);
                        string label = $"{GameLanguage.Text("Bộ thử thách")}: {assignment.Title} · {_services.Progress.LessonName(id, lesson.title)}";
                        rows.Add(() =>
                        {
                            var button = AddButton(_rows, playable ? label : label + " (đang khóa)",
                                () => { if (!_busy) _ = OpenLessonAsync(assignment, lesson); }, Pale);
                            button.interactable = playable;
                        });
                    }
                }
                SetRows(rows);
                _message.text = rows.Count == 0 ? "Lớp hiện không có bài giao đang mở." : classroom.Title;
            });
        }

        private void SetRows(System.Collections.Generic.IEnumerable<Action> rows)
        {
            _pageRows = rows.ToArray();
            _page = 0;
            DrawPage();
        }

        private void DrawPage()
        {
            ClearRows();
            foreach (var row in _pageRows.Skip(_page * 10).Take(10)) row();
            int pages = (_pageRows.Length + 9) / 10;
            _paging.gameObject.SetActive(pages > 1);
            _previous.interactable = _page > 0;
            _next.interactable = _page + 1 < pages;
            _pageLabel.text = pages > 0 ? $"{_page + 1}/{pages}" : "";
        }

        private void MovePage(int offset)
        {
            if (_busy) return;
            if (_quiz == null)
            {
                _page += offset;
                DrawPage();
            }
            else if (QuizCanEdit)
            {
                _question += offset;
                DrawQuiz();
            }
        }

        private bool QuizCanEdit => _quiz != null && !_confirmQuiz && !_quizBlocked && _quiz.Submission == null;

        private async Task OpenQuizAsync(LearnerClassroom classroom, string quizId)
        {
            await LoadAsync(async () =>
            {
                var quiz = await _services.Account.LoadClassroomQuizAsync(classroom.Id, quizId, destroyCancellationToken);
                if (!this) return;

                _quiz = new ClassroomQuizAttempt(quiz);
                _quizResult = null;
                _question = 0;
                _confirmQuiz = _quizBlocked = false;
                _message.text = quiz.Title;
                _refreshButton.gameObject.SetActive(false);
                DrawQuiz();
            });
        }

        private void DrawQuiz()
        {
            ClearRows();
            var quiz = _quiz.Assignment;
            _paging.gameObject.SetActive(QuizCanEdit && quiz.Questions.Length > 1);
            _previous.interactable = QuizCanEdit && _question > 0;
            _next.interactable = QuizCanEdit && _question + 1 < quiz.Questions.Length;
            _pageLabel.text = QuizCanEdit ? $"{_question + 1}/{quiz.Questions.Length}" : "";

            if (_quizResult != null)
            {
                AddQuizText($"Điểm: {_quizResult.ScorePercent}% · Đúng {_quizResult.CorrectCount}/{_quizResult.Total} câu");
                return;
            }
            if (_quizBlocked) return;

            if (_quiz.Submission != null)
            {
                if (!_busy) AddButton(_rows, "Thử nộp lại", () => _ = SubmitQuizAsync(), Gold);
                return;
            }
            if (_confirmQuiz)
            {
                int remaining = quiz.Questions.Length - _quiz.AnsweredCount;
                AddQuizText(remaining == 0 ? "Xác nhận nộp bài trắc nghiệm?" :
                    $"Còn {remaining} câu chưa trả lời. Các câu này sẽ được tính sai.");
                AddButton(_rows, "Quay lại làm bài", () => { _confirmQuiz = false; DrawQuiz(); }, Pale);
                AddButton(_rows, "Xác nhận nộp", () => _ = SubmitQuizAsync(), Gold);
                return;
            }

            if (_question == 0 && !string.IsNullOrWhiteSpace(quiz.Description))
                AddQuizText(quiz.Description, false);
            if (_question == 0 && DateTimeOffset.TryParse(quiz.DueAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var due))
                AddQuizText($"Hạn nộp: {due.ToLocalTime().ToString("g", GameLanguage.Culture)}");
            var question = quiz.Questions[_question];
            AddQuizText($"Đã trả lời {_quiz.AnsweredCount}/{quiz.Questions.Length} câu");
            AddQuizText(question.Prompt, false);
            for (int i = 0; i < question.Options.Length; i++)
                AddQuizOption(question.Options[i], i, _quiz.SelectedIndex(_question) == i);
            AddButton(_rows, "Nộp bài", () => { _confirmQuiz = true; DrawQuiz(); }, Gold);
        }

        private void AddQuizText(string value, bool localize = true)
        {
            var text = Text(_rows, _body, value, 17, TextAlignmentOptions.Left, localize);
            text.richText = false;
        }

        private void AddQuizOption(string option, int index, bool selected)
        {
            var button = ProfileUi.Action(_rows, "Quiz option", selected ? Gold : Pale, () =>
            {
                if (_busy || !QuizCanEdit) return;
                _quiz.Select(_question, index);
                DrawQuiz();
            }, raised: false);
            button.transform.Find("Fill").gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var layout = button.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.childControlWidth = layout.childControlHeight = true;
            button.gameObject.AddComponent<LayoutElement>().minHeight = 44;
            var text = Text(button.transform, _body, $"{(selected ? "✓ " : "")}{(char)('A' + index)}. {option}",
                17, TextAlignmentOptions.Left, localize: false);
            text.richText = false;
        }

        private async Task SubmitQuizAsync()
        {
            if (_busy || _quizBlocked || _quizResult != null) return;
            var submission = _quiz.PrepareSubmission();
            _busy = true;
            _message.text = "Đang nộp bài…";
            DrawQuiz();
            try
            {
                var result = await _services.Account.SubmitClassroomQuizAsync(_quiz.Assignment.Id, submission,
                    destroyCancellationToken);
                if (!this) return;
                _quizResult = result;
                _message.text = "Đã nộp bài trắc nghiệm.";
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error)
            {
                if (!this) return;
                // A network or server error may occur after the write; retry the frozen submission.
                _quizBlocked = error.StatusCode is >= 400 and < 500 and not 408 and not 429;
                _message.text = error.Message;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this) _message.text = "Không xác nhận được kết quả nộp bài. Vui lòng thử lại.";
            }
            finally
            {
                _busy = false;
                if (this) DrawQuiz();
            }
        }

        private async Task OpenLessonAsync(ClassroomAssignment assignment, LessonDefinition lesson)
        {
            _busy = true;
            try
            {
                var progress = _services.Progress;
                if (_services.Account.Settings.Maintenance) throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                var launch = new LessonLaunch(lesson.id, progress.LessonName(lesson.id, lesson.title), LearningMode.Challenge,
                    assignment.Id, assignmentStage: assignment.NextLinkedStage(lesson.id));
                await _services.Account.CheckAssignmentLessonAccessAsync(launch, destroyCancellationToken);
                await _services.Account.RefreshLessonRulesAsync(progress, destroyCancellationToken);
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress)) return;
                if (!progress.LessonPublished(lesson.id))
                    throw new GameServiceException("Bài học hiện chưa được mở.");
                _services.SelectLesson(launch.LessonId, launch.Title, launch.Mode, launch.AssignmentId, launch.AssignmentStage);
                await _services.Navigation.NavigateAsync(AppScene.Learning);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _message.text = error.Message; }
            catch (Exception error) { Debug.LogException(error); }
            finally { _busy = false; }
        }

        private async Task LoadAsync(Func<Task> load)
        {
            _busy = true;
            UpdateClassroomControls();
            SetRows(Array.Empty<Action>());
            _message.text = "Đang tải…";
            try { await load(); }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this) _message.text = error.Message; }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this) _message.text = "Chưa tải được dữ liệu lớp học. Vui lòng thử lại.";
            }
            finally
            {
                _busy = false;
                if (this) UpdateClassroomControls();
            }
        }
    }
}

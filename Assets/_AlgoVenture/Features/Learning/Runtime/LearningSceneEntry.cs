using System;
using AlgoVenture.Core;
using AlgoVenture.UI;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    public sealed class LearningSceneEntry : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private Button backToMap;
        [SerializeField] private TMPro.TMP_Text lessonTitle;
        [SerializeField] private TMPro.TMP_Text lessonMessage;
        [SerializeField] private TMPro.TMP_FontAsset bubbleHeading;
        [SerializeField] private TMPro.TMP_FontAsset bubbleBody;
        [SerializeField] private Sprite bubbleFoxHappy;
        [SerializeField] private Sprite bubbleFoxEncouraging;
        private ApplicationServices _services;
        private ProgressService _progress;
        private RectTransform _lessonContent;
        private LessonResultView _result;
        private FoxLoadingScreen _lessonLoading;
        private bool _openingNext, _choosingDifficulty;
        public async void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            if (services.AccessRevoked) return;
            _progress = services.Progress;
            _progress.Changed += RefreshResult;
            var request = services.PendingLesson;
            if (request != null)
            {
                try
                {
                    if (!services.CanAccessLesson(request))
                        throw new GameServiceException("Hãy đăng nhập để mở bài này.");
                    if (request.Preview != null)
                    {
                        var previewApi = services.Account as IInstructorPreview;
                        if (previewApi?.CanPreviewAssignments != true)
                            throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.");
                        if (services.Account.Settings.Maintenance)
                            throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                        ShowLessonLoading();
                        var preview = await previewApi.LoadAssignmentPreviewAsync(request.Preview.Assignment.Id, destroyCancellationToken);
                        if (!this) return;
                        var isolated = preview.CreateLessonServices(services, request.LessonId, request.Title);
                        _lessonContent = OpenLesson(isolated, isolated.PendingLesson);
                        ShowPreviewBanner();
                        return;
                    }
                    if (!services.Progress.LessonPublished(request.LessonId))
                        throw new GameServiceException("Bài học hiện chưa được mở.");
                    if (request.AssignmentId != null)
                    {
                        var account = services.Account ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.");
                        ShowLessonLoading();
                        await account.CheckAssignmentLessonAccessAsync(request, destroyCancellationToken);
                        if (!this) return;
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (GameServiceException error)
                {
                    if (this)
                    {
                        if (lessonTitle) lessonTitle.text = request.Title;
                        if (lessonMessage) lessonMessage.text = error.Message;
                        backToMap.onClick.AddListener(Back);
                    }
                    return;
                }
                finally { if (_lessonLoading) _lessonLoading.Hide(); }
            }
            _lessonContent = OpenLesson(services, request);
        }

        private void ShowPreviewBanner()
        {
            var banner = new GameObject("Preview notice", typeof(RectTransform), typeof(Image));
            banner.transform.SetParent(transform, false);
            var rect = (RectTransform)banner.transform;
            rect.anchorMin = new Vector2(0, 1); rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, 1); rect.sizeDelta = new Vector2(0, 28);
            banner.GetComponent<Image>().color = new Color(.18f, .12f, .28f, .95f);
            banner.GetComponent<Image>().raycastTarget = false;
            var text = new GameObject("Preview label", typeof(RectTransform), typeof(TMPro.TextMeshProUGUI))
                .GetComponent<TMPro.TextMeshProUGUI>();
            text.transform.SetParent(banner.transform, false);
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = bubbleBody; text.fontSize = 16; text.alignment = TMPro.TextAlignmentOptions.Center;
            text.text = GameLanguage.Text("XEM THỬ · Không lưu tiến độ hoặc kết quả");
            text.raycastTarget = false;
        }

        private void ShowLessonLoading()
        {
            if (!_lessonLoading) _lessonLoading = FoxLoadingScreen.Create(transform);
            _lessonLoading.Show(FoxLoadingScreen.LessonMessage);
        }

        internal bool IsAssignedChallenge => _services?.PendingLesson?.AssignmentId != null;

        internal void TrackResult(LessonResultView result) => _result = result;

        private LessonLaunch MapLesson => _services?.PendingLesson is { AssignmentId: null, PracticeExercise: null,
            Preview: null, AdaptiveBubbleWarmup: false } request && !_services.AccessRevoked ? request : null;

        internal static async void StartDemoChallenge(MonoBehaviour lesson, int defaultLevel, Action<int> start)
        {
            var entry = lesson.GetComponentInParent<LearningSceneEntry>();
            if (!entry || entry.MapLesson is not { Mode: LearningMode.Demo, DifficultyLevel: null } request)
            {
                start(defaultLevel);
                return;
            }
            if (entry._choosingDifficulty) return;
            entry._choosingDifficulty = true;
            try
            {
                var progress = entry._services.Progress;
                int? level = await ChallengeDifficultyPicker.ChooseAsync(entry.transform, progress, request.LessonId,
                    entry.bubbleHeading, entry.bubbleBody);
                if (!level.HasValue || !lesson || !entry || !ReferenceEquals(entry.MapLesson, request) ||
                    !ReferenceEquals(progress, entry._services.Progress) || !progress.LessonPublished(request.LessonId) ||
                    !progress.CanSelectDifficulty(request.LessonId, level.Value)) return;
                entry._services.SelectLesson(request.LessonId, request.Title, LearningMode.Challenge, bubbleLevel: level);
                start(level.Value);
            }
            finally { if (entry) entry._choosingDifficulty = false; }
        }

        internal int? SuggestedDifficulty(int playedLevel, bool canContinueStage)
        {
            if (_services is not { AccessRevoked: false, PendingLesson: { } request }) return null;
            if (MapLesson == null && ChallengeProgression.ForLesson(request.LessonId) != ChallengeProgression.Kind.SequentialStages)
                return null;
            return ChallengeProgression.NextDifficulty(_progress, request.LessonId, playedLevel, canContinueStage);
        }

        internal LessonLaunch FindNextAlgorithm(int playedLevel)
        {
            var request = MapLesson;
            if (request == null || !_services.IsSignedIn || _services.Account.Settings?.Maintenance == true ||
                !ChallengeProgression.CanOpenNextLesson(_progress, request.LessonId, playedLevel)) return null;
            return _services.FindNextCurriculumLesson?.Invoke(_progress, request.LessonId);
        }

        private void RefreshResult() => _result?.Layout();

        internal async void OpenNextAlgorithm(LessonResultView result)
        {
            if (_openingNext || _services.Navigation.IsLoading || !ReferenceEquals(_result, result) || result.NextAlgorithm == null) return;
            var current = _services.PendingLesson;
            var progress = _services.Progress;
            var account = _services.Account;
            _openingNext = true;
            try
            {
                _services.Audio.PlayTap();
                if (account != null)
                {
                    ShowLessonLoading();
                    try { await account.RefreshLessonRulesAsync(progress, destroyCancellationToken); }
                    catch (GameServiceException error) when (error.StatusCode == 0 && account.FeatureEnabled("offline")) { }
                }
                if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress) ||
                    !ReferenceEquals(current, _services.PendingLesson) || !ReferenceEquals(_result, result) || !result.IsOpen) return;
                if (account?.Settings.Maintenance == true)
                    throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                var next = result.NextAlgorithm;
                if (next == null) throw new GameServiceException("Bài học hiện chưa được mở.");
                if (account is IMapLessonResume resume && resume.HasPendingMapWin(next.LessonId))
                {
                    _lessonLoading.Show("Đang xác nhận nấc đã vượt…");
                    await resume.ResolvePendingMapWinsAsync(next.LessonId, destroyCancellationToken);
                    if (!this || _services.Navigation.IsLoading || !ReferenceEquals(_services.Progress, progress) ||
                        !ReferenceEquals(current, _services.PendingLesson) || !ReferenceEquals(_result, result) || !result.IsOpen) return;
                    if (result.NextAlgorithm?.LessonId != next.LessonId)
                        throw new GameServiceException("Bài học hiện chưa được mở.");
                }

                var previousContent = _lessonContent;
                _lessonContent = OpenLesson(_services, next);
                _services.SelectLesson(next.LessonId, next.Title, next.Mode);
                _result = null;
                previousContent.gameObject.SetActive(false);
                Destroy(previousContent.gameObject);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException error) { if (this && result.IsOpen) result.Note = error.Message; }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (this && result.IsOpen) result.Note = "Chưa mở được bài tiếp theo. Hãy thử lại.";
            }
            finally
            {
                if (_lessonLoading) _lessonLoading.Hide();
                _openingNext = false;
            }
        }

        private RectTransform OpenLesson(ApplicationServices services, LessonLaunch request)
        {
            var content = BubbleLessonView.Rect(transform, "Lesson content");
            BubbleLessonView.Stretch(content);
            try
            {
                BuildLesson(services, request, content);
                return content;
            }
            catch
            {
                Destroy(content.gameObject);
                throw;
            }
        }

        private void BuildLesson(ApplicationServices services, LessonLaunch request, RectTransform content)
        {
            if (MatrixExercise.TryGetAlgorithm(request?.LessonId, out _))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Matrix");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<MatrixLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "linked-list")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Linked List Construction");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedConstructionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is LinkedTraversal.LessonId or LinkedTraversal.SearchLessonId)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, LinkedTraversalLesson.TitleFor(request.LessonId));
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedTraversalLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, LinkedInsertionLesson.TitleFor(request.LessonId));
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedInsertionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is "linear" or "binary")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<SearchLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "bubble")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Bubble Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<BubbleLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "selection")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Selection Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<SelectionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "insertion")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Insertion Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<InsertionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "merge")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Merge Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<MergeLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "quick")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, "Quick Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<QuickLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (CollectionMixedExercise.Supports(request?.LessonId))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, request.LessonId);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<CollectionMixedLesson>().Open(services, request,
                    bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            CollectionOperation? collection = CollectionExercise.OperationFor(request?.LessonId);
            if (collection.HasValue)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                string topic = CollectionExercise.IsQueue(collection.Value) ? "Queue" : "Stack";
                var screen = BubbleLessonView.Rect(content, topic + " " + request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<CollectionLesson>().Open(services, collection.Value, request.Mode,
                    bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back, request.AssignmentId, request.Title);
                return;
            }
            if (TreeLessonRound.TryGetLesson(request?.LessonId, out TreeLessonKind tree))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<TreeLesson>().Open(services, tree, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (GraphLessonData.TryGetLesson(request?.LessonId, out GraphLessonKind graph))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(content, request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<GraphLesson>().Open(services, graph, request, bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if(request!=null)
            {
                if(lessonTitle)lessonTitle.text=request.Title;
                if(lessonMessage)lessonMessage.text=(request.Mode==LearningMode.Demo?"Demo":"Challenge")+"\nNội dung bài học đang được chuẩn bị.";
            }
            backToMap.onClick.AddListener(Back);
            var settings = GameSettingsDialog.Create((RectTransform)transform, services, bubbleHeading, bubbleBody);
            settings.AddCornerButton((RectTransform)transform);
        }
        private async void Back()
        {
            if (_services.Navigation.IsLoading) return;
            try { await _services.Navigation.NavigateAsync(AppScene.WorldMap); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private void OnDestroy()
        {
            if (_progress != null) _progress.Changed -= RefreshResult;
        }
    }
}

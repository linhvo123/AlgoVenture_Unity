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
        public async void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            if (services.AccessRevoked) return;
            var request = services.PendingLesson;
            if (request != null)
            {
                try
                {
                    if (request.Preview != null)
                    {
                        var previewApi = services.Account as IInstructorPreview;
                        if (previewApi?.CanPreviewAssignments != true)
                            throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.");
                        if (services.Account.Settings.Maintenance)
                            throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
                        var preview = await previewApi.LoadAssignmentPreviewAsync(request.Preview.Assignment.Id, destroyCancellationToken);
                        if (!this) return;
                        var isolated = preview.CreateLessonServices(services, request.LessonId, request.Title);
                        OpenLesson(isolated, isolated.PendingLesson);
                        ShowPreviewBanner();
                        return;
                    }
                    if (!services.Progress.LessonPublished(request.LessonId))
                        throw new GameServiceException("Bài học hiện chưa được mở.");
                    if (request.AssignmentId != null)
                    {
                        var account = services.Account ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.");
                        await account.CheckAssignmentLessonAccessAsync(request, destroyCancellationToken);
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
            }
            OpenLesson(services, request);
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

        private void OpenLesson(ApplicationServices services, LessonLaunch request)
        {
            if (MatrixExercise.TryGetAlgorithm(request?.LessonId, out _))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Matrix");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<MatrixLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "linked-list")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Linked List Construction");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedConstructionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is LinkedTraversal.LessonId or LinkedTraversal.SearchLessonId)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, LinkedTraversalLesson.TitleFor(request.LessonId));
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedTraversalLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, LinkedInsertionLesson.TitleFor(request.LessonId));
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<LinkedInsertionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId is "linear" or "binary")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<SearchLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "bubble")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Bubble Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<BubbleLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "selection")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Selection Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<SelectionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "insertion")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Insertion Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<InsertionLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "merge")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Merge Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<MergeLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "quick")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Quick Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<QuickLesson>().Open(services, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            CollectionOperation? collection = request?.LessonId switch
            {
                "stack-push" => CollectionOperation.Push,
                "stack-pop" => CollectionOperation.Pop,
                "stack-peek" => CollectionOperation.Peek,
                "queue-enqueue" => CollectionOperation.Enqueue,
                "queue-dequeue" => CollectionOperation.Dequeue,
                "queue-peek" => CollectionOperation.PeekFront,
                _ => null
            };
            if (collection.HasValue)
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                string topic = CollectionExercise.IsQueue(collection.Value) ? "Queue" : "Stack";
                var screen = BubbleLessonView.Rect(transform, topic + " " + request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<CollectionLesson>().Open(services, collection.Value, request.Mode,
                    bubbleHeading, bubbleBody, bubbleFoxHappy, bubbleFoxEncouraging, Back, request.AssignmentId, request.Title);
                return;
            }
            if (TreeLessonRound.TryGetLesson(request?.LessonId, out TreeLessonKind tree))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, request.Title);
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<TreeLesson>().Open(services, tree, request, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (GraphLessonData.TryGetLesson(request?.LessonId, out GraphLessonKind graph))
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, request.Title);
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
    }
}

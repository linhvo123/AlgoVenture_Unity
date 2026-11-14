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

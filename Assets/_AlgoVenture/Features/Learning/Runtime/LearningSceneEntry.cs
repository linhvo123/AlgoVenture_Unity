using System;
using AlgoVenture.Core;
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
        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            var request=services.PendingLesson;
            if (request?.LessonId == "bubble")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Bubble Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<BubbleLesson>().Open(services, request.Mode, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "selection")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Selection Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<SelectionLesson>().Open(services, request.Mode, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "insertion")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Insertion Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<InsertionLesson>().Open(services, request.Mode, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "merge")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Merge Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<MergeLesson>().Open(services, request.Mode, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if (request?.LessonId == "quick")
            {
                if (backToMap) backToMap.transform.parent.gameObject.SetActive(false);
                var screen = BubbleLessonView.Rect(transform, "Quick Sort");
                BubbleLessonView.Stretch(screen);
                screen.gameObject.AddComponent<QuickLesson>().Open(services, request.Mode, bubbleHeading, bubbleBody,
                    bubbleFoxHappy, bubbleFoxEncouraging, Back);
                return;
            }
            if(request!=null)
            {
                if(lessonTitle)lessonTitle.text=request.Title;
                if(lessonMessage)lessonMessage.text=(request.Mode==LearningMode.Demo?"Demo":"Challenge")+"\nNội dung bài học đang được chuẩn bị.";
            }
            backToMap.onClick.AddListener(Back);
        }
        private async void Back()
        {
            if (_services.Navigation.IsLoading) return;
            try { await _services.Navigation.NavigateAsync(AppScene.WorldMap); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }
}

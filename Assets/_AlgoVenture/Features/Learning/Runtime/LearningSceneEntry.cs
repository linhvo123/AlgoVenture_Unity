using System;
using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Features.Learning
{
    // Scene boundary for future real lessons. The starter never fabricates a win or awards progress.
    public sealed class LearningSceneEntry : MonoBehaviour, ISceneEntryPoint
    {
        [SerializeField] private Button backToMap;
        [SerializeField] private TMPro.TMP_Text lessonTitle;
        [SerializeField] private TMPro.TMP_Text lessonMessage;
        private ApplicationServices _services;
        public void Initialize(ApplicationServices services)
        {
            if (_services != null) return;
            _services = services;
            var request=services.PendingLesson;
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

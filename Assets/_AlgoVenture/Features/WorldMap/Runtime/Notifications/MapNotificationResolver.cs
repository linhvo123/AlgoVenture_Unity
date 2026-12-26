using System;
using System.Collections.Generic;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Dữ liệu hiển thị được tính lại mỗi khi tài khoản, tiến độ hoặc ngôn ngữ thay đổi.
    internal struct MapNotificationState
    {
        internal bool JourneyComplete;
        internal LessonLaunch Continuation;
        internal BubbleNextAction Advice;
        internal string BubbleTitle;
        internal string AiId;
        internal LessonLaunch AiLesson;
        internal BubbleReplay AiReplay;
        internal GameNotification[] VisibleFeed;
        internal List<string> Keys;
    }

    internal static class MapNotificationResolver
    {
        internal static MapNotificationState Resolve(CurriculumCatalog catalog, ProgressService progress,
            GameNotification[] feed, NextPlaySuggestion suggestion, string resultKey, bool canPractice)
        {
            var lessons = new MapRecommendationResolver(catalog, progress);
            var latest = Array.Find(feed, item => item.IsMap);
            var nextPlay = lessons.NextPlayLaunch(suggestion, latest, canPractice);
            var state = new MapNotificationState
            {
                JourneyComplete = nextPlay == null && catalog.IsComplete(progress),
                BubbleTitle = progress.LessonName("bubble", "Bubble Sort")
            };

            if (!state.JourneyComplete)
            {
                if (nextPlay != null && !string.IsNullOrEmpty(suggestion.ModelVersion) && !string.IsNullOrEmpty(suggestion.ExerciseId))
                {
                    state.AiId = nextPlay.RecommendationId ?? $"{suggestion.LessonId}:{suggestion.ExerciseId}:{resultKey}";
                    state.AiLesson = nextPlay;
                    state.AiReplay = suggestion.BubbleReplay;
                }
                else
                {
                    if (nextPlay == null)
                        state.Advice = BubbleAdvice(catalog, progress, latest, canPractice);

                    if (state.Advice?.replay is { IsPlayable: true } replay)
                    {
                        state.AiId = replay.recommendationId;
                        state.AiLesson = replay.ToLaunch(state.BubbleTitle);
                        state.AiReplay = replay;
                        state.Advice = null;
                    }
                    else
                        state.Continuation = nextPlay ?? lessons.RecommendMapLesson(latest);
                }
            }

            // Chỉ đánh dấu các mục hiển thị. Thẻ AI có khóa và trạng thái đã đọc riêng.
            state.VisibleFeed = GameNotification.ForBell(feed, state.Advice);
            state.Keys = new List<string>(state.VisibleFeed.Length + 1);
            foreach (var item in state.VisibleFeed)
                state.Keys.Add(NotificationInbox.Key(item));
            if (state.Advice?.IsActionable == true)
                state.Keys.Add(NotificationInbox.AttemptKey(state.Advice.attemptId));
            else if (state.Continuation != null && latest == null &&
                (progress.IsCompleted("bubble") || progress.HasPassedMapEasy("bubble")))
                state.Keys.Add(NotificationInbox.JourneyKey(state.Continuation));
            return state;
        }

        private static BubbleNextAction BubbleAdvice(CurriculumCatalog catalog, ProgressService progress,
            GameNotification latest, bool canPractice)
        {
            var advice = progress.BubbleNextAction;
            if (advice == null || !canPractice && advice.replay?.IsPlayable == true) return null;
            if (latest != null && (latest.LessonId != "bubble" ||
                !string.Equals(latest.AttemptId, advice.attemptId, StringComparison.OrdinalIgnoreCase))) return null;
            var bubble = catalog.FindLesson("bubble");
            return bubble != null && catalog.CanPlayLesson(progress, bubble) ? advice : null;
        }
    }
}

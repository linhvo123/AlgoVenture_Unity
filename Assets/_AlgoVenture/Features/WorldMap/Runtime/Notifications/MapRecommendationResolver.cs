using System;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Xét quyền và tiến độ tại thời điểm dựng lại bảng, không giữ kết quả giữa các phiên.
    internal readonly struct MapRecommendationResolver
    {
        private readonly CurriculumCatalog _catalog;
        private readonly ProgressService _progress;

        internal MapRecommendationResolver(CurriculumCatalog catalog, ProgressService progress)
        {
            _catalog = catalog;
            _progress = progress;
        }

        internal LessonLaunch NextPlayLaunch(NextPlaySuggestion suggestion, GameNotification latestResult, bool canPractice)
        {
            if (suggestion == null || _catalog.FindLesson(suggestion.LessonId) is not { } lesson || !_catalog.CanPlayLesson(_progress, lesson))
                return null;
            string title = _progress.LessonName(lesson.id, lesson.title);
            if (!string.IsNullOrEmpty(suggestion.ExerciseId))
            {
                if (!canPractice)
                    return null;
                if (lesson.id == "bubble" && suggestion.BubbleReplay is { IsPlayable: true } replay &&
                    replay.exerciseId == suggestion.ExerciseId)
                {
                    var launch = replay.ToLaunch(title);
                    return new LessonLaunch(lesson.id, title, LearningMode.Challenge, practiceExercise: launch.PracticeExercise,
                        recommendationId: launch.RecommendationId, nextPlayReasonCode: suggestion.ReasonCode);
                }
                return lesson.id != "bubble" && _progress.CanStartMapRound(lesson.id, suggestion.Level)
                    ? new LessonLaunch(lesson.id, title, LearningMode.Challenge, bubbleLevel: suggestion.Level,
                        mapExerciseId: suggestion.ExerciseId, nextPlayReasonCode: suggestion.ReasonCode)
                    : null;
            }
            int level = suggestion.Level;
            if (!_progress.CanStartMapRound(lesson.id, level)) return null;
            if (suggestion.ReasonCode is not ("review_history" or "route" or "queue_ready" or "continue_stage" or "increase_difficulty"))
                return null;
            if (suggestion.ReasonCode != "review_history" && _progress.IsMapRoundCleared(lesson.id, level))
                return null;
            bool intro = suggestion.ReasonCode == "route" && latestResult?.IsCompleted == true &&
                NextLessonAfterNotice(latestResult) is { ProgressionDemo: true } next && next.LessonId == lesson.id;
            return new LessonLaunch(lesson.id, title, intro ? LearningMode.Demo : LearningMode.Challenge,
                bubbleLevel: level, progressionDemo: intro, nextPlayReasonCode: suggestion.ReasonCode);
        }

        internal LessonLaunch RecommendMapLesson(GameNotification latestResult)
        {
            if (latestResult != null && _catalog.FindLesson(latestResult.LessonId) is { } lesson && _catalog.CanPlayLesson(_progress, lesson))
            {
                if (latestResult.IsCompleted && NextLessonAfterNotice(latestResult) is { } next &&
                    !_progress.IsCompleted(next.LessonId) && !_progress.HasPassedMapEasy(next.LessonId))
                    return next;

                if (latestResult.Level is int played)
                {
                    int target = latestResult.IsCompleted ? played + 1 : played;
                    if (_progress.CanStartMapRound(lesson.id, target) && !_progress.IsMapRoundCleared(lesson.id, target))
                        return new LessonLaunch(lesson.id, _progress.LessonName(lesson.id, lesson.title),
                            LearningMode.Challenge, bubbleLevel: target);
                }
            }
            return _catalog.Resume(_progress) ?? _catalog.NextJourneyDemo(_progress);
        }

        // Mỗi thẻ kết quả phải dùng thông tin mở khóa của chính lượt đó.
        internal LessonLaunch NextLessonAfterNotice(GameNotification item)
        {
            if (Guid.TryParse(item.AttemptId, out var attempt) && _progress.UnlockedLessonForAttempt(attempt) is { } unlocked)
                return _catalog.MapDemoForLesson(_progress, unlocked)?.Demo;
            return item.Level is int level && ChallengeProgression.CanOpenNextLesson(_progress, item.LessonId, level)
                ? _catalog.NextPlayableLesson(_progress, item.LessonId) : null;
        }
    }
}

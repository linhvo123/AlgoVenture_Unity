using System;

namespace AlgoVenture.Core
{
    public sealed class GameNotification
    {
        public string Title { get; set; }
        public string AttemptId { get; set; }
        public string ClassroomId { get; set; }
        public string AssignmentId { get; set; }
        public string AssignmentTitle { get; set; }
        public string LessonId { get; set; }
        public string Kind { get; set; }
        public int? Level { get; set; }
        public bool IsMap => Kind is "map_completed" or "map_timed_out";
        public bool IsCompleted => Kind is "map_completed" or "assignment_completed";
        public bool IsAvailability => Kind is "classroom_archived" or "lesson_unpublished";
        public bool IsSupported => IsAvailability
            ? Kind == "classroom_archived" ? !string.IsNullOrWhiteSpace(ClassroomId) && AssignmentId == null
                : !string.IsNullOrWhiteSpace(LessonId) && ClassroomId == null && AssignmentId == null
            : IsMap
            ? ClassroomId == null && AssignmentId == null && !string.IsNullOrWhiteSpace(LessonId) && Level is not (< 0 or > 2)
            : !string.IsNullOrWhiteSpace(ClassroomId) && !string.IsNullOrWhiteSpace(AssignmentId)
                && !string.IsNullOrWhiteSpace(AssignmentTitle)
                && (Kind == "assignment_completed" && LessonId == null || Kind == "lesson_timed_out" && !string.IsNullOrWhiteSpace(LessonId));

        public static GameNotification[] ForBell(GameNotification[] feed, BubbleNextAction displayedAdvice)
        {
            if (displayedAdvice?.IsActionable != true) return feed;
            return Array.FindAll(feed, item => !(item.IsMap && item.LessonId == "bubble"
                && string.Equals(item.AttemptId, displayedAdvice.attemptId, StringComparison.OrdinalIgnoreCase)));
        }
    }
}

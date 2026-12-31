using System;

namespace AlgoVenture.Core
{
    public interface IClassroomNoticeReader
    {
        System.Threading.Tasks.Task MarkNoticeReadAsync(string id, System.Threading.CancellationToken cancellation);
    }

    public sealed class GameNotification
    {
        public string Id { get; set; }
        public string Message { get; set; }
        public string CreatedAt { get; set; }
        public bool Read { get; set; }
        public bool IsClassroomEvent => !string.IsNullOrWhiteSpace(Id) &&
            Kind is "WORK_CLOSED" or "WORK_CANCELED" or "QUIZ_COMPLETED" or "SET_COMPLETED" or "STAGE_COMPLETED" or "MAP_COMPLETED" or "MAINTENANCE";
        public bool MarkReadOnly => Kind is "MAP_COMPLETED" or "MAINTENANCE";
        public string Title { get; set; }
        public string AttemptId { get; set; }
        public string ClassroomId { get; set; }
        public string AssignmentId { get; set; }
        public string AssignmentTitle { get; set; }
        public string LessonId { get; set; }
        public string Kind { get; set; }
        public int? Level { get; set; }
        public bool IsMap => Kind is "MAP_COMPLETED" or "map_completed" or "map_timed_out";
        public bool IsCompleted => Kind is "MAP_COMPLETED" or "map_completed" or "assignment_completed" or "QUIZ_COMPLETED" or "SET_COMPLETED" or "STAGE_COMPLETED";
        public bool IsAvailability => Kind is "classroom_archived" or "lesson_unpublished";
        public bool IsSupported => IsClassroomEvent
            ? Kind switch
            {
                "MAP_COMPLETED" => ClassroomId == null && AssignmentId == null && !string.IsNullOrWhiteSpace(LessonId),
                "MAINTENANCE" => true,
                _ => !string.IsNullOrWhiteSpace(ClassroomId) && !string.IsNullOrWhiteSpace(AssignmentId)
            }
            : Kind == "map_completed" && ClassroomId == null && AssignmentId == null &&
                !string.IsNullOrWhiteSpace(LessonId) && Level is not (< 0 or > 2) ||
                Kind == "assignment_completed" && !string.IsNullOrWhiteSpace(ClassroomId) &&
                !string.IsNullOrWhiteSpace(AssignmentId) && !string.IsNullOrWhiteSpace(AssignmentTitle) && LessonId == null;

        public static GameNotification[] ForBell(GameNotification[] feed, BubbleNextAction displayedAdvice)
        {
            if (displayedAdvice?.IsActionable != true) return feed;
            return Array.FindAll(feed, item => !(!item.IsClassroomEvent && item.IsMap && item.LessonId == "bubble"
                && string.Equals(item.AttemptId, displayedAdvice.attemptId, StringComparison.OrdinalIgnoreCase)));
        }
    }
}

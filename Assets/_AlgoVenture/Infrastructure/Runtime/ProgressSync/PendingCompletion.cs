using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class PendingCompletion
    {
        public bool? MapCourse { get; set; }
        public string OwnerUserId { get; set; }
        public string ClientAttemptId { get; set; }
        public string LessonId { get; set; }
        public int Stage { get; set; }
        public string AssignmentId { get; set; }
        public GameplayAction[] Actions { get; set; }
    }
}

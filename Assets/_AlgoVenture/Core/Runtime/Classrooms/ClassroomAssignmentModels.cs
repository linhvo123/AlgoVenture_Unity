using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class LearnerClassroom
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string InstructorName { get; set; }
        public string ArchivedAt { get; set; }
    }

    public sealed class ClassroomAssignment
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string ClassroomId { get; set; }
        public string Description { get; set; }
        public string DueAt { get; set; }
        public bool PreciseDeadline { get; set; }
        public string[] LessonIds { get; set; }
        public string[] CompletedLessonIds { get; set; }
        public Dictionary<string, PreviewLessonConfiguration> LessonConfigs { get; set; }
        public ClassroomQuizQuestion[] Questions { get; set; }
        public string ArchivedAt { get; set; }
        public bool IsUnarchivedQuiz => Kind == "quiz" && ArchivedAt == null;

        public Dictionary<string, int[]> LinkedLevels { get; set; }
        public Dictionary<string, int[]> StartedLessonStages { get; set; }

        public bool HasStartedLesson(string lessonId) =>
            StartedLessonStages?.TryGetValue(lessonId, out var stages) == true &&
            stages != null && Array.IndexOf(stages, NextLinkedStage(lessonId)) >= 0;

        public int NextLinkedStage(string lessonId)
        {
            if (LinkedLevels?.TryGetValue(lessonId, out var levels) != true || levels == null) return 1;
            for (int stage = 1; stage <= 3; stage++)
                if (Array.IndexOf(levels, stage) == -1) return stage;
            return 1;
        }
    }
}

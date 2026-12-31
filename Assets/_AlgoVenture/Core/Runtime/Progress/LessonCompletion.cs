using System;

namespace AlgoVenture.Core
{
    public static class LessonCompletion
    {
        public static bool EndsCourseAttempt(bool lastStage, int mapStage) => lastStage || mapStage > 0;

        public static bool SaveCourse(ApplicationServices services, Guid attempt, string lesson, string assignment,
            int mapStage, IMapCourseAccount courseAccount, GameplayAction[] actions, int stage = 1)
        {
            if (!services.IsSignedIn)
            {
                services.Progress.CompleteLesson(lesson, recordGuestPractice: true);
                return false;
            }
            if (mapStage > 0) courseAccount.QueueMapCourseWin(attempt, lesson, mapStage);
            else services.Account.QueueCompletion(attempt, lesson, assignment, stage, actions);
            return true;
        }

        public static bool SaveCollection(ApplicationServices services, Guid attempt, string lesson, string assignment,
            int level, GameplayAction[] actions = null)
        {
            if (services.IsSignedIn)
            {
                services.Account.QueueCompletion(attempt, lesson, assignment, actions: actions);
                return true;
            }
            if (assignment == null && (!CollectionMixedExercise.Supports(lesson) || level == 2))
                services.Progress.CompleteLesson(lesson, recordGuestPractice: true);
            return false;
        }

        public static bool SaveGraph(ApplicationServices services, Guid attempt, GraphLessonKind lesson, int level,
            string assignment, GameplayAction[] actions)
        {
            if (!ChallengeProgression.ExpectsOfficialResult(level, assignment))
            {
                services.Progress.CompleteGraphPractice(lesson, level);
                return false;
            }
            string id = GraphLessonData.LessonId(lesson);
            bool signedIn = services.IsSignedIn;
            if (signedIn)
                services.Account.QueueCompletion(attempt, id, assignment, actions: actions);
            else services.Progress.CompleteLesson(id, recordGuestPractice: true);
            if (lesson == GraphLessonKind.Basics && assignment == null)
                services.Progress.CompleteGraphPractice(lesson, level);
            return signedIn;
        }
    }
}

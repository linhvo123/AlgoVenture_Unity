using System;

namespace AlgoVenture.Core
{
    public static class ChallengeProgression
    {
        public enum Kind { Unknown, SingleStage, SequentialStages, SelectableDifficulties }

        public static bool ExpectsOfficialResult(int level, string assignmentId, bool issuedDifficulty = false) =>
            level == 2 || assignmentId != null || issuedDifficulty;

        public static bool SaveDifficultyWin(int level, string lesson, string assignmentId, Guid attempt, IAccountGame account,
            Func<GameplayAction[]> actions, Action<int, bool> completeLevel)
        {
            bool signedIn = account?.IsSignedIn == true;
            if (signedIn && ExpectsOfficialResult(level, assignmentId))
            {
                account.QueueCompletion(attempt, lesson, assignmentId, actions: actions());
                return true;
            }
            completeLevel(level, !signedIn);
            return false;
        }

        public static Kind ForLesson(string lessonId)
        {
            if (CollectionExercise.OperationFor(lessonId).HasValue) return Kind.SingleStage;
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _) || TreeLessonRound.TryGetLesson(lessonId, out _) ||
                lessonId is "linked-list" or LinkedTraversal.LessonId or LinkedTraversal.SearchLessonId or
                    LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId or LinkedReversal.LessonId)
                return Kind.SequentialStages;
            if (GraphLessonData.TryGetLesson(lessonId, out _) || CollectionMixedExercise.Supports(lessonId) ||
                lessonId is "bubble" or "selection" or "insertion" or "merge" or "quick" or "linear" or "binary")
                return Kind.SelectableDifficulties;
            return Kind.Unknown;
        }

        public static int? NextDifficulty(ProgressService progress, string lessonId, int playedLevel, bool canContinueStage)
        {
            switch (ForLesson(lessonId))
            {
                case Kind.SequentialStages:
                    return canContinueStage && playedLevel < 2 ? playedLevel + 1 : null;
                case Kind.SelectableDifficulties:
                    int minimum = progress.LessonDifficulty(lessonId, 0);
                    int? next = progress.FirstUnclearedDifficulty(lessonId, playedLevel, minimum);
                    if (!next.HasValue && playedLevel < 2)
                    {
                        int following = playedLevel + 1;
                        next = progress.IsDifficultyCleared(lessonId, following) ? following : Math.Max(minimum, following);
                    }
                    return next is int level && progress.CanSelectDifficulty(lessonId, level) ? next : null;
                default:
                    return null;
            }
        }

        public static bool CanOpenNextLesson(ProgressService progress, string lessonId, int playedLevel) =>
            ForLesson(lessonId) switch
            {
                Kind.SingleStage => playedLevel == 0 && progress.IsCompleted(lessonId),
                Kind.SequentialStages => playedLevel == 2 && progress.IsCompleted(lessonId),
                Kind.SelectableDifficulties => playedLevel == 2 &&
                    !progress.FirstUnclearedDifficulty(lessonId, minimum: progress.LessonDifficulty(lessonId, 0)).HasValue,
                _ => false
            };
    }
}

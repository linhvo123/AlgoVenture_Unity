namespace AlgoVenture.Core
{
    public static class ChallengeProgression
    {
        public enum Kind { Unknown, SingleStage, SequentialStages, SelectableDifficulties }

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
                    int minimum = MinimumDifficulty(progress, lessonId);
                    return progress.FirstUnclearedDifficulty(lessonId, playedLevel, minimum) ??
                        (playedLevel < 2 ? (int?)System.Math.Max(minimum, playedLevel + 1) : null);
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
                    !progress.FirstUnclearedDifficulty(lessonId, minimum: MinimumDifficulty(progress, lessonId)).HasValue,
                _ => false
            };

        private static int MinimumDifficulty(ProgressService progress, string lessonId) =>
            CollectionMixedExercise.Supports(lessonId) ? progress.LessonDifficulty(lessonId, 0) : 0;
    }
}

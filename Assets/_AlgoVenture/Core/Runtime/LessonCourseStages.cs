using System;

namespace AlgoVenture.Core
{
    public enum LessonStageChange { None, AdvanceLocally, RequestNextStage }

    public sealed class LessonCourseStages
    {
        private readonly bool _demo;
        private readonly LessonChallenge _challenge;
        private readonly float _fallbackLimit;

        public int MapStage => _challenge?.MapStage ?? 0;
        public bool IsMapCourse => MapStage > 0;
        public int FirstIndex => Math.Max(0, MapStage - 1);
        public int AttemptStage => IsMapCourse ? MapStage : 1;

        public LessonCourseStages(bool demo, LessonChallenge challenge, float fallbackLimit)
        {
            _demo = demo;
            _challenge = challenge;
            _fallbackLimit = fallbackLimit;
        }

        public static IMapCourseAccount AccountFor(LessonLaunch request, IAccountGame account) =>
            request.AssignmentId == null && request.Preview == null && request.PracticeExercise == null
                ? account as IMapCourseAccount : null;

        public static int? RequestedMapStage(IMapCourseAccount account, LessonLaunch request) =>
            account?.CanResumeMapCourse(request.LessonId) == true ? request.DifficultyLevel + 1 : null;

        public float TimeLimit(int index)
        {
            int issued = _challenge?.TimeLimitForStage(index) ?? 0;
            return issued > 0 ? issued : _fallbackLimit;
        }

        public static bool Accepted(AttemptSyncState? receipt) => receipt == AttemptSyncState.Confirmed;

        public LessonStageChange Next(bool won, bool final, AttemptSyncState? receipt)
        {
            if (_demo || !won || final) return LessonStageChange.None;
            if (!IsMapCourse) return LessonStageChange.AdvanceLocally;
            return Accepted(receipt) ? LessonStageChange.RequestNextStage : LessonStageChange.None;
        }
    }
}

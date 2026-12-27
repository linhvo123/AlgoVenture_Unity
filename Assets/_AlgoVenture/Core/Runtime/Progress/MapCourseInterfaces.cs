using System;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IMapLessonResume
    {
        bool HasPendingMapWin(string lessonId);
        Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation);
    }

    public interface IMapCourseAccount : IAttemptResults
    {
        bool CanResumeMapCourse(string lessonId);
        int ClearedMapCourseStages(string lessonId);
        Task<LessonChallenge> IssueMapCourseChallengeAsync(string lessonId, CancellationToken cancellation, int? stage = null);
        void QueueMapCourseWin(Guid attemptId, string lessonId, int stage);
    }
}

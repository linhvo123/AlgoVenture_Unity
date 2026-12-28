using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using static AlgoVenture.Infrastructure.ProgressSync.WinRecovery;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IMapLessonResume, IMapCourseAccount
    {
        public bool CanResumeMapCourse(string lessonId) =>
            IsSignedIn && SupportsMapCourse(lessonId) && _progress?.HasMapCourse(lessonId) == true;

        public int ClearedMapCourseStages(string lessonId) =>
            _progress?.ClearedMapCourseStages(lessonId) ?? 0;

        public Task<LessonChallenge> IssueMapCourseChallengeAsync(string lessonId, CancellationToken cancellation, int? stage = null) =>
            IssueMapCourseChallenge(lessonId, cancellation, stage);

        private async Task<LessonChallenge> IssueMapCourseChallenge(string lessonId, CancellationToken cancellation,
            int? stage, string exerciseId = null)
        {
            if (!SupportsMapCourse(lessonId)) throw new ArgumentException("Unsupported map course.", nameof(lessonId));
            var session = Sessions.Require("Hãy đăng nhập để nhận đề.");
            await ResolvePendingMapWinsAsync(lessonId, cancellation);
            return await _challenges.LoadMapCourseAsync(session, lessonId, stage, exerciseId, cancellation);
        }

        public void QueueMapCourseWin(Guid attemptId, string lessonId, int stage) =>
            Wins.QueueCompletionFile(Scope, attemptId, lessonId, null, stage, null, mapCourse: true);

        public bool HasPendingMapWin(string lessonId) => MapWins.HasPendingMapWin(Scope, _progress, lessonId);

        public Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation) =>
            MapWins.ResolveAsync(Scope, _progress, lessonId, cancellation);
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class MatrixChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal MatrixChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal async Task<LessonChallenge> IssueLessonAsync(string lessonId, MatrixAlgorithm matrix,
            string assignmentId, CancellationToken cancellation)
        {
            var session = _sender.RequireSession();
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, lessonId);
            var (challenge, pending) = await _sender.SendChallengeAsync<LessonChallenge>(
                "/me/matrix-challenges" + query, path, session, cancellation);
            if (!Guid.TryParse(challenge?.ClientAttemptId, out var attempt) || attempt == Guid.Empty ||
                challenge.TimeLimitSeconds is < 10 or > 86400 ||
                !_sender.ValidCourse(assignmentId, lessonId, challenge.ClassroomStage, challenge.StageTimeLimits))
                throw new GameServiceException("Đề Matrix trả về không hợp lệ.");
            MatrixExercise.ValidateBoards(matrix, challenge.Boards, challenge.ClassroomStage);
            _sender.AcceptResumable(pending, attempt, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }
    }
}

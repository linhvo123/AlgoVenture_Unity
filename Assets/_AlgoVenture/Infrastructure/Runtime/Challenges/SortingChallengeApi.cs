using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class SortingChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal SortingChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            IssueSortChallengeAsync(lesson, 2, assignmentId, cancellation);

        private async Task<SortChallenge> IssueSortChallengeAsync(string lesson, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sender.RequireSession();
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string requested = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (assigned) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, lesson);
            var (challenge, pending) = await _sender.SendChallengeAsync<SortChallenge>(
                "/me/sort-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), path, session, cancellation);
            if (challenge?.Input == null || challenge.Input.Length < 2 || challenge.Input.Length > (lesson == "merge" ? 10 : 8) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.Difficulty is not ("easy" or "medium" or "hard") || challenge.TimeLimitSeconds is < 10 or > 86400 ||
                (!assigned && challenge.Difficulty != requested) ||
                challenge.SortOrder is not (null or "ascending" or "descending"))
                throw new GameServiceException("Đề sắp xếp trả về không hợp lệ.");
            ChallengeRequestSender.AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        internal async Task<LessonChallenge> IssueLessonAsync(string lessonId, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId)
        {
            var issued = await IssueSortChallengeAsync(lessonId, level, assignmentId, cancellation, exerciseId);
            return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder,
                ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
        }
    }
}

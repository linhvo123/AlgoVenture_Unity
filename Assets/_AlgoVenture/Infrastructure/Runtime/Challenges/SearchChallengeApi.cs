using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class SearchChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal SearchChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) =>
            IssueSearchChallengeAsync(kind, 2, assignmentId, cancellation);

        private async Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sender.RequireSession();
            bool linear = kind == SearchKind.Linear;
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string expected = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + (linear ? "linear" : "binary") + "&difficulty=" + expected;
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = assigned ? _sender.PendingPath(assignmentId, linear ? "linear" : "binary") : null;
            var (challenge, pending) = await _sender.SendChallengeAsync<SearchChallenge>(
                "/me/search-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), path, session, cancellation);
            string issued = challenge?.Difficulty ?? "hard";
            int count = SearchRound.CardCount(kind, issued == "easy" ? 0 : issued == "medium" ? 1 : 2);
            if (challenge == null || !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                issued is not ("easy" or "medium" or "hard") || (!assigned && issued != expected) ||
                challenge.TimeLimitSeconds is < 10 or > 86400 ||
                challenge.ElapsedSinceIssueMs < 0 || challenge.ElapsedSinceIssueMs >= challenge.TimeLimitSeconds * 1000 ||
                (!assigned && challenge.ElapsedSinceIssueMs != 0) ||
                challenge.Input == null || challenge.Input.Length != count ||
                challenge.Input.Any(value => value < 1 || value > 19) ||
                challenge.Input.Count(value => value == challenge.Target) != 1 ||
                (!linear && challenge.Input.Where((value, index) => index > 0 && value <= challenge.Input[index - 1]).Any()))
                throw new GameServiceException("Đề tìm kiếm trả về không hợp lệ.");
            challenge.Difficulty = issued;
            _sender.AcceptResumable(pending, id);
            return challenge;
        }

        internal async Task<LessonChallenge> IssueLessonAsync(string lessonId, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId)
        {
            var issued = await IssueSearchChallengeAsync(lessonId == "linear" ? SearchKind.Linear : SearchKind.Binary,
                level, assignmentId, cancellation, exerciseId);
            return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input, Target = issued.Target,
                TimeLimitSeconds = issued.TimeLimitSeconds, Difficulty = issued.Difficulty, ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
        }
    }
}

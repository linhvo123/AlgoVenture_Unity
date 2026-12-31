using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class BubbleChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal BubbleChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) =>
            IssueBubbleChallenge(cancellation, assignmentId, null);

        internal Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false)
        {
            if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return IssueBubbleChallenge(cancellation, null, level, adaptiveWarmup);
        }

        private async Task<BubbleChallenge> IssueBubbleChallenge(CancellationToken cancellation, string assignmentId, int? level,
            bool adaptiveWarmup = false)
        {
            var session = _sender.RequireSession();
            string query = assignmentId == null ? "" : "?assignmentId=" + Uri.EscapeDataString(assignmentId);
            if (level.HasValue) query = "?difficulty=" + BubbleNextAction.DifficultyKey(level.Value);
            if (adaptiveWarmup) query += "&adaptiveWarmup=true";
            string path = assignmentId == null ? null : _sender.PendingPath(assignmentId, "bubble");
            var (challenge, pending) = await _sender.SendChallengeAsync<BubbleChallenge>(
                "/me/bubble-challenges" + query, path, session, cancellation);
            int size = level == 0 ? 5 : level == 1 ? 7 : 8;
            if (challenge == null || challenge.SortOrder is not (null or "ascending" or "descending") ||
                (adaptiveWarmup && challenge.SortOrder != SortDirection.Ascending) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.Input == null || challenge.TimeLimitSeconds is < 10 or > 86400 || (assignmentId == null
                    ? challenge.Input.Length != size || challenge.Input.Distinct().Count() != size ||
                        (level.HasValue && challenge.Difficulty != BubbleNextAction.DifficultyKey(level.Value)) ||
                        challenge.Input.Any(value => value < 1 || value > 19)
                    : challenge.Input.Length < 2 || challenge.Input.Length > 8 ||
                        challenge.Input.Any(value => value < -99 || value > 99) ||
                        challenge.Difficulty is not (null or "easy" or "medium" or "hard") ||
                        challenge.TimeLimitSeconds == null || challenge.ElapsedSinceIssueMs < 0 ||
                        challenge.ElapsedSinceIssueMs >= challenge.TimeLimitSeconds.Value * 1000))
                throw new GameServiceException("Đề Bubble Sort trả về không hợp lệ.");
            _sender.AcceptResumable(pending, id);
            return challenge;
        }
    }
}

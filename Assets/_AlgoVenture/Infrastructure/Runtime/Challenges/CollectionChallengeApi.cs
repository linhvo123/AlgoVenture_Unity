using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class CollectionChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal CollectionChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId,
            CancellationToken cancellation) => IssueCollectionChallengeAsync(CollectionExercise.LessonId(operation), 0, assignmentId, cancellation);

        private async Task<CollectionChallenge> IssueCollectionChallengeAsync(string lesson, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sender.RequireSession();
            bool mixed = CollectionMixedExercise.Supports(lesson);
            bool peek = lesson is "stack-peek" or "queue-peek";
            string requested = CollectionMixedExercise.Difficulty(mixed ? level : 0);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (mixed) query += "&ordering=true";
            if (peek) query += "&collectionRulesVersion=" + CollectionExercise.DrainPeekRulesVersion;
            if (!string.IsNullOrEmpty(assignmentId)) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, lesson);
            var (challenge, pending) = await _sender.SendChallengeAsync<CollectionChallenge>(
                "/me/collection-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), path, session, cancellation);
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            bool manual = assigned && !mixed && lesson.StartsWith("stack-", StringComparison.Ordinal) && challenge?.Difficulty == null;
            if (challenge?.Input == null || !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                (!manual && challenge.Difficulty is not ("easy" or "medium" or "hard")) || challenge.TimeLimitSeconds is < 10 or > 86400)
                throw new GameServiceException("Đề Stack/Queue trả về không hợp lệ.");
            int issuedLevel = challenge.Difficulty == "hard" ? 2 : challenge.Difficulty == "medium" ? 1 : 0;
            if (peek && challenge.CollectionRulesVersion != CollectionExercise.DrainPeekRulesVersion)
                throw new GameServiceException("Máy chủ cần được cập nhật để cấp bài Peek và lấy từng thẻ.");
            bool validInput = mixed
                ? (assigned || issuedLevel >= level) && CollectionMixedExercise.ValidInput(challenge.Input, issuedLevel)
                    && challenge.SortOrder is SortDirection.Ascending or SortDirection.Descending
                    && !CollectionMixedExercise.InOrder(lesson == "queue-mixed", challenge.SortOrder, challenge.Input)
                : (manual || challenge.Difficulty == "easy") && (!string.IsNullOrEmpty(exerciseId)
                    ? challenge.Input.Length is >= 4 and <= 6 && challenge.Input.All(value => value is >= 1 and <= 19) &&
                      challenge.Input.Distinct().Count() == challenge.Input.Length
                    : assigned && lesson.StartsWith("stack-", StringComparison.Ordinal)
                    ? challenge.Input.Length is >= 2 and <= 8 && challenge.Input.All(value => value is >= -99 and <= 99)
                    : CollectionMixedExercise.ValidInput(challenge.Input, 0));
            if (!validInput)
                throw new GameServiceException("Đề Stack/Queue trả về không hợp lệ.");
            _sender.AcceptResumable(pending, id, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        internal async Task<LessonChallenge> IssueLessonAsync(string lessonId, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId)
        {
            var issued = await IssueCollectionChallengeAsync(lessonId, level, assignmentId, cancellation, exerciseId);
            return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder,
                ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
        }
    }
}

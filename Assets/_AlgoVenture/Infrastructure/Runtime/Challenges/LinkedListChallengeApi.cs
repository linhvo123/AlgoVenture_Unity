using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class LinkedListChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal LinkedListChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal async Task<Guid> IssueLinkedRouteChallengeAsync(string lessonId, int stage, string assignmentId, CancellationToken cancellation) =>
            (await LoadLinkedRouteChallenge(lessonId, stage, assignmentId, cancellation)).AttemptId;

        internal async Task<LessonChallenge> LoadLinkedRouteChallenge(string lessonId, int stage, string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("A lesson ID is required.", nameof(lessonId));
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            var session = _sender.RequireSession();
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId) + "&stage=" + stage.ToString(CultureInfo.InvariantCulture);
            if (assignmentId != null) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            query += "&randomInput=true";
            string path = _sender.PendingPath(assignmentId, lessonId, stage);
            var (response, pending) = await _sender.SendChallengeAsync<LessonChallenge>(
                "/me/linked-route-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), path, session, cancellation);
            if (response == null || !Guid.TryParse(response.ClientAttemptId, out var attempt) || attempt == Guid.Empty ||
                response.TimeLimitSeconds is < 10 or > 86400)
                throw new GameServiceException("Máy chủ trả về lượt danh sách liên kết không hợp lệ.");
            int required = lessonId switch
            {
                "linked-list" => stage + 3,
                LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId => 4,
                LinkedReversal.LessonId => stage + 2,
                _ => stage + 4
            };
            var supply = response.Supply ?? Array.Empty<int>();
            if (response.Input?.Length != required || supply.Length != (lessonId == LinkedInsertion.LessonId ? stage : 0) ||
                response.Input.Concat(supply).Any(value => value is < 1 or > 99) ||
                response.Input.Concat(supply).Distinct().Count() != required + supply.Length ||
                (lessonId == LinkedTraversal.SearchLessonId && !response.Input.Contains(response.Target)))
                throw new GameServiceException("Máy chủ trả về đề danh sách liên kết không hợp lệ.");
            ChallengeRequestSender.AcceptChallenge(pending, response.ElapsedSinceIssueMs, response.TimeLimitSeconds);
            return response;
        }
    }
}

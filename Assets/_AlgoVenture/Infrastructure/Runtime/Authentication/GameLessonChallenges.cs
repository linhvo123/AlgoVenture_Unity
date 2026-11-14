using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService
    {
        public async Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level,
            string assignmentId, CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string endpoint = lessonId switch
            {
                "selection" or "insertion" or "merge" or "quick" => "sort",
                "linear" or "binary" => "search",
                "stack-push" or "stack-pop" or "stack-peek" or "queue-enqueue" or "queue-dequeue" or "queue-peek" => "collection",
                "graph-basics" or "bfs" or "dfs" or "dijkstra" => "graph",
                "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or "linked-deletion" or "linked-reversal" => "linked-route",
                "tree-dfs" or "tree-bfs" => "tree-traversal",
                "tree-basics" or "bst-search" or "bst-insert" or "bst-delete" => "tree-work",
                _ => throw new ArgumentException("Unsupported challenge lesson.", nameof(lessonId))
            };
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
            if (endpoint == "graph") query += "&client=unity&level=" + level.ToString(CultureInfo.InvariantCulture);
            if (endpoint == "tree-traversal") query += "&client=unity";
            if (endpoint == "linked-route") query += "&stage=" + level.ToString(CultureInfo.InvariantCulture);
            if (assignmentId != null) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            var challenge = await SendAsync<LessonChallenge>("POST", "/me/" + endpoint + "-challenges" + query,
                session, null, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (challenge == null || !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty)
                throw new GameServiceException("Máy chủ trả về mã lượt chơi không hợp lệ.");
            return challenge;
        }
    }
}

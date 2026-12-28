using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class GraphChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal GraphChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal async Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation) =>
            (await LoadGraphChallenge(lesson, level, assignmentId, cancellation)).AttemptId;

        internal async Task<LessonChallenge> LoadGraphChallenge(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sender.RequireSession();
            string query = "?lessonId=" + GraphLessonData.LessonId(lesson) + "&client=unity&randomInput=true&level=" + level;
            if (lesson == GraphLessonKind.Dfs) query += "&dfsStack=true&dfsStackVersion=" + IssuedGraphBoard.CurrentDfsStackVersion;
            if (lesson == GraphLessonKind.Dijkstra) query += "&dijkstraNumberLine=true&dijkstraTraceBack=false";
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            if ((level > 0 || assigned) && lesson == GraphLessonKind.Bfs) query += "&manualDiscovery=true";
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, GraphLessonData.LessonId(lesson));
            var (challenge, pending) = await _sender.SendChallengeAsync<LessonChallenge>(
                "/me/graph-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), path, session, cancellation);
            if (lesson == GraphLessonKind.Dfs && challenge?.Graph != null &&
                challenge.Graph.DfsStackVersion != IssuedGraphBoard.CurrentDfsStackVersion)
                throw new GameServiceException("Máy chủ cần được cập nhật để mở bài Graph DFS.");
            if (lesson == GraphLessonKind.Dijkstra && challenge?.Graph != null && challenge.Graph.DijkstraTraceBack != false)
                throw new GameServiceException("Máy chủ cần được cập nhật để mở bài Dijkstra.");
            if (challenge?.Difficulty != null)
            {
                if (challenge.Difficulty is not ("easy" or "medium" or "hard") ||
                    (!assigned && challenge.Difficulty != BubbleNextAction.DifficultyKey(level)))
                    throw new GameServiceException("Đề đồ thị trả về không hợp lệ.");
                level = LessonChallenge.LevelOr(challenge, level);
            }
            var edges = challenge?.Graph?.Edges;
            bool roads = lesson == GraphLessonKind.Basics;
            int maxWeight = roads ? 99 : lesson == GraphLessonKind.Dijkstra ? 9 : 1;
            if (edges == null || edges.Length is < 1 or > 21 ||
                (lesson == GraphLessonKind.Dfs && challenge.Graph.ManualDiscovery != (level > 0)) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var attempt) || attempt == Guid.Empty ||
                challenge.TimeLimitSeconds is < 10 or > 86400 || (roads ? challenge.Graph.Budget <= 0 : challenge.Graph.Budget != 0) ||
                edges.Any(edge => edge == null || edge.From < 0 || edge.From >= edge.To || edge.To > 6 ||
                    edge.Weight < 1 || edge.Weight > maxWeight) ||
                edges.Select(edge => (edge.From, edge.To)).Distinct().Count() != edges.Length)
                throw new GameServiceException("Đề đồ thị trả về không hợp lệ.");
            ChallengeRequestSender.AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }
    }
}

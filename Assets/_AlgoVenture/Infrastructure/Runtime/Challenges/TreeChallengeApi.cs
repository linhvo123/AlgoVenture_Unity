using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class TreeChallengeApi
    {
        private readonly ChallengeRequestSender _sender;

        internal TreeChallengeApi(ChallengeRequestSender sender) => _sender = sender;

        internal async Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId,
            CancellationToken cancellation)
        {
            var session = _sender.RequireSession();
            string query = "?lessonId=" + Uri.EscapeDataString(lesson);
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, lesson);
            var (challenge, pending) = await _sender.SendChallengeAsync<TreeWorkChallenge>(
                "/me/tree-work-challenges" + query, path, session, cancellation);
            if (challenge == null || challenge.Rounds?.Length != (challenge.ClassroomStage > 0 ? 1 : 3) ||
                !_sender.ValidCourse(assignmentId, lesson, challenge.ClassroomStage, challenge.StageTimeLimits) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                attempt == Guid.Empty || challenge.TimeLimitSeconds is < 10 or > 86400 ||
                Array.Exists(challenge.Rounds, round => round?.Nodes == null || !round.Nodes.ContainsKey(0) ||
                    round.Tasks == null || (lesson != "tree-basics" && round.Tasks.Length == 0) || round.LayoutSlots == null))
                throw new GameServiceException("Đề cây trả về không hợp lệ.");
            _sender.AcceptResumable(pending, attempt, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        internal async Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            (await LoadTreeTraversalChallenge(lesson, assignmentId, cancellation)).AttemptId;

        internal async Task<LessonChallenge> LoadTreeTraversalChallenge(string lesson, string assignmentId, CancellationToken cancellation)
        {
            var session = _sender.RequireSession();
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&client=unity&includeNodes=true&randomRules=true"
                + "&treeActionVersion=" + LessonChallenge.ManualTreeActionVersion;
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string path = _sender.PendingPath(assignmentId, lesson);
            var (challenge, pending) = await _sender.SendChallengeAsync<LessonChallenge>(
                "/me/tree-traversal-challenges" + query, path, session, cancellation);
            if (challenge == null || !_sender.ValidCourse(assignmentId, lesson, challenge.ClassroomStage, challenge.StageTimeLimits) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                attempt == Guid.Empty || challenge.TimeLimitSeconds is < 10 or > 86400 ||
                (lesson == "tree-bfs" && challenge.FlexibleWithinLevel != false) ||
                !TreeLessonRound.ValidTraversalChallenge(lesson == "tree-bfs", challenge.Rounds, challenge.ClassroomStage))
                throw new GameServiceException("Đề duyệt cây trả về không hợp lệ.");
            _sender.AcceptResumable(pending, attempt, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        internal async Task<LessonChallenge> IssueWorkLessonAsync(string lessonId, string assignmentId,
            CancellationToken cancellation)
        {
            var issued = await IssueTreeWorkChallengeAsync(lessonId, assignmentId, cancellation);
            return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId,
                TimeLimitSeconds = issued.TimeLimitSeconds, StageTimeLimits = issued.StageTimeLimits,
                ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs, ClassroomStage = issued.ClassroomStage,
                Rounds = issued.Rounds.Select(round => new TreeChallengeRound
                { Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots }).ToArray() };
        }
    }
}

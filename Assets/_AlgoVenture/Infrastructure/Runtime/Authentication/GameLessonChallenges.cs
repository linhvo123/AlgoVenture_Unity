using System;
using System.Linq;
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
            // Keep the typed API validation while sharing cancellation/loading across lesson views.
            if (lessonId is "selection" or "insertion" or "merge" or "quick")
            {
                var issued = await IssueSortChallengeAsync(lessonId, level, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                    Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder };
            }
            if (lessonId is "linear" or "binary")
            {
                var issued = await IssueSearchChallengeAsync(lessonId == "linear" ? SearchKind.Linear : SearchKind.Binary,
                    level, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input, Target = issued.Target,
                    TimeLimitSeconds = issued.TimeLimitSeconds, Difficulty = issued.Difficulty };
            }
            if (CollectionExercise.OperationFor(lessonId).HasValue || CollectionMixedExercise.Supports(lessonId))
            {
                var issued = await IssueCollectionChallengeAsync(lessonId, level, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                    Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder };
            }
            if (GraphLessonData.TryGetLesson(lessonId, out var graph))
            {
                return await LoadGraphChallenge(graph, level, assignmentId, cancellation);
            }
            if (lessonId is "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or "linked-deletion" or "linked-reversal")
            {
                return await LoadLinkedRouteChallenge(lessonId, level, assignmentId, cancellation);
            }
            if (lessonId is "tree-dfs" or "tree-bfs")
            {
                return await LoadTreeTraversalChallenge(lessonId, assignmentId, cancellation);
            }
            if (lessonId is "tree-basics" or "bst-search" or "bst-insert" or "bst-delete")
            {
                var issued = await IssueTreeWorkChallengeAsync(lessonId, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId,
                    TimeLimitSeconds = issued.TimeLimitSeconds, StageTimeLimits = issued.StageTimeLimits,
                    Rounds = issued.Rounds.Select(round => new TreeChallengeRound
                    { Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots }).ToArray() };
            }
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _))
            {
                var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
                if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
                string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
                query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
                var challenge = await SendAsync<LessonChallenge>("POST", "/me/matrix-challenges" + query,
                    session, null, cancellation);
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                if (challenge?.Boards?.Length != 3 || !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                    attempt == Guid.Empty || !ValidStageTimeLimits(challenge.StageTimeLimits))
                    throw new GameServiceException("Đề Matrix trả về không hợp lệ.");
                return challenge;
            }
            throw new ArgumentException("Unsupported challenge lesson.", nameof(lessonId));
        }
    }
}

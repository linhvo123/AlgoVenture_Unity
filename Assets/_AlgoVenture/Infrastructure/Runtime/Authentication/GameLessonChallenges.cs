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
                var issued = await IssueSortChallengeAsync(lessonId, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                    Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder };
            }
            if (lessonId is "linear" or "binary")
            {
                var issued = await IssueSearchChallengeAsync(lessonId == "linear" ? SearchKind.Linear : SearchKind.Binary,
                    assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input, Target = issued.Target };
            }
            if (lessonId is "stack-push" or "stack-pop" or "stack-peek" or "queue-enqueue" or "queue-dequeue" or "queue-peek")
            {
                var operation = lessonId switch
                {
                    "stack-push" => CollectionOperation.Push, "stack-pop" => CollectionOperation.Pop,
                    "stack-peek" => CollectionOperation.Peek, "queue-enqueue" => CollectionOperation.Enqueue,
                    "queue-dequeue" => CollectionOperation.Dequeue, _ => CollectionOperation.PeekFront
                };
                var issued = await IssueCollectionChallengeAsync(operation, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input, Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds };
            }
            if (GraphLessonData.TryGetLesson(lessonId, out var graph))
            {
                var attempt = await IssueGraphChallengeAsync(graph, level, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = attempt.ToString("D") };
            }
            if (lessonId is "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or "linked-deletion" or "linked-reversal")
            {
                var attempt = await IssueLinkedRouteChallengeAsync(lessonId, level, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = attempt.ToString("D") };
            }
            if (lessonId is "tree-dfs" or "tree-bfs")
            {
                var attempt = await IssueTreeTraversalChallengeAsync(lessonId, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = attempt.ToString("D") };
            }
            if (lessonId is "tree-basics" or "bst-search" or "bst-insert" or "bst-delete")
            {
                var issued = await IssueTreeWorkChallengeAsync(lessonId, assignmentId, cancellation);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId,
                    Rounds = issued.Rounds.Select(round => new TreeChallengeRound
                    { Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots }).ToArray() };
            }
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _))
            {
                var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
                if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
                string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
                if (!string.IsNullOrEmpty(assignmentId)) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
                var challenge = await SendAsync<LessonChallenge>("POST", "/me/matrix-challenges" + query,
                    session, null, cancellation);
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                if (challenge?.Boards?.Length != 3 || !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                    attempt == Guid.Empty)
                    throw new GameServiceException("Đề Matrix trả về không hợp lệ.");
                return challenge;
            }
            throw new ArgumentException("Unsupported challenge lesson.", nameof(lessonId));
        }
    }
}

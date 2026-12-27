using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService
    {
        public Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level,
            string assignmentId, CancellationToken cancellation) =>
            IssueLessonChallenge(lessonId, level, assignmentId, cancellation);

        public Task<LessonChallenge> IssueRecommendedExerciseAsync(string lessonId, int level, string exerciseId,
            CancellationToken cancellation)
        {
            if (SupportsMapCourse(lessonId))
                return IssueMapCourseChallenge(lessonId, cancellation, level + 1, exerciseId);
            int requestLevel = lessonId.StartsWith("linked-", StringComparison.Ordinal) ? level + 1 : level;
            return IssueLessonChallenge(lessonId, requestLevel, null, cancellation, exerciseId);
        }

        private static string ExerciseQuery(string exerciseId) =>
            string.IsNullOrEmpty(exerciseId) ? "" : "&exerciseId=" + Uri.EscapeDataString(exerciseId);

        private async Task<LessonChallenge> IssueLessonChallenge(string lessonId, int level,
            string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            // Nút tăng độ khó ở bảng kết quả có thể mở thẳng lượt mới, bỏ qua màn hình bản đồ.
            if (assignmentId == null && exerciseId == null && level > 0 &&
                ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties &&
                _progress?.HasVerifiedMapDifficulty(lessonId, level - 1) != true)
                await ResolvePendingMapWinsAsync(lessonId, cancellation);

            // Giữ bước xác thực dữ liệu API có kiểu rõ ràng và dùng chung cơ chế hủy, tải cho các giao diện bài học.
            if (lessonId is "selection" or "insertion" or "merge" or "quick")
            {
                var issued = await IssueSortChallengeAsync(lessonId, level, assignmentId, cancellation, exerciseId);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                    Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder,
                    ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
            }
            if (lessonId is "linear" or "binary")
            {
                var issued = await IssueSearchChallengeAsync(lessonId == "linear" ? SearchKind.Linear : SearchKind.Binary,
                    level, assignmentId, cancellation, exerciseId);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input, Target = issued.Target,
                    TimeLimitSeconds = issued.TimeLimitSeconds, Difficulty = issued.Difficulty, ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
            }
            if (CollectionExercise.OperationFor(lessonId).HasValue || CollectionMixedExercise.Supports(lessonId))
            {
                var issued = await IssueCollectionChallengeAsync(lessonId, level, assignmentId, cancellation, exerciseId);
                return new LessonChallenge { ClientAttemptId = issued.ClientAttemptId, Input = issued.Input,
                    Difficulty = issued.Difficulty, TimeLimitSeconds = issued.TimeLimitSeconds, SortOrder = issued.SortOrder,
                    ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs };
            }
            if (GraphLessonData.TryGetLesson(lessonId, out var graph))
            {
                return await LoadGraphChallenge(graph, level, assignmentId, cancellation, exerciseId);
            }
            if (lessonId is "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or "linked-deletion" or "linked-reversal")
            {
                return await LoadLinkedRouteChallenge(lessonId, level, assignmentId, cancellation, exerciseId);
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
                    ElapsedSinceIssueMs = issued.ElapsedSinceIssueMs,
                    Rounds = issued.Rounds.Select(round => new TreeChallengeRound
                    { Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots }).ToArray() };
            }
            if (MatrixExercise.TryGetAlgorithm(lessonId, out var matrix))
            {
                var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
                if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
                string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
                query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
                string pending = ChallengeRequestFile(assignmentId, lessonId);
                var challenge = await SendChallengeAsync<LessonChallenge>("/me/matrix-challenges" + query, pending, session, cancellation);
                if (!Guid.TryParse(challenge?.ClientAttemptId, out var attempt) || attempt == Guid.Empty ||
                    challenge.TimeLimitSeconds is < 10 or > 86400 || !ValidStageTimeLimits(challenge.StageTimeLimits))
                    throw new GameServiceException("Đề Matrix trả về không hợp lệ.");
                MatrixExercise.ValidateBoards(matrix, challenge.Boards);
                AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
                return challenge;
            }
            throw new ArgumentException("Unsupported challenge lesson.", nameof(lessonId));
        }
    }
}

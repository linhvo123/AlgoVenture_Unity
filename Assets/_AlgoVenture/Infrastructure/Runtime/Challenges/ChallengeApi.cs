using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class ChallengeApi
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;
        private readonly ChallengeRequestStore _requests;

        internal ChallengeApi(IGameApi api, AccountSession sessions, ChallengeRequestStore requests)
        {
            _api = api;
            _sessions = sessions;
            _requests = requests;
        }

        public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) =>
            IssueBubbleChallenge(cancellation, assignmentId, null);

        // Giữ khóa khi chưa rõ kết quả. Chỉ bỏ khóa sau khi kiểm tra đủ đề hoặc máy chủ từ chối dứt khoát.
        private async Task<T> SendChallengeAsync<T>(string url, string pending, AuthSession session, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (pending != null) url += "&clientRequestId=" + ChallengeRequestStore.GetOrCreate(pending);
            try
            {
                var challenge = await _api.SendAsync<T>("POST", url, session, null, cancellation);
                cancellation.ThrowIfCancellationRequested();
                _sessions.CheckCurrent(session);
                return challenge;
            }
            catch (GameServiceException error) when (pending != null && RejectedChallengeRequest(error))
            {
                ChallengeRequestStore.Retire(pending);
                throw;
            }
        }

        private static void AcceptChallenge(string pending, int elapsedMs, int limitSeconds)
        {
            if (elapsedMs < 0 || (elapsedMs > 0 && (pending == null || elapsedMs >= (long)limitSeconds * 1000)))
                throw new GameServiceException("Thời gian của lượt chơi không hợp lệ.");
            ChallengeRequestStore.Retire(pending);
        }

        private static bool RejectedChallengeRequest(GameServiceException error) =>
            error.StatusCode == 409 && error.Code == "CHALLENGE_UNAVAILABLE";

        public Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false)
        {
            if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return IssueBubbleChallenge(cancellation, null, level, adaptiveWarmup);
        }

        private async Task<BubbleChallenge> IssueBubbleChallenge(CancellationToken cancellation, string assignmentId, int? level,
            bool adaptiveWarmup = false)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            string query = assignmentId == null ? "" : "?assignmentId=" + Uri.EscapeDataString(assignmentId);
            if (level.HasValue) query = "?difficulty=" + BubbleNextAction.DifficultyKey(level.Value);
            if (adaptiveWarmup) query += "&adaptiveWarmup=true";
            string pending = assignmentId == null ? null : _requests.PathFor(assignmentId, "bubble");
            var challenge = await SendChallengeAsync<BubbleChallenge>("/me/bubble-challenges" + query, pending, session, cancellation);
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
                        challenge.Difficulty is not ("easy" or "medium" or "hard") ||
                        challenge.TimeLimitSeconds == null || challenge.ElapsedSinceIssueMs < 0 ||
                        challenge.ElapsedSinceIssueMs >= challenge.TimeLimitSeconds.Value * 1000))
                throw new GameServiceException("Đề Bubble Sort trả về không hợp lệ.");
            ChallengeRequestStore.Retire(pending);
            return challenge;
        }

        public async Task<Guid> IssueLinkedRouteChallengeAsync(string lessonId, int stage, string assignmentId, CancellationToken cancellation) =>
            (await LoadLinkedRouteChallenge(lessonId, stage, assignmentId, cancellation)).AttemptId;

        private async Task<LessonChallenge> LoadLinkedRouteChallenge(string lessonId, int stage, string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("A lesson ID is required.", nameof(lessonId));
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId) + "&stage=" + stage.ToString(CultureInfo.InvariantCulture);
            if (assignmentId != null) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            query += "&randomInput=true";
            string pending = _requests.PathFor(assignmentId, lessonId, stage);
            var response = await SendChallengeAsync<LessonChallenge>("/me/linked-route-challenges" + query + ExerciseQuery(exerciseId), pending, session, cancellation);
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
            AcceptChallenge(pending, response.ElapsedSinceIssueMs, response.TimeLimitSeconds);
            return response;
        }

        public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) =>
            IssueSearchChallengeAsync(kind, 2, assignmentId, cancellation);

        private async Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            bool linear = kind == SearchKind.Linear;
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string expected = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + (linear ? "linear" : "binary") + "&difficulty=" + expected;
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = assigned ? _requests.PathFor(assignmentId, linear ? "linear" : "binary") : null;
            var challenge = await SendChallengeAsync<SearchChallenge>("/me/search-challenges" + query + ExerciseQuery(exerciseId), pending, session, cancellation);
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
            ChallengeRequestStore.Retire(pending);
            return challenge;
        }

        public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId,
            CancellationToken cancellation) => IssueCollectionChallengeAsync(CollectionExercise.LessonId(operation), 0, assignmentId, cancellation);

        private async Task<CollectionChallenge> IssueCollectionChallengeAsync(string lesson, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            bool mixed = CollectionMixedExercise.Supports(lesson);
            bool peek = lesson is "stack-peek" or "queue-peek";
            string requested = CollectionMixedExercise.Difficulty(mixed ? level : 0);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (mixed) query += "&ordering=true";
            if (peek) query += "&collectionRulesVersion=" + CollectionExercise.DrainPeekRulesVersion;
            if (!string.IsNullOrEmpty(assignmentId)) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = _requests.PathFor(assignmentId, lesson);
            var challenge = await SendChallengeAsync<CollectionChallenge>("/me/collection-challenges" + query + ExerciseQuery(exerciseId), pending, session, cancellation);
            if (challenge?.Input == null || !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.Difficulty is not ("easy" or "medium" or "hard") || challenge.TimeLimitSeconds is < 10 or > 86400)
                throw new GameServiceException("Đề Stack/Queue trả về không hợp lệ.");
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            int issuedLevel = challenge.Difficulty == "hard" ? 2 : challenge.Difficulty == "medium" ? 1 : 0;
            if (peek && challenge.CollectionRulesVersion != CollectionExercise.DrainPeekRulesVersion)
                throw new GameServiceException("Máy chủ cần được cập nhật để cấp bài Peek và lấy từng thẻ.");
            bool validInput = mixed
                ? (assigned || issuedLevel >= level) && CollectionMixedExercise.ValidInput(challenge.Input, issuedLevel)
                    && challenge.SortOrder is SortDirection.Ascending or SortDirection.Descending
                    && !CollectionMixedExercise.InOrder(lesson == "queue-mixed", challenge.SortOrder, challenge.Input)
                : challenge.Difficulty == "easy" && (!string.IsNullOrEmpty(exerciseId)
                    ? challenge.Input.Length is >= 4 and <= 6 && challenge.Input.All(value => value is >= 1 and <= 19) &&
                      challenge.Input.Distinct().Count() == challenge.Input.Length
                    : assigned && lesson.StartsWith("stack-", StringComparison.Ordinal)
                    ? challenge.Input.Length is >= 2 and <= 8 && challenge.Input.All(value => value is >= -99 and <= 99)
                    : CollectionMixedExercise.ValidInput(challenge.Input, 0));
            if (!validInput)
                throw new GameServiceException("Đề Stack/Queue trả về không hợp lệ.");
            AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        public Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            IssueSortChallengeAsync(lesson, 2, assignmentId, cancellation);

        private async Task<SortChallenge> IssueSortChallengeAsync(string lesson, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string requested = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (assigned) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = _requests.PathFor(assignmentId, lesson);
            var challenge = await SendChallengeAsync<SortChallenge>("/me/sort-challenges" + query + ExerciseQuery(exerciseId), pending, session, cancellation);
            if (challenge?.Input == null || challenge.Input.Length < 2 || challenge.Input.Length > (lesson == "merge" ? 10 : 8) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.Difficulty is not ("easy" or "medium" or "hard") || challenge.TimeLimitSeconds is < 10 or > 86400 ||
                (!assigned && challenge.Difficulty != requested) ||
                challenge.SortOrder is not (null or "ascending" or "descending"))
                throw new GameServiceException("Đề sắp xếp trả về không hợp lệ.");
            AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        public async Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId,
            CancellationToken cancellation)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            string query = "?lessonId=" + Uri.EscapeDataString(lesson);
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = _requests.PathFor(assignmentId, lesson);
            var challenge = await SendChallengeAsync<TreeWorkChallenge>("/me/tree-work-challenges" + query, pending, session, cancellation);
            if (challenge?.Rounds?.Length != 3 || !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                attempt == Guid.Empty || challenge.TimeLimitSeconds is < 10 or > 86400 || !ValidStageTimeLimits(challenge.StageTimeLimits) ||
                Array.Exists(challenge.Rounds, round => round?.Nodes == null || !round.Nodes.ContainsKey(0) ||
                    round.Tasks == null || (lesson != "tree-basics" && round.Tasks.Length == 0) || round.LayoutSlots == null))
                throw new GameServiceException("Đề cây trả về không hợp lệ.");
            AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        public async Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            (await LoadTreeTraversalChallenge(lesson, assignmentId, cancellation)).AttemptId;

        private async Task<LessonChallenge> LoadTreeTraversalChallenge(string lesson, string assignmentId, CancellationToken cancellation)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&client=unity&includeNodes=true&randomRules=true"
                + "&treeActionVersion=" + LessonChallenge.ManualTreeActionVersion;
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = _requests.PathFor(assignmentId, lesson);
            var challenge = await SendChallengeAsync<LessonChallenge>("/me/tree-traversal-challenges" + query, pending, session, cancellation);
            if (challenge?.Rounds?.Length != 3 || !Guid.TryParse(challenge.ClientAttemptId, out var attempt) ||
                attempt == Guid.Empty || challenge.TimeLimitSeconds is < 10 or > 86400 || !ValidStageTimeLimits(challenge.StageTimeLimits) ||
                (lesson == "tree-bfs" && challenge.FlexibleWithinLevel != false) ||
                !TreeLessonRound.ValidTraversalChallenge(lesson == "tree-bfs", challenge.Rounds))
                throw new GameServiceException("Đề duyệt cây trả về không hợp lệ.");
            AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        private static bool ValidStageTimeLimits(int[] limits) => limits == null ||
            limits.Length == 3 && Array.TrueForAll(limits, limit => limit is >= 10 and <= 86400);

        public async Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation) =>
            (await LoadGraphChallenge(lesson, level, assignmentId, cancellation)).AttemptId;

        private async Task<LessonChallenge> LoadGraphChallenge(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
            string query = "?lessonId=" + GraphLessonData.LessonId(lesson) + "&client=unity&randomInput=true&level=" + level;
            if (lesson == GraphLessonKind.Dfs) query += "&dfsStack=true&dfsStackVersion=" + IssuedGraphBoard.CurrentDfsStackVersion;
            if (lesson == GraphLessonKind.Dijkstra) query += "&dijkstraNumberLine=true&dijkstraTraceBack=false";
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            if ((level > 0 || assigned) && lesson == GraphLessonKind.Bfs) query += "&manualDiscovery=true";
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = _requests.PathFor(assignmentId, GraphLessonData.LessonId(lesson));
            var challenge = await SendChallengeAsync<LessonChallenge>("/me/graph-challenges" + query + ExerciseQuery(exerciseId), pending, session, cancellation);
            if (lesson == GraphLessonKind.Dfs && challenge?.Graph != null &&
                challenge.Graph.DfsStackVersion != IssuedGraphBoard.CurrentDfsStackVersion)
                throw new GameServiceException("Máy chủ cần được cập nhật để mở bài Graph DFS.");
            if (lesson == GraphLessonKind.Dijkstra && challenge?.Graph != null && challenge.Graph.DijkstraTraceBack != false)
                throw new GameServiceException("Máy chủ cần được cập nhật để mở bài Dijkstra.");
            if (challenge?.Difficulty != null)
            {
                if (challenge.Difficulty is not ("easy" or "medium" or "hard") ||
                    (pending == null && challenge.Difficulty != BubbleNextAction.DifficultyKey(level)))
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
            AcceptChallenge(pending, challenge.ElapsedSinceIssueMs, challenge.TimeLimitSeconds);
            return challenge;
        }

        public async Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true)
        {
            var session = _sessions.Current ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.", 401);
            var query = "?assignmentId=" + Uri.EscapeDataString(launch.AssignmentId) +
                "&lessonId=" + Uri.EscapeDataString(launch.LessonId) + "&stage=" + launch.AssignmentStage;
            // This GET only checks access. Only the POST with the original key can retire it.
            if (starting && !_requests.HasPendingLessonChallenge(launch.AssignmentId, launch.LessonId, launch.AssignmentStage))
                query += "&starting=true";
            await _api.SendAsync<object>("GET", "/me/assignment-lesson-access" + query, session, null, cancellation);
            _sessions.CheckCurrent(session);
        }

        private static string ExerciseQuery(string exerciseId) =>
            string.IsNullOrEmpty(exerciseId) ? "" : "&exerciseId=" + Uri.EscapeDataString(exerciseId);

        internal async Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level,
            string assignmentId, CancellationToken cancellation, string exerciseId)
        {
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
                var session = _sessions.Require("Hãy đăng nhập để nhận đề.");
                string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
                query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
                string pending = _requests.PathFor(assignmentId, lessonId);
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

        internal async Task<LessonChallenge> LoadMapCourseAsync(AuthSession session, string lessonId,
            int? stage, string exerciseId, CancellationToken cancellation)
        {
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
            if (stage.HasValue) query += "&stage=" + stage.Value;
            var challenge = await _api.SendAsync<LessonChallenge>("POST", "/me/map-course-challenges" + query + ExerciseQuery(exerciseId), session, null, cancellation);
            _sessions.CheckCurrent(session);
            if (!ValidMapCourseChallenge(lessonId, challenge) || stage.HasValue && challenge.MapStage != stage.Value)
                throw new GameServiceException("Đề chặng trả về không hợp lệ.");
            return challenge;
        }

        private static bool ValidMapCourseChallenge(string lessonId, LessonChallenge challenge)
        {
            if (challenge == null || challenge.MapStage is < 1 or > 3 || challenge.StageTimeLimits == null ||
                !ValidStageTimeLimits(challenge.StageTimeLimits) ||
                challenge.TimeLimitSeconds != challenge.TimeLimitForStage(challenge.MapStage - 1) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.PreviousValidMoves < 0 || challenge.PreviousErrors < 0) return false;
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _)) return challenge.Boards?.Length == 3;
            if (challenge.Rounds?.Length != 3 || challenge.Rounds.Any(round => round?.Nodes == null)) return false;
            return lessonId is "tree-dfs" or "tree-bfs"
                ? challenge.TreeActionVersion == LessonChallenge.ManualTreeActionVersion &&
                    TreeLessonRound.ValidTraversalChallenge(lessonId == "tree-bfs", challenge.Rounds)
                : challenge.Rounds.All(round => round.Tasks != null && round.LayoutSlots != null);
        }
    }
}

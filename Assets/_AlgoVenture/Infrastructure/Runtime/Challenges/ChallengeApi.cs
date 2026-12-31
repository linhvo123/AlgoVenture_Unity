using System;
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
        private readonly SearchChallengeApi _search;
        private readonly SortingChallengeApi _sorting;
        private readonly BubbleChallengeApi _bubble;
        private readonly LinkedListChallengeApi _linkedList;
        private readonly CollectionChallengeApi _collections;
        private readonly GraphChallengeApi _graph;
        private readonly TreeChallengeApi _tree;
        private readonly MatrixChallengeApi _matrix;
        private readonly MapCourseChallengeApi _mapCourse;

        internal ChallengeApi(IGameApi api, AccountSession sessions, ChallengeRequestStore requests)
        {
            _api = api;
            _sessions = sessions;
            _requests = requests;
            var sender = new ChallengeRequestSender(api, sessions, requests);
            _search = new SearchChallengeApi(sender);
            _sorting = new SortingChallengeApi(sender);
            _bubble = new BubbleChallengeApi(sender);
            _linkedList = new LinkedListChallengeApi(sender);
            _collections = new CollectionChallengeApi(sender);
            _graph = new GraphChallengeApi(sender);
            _tree = new TreeChallengeApi(sender);
            _matrix = new MatrixChallengeApi(sender);
            _mapCourse = new MapCourseChallengeApi(api, sessions);
        }

        public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) =>
            _bubble.IssueBubbleChallengeAsync(cancellation, assignmentId);

        public Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation,
            bool adaptiveWarmup = false) => _bubble.IssueMapBubbleChallengeAsync(level, cancellation, adaptiveWarmup);

        public Task<Guid> IssueLinkedRouteChallengeAsync(string lessonId, int stage, string assignmentId, CancellationToken cancellation) =>
            _linkedList.IssueLinkedRouteChallengeAsync(lessonId, stage, assignmentId, cancellation);

        public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) =>
            _search.IssueSearchChallengeAsync(kind, assignmentId, cancellation);

        public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId,
            CancellationToken cancellation) => _collections.IssueCollectionChallengeAsync(operation, assignmentId, cancellation);

        public Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            _sorting.IssueSortChallengeAsync(lesson, assignmentId, cancellation);

        public Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId,
            CancellationToken cancellation) => _tree.IssueTreeWorkChallengeAsync(lesson, assignmentId, cancellation);

        public Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            _tree.IssueTreeTraversalChallengeAsync(lesson, assignmentId, cancellation);

        public Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation) =>
            _graph.IssueGraphChallengeAsync(lesson, level, assignmentId, cancellation);

        internal sealed class AssignmentTiming
        {
            public DateTimeOffset? DueAt { get; set; }
            public DateTimeOffset? ServerTime { get; set; }
            public long? ElapsedSinceIssueMs { get; set; }
            public long? RawElapsedSinceIssueMs { get; set; }
        }

        public async Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true)
        {
            var session = _sessions.Current ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.", 401);
            var query = "?assignmentId=" + Uri.EscapeDataString(launch.AssignmentId) +
                "&lessonId=" + Uri.EscapeDataString(launch.LessonId) + "&stage=" + launch.AssignmentStage + "&timing=true";
            // A preflight has no board. An in-scene check follows the specific board,
            // even when INS has granted another attempt at the same stage.
            var board = starting ? Guid.Empty : launch.AssignmentAttemptId;
            if (board != Guid.Empty) query += "&clientAttemptId=" + board.ToString("D");
            if (starting && !_requests.HasPendingLessonChallenge(launch.AssignmentId, launch.LessonId, launch.AssignmentStage))
                query += "&starting=true";
            AssignmentTiming timing = null;
            bool leavingBoard = false;
            try
            {
                var reply = await _api.SendAsync<AssignmentTiming>("GET", "/me/assignment-lesson-access" + query, session, null, cancellation);
                _sessions.CheckCurrent(session);
                timing = reply;
                if (timing?.ServerTime is DateTimeOffset now) _sessions.ObserveServerTime(now);
                if (timing?.DueAt is DateTimeOffset dueAt) launch.ExtendAssignmentDeadline(dueAt);
            }
            catch (GameServiceException error) when (board != Guid.Empty &&
                (error.StatusCode is 400 or 401 or 403 or 404 or 409 || error.Code == "MAINTENANCE"))
            {
                // The scene is suspended or leaving. Do not resolve a pending clock
                // check as an offline timeout in the last frame before the transition.
                leavingBoard = true;
                if (error.StatusCode == 409 && error.Code == "CHALLENGE_UNAVAILABLE" &&
                    !cancellation.IsCancellationRequested && ReferenceEquals(_sessions.Current, session) && !_sessions.Invalidated)
                    _requests.RetireSupersededBoard(board);
                throw;
            }
            finally
            {
                if (!leavingBoard && board != Guid.Empty && board == launch.AssignmentAttemptId)
                    launch.AssignmentRound.AcceptBoardTime(timing?.ElapsedSinceIssueMs, timing?.ServerTime,
                        timing?.RawElapsedSinceIssueMs);
            }
        }

        internal async Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level,
            string assignmentId, CancellationToken cancellation, string exerciseId)
        {
            if (lessonId is "selection" or "insertion" or "merge" or "quick")
                return await _sorting.IssueLessonAsync(lessonId, level, assignmentId, cancellation, exerciseId);
            if (lessonId is "linear" or "binary")
                return await _search.IssueLessonAsync(lessonId, level, assignmentId, cancellation, exerciseId);
            if (CollectionExercise.OperationFor(lessonId).HasValue || CollectionMixedExercise.Supports(lessonId))
                return await _collections.IssueLessonAsync(lessonId, level, assignmentId, cancellation, exerciseId);
            if (GraphLessonData.TryGetLesson(lessonId, out var graph))
                return await _graph.LoadGraphChallenge(graph, level, assignmentId, cancellation, exerciseId);
            if (lessonId is "linked-list" or "linked-traversal" or "linked-search" or "linked-insertion" or
                "linked-deletion" or "linked-reversal")
                return await _linkedList.LoadLinkedRouteChallenge(lessonId, level, assignmentId, cancellation, exerciseId);
            if (lessonId is "tree-dfs" or "tree-bfs")
                return await _tree.LoadTreeTraversalChallenge(lessonId, assignmentId, cancellation);
            if (lessonId is "tree-basics" or "bst-search" or "bst-insert" or "bst-delete")
                return await _tree.IssueWorkLessonAsync(lessonId, assignmentId, cancellation);
            if (MatrixExercise.TryGetAlgorithm(lessonId, out var matrix))
                return await _matrix.IssueLessonAsync(lessonId, matrix, assignmentId, cancellation);
            throw new ArgumentException("Unsupported challenge lesson.", nameof(lessonId));
        }

        internal Task<LessonChallenge> LoadMapCourseAsync(AuthSession session, string lessonId,
            int? stage, string exerciseId, CancellationToken cancellation) =>
            _mapCourse.LoadMapCourseAsync(session, lessonId, stage, exerciseId, cancellation);
    }
}

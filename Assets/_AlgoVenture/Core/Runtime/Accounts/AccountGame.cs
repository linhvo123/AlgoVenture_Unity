using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IGuestBubbleTransfers
    {
        Guid? RegisteredGuestTrialId { get; }
        void SaveGuestBubbleAttempt(BubbleAttempt attempt);
        Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
            GuestBubbleTrial trial, CancellationToken cancellation);
    }

    public sealed class GuestBubbleTrial
    {
        public Guid Id { get; }
        public int CompletedLevels { get; }

        public GuestBubbleTrial(Guid id, int completedLevels)
        {
            Id = id;
            CompletedLevels = completedLevels;
        }
    }

    public interface IBubbleDifficultyChallenges
    {
        Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false);
    }

    public interface IPendingBubbleChallenge
    {
        bool HasPendingBubbleChallenge(string assignmentId);
    }

    public interface IAccountGame : IAuthenticationService
    {
        bool IsSignedIn { get; }
        string AccountId { get; }
        bool CanJoinClassrooms { get; }
        bool LeaderboardEnabled { get; }
        bool FeatureEnabled(string id);
        GameSettings Settings { get; }
        Task RefreshSettingsAsync(CancellationToken cancellation);
        string SyncStatus { get; }
        PlayerProfile Profile { get; }
        event Action SyncChanged;
        event Action ProfileChanged;
        event Action<string> SessionInvalidated;
        Task<ProgressService> OpenAsync(AuthSession session, CancellationToken cancellation);
        Task CloseAsync();
        Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null);
        Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation);
        Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId, CancellationToken cancellation);
        Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation);
        Task<Guid> IssueLinkedRouteChallengeAsync(string lesson, int stage, string assignmentId, CancellationToken cancellation);
        Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation);
        Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation);
        Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation);
        Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level, string assignmentId, CancellationToken cancellation);
        Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble");
        Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId, CancellationToken cancellation, string lessonId = "bubble");
        Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation);
        Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation);
        void Queue(BubbleAttempt attempt);
        void QueueGameplayAttempt(GameplayAttempt attempt);
        void QueueCompletion(Guid attemptId, string lessonId, string assignmentId = null, int stage = 1, GameplayAction[] actions = null);
        bool IsAssignmentAttemptAccepted(Guid attemptId);
        Task SyncAsync(bool refresh = false);
        Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation);
        Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true);
        Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation);
        Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation);
        Task LeaveClassroomAsync(string classroomId, CancellationToken cancellation);
        Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation);
        Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId, CancellationToken cancellation);
        Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId, CancellationToken cancellation);
        Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission, CancellationToken cancellation);
    }

    public interface IMapLessonResume
    {
        bool HasPendingMapWin(string lessonId);
        Task ResolvePendingMapWinsAsync(string lessonId, CancellationToken cancellation);
    }

    public interface IMapCourseAccount : IAttemptResults
    {
        bool CanResumeMapCourse(string lessonId);
        int ClearedMapCourseStages(string lessonId);
        Task<LessonChallenge> IssueMapCourseChallengeAsync(string lessonId, CancellationToken cancellation, int? stage = null);
        void QueueMapCourseWin(Guid attemptId, string lessonId, int stage);
    }

    public interface INextPlayAccount
    {
        Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation);
        Task<LessonChallenge> IssueRecommendedExerciseAsync(string lessonId, int level, string exerciseId, CancellationToken cancellation);
    }

    public interface IChallengeFeedbackAccount
    {
        Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation);
        Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation);
        Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation);
    }

    public sealed class GameplayAction
    {
        public string Action { get; set; }
        public int Index { get; set; }
        public int? Target { get; set; }
    }

    public sealed class BubbleAttempt
    {
        public string OwnerUserId { get; set; }
        public string ClientAttemptId { get; set; }
        public bool ServerIssuedDifficulty { get; set; }
        public BubbleAttemptLog Log { get; set; }

        public static BubbleAttempt Start(string id, int level, int[] input) => new BubbleAttempt
        {
            ClientAttemptId = id ?? Guid.NewGuid().ToString(),
            Log = new BubbleAttemptLog
            {
                Difficulty = level == 0 ? "easy" : level == 1 ? "medium" : "hard",
                Input = input,
                StartedAt = DateTime.UtcNow.ToString("O")
            }
        };

        public BubbleMoveResult Move(BubbleSort model, int itemId, int target, string inputMethod, int elapsedMs)
        {
            var before = new BubbleMoveSnapshot
            {
                Items = model.CopyItems(),
                Pair = model.Pair,
                End = model.SettledFrom - 1,
                Pass = model.Pass
            };
            BubbleMoveResult result = model.Move(itemId, target);
            if (result == BubbleMoveResult.Ignored) return result;
            var entry = Add("move", elapsedMs);
            entry.ItemId = itemId;
            entry.TargetIndex = target;
            entry.InputMethod = inputMethod;
            entry.Before = before;
            return result;
        }

        public void RecordLifecycle(string kind, int elapsedMs, string reason = null, int? clientTimeScore = null)
        {
            var entry = Add(kind, elapsedMs);
            entry.Reason = reason;
            if (kind == "completed") entry.ClientTimeScore = clientTimeScore;
        }

        private BubbleAttemptEvent Add(string kind, int elapsedMs)
        {
            var entry = new BubbleAttemptEvent
            {
                EventId = Guid.NewGuid().ToString(),
                Sequence = Log.Events.Count + 1,
                Kind = kind,
                OccurredAt = DateTime.UtcNow.ToString("O"),
                ElapsedMs = elapsedMs
            };
            Log.Events.Add(entry);
            return entry;
        }
    }

    public sealed class BubbleAttemptLog
    {
        public int? TimingRulesVersion { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Guid? GuestTrialId { get; set; }
        public string SortOrder { get; set; }
        public int SchemaVersion { get; set; } = 1;
        public string EngineVersion { get; set; } = "bubble-v1";
        public string LessonId { get; set; } = "bubble";
        public string Mode { get; set; } = "play";
        public string Source { get; set; } = "map";
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Activity { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string ExerciseId { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string RecommendationId { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string AssignmentId { get; set; }
        public string Difficulty { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? TimeLimitSeconds { get; set; }
        public int[] Input { get; set; }
        public string StartedAt { get; set; }
        public List<BubbleAttemptEvent> Events { get; set; } = new List<BubbleAttemptEvent>();
    }

    public sealed class BubbleAttemptEvent
    {
        public string EventId { get; set; }
        public int Sequence { get; set; }
        public string Kind { get; set; }
        public string OccurredAt { get; set; }
        public int ElapsedMs { get; set; }
        public int? ItemId { get; set; }
        public int? TargetIndex { get; set; }
        public string InputMethod { get; set; }
        public string Reason { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? ClientTimeScore { get; set; }
        public BubbleMoveSnapshot Before { get; set; }
    }

    public sealed class BubbleMoveSnapshot
    {
        public BubbleItem[] Items { get; set; }
        public int Pair { get; set; }
        public int End { get; set; }
        public int Pass { get; set; }
    }
}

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

    [Serializable]
    public sealed class BubbleNextAction
    {
        public string attemptId;
        public string playedDifficulty;
        public bool completed;
        public int elapsedSeconds;
        public int correctMoves;
        public int incorrectMoves;
        public string kind;
        public string targetDifficulty;
        public string source;
        public BubbleReplay replay;

        public bool IsActionable => !string.IsNullOrEmpty(attemptId) && (kind is "demo" or "play" || replay?.IsPlayable == true);
        public int TargetLevel => targetDifficulty == "hard" ? 2 : targetDifficulty == "medium" ? 1 : 0;
        public bool IsDemo => kind == "demo";
        public string PlayLabel => IsDemo && TargetLevel == 0 ? "Chơi lại mức Dễ" : $"Chơi mức {DifficultyName(targetDifficulty)}";
        public string ActionLabel => IsDemo ? "Xem demo" : PlayLabel;
        public string Advice => IsDemo
            ? $"Xem lại cách chọn cặp cần đổi chỗ rồi thử mức {DifficultyName(targetDifficulty)}."
            : $"Bạn có thể thử Bubble Sort mức {DifficultyName(targetDifficulty)} tiếp theo.";

        public string Summary
        {
            get
            {
                int moves = correctMoves + incorrectMoves;
                int accuracy = moves > 0 ? (int)Math.Round(100d * correctMoves / moves) : 0;
                string level = "Bubble Sort – " + DifficultyName(playedDifficulty);
                string time = elapsedSeconds >= 60 ? $"{elapsedSeconds / 60} phút {elapsedSeconds % 60} giây" : $"{elapsedSeconds} giây";
                return completed ? $"Bạn đã vượt qua {level} trong {time}. Thao tác đúng {accuracy}%."
                    : $"Bạn chưa hoàn thành {level} trong lượt này.";
            }
        }

        public static string DifficultyName(string difficulty) => difficulty == "hard" ? "Khó" : difficulty == "medium" ? "Thường" : "Dễ";
        public static string DifficultyKey(int level) => level == 2 ? "hard" : level == 1 ? "medium" : "easy";

        public static BubbleNextAction FromGuestResult(int level, bool won, int elapsed, int correct, int incorrect) => new()
        {
            attemptId = Guid.NewGuid().ToString(),
            playedDifficulty = DifficultyKey(level),
            completed = won,
            elapsedSeconds = elapsed,
            correctMoves = correct,
            incorrectMoves = incorrect,
            kind = won ? (level == 2 ? "finished" : "play") : "demo",
            targetDifficulty = DifficultyKey(won ? Math.Min(level + 1, 2) : Math.Max(level - 1, 0)),
            source = "rules"
        };
    }

    [Serializable]
    public sealed class BubbleReplay
    {
        public string exerciseId, difficulty, recommendationId, modelVersion, modelArchitecture, policyVersion, predictionTarget, practiceFocus;
        public int version;
        public int[] input;
        public double predictedCorrectness;

        public bool IsPlayable => !string.IsNullOrWhiteSpace(exerciseId) && version > 0 &&
            difficulty is "easy" or "medium" or "hard" && input?.Length == (difficulty == "easy" ? 5 : difficulty == "medium" ? 7 : 8) &&
            Guid.TryParse(recommendationId, out var id) && id != Guid.Empty &&
            modelArchitecture == "simplekt" && policyVersion == AdaptivePractice.Policy &&
            predictionTarget == AdaptivePractice.Target && AdaptivePractice.Probability(predictedCorrectness);

        public string FocusExplanation(bool english) => practiceFocus switch
        {
            "left" => english ? "You often miss swaps on the left half of the pass."
                : "Gần đây bạn hay sai khi cặp cần đổi nằm ở nửa trái của lượt quét.",
            "right" => english ? "You often miss swaps on the right half of the pass."
                : "Gần đây bạn hay sai khi cặp cần đổi nằm ở nửa phải của lượt quét.",
            _ => null
        };

        public LessonLaunch ToLaunch(string title) => new LessonLaunch("bubble", title, LearningMode.Challenge,
            practiceExercise: new PracticeExercise
            {
                Id = exerciseId, Version = version, LessonId = "bubble", CandidateKind = "playable_exercise",
                Difficulty = difficulty, Title = title, Input = (int[])input.Clone()
            }, recommendationId: recommendationId);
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

    public sealed class MaintenanceState
    {
        public bool Enabled { get; set; }
        public string Reason { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? EstimatedEndAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    public sealed class GameSettings
    {
        public string PlatformName { get; set; } = "AlgoVenture";
        public bool Maintenance { get; set; }
        public MaintenanceState MaintenanceState { get; set; }
        public Dictionary<string, string> TopicNames { get; set; } = new();
        public Dictionary<string, bool> AchievementAvailability { get; set; } = new();
        public bool CanEarnAchievement(string id) => AchievementAvailability?.GetValueOrDefault(id) == true;
        public string TopicName(string id, string fallback) => TopicNames?.GetValueOrDefault(id) ?? fallback;
    }

    public sealed class LearnerClassroom
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string InstructorName { get; set; }
        public string ArchivedAt { get; set; }
    }

    public sealed class ClassroomAssignment
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string ClassroomId { get; set; }
        public string Description { get; set; }
        public string DueAt { get; set; }
        public bool PreciseDeadline { get; set; }
        public string[] LessonIds { get; set; }
        public string[] CompletedLessonIds { get; set; }
        public Dictionary<string, PreviewLessonConfiguration> LessonConfigs { get; set; }
        public ClassroomQuizQuestion[] Questions { get; set; }
        public string ArchivedAt { get; set; }
        public bool IsUnarchivedQuiz => Kind == "quiz" && ArchivedAt == null;

        public Dictionary<string, int[]> LinkedLevels { get; set; }
        public Dictionary<string, int[]> StartedLessonStages { get; set; }

        public bool HasStartedLesson(string lessonId) =>
            StartedLessonStages?.TryGetValue(lessonId, out var stages) == true &&
            stages != null && Array.IndexOf(stages, NextLinkedStage(lessonId)) >= 0;

        public int NextLinkedStage(string lessonId)
        {
            if (LinkedLevels?.TryGetValue(lessonId, out var levels) != true || levels == null) return 1;
            for (int stage = 1; stage <= 3; stage++)
                if (Array.IndexOf(levels, stage) == -1) return stage;
            return 1;
        }
    }

    public sealed class NextPlaySuggestion
    {
        public string LessonId { get; set; }
        public int Level { get; set; }
        public string ReasonCode { get; set; }
        public string ExerciseId { get; set; }
        public string ModelVersion { get; set; }
        public double? PredictedCorrectness { get; set; }
        public CandidateScore[] CandidateScores { get; set; }
        public BubbleReplay BubbleReplay { get; set; }

        public sealed class CandidateScore
        {
            public string ExerciseId { get; set; }
            public double PredictedCorrectness { get; set; }
        }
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

    public sealed class GameNotification
    {
        public string Title { get; set; }
        public string AttemptId { get; set; }
        public string ClassroomId { get; set; }
        public string AssignmentId { get; set; }
        public string AssignmentTitle { get; set; }
        public string LessonId { get; set; }
        public string Kind { get; set; }
        public int? Level { get; set; }
        public bool IsMap => Kind is "map_completed" or "map_timed_out";
        public bool IsCompleted => Kind is "map_completed" or "assignment_completed";
        public bool IsAvailability => Kind is "classroom_archived" or "lesson_unpublished";
        public bool IsSupported => IsAvailability
            ? Kind == "classroom_archived" ? !string.IsNullOrWhiteSpace(ClassroomId) && AssignmentId == null
                : !string.IsNullOrWhiteSpace(LessonId) && ClassroomId == null && AssignmentId == null
            : IsMap
            ? ClassroomId == null && AssignmentId == null && !string.IsNullOrWhiteSpace(LessonId) && Level is not (< 0 or > 2)
            : !string.IsNullOrWhiteSpace(ClassroomId) && !string.IsNullOrWhiteSpace(AssignmentId)
                && !string.IsNullOrWhiteSpace(AssignmentTitle)
                && (Kind == "assignment_completed" && LessonId == null || Kind == "lesson_timed_out" && !string.IsNullOrWhiteSpace(LessonId));

        public static GameNotification[] ForBell(GameNotification[] feed, BubbleNextAction displayedAdvice)
        {
            if (displayedAdvice?.IsActionable != true) return feed;
            return Array.FindAll(feed, item => !(item.IsMap && item.LessonId == "bubble"
                && string.Equals(item.AttemptId, displayedAdvice.attemptId, StringComparison.OrdinalIgnoreCase)));
        }
    }

    public sealed class ChallengeSetFeedback
    {
        public int CompletedLessons { get; set; }
        public int TotalLessons { get; set; }
        public string[] CompletedLessonIds { get; set; }
        public ChallengeLessonFeedback[] Lessons { get; set; }
    }

    public sealed class ChallengeLessonFeedback
    {
        public string LessonId { get; set; }
        public string Difficulty { get; set; }
        public int CorrectFirstResponses { get; set; }
        public int IncorrectFirstResponses { get; set; }
        public int TimedOutStages { get; set; }
        public bool NeedsReview => IncorrectFirstResponses > 0 || TimedOutStages > 0;
    }

    public enum LeaderboardPeriod { Weekly, AllTime }

    public sealed class LessonChallenge
    {
        public const int ManualTreeActionVersion = 1;

        public bool? FlexibleWithinLevel { get; set; }
        public int TreeActionVersion { get; set; }
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public int[] Supply { get; set; }
        public IssuedGraphBoard Graph { get; set; }
        public int Target { get; set; }
        public string Difficulty { get; set; }
        public int TimeLimitSeconds { get; set; }
        public int[] StageTimeLimits { get; set; }
        public TreeChallengeRound[] Rounds { get; set; }
        public MatrixChallengeBoard[] Boards { get; set; }
        public int MapStage { get; set; }
        public int PreviousValidMoves { get; set; }
        public int PreviousErrors { get; set; }
        public Guid AttemptId => Guid.Parse(ClientAttemptId);

        public static int LevelOr(LessonChallenge challenge, int fallback) => challenge == null ? fallback :
            challenge.Difficulty switch { "easy" => 0, "medium" => 1, _ => 2 };

        public static int TimeLimitOr(LessonChallenge challenge, Func<int> fallback) =>
            challenge?.TimeLimitSeconds > 0 ? challenge.TimeLimitSeconds : fallback();

        public int TimeLimitForStage(int stage) => StageTimeLimits == null ? TimeLimitSeconds : StageTimeLimits[stage];
    }

    public sealed class TreeChallengeRound
    {
        public System.Collections.Generic.Dictionary<int, int> Nodes { get; set; }
        public int[] Tasks { get; set; }
        public int[] LayoutSlots { get; set; }
        public string Order { get; set; }
    }

    public sealed class LeaderboardResult
    {
        public LeaderboardEntry[] Entries { get; set; }
        public LeaderboardEntry Player { get; set; }
    }

    public sealed class LeaderboardEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Avatar { get; set; }
        public string AvatarImage { get; set; }
        public string Color { get; set; }
        public int Rank { get; set; }
        public long Score { get; set; }
        public int Climb { get; set; }
        public bool IsPlayer { get; set; }
    }

    public sealed class SearchLessonRule
    {
        public string SortOrder { get; set; }
        public string Id { get; set; }
        public bool Published { get; set; }
        public string Name { get; set; }
        public string Difficulty { get; set; }
        public string[] Prerequisites { get; set; }
        public int? TimeLimit { get; set; }
        public int[] StarThresholds { get; set; }
        public System.Collections.Generic.Dictionary<string, int> TimeLimitsByDifficulty { get; set; }
        public bool? HintsAllowed { get; set; }
    }

    public sealed class GameServiceException : Exception
    {
        public long StatusCode { get; }

        public string Code { get; }
        public static bool IsAccountLock(string code) => code is "ACCOUNT_DEACTIVATED" or "ACCOUNT_SUSPENDED";

        public GameServiceException(string message, long statusCode = 0, string code = null) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    public sealed class BubbleChallenge
    {
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int? TimeLimitSeconds { get; set; }
        public int ElapsedSinceIssueMs { get; set; }
    }

    public sealed class SearchChallenge
    {
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public int Target { get; set; }
        public int TimeLimitSeconds { get; set; }
        public string Difficulty { get; set; }
    }

    public sealed class CollectionChallenge
    {
        public int CollectionRulesVersion { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string SortOrder { get; set; }
        public string Difficulty { get; set; } = "hard";
        public int TimeLimitSeconds { get; set; } = 300;
    }

    public sealed class TreeWorkChallenge
    {
        public string ClientAttemptId { get; set; }
        public TreeWorkRound[] Rounds { get; set; }
        public int TimeLimitSeconds { get; set; }
        public int[] StageTimeLimits { get; set; }
    }

    public sealed class TreeWorkRound
    {
        public Dictionary<int, int> Nodes { get; set; }
        public int[] Tasks { get; set; }
        public int[] LayoutSlots { get; set; }
    }

    public sealed class SortChallenge
    {
        public string SortOrder { get; set; }
        public string ClientAttemptId { get; set; }
        public int[] Input { get; set; }
        public string Difficulty { get; set; }
        public int TimeLimitSeconds { get; set; }
    }

    public sealed class GameplayAction
    {
        public string Action { get; set; }
        public int Index { get; set; }
        public int? Target { get; set; }
    }

    public sealed class PracticeExercise
    {
        public string CandidateKind { get; set; }
        public int Stage { get; set; }
        public Newtonsoft.Json.Linq.JToken InputSnapshot { get; set; }
        public GameplayAction[] AcceptedActions { get; set; }
        public string InputProvenance { get; set; }
        public bool InputVerified { get; set; }
        public string Id { get; set; }
        public int Version { get; set; }
        public string LessonId { get; set; }
        public string KcId { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Difficulty { get; set; }
        public int[] Input { get; set; }
        public string QuestionId { get; set; }
    }

    public sealed class PracticeRecommendation
    {
        public string LessonId { get; set; }
        public string CandidateKind { get; set; }
        public string EncodingVersion { get; set; }
        public bool TestOnly { get; set; }
        public string Id { get; set; }
        public string Status { get; set; }
        public string ExerciseId { get; set; }
        public double? PredictedCorrectness { get; set; }
        public string ModelVersion { get; set; }
        public string ModelArchitecture { get; set; }
        public bool Experimental { get; set; }
        public bool QualityValidated { get; set; }
        public string DeploymentPurpose { get; set; }
        public string PolicyVersion { get; set; }
        public string ReasonCode { get; set; }
        public string PredictionTarget { get; set; }
        public int? HistoryUsed { get; set; }
        public int? HistorySkipped { get; set; }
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
        public string DifficultyRecommendationId { get; set; }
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

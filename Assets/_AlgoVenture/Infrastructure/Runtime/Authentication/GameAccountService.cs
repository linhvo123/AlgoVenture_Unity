using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Accounts;
using AlgoVenture.Infrastructure.Challenges;
using AlgoVenture.Infrastructure.Classrooms;
using AlgoVenture.Infrastructure.Configuration;
using AlgoVenture.Infrastructure.Http;
using AlgoVenture.Infrastructure.Persistence;
using AlgoVenture.Infrastructure.Practice;
using AlgoVenture.Infrastructure.ProgressSync;
using UnityEngine;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGame, IClassroomRecovery, IClassroomHistory, IClassroomQuizDrafts, IClassroomQuizSessions, IClassroomNoticeReader, IInstructorPreview, IBubbleDifficultyChallenges,
        IChallengeFeedbackAccount, IGuestBubbleTransfers, IPendingBubbleChallenge, IPendingLessonChallenge, INextPlayAccount
    {
        private readonly string _serverKey, _saveRoot;
        internal ServerClock Clock { get; } = new ServerClock();
        internal AccountSession Sessions { get; }
        private readonly IGameApi _api;
        private readonly PendingAttemptStore _pending;
        internal WinRecovery Wins { get; }
        internal AttemptScope Scope => new(Sessions.Current, _directory, RegisteredGuestTrialId);

        internal ProgressSyncCoordinator Sync { get; }
        internal AttemptUploadRetry Uploads { get; }
        private readonly ClassroomDevice _classroomDevice;
        private readonly ClassroomDraftStore _drafts;
        private readonly ClassroomService _classrooms;
        private readonly ClassroomQuizService _quizzes;
        private readonly InstructorPreviewService _preview;
        private readonly ChallengeRequestStore _challengeRequests;
        private readonly ChallengeApi _challenges;
        private readonly PracticeApi _practice;
        private readonly AuthenticationApi _authentication;
        internal VerificationApi Verification { get; }
        private readonly ProfileService _profiles;
        private readonly LeaderboardService _leaderboard;
        private readonly GameConfigurationService _configuration;
        private readonly LinkedList<CancellationToken> _stateRequests = new();
        private readonly AttemptResults _results;
        internal MapWinResolver MapWins { get; }
        private ProgressService _progress;
        private string _directory;

        public bool IsSignedIn => Sessions.Current != null;
        public Guid? RegisteredGuestTrialId { get; private set; }
        public string AccountId => Sessions.Current?.UserId;
        public bool CanJoinClassrooms => Sessions.Current?.Role == "LEARNER";
        public bool CanPreviewAssignments => _preview.CanPreviewAssignments;

        public bool LeaderboardEnabled { get; private set; } = true;
        public GameSettings Settings => _configuration.Settings;
        public bool FeatureEnabled(string id) => _configuration.FeatureEnabled(id);
        public string SyncStatus { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public event Action SyncChanged;
        public event Action ProfileChanged;
        public event Action<string> SessionInvalidated;

        public GameAccountService(string apiBase, string saveRoot)
        {
            var baseUrl = apiBase?.Trim().TrimEnd('/');
            _saveRoot = saveRoot;
            _pending = new PendingAttemptStore(saveRoot, SetStatus);
            using var hash = SHA256.Create();
            _serverKey = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(baseUrl ?? ""))).Replace("-", "");
            Sessions = new AccountSession(Clock, message =>
            {
                SetStatus(message);
                SessionInvalidated?.Invoke(message);
            });
            Wins = new WinRecovery(_pending, Sessions, SetStatus);
            _configuration = new GameConfigurationService(Path.Combine(_saveRoot, "configuration", _serverKey),
                NotifySyncChanged, () => NotificationRevision++);
            _classroomDevice = new ClassroomDevice(_saveRoot, _serverKey);
            _drafts = new ClassroomDraftStore(() => _directory, _classroomDevice, _pending);
            _api = new GameApiClient(new UnityWebRequestTransport(baseUrl, _classroomDevice), Clock, Sessions, _configuration);
            var uploader = new AttemptUploader(_api, Sessions, Wins,
                ApplyMapAcknowledgement, SubmitCompletionAsync, LoadBubbleNextActionAsync);
            Uploads = new AttemptUploadRetry(Sessions, _configuration, _pending, uploader);
            Sync = new ProgressSyncCoordinator(Sessions, _pending, Wins, Uploads,
                session => UpdateStateAsync(session, "GET", "/me/state"), SetStatus, NotifySyncChanged);
            _results = new AttemptResults(_pending, Sync, _api, NotifySyncChanged);
            _results.AchievementEarned += id => AchievementEarned?.Invoke(id);
            MapWins = new MapWinResolver(Sessions, _pending, Sync, _results);
            _authentication = new AuthenticationApi(_api, Clock);
            _challengeRequests = new ChallengeRequestStore(() => _directory, _classroomDevice);
            _challenges = new ChallengeApi(_api, Sessions, _challengeRequests);
            _practice = new PracticeApi(_api, Sessions, () => SyncAsync(), HasPendingPracticeEvidence);
            Verification = new VerificationApi(_api, Clock, Sessions);
            _profiles = new ProfileService(Sessions, () => Profile, (session, body, cancellation) =>
                UpdateStateAsync(session, "PUT", "/me/profile", body, cancellation));
            _leaderboard = new LeaderboardService(_api, Sessions);
            var learner = new LearnerApi(_api, Sessions);
            void RequestRefresh() => _ = SyncAsync(refresh: true);
            _classrooms = new ClassroomService(learner, RequestRefresh);
            _quizzes = new ClassroomQuizService(learner, RequestRefresh, _classroomDevice, Clock);
            _preview = new InstructorPreviewService(_api, Sessions);
        }

        public Task<AuthSession> LoginAsync(string identifier, string password, CancellationToken cancellation) =>
            _authentication.LoginAsync(identifier, password, cancellation);

        public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) =>
            _authentication.RegisterAsync(name, email, password, cancellation);

        public Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
            GuestBubbleTrial trial, CancellationToken cancellation) =>
            _authentication.RegisterWithGuestTrialAsync(name, email, password, trial, cancellation);

        public async Task<ProgressService> OpenAsync(AuthSession session, CancellationToken cancellation)
        {
            if (!AuthenticationApi.TryNormalizeUserId(session.UserId, out string userId))
                throw new GameServiceException("Mã tài khoản không hợp lệ.");
            // Sample before the snapshot so a concurrent edit is detected by the next check.
            var versions = await OpeningVersionsAsync(session, cancellation);
            var state = await _api.SendAsync<GameState>("GET", "/me/state", session, null, cancellation);
            string directory = AccountDirectory(_saveRoot, _serverKey, userId);
            var progress = new ProgressService(new JsonProgressStore(Path.Combine(directory, "progress.v1.json"), recoverAccount: true));
            ApplyState(progress, state);
            var recent = await _results.LoadRecentResultAsync(session, directory, cancellation);
            cancellation.ThrowIfCancellationRequested();
            _classroomDevice.Bind(null);
            _challengeRequests.Clear();
            _directory = directory;
            _progress = progress;
            Sync.Reset();
            RegisteredGuestTrialId = state.GuestBubbleTrialId;
            Sessions.Replace(session);
            OpenRevisions(versions, state.LessonRules != null);
            _results.Reset(state.Achievements, recent);
            SetLeaderboardEnabled(state.LeaderboardEnabled ?? true);
            SetProfile(state.Profile);
            SetStatus(null);
            return progress;
        }

        public async Task CloseAsync()
        {
            var session = Sessions.Current;
            Sessions.Replace(null);
            OpenRevisions(null, false);
            Sync.Reset();
            RegisteredGuestTrialId = null;
            _results.Reset();
            _classroomDevice.Bind(null);
            _challengeRequests.Clear();
            _directory = null;
            _progress = null;
            SetLeaderboardEnabled(true);
            SetProfile(null);
            SetStatus(null);
            if (session == null) return;
            try { await _api.SendAsync<object>("POST", "/auth/logout", session); }
            catch (GameServiceException) { } // Phiên cục bộ đã được xóa.
        }

        public bool HasPendingBubbleChallenge(string assignmentId) =>
            _challengeRequests.HasPendingBubbleChallenge(assignmentId);

        public bool HasPendingLessonChallenge(string assignmentId, string lessonId, int stage = 1) =>
            _challengeRequests.HasPendingLessonChallenge(assignmentId, lessonId, stage);

        public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) =>
            _challenges.IssueBubbleChallengeAsync(cancellation, assignmentId);

        public Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false) =>
            _challenges.IssueMapBubbleChallengeAsync(level, cancellation, adaptiveWarmup);

        public Task<Guid> IssueLinkedRouteChallengeAsync(string lessonId, int stage, string assignmentId, CancellationToken cancellation) =>
            _challenges.IssueLinkedRouteChallengeAsync(lessonId, stage, assignmentId, cancellation);

        public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) =>
            _challenges.IssueSearchChallengeAsync(kind, assignmentId, cancellation);

        public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId,
            CancellationToken cancellation) =>
            _challenges.IssueCollectionChallengeAsync(operation, assignmentId, cancellation);

        public Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            _challenges.IssueSortChallengeAsync(lesson, assignmentId, cancellation);

        public Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId,
            CancellationToken cancellation) =>
            _challenges.IssueTreeWorkChallengeAsync(lesson, assignmentId, cancellation);

        public Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) =>
            _challenges.IssueTreeTraversalChallengeAsync(lesson, assignmentId, cancellation);

        public Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation) =>
            _challenges.IssueGraphChallengeAsync(lesson, level, assignmentId, cancellation);

        public async Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true)
        {
            await _challenges.CheckAssignmentLessonAccessAsync(launch, cancellation, starting);
            if (starting) _classroomDevice.Bind(launch);
        }

        public Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble") =>
            _practice.LoadPracticeExercisesAsync(assignmentId, cancellation, lessonId);

        public Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId,
            CancellationToken cancellation, string lessonId = "bubble") =>
            _practice.RecommendPracticeAsync(clientRequestId, assignmentId, cancellation, lessonId);

        public Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation) =>
            _practice.LoadNextPlayAsync(cancellation);

        public Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation) =>
            _profiles.UpdateProfileAsync(name, avatarImage, cancellation);

        public Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation) =>
            _leaderboard.LoadLeaderboardAsync(period, cancellation);

        internal bool HasPendingPracticeEvidence() => _pending.HasPendingPracticeEvidence(Scope);

        public void Queue(BubbleAttempt attempt)
        {
            if (!Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty)
                throw new ArgumentException("Invalid attempt ID.", nameof(attempt));
            if (!IsSignedIn || attempt.OwnerUserId != null && attempt.OwnerUserId != Sessions.Current.UserId)
                throw new GameServiceException("The Bubble log belongs to a different account.");
            _pending.SaveBubbleSnapshot(id.ToString("D") + ".pending.json", _directory, attempt);
            if (attempt.Log.AssignmentId != null && attempt.Log.Events.Count > 0)
                _challengeRequests.Finish(id, attempt.Log.Events[^1].Kind);
        }

        public void SaveGuestBubbleAttempt(BubbleAttempt attempt)
        {
            if (IsSignedIn || attempt?.OwnerUserId != null || attempt?.Log?.GuestTrialId is not Guid trialId ||
                trialId == Guid.Empty || !Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty)
                throw new ArgumentException("Invalid guest Bubble attempt.", nameof(attempt));
            _pending.SaveBubbleSnapshot(id.ToString("D") + GuestBubbleSuffix, GuestDirectory(_saveRoot, trialId), attempt);
        }

        public void QueueGameplayAttempt(GameplayAttempt attempt)
        {
            Wins.QueueGameplayAttempt(Scope, attempt);
            if (attempt.Log.AssignmentId != null && attempt.Log.Events.Count > 0)
                _challengeRequests.Finish(Guid.Parse(attempt.ClientAttemptId), attempt.Log.Events[^1].Kind);
        }

        public BubbleAttempt RestoreBubble(Guid id) => _challengeRequests.ReadAttempt(id, bubble: true) is string payload
            ? AttemptJournal.ReadBubbleAttempt(payload) : null;

        public GameplayAttempt RestoreGameplay(Guid id) => _challengeRequests.ReadAttempt(id, bubble: false) is string payload
            ? AttemptJournal.ReadGameplayAttempt(payload) : null;

        public void QueueCompletion(Guid attemptId, string lessonId, string assignmentId = null, int stage = 1,
            GameplayAction[] actions = null)
            => Wins.QueueCompletionFile(Scope, attemptId, lessonId, assignmentId, stage, actions, mapCourse: false);

        public Task SyncAsync(bool refresh = false) => Sync.SyncAsync(Scope, refresh);

        public void RestoreConfiguration(ProgressService progress) => _configuration.RestoreConfiguration(progress);

        public Task RefreshSettingsAsync(CancellationToken cancellation) =>
            _configuration.RefreshSettingsAsync(_api, cancellation);

        public Task RefreshConfigurationAsync(CancellationToken cancellation) =>
            _configuration.RefreshConfigurationAsync(_api, cancellation);

        public Task RefreshFeaturesAsync(CancellationToken cancellation) =>
            _configuration.RefreshFeaturesAsync(_api, cancellation);

        // UnityWebRequest chạy trên luồng chính. Xử lý các yêu cầu đang chờ theo thứ tự đến.
        private async Awaitable WaitForStateTurnAsync(CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            var turn = _stateRequests.AddLast(cancellation);
            try
            {
                while (_stateRequests.First != turn)
                    await Awaitable.NextFrameAsync(cancellation);
                cancellation.ThrowIfCancellationRequested();
            }
            catch
            {
                _stateRequests.Remove(turn);
                throw;
            }
        }

        public async Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation)
        {
            var session = Sessions.Current;
            await WaitForStateTurnAsync(cancellation);
            try
            {
                Sessions.CheckCurrent(session);
                var rules = await _api.SendAsync<LessonRule[]>("GET", "/lesson-rules", session, null, cancellation);
                Sessions.CheckCurrent(session);
                progress.ApplyLessonRules(rules);
                _configuration.CacheRules(rules);
            }
            finally { _stateRequests.RemoveFirst(); }
        }

        public Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation) =>
            _preview.LoadPreviewClassesAsync(cancellation);

        public Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string classId, CancellationToken cancellation) =>
            _preview.LoadPreviewAssignmentsAsync(classId, cancellation);

        public Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation) =>
            _preview.LoadAssignmentPreviewAsync(assignmentId, cancellation);

        public Task<AssignmentPreview> LoadStagePreviewAsync(string assignmentId, string lessonId, int stage,
            CancellationToken cancellation) => _preview.LoadStagePreviewAsync(assignmentId, lessonId, stage, cancellation);

        public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) =>
            _classrooms.LoadClassroomsAsync(cancellation);

        public Task<DepartedClass[]> LoadClassHistoryAsync(CancellationToken cancellation) =>
            _classrooms.LoadClassHistoryAsync(cancellation);

        public Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation) =>
            _classrooms.JoinClassroomAsync(code, cancellation);

        public Task LeaveClassroomAsync(ClassroomLeaveConfirmation confirmation, CancellationToken cancellation) =>
            _classrooms.LeaveClassroomAsync(confirmation, cancellation);

        public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) =>
            _classrooms.LoadClassroomAssignmentsAsync(classroomId, cancellation);

        public async Task MarkNoticeReadAsync(string id, CancellationToken cancellation)
        {
            await _classrooms.MarkNoticeReadAsync(id, cancellation);
            NotificationRevision++;
        }

        public Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation) =>
            _classrooms.LoadGameNotificationsAsync(cancellation);

        public Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation) =>
            _classrooms.LoadChallengeFeedbackAsync(assignmentId, cancellation);

        public Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation) =>
            _classrooms.RecommendChallengeReplayAsync(assignmentId, cancellation);

        public Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId, CancellationToken cancellation) =>
            _quizzes.LoadClassroomQuizAttemptsAsync(quizId, cancellation);

        public Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
            CancellationToken cancellation) =>
            _quizzes.LoadClassroomQuizAsync(classroomId, quizId, cancellation);

        public bool KeepQuizDraft(ClassroomQuizAttempt attempt, long acknowledgedRevision) =>
            _drafts.Save(attempt, acknowledgedRevision);

        public ClassroomQuizAttempt RestoreQuizDraft(ClassroomAssignment quiz, ClassroomQuizSession session, out bool needsReview) =>
            _drafts.Restore(quiz, session, out needsReview);

        public void AcknowledgeQuizDraft(Guid id, long revision) => _drafts.Acknowledge(id, revision);

        public Task<ClassroomQuizSession> StartClassroomQuizAsync(string quizId, CancellationToken cancellation) =>
            _quizzes.StartAsync(quizId, cancellation);

        public Task<ClassroomQuizSession> SaveClassroomQuizDraftAsync(string quizId, ClassroomQuizSubmission draft,
            CancellationToken cancellation) => _quizzes.SaveDraftAsync(quizId, draft, cancellation);

        public Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
            CancellationToken cancellation) =>
            _quizzes.SubmitClassroomQuizAsync(quizId, submission, cancellation);

        private async Task SubmitCompletionAsync(AuthSession session, Guid id, PendingCompletion completion)
        {
            var state = await UpdateStateAsync(session, "POST", "/me/completions", new PendingCompletion
            {
                ClientAttemptId = completion.ClientAttemptId, LessonId = completion.LessonId, Stage = completion.Stage,
                AssignmentId = completion.AssignmentId, Actions = completion.Actions
            });
            if (!ReferenceEquals(Sessions.Current, session)) return;
            _results.RememberResult(id, completion, state, _directory, _progress);
        }

        private async Task LoadBubbleNextActionAsync(AuthSession session, string bubbleId)
        {
            // Các mục cũ trong hàng đợi gửi vẫn có thể tải lên backend cũ.
            await WaitForStateTurnAsync();
            try
            {
                if (!ReferenceEquals(Sessions.Current, session)) return;
                var next = await _api.SendAsync<BubbleNextAction>("POST", "/me/bubble-next-actions/" + bubbleId, session);
                if (ReferenceEquals(Sessions.Current, session)) _progress.SetBubbleNextAction(next);
            }
            catch (GameServiceException error) when (error.StatusCode == 404) { }
            finally { _stateRequests.RemoveFirst(); }
        }

        private void NotifySyncChanged() => SyncChanged?.Invoke();

        private void SetStatus(string status)
        {
            if (SyncStatus == status) return;
            SyncStatus = status;
            NotifySyncChanged();
        }

        private void SetLeaderboardEnabled(bool enabled)
        {
            if (LeaderboardEnabled == enabled) return;
            LeaderboardEnabled = enabled;
            NotifySyncChanged();
        }

        private void ApplyState(ProgressService progress, GameState state)
        {
            if (state.Completed == null || state.Profile == null || string.IsNullOrWhiteSpace(state.Profile.Name))
                throw new GameServiceException("Máy chủ trả về hồ sơ không hợp lệ.");
            int[] construction = null, traversal = null, linkedSearch = null, linkedInsertion = null, linkedDeletion = null, linkedReversal = null;
            state.LinkedLevels?.TryGetValue("linked-list", out construction);
            state.LinkedLevels?.TryGetValue(LinkedTraversal.LessonId, out traversal);
            state.LinkedLevels?.TryGetValue(LinkedTraversal.SearchLessonId, out linkedSearch);
            state.LinkedLevels?.TryGetValue(LinkedInsertion.LessonId, out linkedInsertion);
            state.LinkedLevels?.TryGetValue(LinkedInsertion.DeletionLessonId, out linkedDeletion);
            state.LinkedLevels?.TryGetValue(LinkedReversal.LessonId, out linkedReversal);
            progress.ApplyServerCompletions(state.Completed.Where(pair => pair.Value).Select(pair => pair.Key),
                construction ?? Array.Empty<int>(), traversal ?? Array.Empty<int>(), linkedSearch ?? Array.Empty<int>(),
                linkedInsertion ?? Array.Empty<int>(), linkedDeletion ?? Array.Empty<int>(), linkedReversal ?? Array.Empty<int>(),
                state.BubbleDifficulties);
            progress.ApplyServerCourseStages(state.MapCourseStages);
            state.ApplyMapProgress(progress);
            progress.ApplyServerMixedLevels(state.MixedDifficulties);
            if (state.BubbleDifficulties != null)
            {
                progress.SetBubbleNextAction(state.BubbleNextAction);
                if (state.SelectionStarted) progress.MarkSelectionStarted();
            }
            progress.ApplyLessonRules(state.LessonRules);
            if (state.LessonRules != null) _configuration.CacheRules(state.LessonRules);
        }

        private async Task<GameState> UpdateStateAsync(AuthSession session, string method, string path, object body = null,
            CancellationToken cancellation = default)
        {
            // Áp dụng thay đổi hồ sơ và phản hồi tiến độ theo thứ tự yêu cầu.
            await WaitForStateTurnAsync(cancellation);
            try
            {
                Sessions.CheckCurrent(session);
                var state = await _api.SendAsync<GameState>(method, path, session, body, cancellation);
                Sessions.CheckCurrent(session);
                ApplyState(_progress, state);
                if (state.LeaderboardEnabled.HasValue) SetLeaderboardEnabled(state.LeaderboardEnabled.Value);
                var awards = state.Achievements == null ? null : AchievementCatalog.FromServer(state.Achievements);
                bool awardsChanged = _results.UpdateAchievements(awards);
                SetProfile(state.Profile);
                if (awards != null) _results.AnnounceAchievements(awards);
                else if (state.NewAchievements != null) _results.AnnounceAchievements(AchievementCatalog.FromServer(state.NewAchievements));
                if (awardsChanged) NotifySyncChanged();
                return state;
            }
            finally { _stateRequests.RemoveFirst(); }
        }

        private void SetProfile(ProfileResponse response)
        {
            var next = response == null ? null : new PlayerProfile(
                response.Name, response.Avatar, response.AvatarImage, response.PracticeDays);
            if (next != null && Profile != null && next.Name == Profile.Name && next.Avatar == Profile.Avatar &&
                next.AvatarImage == Profile.AvatarImage && next.PracticeDays.SequenceEqual(Profile.PracticeDays)) return;
            Profile = next;
            ProfileChanged?.Invoke();
        }

        private void ApplyMapAcknowledgement(Guid attempt, LogAcknowledgement ack)
        {
            ack.ApplyMapProgress(_progress);
            ack.ApplyUnlock(_progress, attempt);
        }
    }
}

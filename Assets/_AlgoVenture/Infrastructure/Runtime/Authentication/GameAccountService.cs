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
using Newtonsoft.Json;
using UnityEngine;
using static AlgoVenture.Infrastructure.Http.GameJson;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGame, IInstructorPreview, IBubbleDifficultyChallenges,
        IChallengeFeedbackAccount, IGuestBubbleTransfers, IPendingBubbleChallenge, IPendingLessonChallenge, INextPlayAccount
    {
        private const string GuestBubbleSuffix = ".guest-bubble.pending.json";

        private readonly string _serverKey, _saveRoot;
        internal ServerClock Clock { get; } = new ServerClock();
        internal AccountSession Sessions { get; }
        private readonly IGameApi _api;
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
        private readonly HashSet<Guid> _acceptedAssignmentAttempts = new();
        private AuthSession _syncSession;
        private ProgressService _progress;
        private string _directory;
        private Task _sync;
        private long _pendingVersion;
        private bool _refreshRequested;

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
            using var hash = SHA256.Create();
            _serverKey = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(baseUrl ?? ""))).Replace("-", "");
            Sessions = new AccountSession(Clock, message =>
            {
                SetStatus(message);
                SessionInvalidated?.Invoke(message);
            });
            _configuration = new GameConfigurationService(Path.Combine(_saveRoot, "configuration", _serverKey),
                () => SyncChanged?.Invoke(), () => NotificationRevision++);
            _api = new GameApiClient(new UnityWebRequestTransport(baseUrl), Clock, Sessions, _configuration);
            _authentication = new AuthenticationApi(_api, Clock);
            _challengeRequests = new ChallengeRequestStore(() => _directory);
            _challenges = new ChallengeApi(_api, Sessions, _challengeRequests);
            _practice = new PracticeApi(_api, Sessions, () => SyncAsync(), HasPendingPracticeEvidence);
            Verification = new VerificationApi(_api, Clock, Sessions);
            _profiles = new ProfileService(Sessions, () => Profile, (session, body, cancellation) =>
                UpdateStateAsync(session, "PUT", "/me/profile", body, cancellation));
            _leaderboard = new LeaderboardService(_api, Sessions);
            var learner = new LearnerApi(_api, Sessions);
            void RequestRefresh() => _ = SyncAsync(refresh: true);
            _classrooms = new ClassroomService(learner, RequestRefresh);
            _quizzes = new ClassroomQuizService(learner, RequestRefresh);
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
            string directory = Path.Combine(_saveRoot, "accounts", _serverKey, userId);
            var progress = new ProgressService(new JsonProgressStore(Path.Combine(directory, "progress.v1.json"), recoverAccount: true));
            ApplyState(progress, state);
            var recent = await LoadRecentResultAsync(session, directory, cancellation);
            cancellation.ThrowIfCancellationRequested();
            _directory = directory;
            _progress = progress;
            _prioritizedMapWins.Clear();
            RegisteredGuestTrialId = state.GuestBubbleTrialId;
            Sessions.Replace(session);
            OpenRevisions(versions, state.LessonRules != null);
            _acceptedAssignmentAttempts.Clear();
            ResetResults(state.Achievements);
            if (recent != null && Guid.TryParse(recent.ClientAttemptId, out var resultId))
                _attemptResults[resultId] = RecentResult = recent;
            _refreshRequested = false;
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
            _prioritizedMapWins.Clear();
            RegisteredGuestTrialId = null;
            ResetResults();
            _acceptedAssignmentAttempts.Clear();
            _directory = null;
            _progress = null;
            SetLeaderboardEnabled(true);
            SetProfile(null);
            SetStatus(null);
            if (session == null) return;
            try { await _api.SendAsync<object>("POST", "/auth/logout", session); }
            catch (GameServiceException) { } // Phiên cục bộ đã được xóa.
        }

        // Older servers do not yet send a code for this reversible conflict.
        private static bool ClassroomLocked(GameServiceException error) => error.StatusCode == 409 &&
            (error.Code == "CLASSROOM_LOCKED" || string.IsNullOrEmpty(error.Code) && error.Message == "Lớp học đã lưu trữ.");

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

        public Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true) =>
            _challenges.CheckAssignmentLessonAccessAsync(launch, cancellation, starting);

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

        private const string SaveFailed = "Chưa lưu được tiến độ trên thiết bị. Game đang thử lại. Hãy kiểm tra dung lượng trống.";
        private readonly Dictionary<string, byte[]> _deferredWrites = new();
        private long _requestedVersion;

        private const string LegacyAdviceSuffix = ".level-advice.pending.json";
        private const string WinSuffix = ".gameplay.win";

        private static IEnumerable<string> UnpublishedWins(string directory) =>
            Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*" + WinSuffix) : Array.Empty<string>();

        private bool HasPendingPracticeEvidence() =>
            UnpublishedWins(_directory).Any() || SessionPendingFiles(_directory).Concat(DeferredPaths(_directory))
                .Any(path => !path.EndsWith(LegacyAdviceSuffix, StringComparison.Ordinal));

        public void Queue(BubbleAttempt attempt)
        {
            if (!Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty)
                throw new ArgumentException("Invalid attempt ID.", nameof(attempt));
            if (!IsSignedIn || attempt.OwnerUserId != null && attempt.OwnerUserId != Sessions.Current.UserId)
                throw new GameServiceException("The Bubble log belongs to a different account.");
            SaveBubbleSnapshot(id.ToString("D") + ".pending.json", _directory, attempt);
        }

        public void SaveGuestBubbleAttempt(BubbleAttempt attempt)
        {
            if (IsSignedIn || attempt?.OwnerUserId != null || attempt?.Log?.GuestTrialId is not Guid trialId ||
                trialId == Guid.Empty || !Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty)
                throw new ArgumentException("Invalid guest Bubble attempt.", nameof(attempt));
            SaveBubbleSnapshot(id.ToString("D") + GuestBubbleSuffix, GuestDirectory(trialId), attempt);
        }

        private void SaveBubbleSnapshot(string filename, string directory, BubbleAttempt attempt)
        {
            var events = attempt.Log?.Events ?? throw new ArgumentException("Missing Bubble log.", nameof(attempt));
            var last = events.LastOrDefault();
            WriteLog(filename, directory, attempt, last?.EventId,
                events.Count >= 2 && last?.Kind == "move" && last.Sequence == events.Count ? events[^2]?.EventId : null, last);
        }

        private string GuestDirectory(Guid trialId) => Path.Combine(_saveRoot, "guest-bubble", trialId.ToString("D"));

        private static IEnumerable<string> PendingFiles(string directory) =>
            Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.pending.json") : Array.Empty<string>();

        private IEnumerable<string> SessionPendingFiles(string accountDirectory)
        {
            var files = PendingFiles(accountDirectory);
            return RegisteredGuestTrialId is Guid trialId
                ? files.Concat(PendingFiles(GuestDirectory(trialId)).Where(file => file.EndsWith(GuestBubbleSuffix, StringComparison.Ordinal)))
                : files;
        }

        // Một lượt đang chơi. Nếu luân phiên nhiều lượt, lượt kế tiếp sẽ ghi lại bản đầy đủ.
        private (string Path, string EventId, long Length) _gameplayTail;
        private const char RecordSeparator = '\u001e';
        private const string EntryBoundary = "\n,";
        private const string ArrayEnd = "]}}";
        private const string JournalEnd = "\n" + ArrayEnd;

        public void QueueGameplayAttempt(GameplayAttempt attempt)
        {
            if (!IsSignedIn || attempt?.OwnerUserId != Sessions.Current.UserId)
                throw new GameServiceException("The gameplay log belongs to a different account.");
            if (!Guid.TryParse(attempt.ClientAttemptId, out var id) || id == Guid.Empty || attempt.Log?.Events == null)
                throw new ArgumentException("Invalid gameplay attempt.", nameof(attempt));
            var events = attempt.Log.Events;
            var last = events.LastOrDefault();
            if (attempt.Completion != null)
            {
                _gameplayTail = default;
                ValidateTerminal(id, attempt);
                WriteSnapshot(id + WinSuffix, attempt);
                return;
            }
            WriteLog(id.ToString("D") + ".gameplay.pending.json", _directory, attempt, last?.EventId,
                events.Count >= 2 && last?.Kind == "action" && last.Sequence == events.Count ? events[^2]?.EventId : null, last);
        }

        private void WriteLog(string filename, string directory, object attempt, string eventId, string previousId, object entry)
        {
            string path = Path.Combine(directory, filename);
            var tail = _gameplayTail;
            _gameplayTail = default;
            if (tail.Path == path && !string.IsNullOrEmpty(previousId) && previousId == tail.EventId && File.Exists(path))
            {
                try
                {
                    // Both Log and Events serialize last. Replace only the three closing bytes.
                    // Older clients can deserialize every committed checkpoint as ordinary JSON.
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    if (stream.Length == tail.Length && stream.Length >= ArrayEnd.Length &&
                        stream.Seek(-ArrayEnd.Length, SeekOrigin.End) >= 0 &&
                        stream.ReadByte() == ']' && stream.ReadByte() == '}' && stream.ReadByte() == '}')
                    {
                        var bytes = Encoding.UTF8.GetBytes(EntryBoundary + JsonConvert.SerializeObject(entry, Formatting.None, Json) + JournalEnd);
                        stream.Seek(-ArrayEnd.Length, SeekOrigin.End);
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(true);
                        _gameplayTail = (path, eventId, stream.Length);
                        _pendingVersion++;
                        return;
                    }
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // Ghi lại toàn bộ qua cơ chế thay thế nguyên tử hoặc giữ bản mới nhất trong RAM.
                }
            }
            int length = WriteSnapshot(filename, attempt, directory);
            _gameplayTail = (path, eventId, length);
        }

        // Do not change the original string used by FinishUpload to reject stale acknowledgements.
        // A partial write can replace just the first closing byte or stop anywhere after the comma.
        private static string RecoverLog(string payload)
        {
            if (payload.EndsWith(JournalEnd, StringComparison.Ordinal)) return payload;
            if (payload.EndsWith("\n}}", StringComparison.Ordinal))
                return payload.Substring(0, payload.Length - ArrayEnd.Length) + ArrayEnd;
            int boundary = payload.LastIndexOf(EntryBoundary, StringComparison.Ordinal);
            return boundary < 0 ? payload : payload.Substring(0, boundary) + ArrayEnd;
        }

        private static BubbleAttempt ReadBubbleAttempt(string payload) =>
            JsonConvert.DeserializeObject<BubbleAttempt>(RecoverLog(payload), Json);

        private static GameplayAttempt ReadGameplayAttempt(string payload)
        {
            // Retain support for existing record-separated journals.
            int start = payload.IndexOf(RecordSeparator);
            if (start < 0) return JsonConvert.DeserializeObject<GameplayAttempt>(RecoverLog(payload), Json);
            var attempt = JsonConvert.DeserializeObject<GameplayAttempt>(payload.Substring(0, start), Json);
            var events = attempt?.Log?.Events ?? throw new JsonSerializationException("Missing gameplay snapshot.");
            while (start < payload.Length)
            {
                if (payload[start] != RecordSeparator) throw new JsonSerializationException("Invalid gameplay record.");
                int end = payload.IndexOf('\n', start + 1);
                if (end < 0) break; // Mất điện giữa lần ghi cuối. Giữ tất cả sự kiện trước đó.
                var entry = JsonConvert.DeserializeObject<GameplayAttemptEvent>(payload.Substring(start + 1, end - start - 1), Json);
                if (entry?.Kind != "action" || entry.Sequence != events.Count + 1 || string.IsNullOrEmpty(entry.EventId))
                    throw new JsonSerializationException("Invalid gameplay event sequence.");
                events.Add(entry);
                start = end + 1;
            }
            return attempt;
        }

        private int WriteSnapshot(string filename, object attempt, string directory = null)
        {
            string path = Path.Combine(directory ?? _directory, filename);
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(attempt, Json));
            _pendingVersion++;
            try
            {
                PersistSnapshot(path, bytes);
                if (path.EndsWith(WinSuffix, StringComparison.Ordinal))
                    PublishWin(path, (GameplayAttempt)attempt, bytes);
                return bytes.Length;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                // Chỉ giữ bản mới nhất của từng tệp, kể cả khi màn chơi đã bị đóng.
                _deferredWrites[path] = bytes;
                SetStatus(SaveFailed);
                throw;
            }
        }

        private void PersistSnapshot(string path, byte[] bytes)
        {
            // A small claim can fit on disk even if its larger final log did not.
            // Keep both in the retry queue until the terminal evidence is durable.
            if (_deferredWrites.Count > 0 && path.EndsWith(".completion.pending.json", StringComparison.Ordinal) &&
                (_deferredWrites.ContainsKey(Path.Combine(Path.GetDirectoryName(path), PendingAttemptId(path) + ".gameplay.pending.json")) ||
                 _deferredWrites.ContainsKey(Path.Combine(Path.GetDirectoryName(path), PendingAttemptId(path) + WinSuffix))))
                throw new IOException("Terminal gameplay log is not saved yet.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            try
            {
                // Thay thế nguyên tử để không làm hỏng bản chụp trước khi ứng dụng bị gián đoạn.
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                _deferredWrites.Remove(path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private IEnumerable<string> DeferredPaths(string directory)
        {
            if (_deferredWrites.Count == 0) return Array.Empty<string>();
            string account = Path.GetFullPath(directory);
            var guest = RegisteredGuestTrialId is Guid trialId ? Path.GetFullPath(GuestDirectory(trialId)) : null;
            return _deferredWrites.Keys.Where(path =>
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(path));
                return parent == account || guest != null && parent == guest;
            });
        }

        // A legacy client can acknowledge and delete a gameplay log without reading its
        // embedded proof. Keep the full win outside its *.pending.json scan until both
        // legacy files exist. Replaying the same attempt and event IDs is idempotent.
        private void PublishWin(string path, GameplayAttempt attempt, byte[] bytes)
        {
            EnsureSnapshot(Path.Combine(_directory, attempt.ClientAttemptId + ".gameplay.pending.json"), bytes);
            RestoreCompletion(path, attempt);
            File.Delete(path);
        }

        private void EnsureSnapshot(string path, byte[] bytes)
        {
            // Recovery may have space for just the small claim, not another full log.
            if (File.Exists(path) && new FileInfo(path).Length == bytes.Length &&
                File.ReadAllBytes(path).SequenceEqual(bytes))
                _deferredWrites.Remove(path);
            else
                PersistSnapshot(path, bytes);
        }

        private void RetryDeferredWrites(string directory)
        {
            var wins = directory == _directory ? UnpublishedWins(directory) : Array.Empty<string>();
            foreach (var path in DeferredPaths(directory).Union(wins)
                .OrderBy(path => path.EndsWith(".completion.pending.json", StringComparison.Ordinal)).ToArray())
            {
                byte[] bytesForRetry = null;
                try
                {
                    _deferredWrites.TryGetValue(path, out bytesForRetry);
                    if (!path.EndsWith(WinSuffix, StringComparison.Ordinal))
                    {
                        if (bytesForRetry != null) PersistSnapshot(path, bytesForRetry);
                        continue;
                    }
                    if (bytesForRetry != null) EnsureSnapshot(path, bytesForRetry);
                    else bytesForRetry = File.ReadAllBytes(path);
                    var attempt = ReadGameplayAttempt(Encoding.UTF8.GetString(bytesForRetry));
                    ValidateTerminal(PendingAttemptId(path), attempt);
                    PublishWin(path, attempt, bytesForRetry);
                }
                catch (JsonException)
                {
                    Reject(path);
                    SetStatus("Không đọc được một lượt chơi chờ đồng bộ.");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    if (path.EndsWith(WinSuffix, StringComparison.Ordinal) && bytesForRetry != null)
                        _deferredWrites[path] = bytesForRetry;
                    SetStatus(SaveFailed);
                }
            }
        }

        public void QueueCompletion(Guid attemptId, string lessonId, string assignmentId = null, int stage = 1,
            GameplayAction[] actions = null)
            => QueueCompletionFile(attemptId, lessonId, assignmentId, stage, actions, mapCourse: false);

        private void QueueCompletionFile(Guid attemptId, string lessonId, string assignmentId, int stage,
            GameplayAction[] actions, bool mapCourse)
        {
            if (attemptId == Guid.Empty || string.IsNullOrWhiteSpace(lessonId))
                throw new ArgumentException("A completion requires an attempt and lesson ID.");
            if (!ValidCompletionStage(lessonId, stage, assignmentId, mapCourse)) throw new ArgumentOutOfRangeException(nameof(stage));
            WritePending(attemptId.ToString() + ".completion.pending.json", new LessonCompletion
            {
                ClientAttemptId = attemptId.ToString(),
                OwnerUserId = AccountId,
                LessonId = lessonId,
                Stage = stage,
                AssignmentId = assignmentId,
                Actions = actions,
                MapCourse = mapCourse ? true : null
            });
        }

        public bool IsAssignmentAttemptAccepted(Guid attemptId) => _acceptedAssignmentAttempts.Contains(attemptId);

        private void ValidateTerminal(Guid id, GameplayAttempt attempt)
        {
            var proof = attempt?.Completion;
            var log = attempt?.Log;
            if (proof == null || log?.Events == null)
                throw new JsonSerializationException("Missing terminal gameplay proof.");
            bool course = proof.MapStage != 0;
            if (id == Guid.Empty || attempt.OwnerUserId != AccountId || attempt.ClientAttemptId != id.ToString("D") ||
                log.ServerChallengeId != attempt.ClientAttemptId || log.Mode != "play" ||
                log.Source != (log.AssignmentId == null ? "map" : "classroom") ||
                log.Events.LastOrDefault()?.Kind != "completed" || string.IsNullOrWhiteSpace(log.LessonId) ||
                !ValidCompletionStage(log.LessonId, log.Stage, log.AssignmentId, course) ||
                (course ? proof.MapStage != log.Stage || proof.Actions != null
                    : proof.Actions == null && !CollectionMixedExercise.Supports(log.LessonId)))
                throw new JsonSerializationException("Invalid terminal gameplay proof.");
        }

        // Also recover embedded proofs saved by versions predating the paired files.
        private void RestoreCompletion(string file, GameplayAttempt attempt)
        {
            if (attempt.Completion == null) return;
            var id = PendingAttemptId(file);
            ValidateTerminal(id, attempt);
            var log = attempt.Log;
            QueueCompletionFile(id, log.LessonId, log.AssignmentId, log.Stage, attempt.Completion.Actions,
                attempt.Completion.MapStage != 0);
        }

        private static bool ValidCompletionStage(string lessonId, int stage, string assignmentId, bool mapCourse) =>
            mapCourse ? assignmentId == null && SupportsMapCourse(lessonId) && stage is >= 1 and <= 3 :
                stage == 1 || IsLinkedMapLesson(lessonId) && stage is 2 or 3;

        private void WritePending(string filename, object payload)
        {
            if (!IsSignedIn) throw new GameServiceException("Phiên tài khoản đã kết thúc.");
            if (File.Exists(Path.Combine(_directory, filename))) return;
            WriteSnapshot(filename, payload);
            _requestedVersion = _pendingVersion;
            if (!Sessions.Invalidated) SetStatus("Đang chờ đồng bộ…");
        }

        public Task SyncAsync(bool refresh = false)
        {
            if (!IsSignedIn || Sessions.RequiresSignIn()) return Task.CompletedTask;
            _refreshRequested |= refresh;
            _requestedVersion = _pendingVersion;
            if (ReferenceEquals(Sessions.Current, _syncSession) && _sync != null && !_sync.IsCompleted) return _sync;
            _syncSession = Sessions.Current;
            return _sync = SynchronizeQueuedAsync(Sessions.Current, _directory);
        }

        private async Task SynchronizeQueuedAsync(AuthSession session, string directory)
        {
            while (ReferenceEquals(Sessions.Current, session) && !Sessions.RequiresSignIn())
            {
                long version = _requestedVersion;
                long priorityVersion = _mapWinPriorityVersion;
                bool refresh = _refreshRequested;
                _refreshRequested = false;
                await SynchronizeAsync(session, directory, refresh, priorityVersion);
                // Chỉ chạy thêm khi có yêu cầu mới hoặc kết quả cần gửi. Ghi thao tác cục bộ không tạo vòng lặp HTTP.
                if (version == _requestedVersion && priorityVersion == _mapWinPriorityVersion && !_refreshRequested) return;
            }
        }

        private static bool FinishUpload(string file, string sent, bool accepted)
        {
            // Phản hồi của bản trước không được xóa hoặc cách ly bản có thêm thao tác.
            if (!File.Exists(file) || File.ReadAllText(file) != sent) return false;
            if (!accepted) Reject(file);
            else
            {
                // Bản đầy đủ đã được chấp nhận nên lỗi của bản cũ không còn chặn xác nhận hoàn thành.
                if (file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
                    foreach (string old in RejectedLogs(Path.GetDirectoryName(file), PendingAttemptId(file).ToString("D"), includeBubble: false))
                        Archive(old, old + ".superseded", "g", ".superseded");
                File.Delete(file);
            }
            return true;
        }

        private async Task SynchronizeAsync(AuthSession session, string directory, bool refresh, long priorityVersion)
        {
            try
            {
                RetryDeferredWrites(directory);
                var files = SessionPendingFiles(directory)
                    .OrderBy(file => _prioritizedMapWins.ContainsKey(PendingAttemptId(file)) ? 0 : 1)
                    .ThenBy(file => file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                    .ThenBy(file => file, StringComparer.Ordinal).ToArray();
                if (!refresh && files.Length == 0) return;
                string rejection = null;
                if (files.Length != 0) SetStatus("Đang đồng bộ…");
                foreach (string file in files)
                {
                    if (!ReferenceEquals(Sessions.Current, session)) return;
                    if (priorityVersion != _mapWinPriorityVersion)
                    {
                        _refreshRequested |= refresh;
                        return;
                    }
                    var attemptId = PendingAttemptId(file);
                    // Không gửi bản cũ hay xác nhận hoàn thành khi bản mới nhất vẫn chỉ còn trong RAM.
                    if (File.Exists(Path.Combine(directory, attemptId + WinSuffix)) ||
                        _deferredWrites.Count != 0 && DeferredPaths(directory).Any(path => PendingAttemptId(path) == attemptId))
                        continue;
                    if (file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                    {
                        string attempt = Path.GetFileName(file).Replace(".completion.pending.json", "");
                        bool pendingLog = File.Exists(Path.Combine(directory, attempt + ".pending.json")) ||
                            File.Exists(Path.Combine(directory, attempt + ".gameplay.pending.json"));
                        if (pendingLog || RejectedLogs(directory, attempt, includeBubble: true).Any())
                        {
                            rejection ??= "Cần đồng bộ nhật ký lượt chơi trước khi ghi hoàn thành.";
                            if (!pendingLog)
                            {
                                if (_prioritizedMapWins.ContainsKey(attemptId)) _prioritizedMapWins[attemptId] ??= rejection;
                                Reject(file);
                            }
                            continue;
                        }
                    }
                    string uploadedSnapshot = null;
                    _uploadingAttempt = attemptId;
                    SyncChanged?.Invoke();
                    try
                    {
                        uploadedSnapshot = File.ReadAllText(file);
                        await UploadWithRetryAsync(session, file, uploadedSnapshot);
                        if (!ReferenceEquals(Sessions.Current, session)) return;
                        FinishUpload(file, uploadedSnapshot, accepted: true);
                    }
                    catch (GameServiceException error) when (ClassroomLocked(error))
                    {
                        if (!ReferenceEquals(Sessions.Current, session)) return;
                        // Leave this file pending for the next sync, without blocking other classes.
                        _retryAttempt = attemptId;
                        rejection = "Lớp đang khóa. Game sẽ gửi lại kết quả khi lớp mở.";
                    }
                    catch (GameServiceException error) when (error.StatusCode == 400 || error.StatusCode == 404 || error.StatusCode == 409)
                    {
                        if (!ReferenceEquals(Sessions.Current, session)) return;
                        if (!FinishUpload(file, uploadedSnapshot, accepted: false)) continue;
                        if (_prioritizedMapWins.ContainsKey(attemptId)) _prioritizedMapWins[attemptId] = error.Message;
                        rejection = error.Message;
                    }
                    catch (JsonException)
                    {
                        if (!ReferenceEquals(Sessions.Current, session)) return;
                        if (!FinishUpload(file, uploadedSnapshot, accepted: false)) continue;
                        rejection = "Không đọc được một lượt chơi chờ đồng bộ.";
                        if (_prioritizedMapWins.ContainsKey(attemptId)) _prioritizedMapWins[attemptId] = rejection;
                    }
                    catch (Exception) when (ReferenceEquals(Sessions.Current, session))
                    {
                        _retryAttempt = _uploadingAttempt;
                        throw;
                    }
                    finally
                    {
                        if (ReferenceEquals(Sessions.Current, session))
                        {
                            _uploadingAttempt = Guid.Empty;
                            SyncChanged?.Invoke();
                        }
                    }
                }
                if (refresh) await UpdateStateAsync(session, "GET", "/me/state");
                if (ReferenceEquals(Sessions.Current, session))
                    SetStatus(DeferredPaths(directory).Any() || UnpublishedWins(directory).Any() ? SaveFailed : rejection ?? (SessionPendingFiles(directory).Any()
                        ? "Đang chờ đồng bộ…" : null));
            }
            catch (GameServiceException error)
            {
                if (ReferenceEquals(Sessions.Current, session)) SetStatus(error.Message);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Progress sync failed (" + error.GetType().Name + ").");
                if (ReferenceEquals(Sessions.Current, session)) SetStatus("Chưa đồng bộ được tiến độ. Game sẽ tự thử lại.");
            }
        }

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

        public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) =>
            _classrooms.LoadClassroomsAsync(cancellation);

        public Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation) =>
            _classrooms.JoinClassroomAsync(code, cancellation);

        public Task LeaveClassroomAsync(string classroomId, CancellationToken cancellation) =>
            _classrooms.LeaveClassroomAsync(classroomId, cancellation);

        public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) =>
            _classrooms.LoadClassroomAssignmentsAsync(classroomId, cancellation);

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

        public Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
            CancellationToken cancellation) =>
            _quizzes.SubmitClassroomQuizAsync(quizId, submission, cancellation);

        private readonly System.Random _uploadSchedule = new(Guid.NewGuid().GetHashCode());

        private bool RetryStillCurrent(AuthSession session, int backgroundVersion, string file, string payload)
        {
            if (!ReferenceEquals(session, Sessions.Current) || !InForeground || backgroundVersion != _backgroundVersion ||
                Settings.Maintenance || Sessions.RequiresSignIn() || _deferredWrites.ContainsKey(file) ||
                !File.Exists(file) || File.ReadAllText(file) != payload) return false;
            if (!file.EndsWith(".completion.pending.json", StringComparison.Ordinal)) return true;
            // A later log for this attempt must be acknowledged before retrying the completion.
            var id = PendingAttemptId(file);
            return !DeferredPaths(_directory).Any(path => PendingAttemptId(path) == id) &&
                !File.Exists(Path.Combine(_directory, id + ".pending.json")) &&
                !File.Exists(Path.Combine(_directory, id + ".gameplay.pending.json"));
        }

        private async Task UploadWithRetryAsync(AuthSession session, string file, string payload)
        {
            int foreground = _backgroundVersion;
            try { await UploadPendingAsync(session, file, payload); }
            catch (GameServiceException error) when (error.StatusCode <= 0 && error.Code == GameApiClient.PendingConnectionError)
            {
                // Stay in the serial queue. Reuse the same attempt ID once, never replay
                // a superseded checkpoint or an unrelated POST such as a recommendation.
                if (!RetryStillCurrent(session, foreground, file, payload)) throw;
                double retryAt = Time.realtimeSinceStartupAsDouble +
                    AccountRefreshPolicy.RetryInterval((float)_uploadSchedule.NextDouble(), 1, 0);
                while (Time.realtimeSinceStartupAsDouble < retryAt)
                {
                    await Awaitable.NextFrameAsync();
                    if (!ReferenceEquals(session, Sessions.Current) || !InForeground || foreground != _backgroundVersion) throw;
                }
                if (!RetryStillCurrent(session, foreground, file, payload)) throw;
                await UploadPendingAsync(session, file, payload);
            }
        }

        private async Task UploadPendingAsync(AuthSession session, string file, string payload)
        {
            // Let the normal queue cleanup retire obsolete requests saved by older clients.
            if (file.EndsWith(LegacyAdviceSuffix, StringComparison.Ordinal)) return;
            if (file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
            {
                var gameplay = ReadGameplayAttempt(payload);
                if (gameplay?.OwnerUserId != session.UserId || gameplay.Log?.Events == null ||
                    !Guid.TryParse(gameplay.ClientAttemptId, out var gameplayId) || gameplayId == Guid.Empty)
                    throw new JsonSerializationException("Invalid gameplay log owner or identity.");
                RestoreCompletion(file, gameplay);
                var acknowledgement = await _api.SendAsync<LogAcknowledgement>("PUT",
                    "/me/learning-attempts/" + gameplayId.ToString("D") + "?format=gameplay-v1", session, gameplay.Log);
                var last = gameplay.Log.Events.LastOrDefault();
                // Phản hồi xác nhận chứa điểm của cả lượt làm. Điểm từng chặng nằm trong sự kiện tương ứng.
                RequireLogAcknowledgement(acknowledgement, gameplay.Log.Events.Count,
                    last?.Kind == "completed" ? last.ClientTimeScore : null);
                if (ReferenceEquals(Sessions.Current, session) && gameplay.Log.Source == "map" && gameplay.Log.AssignmentId == null)
                {
                    ApplyMapAcknowledgement(gameplayId, acknowledgement);
                }
                return;
            }
            if (file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
            {
                var completion = JsonConvert.DeserializeObject<LessonCompletion>(payload, Json);
                if (completion == null || !Guid.TryParse(completion.ClientAttemptId, out var id) ||
                    id == Guid.Empty || PendingAttemptId(file) != id ||
                    (completion.OwnerUserId != null && completion.OwnerUserId != session.UserId) ||
                    string.IsNullOrWhiteSpace(completion.LessonId) ||
                    !ValidCompletionStage(completion.LessonId, completion.Stage, completion.AssignmentId, completion.MapCourse == true))
                    throw new JsonSerializationException("Missing completion data.");
                var state = await UpdateStateAsync(session, "POST", "/me/completions", new
                {
                    completion.ClientAttemptId, completion.LessonId, completion.Stage, completion.AssignmentId, completion.Actions
                });
                if (ReferenceEquals(Sessions.Current, session))
                {
                    if (completion.AssignmentId != null) _acceptedAssignmentAttempts.Add(id);
                    RememberResult(id, completion.LessonId, state, completion.AssignmentId == null);
                }
                return;
            }

            var attempt = ReadBubbleAttempt(payload);
            bool guestFile = file.EndsWith(GuestBubbleSuffix, StringComparison.Ordinal);
            if (attempt?.Log?.Events == null || attempt.Log.Events.Count == 0 ||
                attempt.OwnerUserId != null && attempt.OwnerUserId != session.UserId ||
                guestFile != attempt.Log.GuestTrialId.HasValue ||
                guestFile && (attempt.OwnerUserId != null || attempt.Log.GuestTrialId != RegisteredGuestTrialId) ||
                !Guid.TryParse(attempt.ClientAttemptId, out var attemptId))
                throw new JsonSerializationException("Missing attempt data.");
            string bubbleId = attemptId.ToString();
            var ack = await _api.SendAsync<LogAcknowledgement>("PUT", "/me/learning-attempts/" + bubbleId, session, attempt.Log);
            if (!ReferenceEquals(Sessions.Current, session)) return;
            RequireLogAcknowledgement(ack, attempt.Log.Events.Count, attempt.Log.Events[^1].ClientTimeScore);
            if (attempt.Log.GuestTrialId != null) return;
            string outcome = attempt.Log.Events.Last().Kind;
            bool minigame = string.IsNullOrEmpty(attempt.Log.Activity);
            if (minigame && attempt.Log.AssignmentId == null)
                ApplyMapAcknowledgement(attemptId, ack);
            if (minigame && outcome == "completed" &&
                (attempt.Log.Difficulty == "hard" || attempt.Log.AssignmentId != null || attempt.ServerIssuedDifficulty))
            {
                var state = await UpdateStateAsync(session, "POST", "/me/completions",
                    new LessonCompletion { ClientAttemptId = bubbleId, LessonId = "bubble", Stage = 1, AssignmentId = attempt.Log.AssignmentId });
                if (ReferenceEquals(Sessions.Current, session))
                {
                    if (attempt.Log.AssignmentId != null) _acceptedAssignmentAttempts.Add(attemptId);
                    RememberResult(attemptId, "bubble", state, attempt.Log.AssignmentId == null);
                }
            }
            if (minigame && attempt.Log.AssignmentId == null && outcome is "completed" or "timed_out")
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
        }

        private static IEnumerable<string> RejectedLogs(string directory, string attempt, bool includeBubble)
        {
            // Keep the search pattern short and recognize both legacy and compact archives.
            foreach (string path in Directory.GetFiles(directory, attempt + ".*.rejected"))
            {
                string suffix = Path.GetFileName(path).Substring(attempt.Length);
                if (suffix.StartsWith(".gameplay.pending.json.", StringComparison.Ordinal) ||
                    suffix.StartsWith(".g.", StringComparison.Ordinal) ||
                    (includeBubble && (suffix.StartsWith(".pending.json.", StringComparison.Ordinal) ||
                                       suffix.StartsWith(".b.", StringComparison.Ordinal))))
                    yield return path;
            }
        }

        private static void Reject(string path)
        {
            string kind = path.EndsWith(".gameplay.pending.json", StringComparison.Ordinal) ? "g" :
                Path.GetFileName(path) == PendingAttemptId(path) + ".pending.json" ? "b" : "other";
            Archive(path, path + "." + Guid.NewGuid().ToString("N") + ".rejected", kind, ".rejected");
        }

        private static void Archive(string source, string destination, string kind, string extension)
        {
            // Unity on Windows can move a file past MAX_PATH but fail to read it afterwards.
            if (Path.DirectorySeparatorChar == '\\' && destination.Length >= 260)
            {
                string prefix = Path.Combine(Path.GetDirectoryName(source), PendingAttemptId(source) + "." + kind + ".");
                do destination = prefix + Guid.NewGuid().ToString("N").Substring(0, 8) + extension;
                while (File.Exists(destination));
            }
            File.Move(source, destination);
        }

        private void SetStatus(string status)
        {
            if (SyncStatus == status) return;
            SyncStatus = status;
            SyncChanged?.Invoke();
        }

        private void SetLeaderboardEnabled(bool enabled)
        {
            if (LeaderboardEnabled == enabled) return;
            LeaderboardEnabled = enabled;
            SyncChanged?.Invoke();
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
            progress.ApplyServerMapDifficulties(state.MapPassedDifficulties);
            progress.ApplyServerMapBestStars(state.MapBestStars);
            progress.ApplyServerMapProgress(state.MapEasyPassedLessonIds, state.UnlockedLessonIds, state.UnlockedTopicIds);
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
                bool awardsChanged = awards != null &&
                    !Achievements.Select(item => item.Id).SequenceEqual(awards.Select(item => item.Id));
                if (awards != null) Achievements = awards;
                SetProfile(state.Profile);
                if (awards != null) AnnounceAchievements(awards);
                else if (state.NewAchievements != null) AnnounceAchievements(AchievementCatalog.FromServer(state.NewAchievements));
                if (awardsChanged) SyncChanged?.Invoke();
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

        private sealed class GameState
        {
            public bool? LeaderboardEnabled { get; set; }
            public Dictionary<string, bool> Completed { get; set; }
            public string[] UnlockedTopicIds { get; set; }
            public string[] UnlockedLessonIds { get; set; }
            public string[] MapEasyPassedLessonIds { get; set; }
            public Dictionary<string, string[]> MapPassedDifficulties { get; set; }
            public Dictionary<string, Dictionary<int, int>> MapBestStars { get; set; }
            public string NewlyUnlockedLessonId { get; set; }
            public string NewlyUnlockedTopicId { get; set; }
            public Dictionary<string, int[]> LinkedLevels { get; set; }
            public Dictionary<string, string[]> MixedDifficulties { get; set; }
            public Dictionary<string, int> MapCourseStages { get; set; }
            public string[] BubbleDifficulties { get; set; }
            public Guid? GuestBubbleTrialId { get; set; }
            public BubbleNextAction BubbleNextAction { get; set; }
            public bool SelectionStarted { get; set; }
            public LessonRule[] LessonRules { get; set; }
            public OfficialAttemptScore AttemptScore { get; set; }
            public EarnedAchievement[] Achievements { get; set; }
            public EarnedAchievement[] NewAchievements { get; set; }
            public ProfileResponse Profile { get; set; }
        }
        private sealed class ProfileResponse
        {
            public string Name { get; set; }
            public string Avatar { get; set; }
            public string AvatarImage { get; set; }
            public string[] PracticeDays { get; set; }
        }
        private static void RequireLogAcknowledgement(LogAcknowledgement ack, int sequence, int? clientTimeScore)
        {
            if (ack.AcknowledgedSequence < sequence)
                throw new GameServiceException("Máy chủ chưa nhận đủ nhật ký lượt chơi.");
            if (clientTimeScore.HasValue && ack.ClientTimeScore != clientTimeScore)
                throw new GameServiceException("Máy chủ chưa xác nhận điểm thời gian của lượt chơi.");
        }

        private void ApplyMapAcknowledgement(Guid attempt, LogAcknowledgement ack)
        {
            _progress.ApplyServerMapDifficulties(ack.MapPassedDifficulties);
            _progress.ApplyServerMapBestStars(ack.MapBestStars);
            _progress.ApplyServerMapProgress(ack.MapEasyPassedLessonIds, ack.UnlockedLessonIds, ack.UnlockedTopicIds);
            _progress.ApplyServerMapUnlock(attempt, ack.NewlyUnlockedLessonId, ack.NewlyUnlockedTopicId);
        }

        private sealed class LogAcknowledgement
        {
            public string[] MapEasyPassedLessonIds { get; set; }
            public Dictionary<string, string[]> MapPassedDifficulties { get; set; }
            public Dictionary<string, Dictionary<int, int>> MapBestStars { get; set; }
            public string[] UnlockedLessonIds { get; set; }
            public string[] UnlockedTopicIds { get; set; }
            public string NewlyUnlockedLessonId { get; set; }
            public string NewlyUnlockedTopicId { get; set; }
            public int AcknowledgedSequence { get; set; }
            public int? ClientTimeScore { get; set; }
        }
        private sealed class LessonCompletion
        {
            public bool? MapCourse { get; set; }
            public string OwnerUserId { get; set; }
            public string ClientAttemptId { get; set; }
            public string LessonId { get; set; }
            public int Stage { get; set; }
            public string AssignmentId { get; set; }
            public GameplayAction[] Actions { get; set; }
        }
    }
}

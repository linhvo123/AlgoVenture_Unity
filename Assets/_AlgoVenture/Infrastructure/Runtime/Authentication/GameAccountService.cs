using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Persistence;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGame, IInstructorPreview, IBubbleDifficultyChallenges,
        IChallengeFeedbackAccount, IGuestBubbleTransfers, IPendingBubbleChallenge, IPendingLessonChallenge, INextPlayAccount
    {
        private const string SignInAgain = "Phiên đăng nhập đã hết hạn hoặc không còn quyền truy cập. Hãy đăng nhập lại.";
        private const string GuestBubbleSuffix = ".guest-bubble.pending.json";
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore
        };

        private readonly string _apiBase, _saveRoot, _configurationCache;
        private readonly LinkedList<CancellationToken> _stateRequests = new();
        private readonly HashSet<Guid> _acceptedAssignmentAttempts = new();
        private AuthSession _session, _syncSession;
        private ProgressService _progress;
        private string _directory;
        private Task _sync;
        private long _pendingVersion;
        private bool _refreshRequested;
        private bool _reauthenticate;
        private Dictionary<string, bool> _features = new(StringComparer.Ordinal);
        public bool IsSignedIn => _session != null;
        public Guid? RegisteredGuestTrialId { get; private set; }
        public string AccountId => _session?.UserId;
        public bool CanJoinClassrooms => _session?.Role == "LEARNER";
        public bool CanPreviewAssignments => _session?.Role == "INSTRUCTOR";

        public Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation) =>
            SendPreviewAsync<LearnerClassroom[]>("/classes", cancellation);

        public Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string classId, CancellationToken cancellation) =>
            SendPreviewAsync<ClassroomAssignment[]>("/classes/" + Uri.EscapeDataString(classId) + "/assignments", cancellation);

        public Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation) =>
            SendPreviewAsync<AssignmentPreview>("/assignments/" + Uri.EscapeDataString(assignmentId), cancellation);

        private async Task<T> SendPreviewAsync<T>(string path, CancellationToken cancellation)
        {
            if (!CanPreviewAssignments) throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.", 403);
            var session = _session;
            var result = await SendAsync<T>("GET", "/instructor-preview" + path, session, null, cancellation);
            if (!ReferenceEquals(session, _session)) throw new OperationCanceledException();
            return result;
        }
        public bool LeaderboardEnabled { get; private set; } = true;
        public GameSettings Settings { get; private set; } = new GameSettings();
        public bool FeatureEnabled(string id) => !_features.TryGetValue(id, out bool enabled) || enabled;
        public string SyncStatus { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public event Action SyncChanged;
        public event Action ProfileChanged;
        public event Action<string> SessionInvalidated;

        public GameAccountService(string apiBase, string saveRoot)
        {
            _apiBase = apiBase?.Trim().TrimEnd('/');
            _saveRoot = saveRoot;
            using var hash = SHA256.Create();
            string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(_apiBase ?? ""))).Replace("-", "");
            _configurationCache = Path.Combine(_saveRoot, "configuration", key);
        }

        public Task<AuthSession> LoginAsync(string identifier, string password, CancellationToken cancellation)
        {
            string value = identifier.Trim();
            object credentials = value.Contains("@") ? new { email = value, password } : new { username = value, password };
            return AuthenticateAsync("/auth/login", credentials, cancellation);
        }

        public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) =>
            RegisterWithGuestTrialAsync(name, email, password, null, cancellation);

        public Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
            GuestBubbleTrial trial, CancellationToken cancellation) =>
            AuthenticateAsync("/auth/register", new { email, password, fullName = name, guestTrial = trial }, cancellation);

        private async Task<AuthSession> AuthenticateAsync(string path, object body, CancellationToken cancellation)
        {
            AuthResponse response;
            try { response = await SendAsync<AuthResponse>("POST", path, null, body, cancellation); }
            catch (GameServiceException error) when (error.StatusCode > 0 && !GameServiceException.IsAccountLock(error.Code))
            {
                string message = error.StatusCode switch
                {
                    400 => "Thông tin chưa hợp lệ. Kiểm tra các trường và thử lại.",
                    401 when path == "/auth/login" => "Email, tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản đã bị khóa.",
                    401 => "Phiên đăng nhập đã hết hạn.",
                    403 => "Tài khoản không có quyền truy cập game hoặc đã bị khóa.",
                    409 => "Email này đã được đăng ký. Hãy đăng nhập hoặc dùng email khác.",
                    429 => "Bạn đã thử quá nhiều lần. Vui lòng đợi rồi thử lại.",
                    _ => "Máy chủ đang gặp sự cố. Vui lòng thử lại sau."
                };
                throw new GameServiceException(message, error.StatusCode);
            }
            return ReadSession(response);
        }

        private AuthSession ReadSession(AuthResponse response)
        {
            long now = ServerNow.ToUnixTimeMilliseconds();
            if (!TryNormalizeUserId(response.UserId, out string userId) || string.IsNullOrWhiteSpace(response.FullName) ||
                string.IsNullOrWhiteSpace(response.Token) || response.TokenType != "Bearer" ||
                response.Role is not ("ADMIN" or "INSTRUCTOR" or "LEARNER") ||
                response.ExpiresIn <= 0 || response.ExpiresIn > long.MaxValue - now)
                throw new GameServiceException("Máy chủ trả về phiên đăng nhập không hợp lệ.");
            long expiresAt = Math.Min(now + response.ExpiresIn, response.ExpiresAt ?? long.MaxValue);
            if (expiresAt <= now) throw new GameServiceException("Máy chủ trả về phiên đăng nhập đã hết hạn.");
            return new AuthSession(userId, response.FullName, response.Token, expiresAt, response.Role);
        }

        public async Task<ProgressService> OpenAsync(AuthSession session, CancellationToken cancellation)
        {
            if (!TryNormalizeUserId(session.UserId, out string userId))
                throw new GameServiceException("Mã tài khoản không hợp lệ.");
            // Sample before the snapshot so a concurrent edit is detected by the next check.
            var versions = await OpeningVersionsAsync(session, cancellation);
            var state = await SendAsync<GameState>("GET", "/me/state", session, null, cancellation);
            using var hash = SHA256.Create();
            string server = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(_apiBase))).Replace("-", "");
            string directory = Path.Combine(_saveRoot, "accounts", server, userId);
            var progress = new ProgressService(new JsonProgressStore(Path.Combine(directory, "progress.v1.json"), recoverAccount: true));
            ApplyState(progress, state);
            var recent = await LoadRecentResultAsync(session, directory, cancellation);
            cancellation.ThrowIfCancellationRequested();
            _directory = directory;
            _progress = progress;
            _prioritizedMapWins.Clear();
            RegisteredGuestTrialId = state.GuestBubbleTrialId;
            _session = session;
            OpenRevisions(versions, state.LessonRules != null);
            _acceptedAssignmentAttempts.Clear();
            ResetResults(state.Achievements);
            if (recent != null && Guid.TryParse(recent.ClientAttemptId, out var resultId))
                _attemptResults[resultId] = RecentResult = recent;
            _refreshRequested = false;
            _reauthenticate = false;
            SetLeaderboardEnabled(state.LeaderboardEnabled ?? true);
            SetProfile(state.Profile);
            SetStatus(null);
            return progress;
        }

        private static bool TryNormalizeUserId(string value, out string userId)
        {
            // ID đã chuẩn hóa giữ đường dẫn lưu tài khoản ổn định và loại bỏ những giá trị có thể trở thành đoạn đường dẫn.
            if (Guid.TryParseExact(value, "D", out Guid uuid) && uuid != Guid.Empty)
            {
                userId = uuid.ToString("D");
                return true;
            }
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long legacyId) && legacyId > 0)
            {
                userId = legacyId.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            userId = null;
            return false;
        }

        public async Task CloseAsync()
        {
            var session = _session;
            _session = null;
            OpenRevisions(null, false);
            _prioritizedMapWins.Clear();
            RegisteredGuestTrialId = null;
            ResetResults();
            _acceptedAssignmentAttempts.Clear();
            _reauthenticate = false;
            _directory = null;
            _progress = null;
            SetLeaderboardEnabled(true);
            SetProfile(null);
            SetStatus(null);
            if (session == null) return;
            try { await SendAsync<object>("POST", "/auth/logout", session); }
            catch (GameServiceException) { } // Phiên cục bộ đã được xóa.
        }

        public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) =>
            IssueBubbleChallenge(cancellation, assignmentId, null);

        private string ChallengeRequestFile(string assignmentId, string lessonId, int stage = 1)
        {
            if (string.IsNullOrEmpty(assignmentId)) return null;
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            string key = Uri.EscapeDataString(lessonId) + "-" + Uri.EscapeDataString(assignmentId);
            if (stage > 1) key += "-" + stage.ToString(CultureInfo.InvariantCulture);
            return Path.Combine(_directory, key + ".request");
        }

        public bool HasPendingBubbleChallenge(string assignmentId) => HasPendingLessonChallenge(assignmentId, "bubble");

        public bool HasPendingLessonChallenge(string assignmentId, string lessonId, int stage = 1) =>
            _directory != null && !string.IsNullOrEmpty(lessonId) && File.Exists(ChallengeRequestFile(assignmentId, lessonId, stage));

        // An ambiguous response keeps the request ID on disk. Only retire it after
        // the complete board validates, or when the server definitively rejects it.
        private async Task<T> SendChallengeAsync<T>(string url, string pending, AuthSession session, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (pending != null) url += "&clientRequestId=" + GetOrCreateChallengeRequest(pending);
            try
            {
                var challenge = await SendAsync<T>("POST", url, session, null, cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                return challenge;
            }
            catch (GameServiceException error) when (pending != null && RejectedChallengeRequest(error))
            {
                File.Delete(pending);
                throw;
            }
        }

        private static void AcceptChallenge(string pending, int elapsedMs, int limitSeconds)
        {
            if (elapsedMs < 0 || (elapsedMs > 0 && (pending == null || elapsedMs >= (long)limitSeconds * 1000)))
                throw new GameServiceException("Thời gian của lượt chơi không hợp lệ.");
            if (pending != null) File.Delete(pending);
        }

        private static Guid GetOrCreateChallengeRequest(string path)
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temporary = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
                try
                {
                    var id = Guid.NewGuid();
                    File.WriteAllText(temporary, id.ToString("D"));
                    try { File.Move(temporary, path); return id; }
                    catch (IOException) when (File.Exists(path)) { } // Một lượt khởi chạy đồng thời đã lưu khóa trước.
                }
                finally { File.Delete(temporary); }
            }
            return Guid.Parse(File.ReadAllText(path));
        }

        private static bool RejectedChallengeRequest(GameServiceException error) =>
            error.StatusCode == 409 && error.Code == "CHALLENGE_UNAVAILABLE";

        // Older servers do not yet send a code for this reversible conflict.
        private static bool ClassroomLocked(GameServiceException error) => error.StatusCode == 409 &&
            (error.Code == "CLASSROOM_LOCKED" || string.IsNullOrEmpty(error.Code) && error.Message == "Lớp học đã lưu trữ.");

        public Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false)
        {
            if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return IssueBubbleChallenge(cancellation, null, level, adaptiveWarmup);
        }

        private async Task<BubbleChallenge> IssueBubbleChallenge(CancellationToken cancellation, string assignmentId, int? level,
            bool adaptiveWarmup = false)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = assignmentId == null ? "" : "?assignmentId=" + Uri.EscapeDataString(assignmentId);
            if (level.HasValue) query = "?difficulty=" + BubbleNextAction.DifficultyKey(level.Value);
            if (adaptiveWarmup) query += "&adaptiveWarmup=true";
            string pending = assignmentId == null ? null : ChallengeRequestFile(assignmentId, "bubble");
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
            if (pending != null) File.Delete(pending);
            return challenge;
        }

        public async Task<Guid> IssueLinkedRouteChallengeAsync(string lessonId, int stage, string assignmentId, CancellationToken cancellation) =>
            (await LoadLinkedRouteChallenge(lessonId, stage, assignmentId, cancellation)).AttemptId;

        private async Task<LessonChallenge> LoadLinkedRouteChallenge(string lessonId, int stage, string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("A lesson ID is required.", nameof(lessonId));
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId) + "&stage=" + stage.ToString(CultureInfo.InvariantCulture);
            if (assignmentId != null) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            query += "&randomInput=true";
            string pending = ChallengeRequestFile(assignmentId, lessonId, stage);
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

        public async Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble")
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để xem bài luyện.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId ?? "bubble");
            if (assignmentId != null)
            {
                if (!Guid.TryParse(assignmentId, out var assignment) || assignment == Guid.Empty)
                    throw new ArgumentException("Invalid assignment ID.", nameof(assignmentId));
                query += "&assignmentId=" + Uri.EscapeDataString(assignment.ToString("D"));
            }
            var response = await SendAsync<PracticeExercisesResponse>("GET", "/me/practice/exercises" + query,
                session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (response?.Exercises == null || response.Exercises.Any(exercise => exercise == null ||
                string.IsNullOrWhiteSpace(exercise.Id) || string.IsNullOrWhiteSpace(exercise.LessonId) ||
                (exercise.CandidateKind == "review_state" ? exercise.InputSnapshot == null : exercise.Input == null) || exercise.Version < 1))
                throw new GameServiceException("Máy chủ trả về danh sách bài luyện không hợp lệ.");
            return response.Exercises;
        }

        public async Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId,
            CancellationToken cancellation, string lessonId = "bubble")
        {
            if (clientRequestId == Guid.Empty) throw new ArgumentException("Invalid request ID.", nameof(clientRequestId));
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề xuất.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            if (assignmentId != null && (!Guid.TryParse(assignmentId, out var assignment) || assignment == Guid.Empty))
                throw new ArgumentException("Invalid assignment ID.", nameof(assignmentId));
            await SyncAsync();
            cancellation.ThrowIfCancellationRequested();
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            // Các bản bị từ chối đã được tách khỏi hàng đợi và không thể đồng bộ lại.
            if (HasPendingPracticeEvidence())
                throw new GameServiceException("Cần đồng bộ nhật ký học tập trước khi nhận đề xuất.");
            var response = await SendAsync<PracticeRecommendation>("POST", "/me/practice/recommendations", session,
                new { clientRequestId = clientRequestId.ToString("D"), assignmentId, lessonId = lessonId ?? "bubble" }, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (response == null || !Guid.TryParse(response.Id, out var recommendationId) || recommendationId == Guid.Empty ||
                response.Status is not ("ready" or "insufficient_history" or "model_not_ready" or "temporarily_unavailable") ||
                response.Status == "ready" && (string.IsNullOrWhiteSpace(response.ExerciseId) ||
                    !response.PredictedCorrectness.HasValue || double.IsNaN(response.PredictedCorrectness.Value) ||
                    double.IsInfinity(response.PredictedCorrectness.Value) || response.PredictedCorrectness.Value < 0 ||
                    response.PredictedCorrectness.Value > 1))
                throw new GameServiceException("Máy chủ trả về đề xuất không hợp lệ.");
            return response;
        }

        public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) =>
            IssueSearchChallengeAsync(kind, 2, assignmentId, cancellation);

        private async Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            bool linear = kind == SearchKind.Linear;
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string expected = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + (linear ? "linear" : "binary") + "&difficulty=" + expected;
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = assigned ? ChallengeRequestFile(assignmentId, linear ? "linear" : "binary") : null;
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
            if (pending != null) File.Delete(pending);
            return challenge;
        }

        public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId,
            CancellationToken cancellation) => IssueCollectionChallengeAsync(CollectionExercise.LessonId(operation), 0, assignmentId, cancellation);

        public async Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation)
        {
            var session = _session;
            if (session == null || !CanJoinClassrooms) return null;
            var suggestion = await SendAsync<NextPlaySuggestion>("GET", "/me/next-play", session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            return suggestion;
        }

        private async Task<CollectionChallenge> IssueCollectionChallengeAsync(string lesson, int level, string assignmentId,
            CancellationToken cancellation, string exerciseId = null)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            bool mixed = CollectionMixedExercise.Supports(lesson);
            bool peek = lesson is "stack-peek" or "queue-peek";
            string requested = CollectionMixedExercise.Difficulty(mixed ? level : 0);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (mixed) query += "&ordering=true";
            if (peek) query += "&collectionRulesVersion=" + CollectionExercise.DrainPeekRulesVersion;
            if (!string.IsNullOrEmpty(assignmentId)) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = ChallengeRequestFile(assignmentId, lesson);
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
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            string requested = BubbleNextAction.DifficultyKey(level);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&difficulty=" + requested;
            if (assigned) query += "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = ChallengeRequestFile(assignmentId, lesson);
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
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson);
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = ChallengeRequestFile(assignmentId, lesson);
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
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = "?lessonId=" + Uri.EscapeDataString(lesson) + "&client=unity&includeNodes=true&randomRules=true"
                + "&treeActionVersion=" + LessonChallenge.ManualTreeActionVersion;
            query += string.IsNullOrEmpty(assignmentId) ? "&stageTimers=true" : "&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = ChallengeRequestFile(assignmentId, lesson);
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
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để nhận đề.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = "?lessonId=" + GraphLessonData.LessonId(lesson) + "&client=unity&randomInput=true&level=" + level;
            if (lesson == GraphLessonKind.Dfs) query += "&dfsStack=true&dfsStackVersion=" + IssuedGraphBoard.CurrentDfsStackVersion;
            if (lesson == GraphLessonKind.Dijkstra) query += "&dijkstraNumberLine=true&dijkstraTraceBack=false";
            bool assigned = !string.IsNullOrEmpty(assignmentId);
            if ((level > 0 || assigned) && lesson == GraphLessonKind.Bfs) query += "&manualDiscovery=true";
            if (assigned) query += "&acceptAssignedDifficulty=true&assignmentId=" + Uri.EscapeDataString(assignmentId);
            string pending = ChallengeRequestFile(assignmentId, GraphLessonData.LessonId(lesson));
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

        public Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để cập nhật hồ sơ.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (!PlayerProfile.IsValidAvatar(avatarImage)) throw new GameServiceException("Ảnh đại diện không hợp lệ.");
            return UpdateStateAsync(session, "PUT", "/me/profile", new
            {
                name = name.Trim(),
                avatar = Profile.Avatar,
                avatarImage = string.IsNullOrEmpty(avatarImage) ? null : avatarImage
            }, cancellation);
        }

        public async Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Đăng nhập để xem bảng xếp hạng.", 401);
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            string query = period switch
            {
                LeaderboardPeriod.Weekly => "weekly",
                LeaderboardPeriod.AllTime => "all-time",
                _ => throw new ArgumentOutOfRangeException(nameof(period))
            };
            var result = await SendAsync<LeaderboardResult>("GET", "/leaderboard?period=" + query, session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (result?.Entries == null || result.Entries.Any(entry => !ValidRanking(entry)) ||
                (result.Player != null && !ValidRanking(result.Player)))
                throw new GameServiceException("Máy chủ trả về bảng xếp hạng không hợp lệ.");
            return result;
        }

        private static bool ValidRanking(LeaderboardEntry entry) => entry != null && entry.Rank > 0 && entry.Score >= 0 &&
            !string.IsNullOrWhiteSpace(entry.Id) && !string.IsNullOrWhiteSpace(entry.Name);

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
            if (!IsSignedIn || attempt.OwnerUserId != null && attempt.OwnerUserId != _session.UserId)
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
            if (!IsSignedIn || attempt?.OwnerUserId != _session.UserId)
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
            if (!_reauthenticate) SetStatus("Đang chờ đồng bộ…");
        }

        public Task SyncAsync(bool refresh = false)
        {
            if (!IsSignedIn || RequiresSignIn()) return Task.CompletedTask;
            _refreshRequested |= refresh;
            _requestedVersion = _pendingVersion;
            if (ReferenceEquals(_session, _syncSession) && _sync != null && !_sync.IsCompleted) return _sync;
            _syncSession = _session;
            return _sync = SynchronizeQueuedAsync(_session, _directory);
        }

        private async Task SynchronizeQueuedAsync(AuthSession session, string directory)
        {
            while (ReferenceEquals(_session, session) && !RequiresSignIn())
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
                    if (!ReferenceEquals(_session, session)) return;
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
                        if (!ReferenceEquals(_session, session)) return;
                        FinishUpload(file, uploadedSnapshot, accepted: true);
                    }
                    catch (GameServiceException error) when (ClassroomLocked(error))
                    {
                        if (!ReferenceEquals(_session, session)) return;
                        // Leave this file pending for the next sync, without blocking other classes.
                        _retryAttempt = attemptId;
                        rejection = "Lớp đang khóa. Game sẽ gửi lại kết quả khi lớp mở.";
                    }
                    catch (GameServiceException error) when (error.StatusCode == 400 || error.StatusCode == 404 || error.StatusCode == 409)
                    {
                        if (!ReferenceEquals(_session, session)) return;
                        if (!FinishUpload(file, uploadedSnapshot, accepted: false)) continue;
                        if (_prioritizedMapWins.ContainsKey(attemptId)) _prioritizedMapWins[attemptId] = error.Message;
                        rejection = error.Message;
                    }
                    catch (JsonException)
                    {
                        if (!ReferenceEquals(_session, session)) return;
                        if (!FinishUpload(file, uploadedSnapshot, accepted: false)) continue;
                        rejection = "Không đọc được một lượt chơi chờ đồng bộ.";
                        if (_prioritizedMapWins.ContainsKey(attemptId)) _prioritizedMapWins[attemptId] = rejection;
                    }
                    catch (Exception) when (ReferenceEquals(_session, session))
                    {
                        _retryAttempt = _uploadingAttempt;
                        throw;
                    }
                    finally
                    {
                        if (ReferenceEquals(_session, session))
                        {
                            _uploadingAttempt = Guid.Empty;
                            SyncChanged?.Invoke();
                        }
                    }
                }
                if (refresh) await UpdateStateAsync(session, "GET", "/me/state");
                if (ReferenceEquals(_session, session))
                    SetStatus(DeferredPaths(directory).Any() || UnpublishedWins(directory).Any() ? SaveFailed : rejection ?? (SessionPendingFiles(directory).Any()
                        ? "Đang chờ đồng bộ…" : null));
            }
            catch (GameServiceException error)
            {
                if (ReferenceEquals(_session, session)) SetStatus(error.Message);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Progress sync failed (" + error.GetType().Name + ").");
                if (ReferenceEquals(_session, session)) SetStatus("Chưa đồng bộ được tiến độ. Game sẽ tự thử lại.");
            }
        }

        public void RestoreConfiguration(ProgressService progress)
        {
            var rules = ReadCache<LessonRule[]>("lessons");
            if (rules != null) progress.ApplyLessonRules(rules);
            var cached = ReadCache<CachedSettings>("settings");
            if (cached?.Settings != null && cached.Features != null)
            {
                Settings = cached.Settings;
                Settings.TopicNames ??= new Dictionary<string, string>();
                Settings.AchievementAvailability ??= new Dictionary<string, bool>();
                _features = cached.Features;
            }
        }

        private T ReadCache<T>(string name) where T : class
        {
            try
            {
                string file = Path.Combine(_configurationCache, name + ".json");
                return File.Exists(file) ? JsonConvert.DeserializeObject<T>(File.ReadAllText(file), Json) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (JsonException) { return null; }
        }

        private void WriteCache<T>(string name, T data)
        {
            try
            {
                Directory.CreateDirectory(_configurationCache);
                string file = Path.Combine(_configurationCache, name + ".json");
                string temporary = file + ".tmp";
                File.WriteAllText(temporary, JsonConvert.SerializeObject(data, Json));
                if (File.Exists(file)) File.Replace(temporary, file, null);
                else File.Move(temporary, file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public async Task RefreshSettingsAsync(CancellationToken cancellation)
        {
            await RefreshConfigurationAsync(cancellation);
            await RefreshFeaturesAsync(cancellation);
        }

        public async Task RefreshConfigurationAsync(CancellationToken cancellation)
        {
            // Trạng thái khả dụng vẫn được áp dụng kể cả khi yêu cầu lấy tính năng sau đó thất bại.
            var configuration = await SendAsync<GameSettings>("GET", "/settings", null, null, cancellation);
            configuration.TopicNames ??= new Dictionary<string, string>();
            configuration.AchievementAvailability ??= new Dictionary<string, bool>();
            bool changed = Settings.PlatformName != configuration.PlatformName || Settings.Maintenance != configuration.Maintenance ||
                Settings.MaintenanceState?.UpdatedAt != configuration.MaintenanceState?.UpdatedAt ||
                Settings.MaintenanceState?.Reason != configuration.MaintenanceState?.Reason ||
                !Settings.TopicNames.OrderBy(pair => pair.Key).SequenceEqual(configuration.TopicNames.OrderBy(pair => pair.Key)) ||
                !Settings.AchievementAvailability.OrderBy(pair => pair.Key).SequenceEqual(configuration.AchievementAvailability.OrderBy(pair => pair.Key));
            Settings = configuration;
            if (changed) { WriteCache("settings", new CachedSettings {Features = _features, Settings = configuration}); SyncChanged?.Invoke(); }
        }

        public async Task RefreshFeaturesAsync(CancellationToken cancellation)
        {
            var flags = await SendAsync<FeatureFlag[]>("GET", "/features", null, null, cancellation);
            var next = flags.Where(flag => flag != null && !string.IsNullOrEmpty(flag.Id))
                .ToDictionary(flag => flag.Id, flag => flag.Enabled, StringComparer.Ordinal);
            if (next.Count != _features.Count || next.Any(flag => !_features.TryGetValue(flag.Key, out bool enabled) || enabled != flag.Value))
            {
                if (FeatureEnabled("practice") != next.GetValueOrDefault("practice", true))
                    NotificationRevision++;
                _features = next;
                WriteCache("settings", new CachedSettings {Features = next, Settings = Settings});
                SyncChanged?.Invoke();
            }
        }

        private static bool ReadableDuringMaintenance(string method, string path, string prefix) =>
            prefix == "/api/game" && (path.StartsWith("/auth/", StringComparison.Ordinal) || method == "GET" &&
                (path == "/settings" || path == "/features" || path == "/lesson-rules" || path == "/curriculum" ||
                 path == "/sync-status" || path == "/me/sync-status")) ||
            prefix == "/api/learner" && method == "GET" && path == "/game-notifications";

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
            var session = _session;
            await WaitForStateTurnAsync(cancellation);
            try
            {
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                var rules = await SendAsync<LessonRule[]>("GET", "/lesson-rules", session, null, cancellation);
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                progress.ApplyLessonRules(rules);
                WriteCache("lessons", rules);
            }
            finally { _stateRequests.RemoveFirst(); }
        }

        public async Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để mở bài giao.", 401);
            var query = "?assignmentId=" + Uri.EscapeDataString(launch.AssignmentId) +
                "&lessonId=" + Uri.EscapeDataString(launch.LessonId) + "&stage=" + launch.AssignmentStage;
            // This GET only checks access. Only the POST with the original key can retire it.
            if (starting && !HasPendingLessonChallenge(launch.AssignmentId, launch.LessonId, launch.AssignmentStage))
                query += "&starting=true";
            await SendAsync<object>("GET", "/me/assignment-lesson-access" + query, session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
        }

        public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) =>
            SendClassroomAsync<LearnerClassroom[]>(ClassroomSession(), "GET", "/classes", null, cancellation);

        public async Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation)
        {
            var classroom = await SendClassroomAsync<LearnerClassroom>(ClassroomSession(), "POST", "/classes/join", new { code }, cancellation);
            _ = SyncAsync(refresh: true);
            return classroom;
        }

        public Task LeaveClassroomAsync(string classroomId, CancellationToken cancellation) =>
            SendClassroomAsync<object>(ClassroomSession(), "DELETE", ClassroomPath(classroomId), null, cancellation);

        public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) =>
            SendClassroomAsync<ClassroomAssignment[]>(ClassroomSession(), "GET", ClassroomAssignmentsPath(classroomId), null, cancellation);

        public async Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation)
        {
            var rows = await SendClassroomAsync<GameNotification[]>(ClassroomSession(), "GET",
                "/game-notifications", null, cancellation);
            if (rows == null) throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return rows.Where(row => row?.IsSupported == true).ToArray();
        }

        public Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation) =>
            SendClassroomAsync<ChallengeSetFeedback>(ClassroomSession(), "GET",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback", null, cancellation);

        public Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation) =>
            SendClassroomAsync<BubbleReplay>(ClassroomSession(), "POST",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback/bubble-replay", null, cancellation);

        public async Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId, CancellationToken cancellation)
        {
            var results = await SendClassroomAsync<ClassroomQuizResult[]>(ClassroomSession(), "GET",
                QuizPath(quizId) + "/attempts", null, cancellation);
            if (results == null || results.Any(result => !ValidQuizResult(result, quizId)))
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return results;
        }

        public async Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
            CancellationToken cancellation)
        {
            var session = ClassroomSession();
            var assignments = await SendClassroomAsync<ClassroomAssignment[]>(session, "GET",
                ClassroomAssignmentsPath(classroomId), null, cancellation);
            // Danh sách bài giao đang hoạt động là nguồn xác định trạng thái chính thức. Endpoint chi tiết cũng có thể trả về bài kiểm tra đã đóng.
            if (!assignments.Any(assignment => assignment != null && assignment.Id == quizId && assignment.IsUnarchivedQuiz))
                throw QuizUnavailable();

            var quiz = await SendClassroomAsync<ClassroomAssignment>(session, "GET", QuizPath(quizId), null, cancellation);
            if (!quiz.IsUnarchivedQuiz || quiz.Id != quizId || quiz.ClassroomId != classroomId)
                throw QuizUnavailable();
            return quiz;
        }

        public async Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
            CancellationToken cancellation)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));
            // Thử lại với cùng ID có thể nhận được kết quả đã lưu, kể cả khi bài kiểm tra đã đóng.
            var result = await SendClassroomAsync<ClassroomQuizResult>(ClassroomSession(), "POST",
                QuizPath(quizId) + "/attempts", submission, cancellation);
            if (!ValidQuizResult(result, quizId))
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            _ = SyncAsync(refresh: true);
            return result;
        }

        private static bool ValidQuizResult(ClassroomQuizResult result, string quizId) =>
            result != null && result.AssignmentId == quizId && !string.IsNullOrEmpty(result.Id) && result.Total >= 1 &&
            result.CorrectCount >= 0 && result.CorrectCount <= result.Total && result.ScorePercent is >= 0 and <= 100;

        private static string ClassroomPath(string classroomId) => "/classes/" + Uri.EscapeDataString(classroomId);
        private static string ClassroomAssignmentsPath(string classroomId) => ClassroomPath(classroomId) + "/assignments";

        private static string QuizPath(string quizId) => "/assignments/" + Uri.EscapeDataString(quizId);

        private static GameServiceException QuizUnavailable() =>
            new GameServiceException("Bài trắc nghiệm chưa mở hoặc đã đóng.", 409);

        private AuthSession ClassroomSession()
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để mở lớp học.", 401);
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            return session;
        }

        private async Task<T> SendClassroomAsync<T>(AuthSession session, string method, string path, object body,
            CancellationToken cancellation)
        {
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            var result = await SendAsync<T>(method, path, session, body, cancellation, "/api/learner");
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            return result;
        }

        private const string PendingConnectionError = "PENDING_CONNECTION_ERROR";
        private readonly System.Random _uploadSchedule = new(Guid.NewGuid().GetHashCode());

        private static bool RetryableUpload(string method, string path, bool connectionError, long responseCode) =>
            connectionError && responseCode <= 0 &&
            (method == "PUT" && path.StartsWith("/me/learning-attempts/", StringComparison.Ordinal) ||
             method == "POST" && path == "/me/completions");

        private bool RetryStillCurrent(AuthSession session, int backgroundVersion, string file, string payload)
        {
            if (!ReferenceEquals(session, _session) || !InForeground || backgroundVersion != _backgroundVersion ||
                Settings.Maintenance || RequiresSignIn() || _deferredWrites.ContainsKey(file) ||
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
            catch (GameServiceException error) when (error.StatusCode <= 0 && error.Code == PendingConnectionError)
            {
                // Stay in the serial queue. Reuse the same attempt ID once, never replay
                // a superseded checkpoint or an unrelated POST such as a recommendation.
                if (!RetryStillCurrent(session, foreground, file, payload)) throw;
                double retryAt = Time.realtimeSinceStartupAsDouble +
                    AccountRefreshPolicy.RetryInterval((float)_uploadSchedule.NextDouble(), 1, 0);
                while (Time.realtimeSinceStartupAsDouble < retryAt)
                {
                    await Awaitable.NextFrameAsync();
                    if (!ReferenceEquals(session, _session) || !InForeground || foreground != _backgroundVersion) throw;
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
                var acknowledgement = await SendAsync<LogAcknowledgement>("PUT",
                    "/me/learning-attempts/" + gameplayId.ToString("D") + "?format=gameplay-v1", session, gameplay.Log);
                var last = gameplay.Log.Events.LastOrDefault();
                // Phản hồi xác nhận chứa điểm của cả lượt làm. Điểm từng chặng nằm trong sự kiện tương ứng.
                RequireLogAcknowledgement(acknowledgement, gameplay.Log.Events.Count,
                    last?.Kind == "completed" ? last.ClientTimeScore : null);
                if (ReferenceEquals(_session, session) && gameplay.Log.Source == "map" && gameplay.Log.AssignmentId == null)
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
                if (ReferenceEquals(_session, session))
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
            var ack = await SendAsync<LogAcknowledgement>("PUT", "/me/learning-attempts/" + bubbleId, session, attempt.Log);
            if (!ReferenceEquals(_session, session)) return;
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
                if (ReferenceEquals(_session, session))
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
                    if (!ReferenceEquals(_session, session)) return;
                    var next = await SendAsync<BubbleNextAction>("POST", "/me/bubble-next-actions/" + bubbleId, session);
                    if (ReferenceEquals(_session, session)) _progress.SetBubbleNextAction(next);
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

        private bool RequiresSignIn()
        {
            var session = _session;
            if (session != null && session.ExpiresAtUnixMs <= ServerNow.ToUnixTimeMilliseconds())
                InvalidateSession(session, SignInAgain);
            return _reauthenticate;
        }

        private void InvalidateSession(AuthSession session, string message)
        {
            if (!ReferenceEquals(_session, session) || _reauthenticate) return;
            _reauthenticate = true;
            SetStatus(message);
            SessionInvalidated?.Invoke(message);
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
            if (state.LessonRules != null) WriteCache("lessons", state.LessonRules);
        }

        private async Task<GameState> UpdateStateAsync(AuthSession session, string method, string path, object body = null,
            CancellationToken cancellation = default)
        {
            // Áp dụng thay đổi hồ sơ và phản hồi tiến độ theo thứ tự yêu cầu.
            await WaitForStateTurnAsync(cancellation);
            try
            {
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
                var state = await SendAsync<GameState>(method, path, session, body, cancellation);
                if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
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

        private async Task<T> SendAsync<T>(string method, string path, AuthSession session, object body = null,
            CancellationToken cancellation = default, string apiPrefix = "/api/game", string csrfToken = null)
        {
            cancellation.ThrowIfCancellationRequested();
            if (Settings.Maintenance && !ReadableDuringMaintenance(method, path, apiPrefix))
                throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.", 503, "MAINTENANCE");
            if (session != null && session.ExpiresAtUnixMs <= ServerNow.ToUnixTimeMilliseconds())
            {
                InvalidateSession(session, SignInAgain);
                throw new GameServiceException(SignInAgain, 401);
            }
            if (!Uri.TryCreate(_apiBase, UriKind.Absolute, out var address) ||
                (address.Scheme != Uri.UriSchemeHttps &&
                    !(address.Scheme == Uri.UriSchemeHttp && (address.IsLoopback || Application.isEditor || Debug.isDebugBuild))) ||
                !string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query) ||
                !string.IsNullOrEmpty(address.Fragment))
                throw new GameServiceException("Hãy cấu hình địa chỉ máy chủ HTTPS hoặc localhost trong AppConfig.");
            using var request = new UnityWebRequest(_apiBase + apiPrefix + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15,
                redirectLimit = 0
            };
            if (session != null) request.SetRequestHeader("Authorization", "Bearer " + session.AccessToken);
            if (csrfToken != null)
            {
                request.SetRequestHeader("X-XSRF-TOKEN", csrfToken);
                // UnityWebRequest gửi cookie XSRF-TOKEN nhận được từ yêu cầu GET trước đó.
            }
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body, Json)));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            var operation = request.SendWebRequest();
            while (!operation.isDone) await Awaitable.NextFrameAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (request.result != UnityWebRequest.Result.Success)
            {
                if (apiPrefix == "/api/game" && RetryableUpload(method, path,
                    request.result == UnityWebRequest.Result.ConnectionError, request.responseCode))
                    throw new GameServiceException("Không kết nối được máy chủ. Hãy kiểm tra kết nối và thử lại.",
                        request.responseCode, PendingConnectionError);
                ApiError error = null;
                try { error = JsonConvert.DeserializeObject<ApiError>(request.downloadHandler.text, Json); }
                catch (JsonException) { }
                string message = ErrorMessage(error);
                if (request.responseCode == 503 && error?.Code == "MAINTENANCE")
                {
                    Settings.Maintenance = true;
                    Settings.MaintenanceState = error.Maintenance ?? new MaintenanceState {Enabled = true, Reason = message};
                    WriteCache("settings", new CachedSettings {Features = _features, Settings = Settings});
                    SyncChanged?.Invoke();
                }
                bool accountLocked = GameServiceException.IsAccountLock(error?.Code);
                if (session != null && (request.responseCode == 401 || (request.responseCode == 403 && accountLocked)))
                {
                    message = accountLocked ? message ?? SignInAgain : SignInAgain;
                    InvalidateSession(session, message);
                }
                throw new GameServiceException(message ?? (request.responseCode == 0
                    ? "Không kết nối được máy chủ. Hãy kiểm tra kết nối và thử lại."
                    : $"Máy chủ từ chối yêu cầu ({request.responseCode})."), request.responseCode, error?.Code);
            }
            // Registration and reset can run before the first sync-status response.
            // Use the HTTP clock only until a precise server time is available.
            if (DateTimeOffset.TryParseExact(request.GetResponseHeader("Date"), "r",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var responseTime))
                CalibrateClock(responseTime, precise: false);
            if (request.responseCode == 204) return default;
            try
            {
                var value = JsonConvert.DeserializeObject<T>(request.downloadHandler.text, Json);
                if (value != null) return value;
            }
            catch (JsonException) { }
            throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
        }

        private static string ErrorMessage(ApiError error)
        {
            if (error?.Errors == null) return error?.Message;
            foreach (var (field, detail) in error.Errors)
                if (!string.IsNullOrWhiteSpace(detail) && error.Message == $"{field}: {detail}")
                    return detail;
            return error.Message;
        }

        private sealed class AuthResponse
        {
            public string UserId { get; set; }
            public string FullName { get; set; }
            public string Role { get; set; }
            public string Token { get; set; }
            public string TokenType { get; set; }
            public long ExpiresIn { get; set; }
            public long? ExpiresAt { get; set; }
            public string Email { get; set; }
            public string OnboardingToken { get; set; }
            public DateTimeOffset? OnboardingExpiresAt { get; set; }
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
        private sealed class PracticeExercisesResponse
        {
            public PracticeExercise[] Exercises { get; set; }
        }
        private sealed class ProfileResponse
        {
            public string Name { get; set; }
            public string Avatar { get; set; }
            public string AvatarImage { get; set; }
            public string[] PracticeDays { get; set; }
        }
        private sealed class IssuedAttempt
        {
            public string ClientAttemptId { get; set; }
            public int TimeLimitSeconds { get; set; }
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
        private sealed class CachedSettings
        {
            public GameSettings Settings { get; set; }
            public Dictionary<string, bool> Features { get; set; }
        }

        private sealed class FeatureFlag
        {
            public string Id { get; set; }
            public bool Enabled { get; set; }
        }

        private sealed class ApiError
        {
            public MaintenanceState Maintenance { get; set; }
            public string Message { get; set; }
            public string Code { get; set; }
            public Dictionary<string, string> Errors { get; set; }
        }
    }
}

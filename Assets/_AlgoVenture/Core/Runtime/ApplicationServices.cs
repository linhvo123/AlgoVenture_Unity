using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public enum AppScene { Entry, WorldMap, Learning }
    public enum LearningMode { Demo, Challenge }

    public sealed class LessonLaunch
    {
        public string LessonId { get; }
        public string Title { get; }
        public LearningMode Mode { get; }
        public string AssignmentId { get; }
        public DateTimeOffset? AssignmentDeadline { get; }
        public int AssignmentStage { get; }
        public PracticeExercise PracticeExercise { get; }
        public string RecommendationId { get; }
        public AssignmentPreview Preview { get; }
        public int? DifficultyLevel { get; }
        public int? BubbleLevel => DifficultyLevel;
        public bool AdaptiveBubbleWarmup { get; }
        public bool ProgressionDemo { get; }
        public string MapExerciseId { get; }
        public string NextPlayReasonCode { get; }
        public bool IsMapLesson => AssignmentId == null && PracticeExercise == null && Preview == null && !AdaptiveBubbleWarmup;
        public LevelRecommendation LevelRecommendation { get; }
        private bool _recommendationStarted;

        public LessonLaunch(string lessonId, string title, LearningMode mode, string assignmentId = null,
            PracticeExercise practiceExercise = null, string recommendationId = null, int assignmentStage = 1,
            AssignmentPreview preview = null, int? bubbleLevel = null, bool adaptiveBubbleWarmup = false,
            LevelRecommendation levelRecommendation = null, bool progressionDemo = false, string mapExerciseId = null,
            string nextPlayReasonCode = null, DateTimeOffset? assignmentDeadline = null)
        {
            LessonId = lessonId;
            Title = title;
            Mode = mode;
            AssignmentId = assignmentId;
            AssignmentDeadline = assignmentDeadline;
            AssignmentStage = assignmentStage;
            PracticeExercise = practiceExercise;
            RecommendationId = recommendationId;
            Preview = preview;
            DifficultyLevel = bubbleLevel;
            AdaptiveBubbleWarmup = adaptiveBubbleWarmup;
            LevelRecommendation = levelRecommendation;
            ProgressionDemo = progressionDemo;
            MapExerciseId = mapExerciseId;
            NextPlayReasonCode = nextPlayReasonCode;
        }

        internal string TakeLevelRecommendation(string lesson, int level, string assignment, string owner)
        {
            if (_recommendationStarted || LevelRecommendation?.IsPlayable != true || Mode != LearningMode.Challenge ||
                assignment != null || AssignmentId != null || Preview != null || PracticeExercise != null ||
                LevelRecommendation.OwnerAccountId != null && LevelRecommendation.OwnerAccountId != owner ||
                LevelRecommendation.LessonId != lesson || LessonId != lesson || LevelRecommendation.Level != level || DifficultyLevel != level)
                return null;
            _recommendationStarted = true;
            return LevelRecommendation.Id;
        }
    }

    public interface ISceneNavigator
    {
        bool IsLoading { get; }
        Task NavigateAsync(AppScene scene);
    }

    public enum AudioCue { Tap, IslandSelect, Locked, UiOpen, UiClose, SoundOn, Achievement, Notification, AiRecommendation }

    public interface IAudioService
    {
        bool Enabled { get; set; }
        float Volume { get; set; }
        void PlayTap();
        void Play(AudioCue cue);
    }

    public interface ISceneEntryPoint
    {
        void Initialize(ApplicationServices services);
    }

    // Các dịch vụ được lắp ghép tường minh. Từng tính năng nhận các giao ước này qua tham số thay vì tự tìm singleton.
    public sealed class ApplicationServices
    {
        private readonly ProgressService _guestProgress;
        private (string ClassroomId, string AssignmentId) _classroomReturn;
        public ProgressService Progress { get; private set; }
        public ProgressService GuestProgress => _guestProgress;
        public NotificationInbox Notifications { get; } = new();
        public ISceneNavigator Navigation { get; }
        public IAuthenticationService Authentication { get; }
        public IAccountGame Account => Authentication as IAccountGame;
        public bool IsSignedIn => Account?.IsSignedIn == true;
        public PlayerProfile Profile => Account?.Profile ?? GuestProgress.GuestProfile;
        public IAudioService Audio { get; }
        public LessonLaunch PendingLesson { get; private set; }
        public Func<ProgressService, string, LessonLaunch> FindNextCurriculumLesson { get; set; }
        public Func<ProgressService, string, (string TopicId, string TopicTitle, LessonLaunch Demo)?> FindMapDemoForLesson { get; set; }
        public Func<ProgressService, LessonLaunch> FindNextJourneyDemo { get; set; }
        public Func<ProgressService, bool> IsCurriculumComplete { get; set; }
        public bool HasClassroomReturn => _classroomReturn.ClassroomId != null;
        public bool OpenLoginOnEntry { get; set; }
        public string LoginNotice { get; private set; }
        public bool AccessRevoked { get; set; }
        public bool MaintenanceActive { get; set; }

        // Xóa yêu cầu mở bài và điểm quay về lớp học khi game chuyển vào chế độ bảo trì
        public void ClearPendingLessonForMaintenance()
        {
            PendingLesson = null;
            _classroomReturn = default;
        }

        //Kiểm tra game có đang bảo trì hay không trước khi chọn bài học
        private void RequireAvailable()
        {
            if (MaintenanceActive || Account?.Settings?.Maintenance == true)
                throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.", 503, "MAINTENANCE");
        }
        public string MapNotice { get; set; }
        public event Action LoginRequested;
        public event Action<string> AchievementEarned;

        public void RequestLogin(string notice)
        {
            LoginNotice = notice;
            OpenLoginOnEntry = true;
            LoginRequested?.Invoke();
        }

        public string TakeLoginNotice()
        {
            string notice = LoginNotice;
            LoginNotice = null;
            OpenLoginOnEntry = false;
            return notice;
        }

        public LessonLaunch CurrentMapLesson => !AccessRevoked && !MaintenanceActive && PendingLesson?.IsMapLesson == true ? PendingLesson : null;

        //Gợi ý mức hoặc chặng tiếp theo của bài vừa chơi
        public int? SuggestedDifficulty(int playedLevel, bool canContinueStage)
        {
            if (AccessRevoked || PendingLesson == null) return null;
            if (CurrentMapLesson == null && ChallengeProgression.ForLesson(PendingLesson.LessonId) != ChallengeProgression.Kind.SequentialStages)
                return null;
            return ChallengeProgression.NextDifficulty(Progress, PendingLesson.LessonId, playedLevel, canContinueStage);
        }

        public LessonLaunch NextMapLesson(int playedLevel)
        {
            var request = CurrentMapLesson;
            if (request == null || !IsSignedIn || Account.Settings?.Maintenance == true ||
                !ChallengeProgression.CanOpenNextLesson(Progress, request.LessonId, playedLevel)) return null;
            return FindNextCurriculumLesson?.Invoke(Progress, request.LessonId);
        }

        public bool CanAccessLesson(string lessonId) => !MaintenanceActive && Account?.Settings?.Maintenance != true && (IsSignedIn || lessonId == "bubble");

        public bool CanAccessLesson(LessonLaunch lesson) => !MaintenanceActive && Account?.Settings?.Maintenance != true && (IsSignedIn || lesson.LessonId == "bubble" &&
            lesson.AssignmentId == null && lesson.PracticeExercise == null && lesson.RecommendationId == null &&
            lesson.Preview == null && lesson.LevelRecommendation == null && !lesson.AdaptiveBubbleWarmup);

        public async Task OpenLoginAsync(string notice = null)
        {
            if (Navigation.IsLoading) return;
            RequestLogin(notice);
            try { await Navigation.NavigateAsync(AppScene.Entry); }
            catch { TakeLoginNotice(); throw; }
        }

        public void SelectLesson(string id, string title, LearningMode mode, string assignmentId = null, int assignmentStage = 1,
            int? bubbleLevel = null, DateTimeOffset? assignmentDeadline = null)
        {
            RequireAvailable();
            PendingLesson = new LessonLaunch(id, title, mode, assignmentId, assignmentStage: assignmentStage,
                bubbleLevel: bubbleLevel, assignmentDeadline: assignmentDeadline);
        }
        public void SelectPracticeLesson(PracticeExercise exercise, string recommendationId = null, string assignmentId = null)
        {
            RequireAvailable();
            PendingLesson = new LessonLaunch(exercise.LessonId, exercise.Title, LearningMode.Challenge,
                assignmentId, exercise, recommendationId);
        }

        public void SelectMapLesson(LessonLaunch lesson)
        {
            RequireAvailable();
            if (lesson?.IsMapLesson != true) throw new ArgumentException("Expected a map lesson.", nameof(lesson));
            PendingLesson = lesson;
        }

        public void SelectAdaptiveBubbleWarmup(string title)
        {
            RequireAvailable();
            PendingLesson = new LessonLaunch("bubble", title, LearningMode.Challenge, adaptiveBubbleWarmup: true);
        }

        public bool CanSelectLevelRecommendation(LevelRecommendation recommendation)
        {
            if (!IsSignedIn || Account.CanJoinClassrooms != true || !Account.FeatureEnabled("adaptive") || AccessRevoked || MaintenanceActive || Account.Settings?.Maintenance == true ||
                recommendation?.IsPlayable != true || !Progress.LessonPublished(recommendation.LessonId) ||
                Progress.HasServerMapProgress && !Progress.HasMapLessonAccess(recommendation.LessonId) ||
                recommendation.OwnerAccountId != null && recommendation.OwnerAccountId != Account.AccountId) return false;
            if (recommendation.LessonId == "bubble" && recommendation.Level == 2 &&
                !Progress.CanSelectDifficulty("bubble", recommendation.Level)) return false;
            return recommendation.Level >= Progress.LessonDifficulty(recommendation.LessonId, 0) ||
                Progress.IsDifficultyCleared(recommendation.LessonId, recommendation.Level);
        }

        public bool SelectLevelRecommendation(LevelRecommendation recommendation, string title)
        {
            if (!CanSelectLevelRecommendation(recommendation)) return false;
            PendingLesson = recommendation.ToLaunch(title);
            return true;
        }

        public void SetClassroomReturn(string classroomId, string assignmentId) => _classroomReturn = (classroomId, assignmentId);

        public (string ClassroomId, string AssignmentId) TakeClassroomReturn()
        {
            var destination = _classroomReturn;
            _classroomReturn = default;
            return destination;
        }

        public void SelectPreviewLesson(AssignmentPreview preview, string lessonId, string title)
        {
            RequireAvailable();
            PendingLesson = new LessonLaunch(lessonId, title, LearningMode.Challenge, preview: preview);
        }

        public void SetSoundEnabled(bool enabled)
        {
            Progress.SetSoundEnabled(enabled);
            Audio.Enabled = enabled;
            if (enabled) Audio.Play(AudioCue.SoundOn);
        }

        public ApplicationServices(ProgressService progress, ISceneNavigator navigation,
            IAuthenticationService authentication, IAudioService audio)
        {
            Progress = _guestProgress = progress ?? throw new ArgumentNullException(nameof(progress));
            Navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
            Authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
        }

        public async Task SignInAsync(AuthSession session, CancellationToken cancellation, bool newAccount = false)
        {
            if (Account == null) throw new AuthenticationUnavailableException();
            Progress = await Account.OpenAsync(session, cancellation);
            if (Account is IGuestBubbleTransfers transfers)
                ConfirmGuestBubbleTransfer(transfers.RegisteredGuestTrialId);
            Audio.Enabled = Progress.SoundEnabled;
            if (newAccount && Account is IAttemptResults results && results.Achievements.Any(badge => badge.Id == "account"))
                AchievementEarned?.Invoke("account");
            _ = Account.SyncAsync();
        }

        public void RecordLocalAchievements(long eligible)
        {
            long earned = Progress.RecordLocalAchievements(eligible, Account?.Settings);
            for (int i = 0; i < AchievementCatalog.Definitions.Count; i++)
            {
                if ((earned & (1L << i)) != 0) AchievementEarned?.Invoke(AchievementCatalog.Definitions[i].Id);
            }
        }

        public void ConfirmGuestBubbleTransfer(Guid? trialId)
        {
            if (trialId is not Guid transferred) return;
            try { _guestProgress.RetireGuestBubbleTrial(transferred); }
            catch (IOException) { /* Đăng ký đã thành công. Thử lại ở lần đăng nhập sau. */ }
            catch (UnauthorizedAccessException) { /* Giữ bản lưu cục bộ cho đến khi có thể cập nhật. */ }
        }

        public Task SignOutAsync()
        {
            Notifications.SetOwner(null);
            Progress = _guestProgress;
            Audio.Enabled = Progress.SoundEnabled;
            PendingLesson = null;
            _classroomReturn = default;
            return Account?.CloseAsync() ?? Task.CompletedTask;
        }
    }

    public interface IAuthenticationService
    {
        Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation);
        Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation);
    }

    // Thông tin xác thực của phiên chỉ nằm trong bộ nhớ. Kiểu này không dùng để lưu dữ liệu xuống đĩa.
    public sealed class AuthSession
    {
        public string UserId { get; }
        public string DisplayName { get; }
        public string AccessToken { get; }
        public long ExpiresAtUnixMs { get; }
        public string Role { get; }

        public AuthSession(string userId, string displayName, string accessToken, long expiresAtUnixMs = long.MaxValue,
            string role = "LEARNER")
        {
            UserId = userId;
            DisplayName = displayName;
            AccessToken = accessToken;
            ExpiresAtUnixMs = expiresAtUnixMs;
            Role = role;
        }
    }

    public sealed class AuthenticationUnavailableException : Exception
    {
        public AuthenticationUnavailableException() : base("Tính năng tài khoản hiện chưa khả dụng. Hãy thử lại sau.") { }
    }
}

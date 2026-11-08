using System;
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
        public LessonLaunch(string lessonId,string title,LearningMode mode)
        { LessonId=lessonId;Title=title;Mode=mode; }
    }

    public interface ISceneNavigator
    {
        bool IsLoading { get; }
        Task NavigateAsync(AppScene scene);
    }

    public enum AudioCue { Tap, IslandSelect, Locked, UiOpen, UiClose, SoundOn }

    public interface IAudioService
    {
        bool Enabled { get; set; }
        void PlayTap();
        void Play(AudioCue cue);
    }

    public interface ISceneEntryPoint
    {
        void Initialize(ApplicationServices services);
    }

    // Composition is explicit. Features receive these contracts; they do not locate singletons.
    public sealed class ApplicationServices
    {
        public ProgressService Progress { get; }
        public ISceneNavigator Navigation { get; }
        public IAuthenticationService Authentication { get; }
        public IAudioService Audio { get; }
        public LessonLaunch PendingLesson { get; private set; }
        public void SelectLesson(string id,string title,LearningMode mode) => PendingLesson = new LessonLaunch(id,title,mode);

        public ApplicationServices(ProgressService progress, ISceneNavigator navigation,
            IAuthenticationService authentication, IAudioService audio)
        {
            Progress = progress ?? throw new ArgumentNullException(nameof(progress));
            Navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
            Authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
            Audio = audio ?? throw new ArgumentNullException(nameof(audio));
        }
    }

    public interface IAuthenticationService
    {
        Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation);
        Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation);
    }

    // Session credentials are memory-only; this type is intentionally not a save-data object.
    public sealed class AuthSession
    {
        public string UserId { get; }
        public string DisplayName { get; }
        public string AccessToken { get; }

        public AuthSession(string userId, string displayName, string accessToken)
        {
            UserId = userId;
            DisplayName = displayName;
            AccessToken = accessToken;
        }
    }

    public sealed class AuthenticationUnavailableException : Exception
    {
        public AuthenticationUnavailableException() : base("Tính năng tài khoản hiện chưa khả dụng. Hãy thử lại sau.") { }
    }
}

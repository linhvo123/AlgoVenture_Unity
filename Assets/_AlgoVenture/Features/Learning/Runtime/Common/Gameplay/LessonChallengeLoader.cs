using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.UI;
using TMPro;
using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    // Mỗi bài có một yêu cầu có thể hủy. Lớp phủ chặn thao tác và đồng hồ của bài vẫn tạm dừng.
    public sealed class LessonChallengeLoader : MonoBehaviour
    {
        private MonoBehaviour _owner;
        private TMP_FontAsset _font;
        private Action _back;
        private LessonLaunch _launch;
        private CancellationTokenSource _request;
        private FoxLoadingScreen.LessonLoading _overlay;
        public bool Loading { get; private set; }

        public static void Configure(MonoBehaviour owner, TMP_FontAsset font, Action back, LessonLaunch launch)
        {
            var loader = owner.gameObject.AddComponent<LessonChallengeLoader>();
            loader._owner = owner;
            loader._font = font;
            loader._back = back;
            loader._launch = launch;
        }

        public static void Run(MonoBehaviour owner, IAccountGame account, string lesson, int level,
            string assignment, bool required, Action<LessonChallenge> ready,
            Func<CancellationToken, Task<LessonChallenge>> request = null)
        {
            var loader = owner.GetComponent<LessonChallengeLoader>();
            bool issueChallenge = required && account?.IsSignedIn == true;
            loader.Cancel(keepOverlay: issueChallenge);
            if (!issueChallenge) { ready(null); return; }
            if (assignment != null && ClassroomReplay.Supports(lesson))
                owner.GetComponent<GameplayTelemetry>()?.End("abandoned", "restart");
            loader._request = new CancellationTokenSource();
            loader.Loading = true;
            owner.enabled = false;
            loader.ShowOverlay();
            var recommended = RecommendedRequest(loader._launch, account, lesson, level, assignment);
            _ = loader.LoadAsync(recommended ?? request ?? (cancellation => account.IssueLessonChallengeAsync(lesson, level, assignment, cancellation)),
                ready, assignment == null ? () => Run(owner, account, lesson, level, assignment, required, ready, request) : null,
                loader._request.Token);
        }

        internal static Func<CancellationToken, Task<LessonChallenge>> RecommendedRequest(
            LessonLaunch launch, IAccountGame account, string lesson, int level, string assignment)
        {
            int mapLevel = lesson.StartsWith("linked-", StringComparison.Ordinal) ? level - 1 : level;
            return launch?.MapExerciseId != null && launch.LessonId == lesson && launch.DifficultyLevel == mapLevel &&
                assignment == null && account is INextPlayAccount nextPlay
                ? token => nextPlay.IssueRecommendedExerciseAsync(lesson, mapLevel, launch.MapExerciseId, token) : null;
        }

        private async Task LoadAsync(Func<CancellationToken, Task<LessonChallenge>> request, Action<LessonChallenge> ready,
            Action retry, CancellationToken cancellation)
        {
            try
            {
                var challenge = await request(cancellation);
                if (cancellation.IsCancellationRequested || !this || !_owner) return;
                ready(challenge);
                Loading = false;
                _owner.enabled = true;
                _overlay.Hide();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (cancellation.IsCancellationRequested || !this) return;
                _overlay.ShowError(error is GameServiceException ? error.Message : "Chưa tải được lượt chơi.", retry);
            }
        }

        private void ShowOverlay()
        {
            _overlay ??= new FoxLoadingScreen.LessonLoading(transform, () => { Cancel(); _back?.Invoke(); }, _font);
            _overlay.Show(FoxLoadingScreen.LessonMessage);
        }

        private void Cancel(bool keepOverlay = false)
        {
            _request?.Cancel(); _request?.Dispose(); _request = null;
            Loading = false;
            if (!keepOverlay) _overlay?.Hide();
            if (_owner) _owner.enabled = true;
        }
        private void OnDestroy() => Cancel();
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Features.WorldMap
{
    // Một lần mở bài chỉ dùng tiến độ của phiên đã bắt đầu yêu cầu.
    internal sealed class MapLessonPreparation
    {
        private readonly ApplicationServices _services;
        private readonly CurriculumCatalog _catalog;
        private readonly LessonDefinition _lesson;
        private readonly IAccountGame _account;
        private readonly CancellationToken _cancellation;
        internal ProgressService Progress { get; }

        internal MapLessonPreparation(ApplicationServices services, CurriculumCatalog catalog,
            LessonDefinition lesson, CancellationToken cancellation)
        {
            _services = services;
            _catalog = catalog;
            _lesson = lesson;
            _account = services.Account;
            Progress = services.Progress;
            _cancellation = cancellation;
        }

        internal bool IsCurrent => !_cancellation.IsCancellationRequested && !_services.AccessRevoked &&
            ReferenceEquals(Progress, _services.Progress);

        private void CheckContext()
        {
            _cancellation.ThrowIfCancellationRequested();
            if (!IsCurrent || _services.Navigation.IsLoading) throw new OperationCanceledException();
        }

        internal bool CanChooseLevel(int level) => IsCurrent && !_services.Navigation.IsLoading &&
            _services.CanAccessLesson(_lesson.id) && _catalog.CanPlayLesson(Progress, _lesson) &&
            Progress.CanSelectDifficulty(_lesson.id, level);

        // Chốt lượt thắng trước khi tạo các lựa chọn, kể cả khi người chơi vừa rời màn kết quả.
        internal async Task ResolvePendingWinAsync(Action onPending = null)
        {
            if (_account is not IMapLessonResume resume || !resume.HasPendingMapWin(_lesson.id)) return;
            onPending?.Invoke();
            await resume.ResolvePendingMapWinsAsync(_lesson.id, _cancellation);
            CheckContext();
        }

        internal async Task PrepareAsync(LearningMode mode, int? level, PracticeExercise exercise)
        {
            if (_account != null)
            {
                try { await _account.RefreshLessonRulesAsync(Progress, _cancellation); }
                catch (GameServiceException error) when (error.StatusCode == 0 && _account.FeatureEnabled("offline"))
                {
                    // Chỉ dùng quy tắc đã lưu nếu cho phép chơi ngoại tuyến.
                }
            }
            CheckContext();
            if (_account?.Settings.Maintenance == true)
                throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.");
            if (!_catalog.CanPlayLesson(Progress, _lesson))
                throw new GameServiceException(!Progress.LessonPublished(_lesson.id) ? LessonRule.MaintenanceNotice
                    : "Bài học hiện chưa được mở.");
            if (mode == LearningMode.Challenge && !level.HasValue && exercise == null)
                await ResolvePendingWinAsync();
        }
    }
}

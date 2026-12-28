using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using static AlgoVenture.Infrastructure.ProgressSync.WinRecovery;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService
    {
        public Task<LessonChallenge> IssueLessonChallengeAsync(string lessonId, int level,
            string assignmentId, CancellationToken cancellation) =>
            IssueLessonChallenge(lessonId, level, assignmentId, cancellation);

        public Task<LessonChallenge> IssueRecommendedExerciseAsync(string lessonId, int level, string exerciseId,
            CancellationToken cancellation)
        {
            if (SupportsMapCourse(lessonId))
                return IssueMapCourseChallenge(lessonId, cancellation, level + 1, exerciseId);
            int requestLevel = lessonId.StartsWith("linked-", StringComparison.Ordinal) ? level + 1 : level;
            return IssueLessonChallenge(lessonId, requestLevel, null, cancellation, exerciseId);
        }

        private async Task<LessonChallenge> IssueLessonChallenge(string lessonId, int level,
            string assignmentId, CancellationToken cancellation, string exerciseId = null)
        {
            // Nút tăng độ khó ở bảng kết quả có thể mở thẳng lượt mới, bỏ qua màn hình bản đồ.
            if (assignmentId == null && exerciseId == null && level > 0 &&
                ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties &&
                _progress?.HasVerifiedMapDifficulty(lessonId, level - 1) != true)
                await ResolvePendingMapWinsAsync(lessonId, cancellation);

            // Giữ bước xác thực dữ liệu API có kiểu rõ ràng và dùng chung cơ chế hủy, tải cho các giao diện bài học.
            return await _challenges.IssueLessonChallengeAsync(lessonId, level, assignmentId, cancellation, exerciseId);
        }
    }
}

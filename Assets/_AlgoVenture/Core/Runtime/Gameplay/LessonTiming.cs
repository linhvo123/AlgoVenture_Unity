using System;

namespace AlgoVenture.Core
{
    public static class LessonTiming
    {
        // Tỉ lệ phạt tích lũy theo số lỗi, tính trên giới hạn thời gian ban đầu.
        private static readonly int[] PenaltyPercent = { 0, 5, 15, 35, 75, 155 };
        private const int MaximumTimeScore = 1000;

        public static int TimeScore(int remainingSeconds, float limit) =>
            limit > 0 ? (int)Math.Clamp(Math.Floor(MaximumTimeScore * (double)remainingSeconds / limit),
                0, MaximumTimeScore) : 0;

        /// <summary>Thời gian đã trôi qua cộng phần phạt, có thể vượt giới hạn của lượt.</summary>
        public static float GetElapsedWithPenalty(float elapsed, float limit, int mistakes) =>
            elapsed + limit * PenaltyPercent[Math.Min(mistakes, 5)] / 100f;

        /// <summary>Thời gian tính cả phần phạt, tối đa bằng giới hạn của lượt.</summary>
        public static float GetCappedElapsedWithPenalty(float elapsed, float limit, int mistakes) =>
            Math.Min(limit, GetElapsedWithPenalty(elapsed, limit, mistakes));

        // Giữ hai tên cũ cho mã đang sử dụng API trước khi đổi tên.
        public static float Charged(float elapsed, float limit, int mistakes) =>
            GetElapsedWithPenalty(elapsed, limit, mistakes);

        public static float Used(float elapsed, float limit, int mistakes) =>
            GetCappedElapsedWithPenalty(elapsed, limit, mistakes);

        public static float Remaining(float elapsed, float limit, int mistakes) =>
            limit - GetCappedElapsedWithPenalty(elapsed, limit, mistakes);

        public static bool Expired(float elapsed, float limit, int mistakes) =>
            GetElapsedWithPenalty(elapsed, limit, mistakes) >= limit;

        public static int StarsForScore(int score) =>
            score >= 800 ? 3 : score >= 500 ? 2 : 1;

        public static int Stars(float elapsed, float limit, int mistakes)
        {
            if (Expired(elapsed, limit, mistakes)) return 0;
            return StarsForScore(TimeScore((int)Math.Ceiling(Remaining(elapsed, limit, mistakes)), limit));
        }
    }
}

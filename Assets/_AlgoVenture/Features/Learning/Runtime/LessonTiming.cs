using System;

namespace AlgoVenture.Features.Learning
{
    internal static class LessonTiming
    {
        // Cumulative shares of the original limit after each mistake.
        private static readonly int[] PenaltyPercent = { 0, 5, 15, 35, 75, 155 };

        internal static float Charged(float elapsed, float limit, int mistakes) =>
            elapsed + limit * PenaltyPercent[Math.Min(mistakes, 5)] / 100f;

        internal static float Used(float elapsed, float limit, int mistakes) =>
            Math.Min(limit, Charged(elapsed, limit, mistakes));

        internal static float Remaining(float elapsed, float limit, int mistakes) =>
            limit - Used(elapsed, limit, mistakes);

        internal static bool Expired(float elapsed, float limit, int mistakes) =>
            Charged(elapsed, limit, mistakes) >= limit;

        internal static int Stars(float elapsed, float limit, int mistakes)
        {
            float used = Charged(elapsed, limit, mistakes);
            if (used >= limit) return 0;
            if (used <= limit / 5f) return 3;
            return used <= limit / 2f ? 2 : 1;
        }
    }
}

using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal static class ArraySwapPath
    {
        internal static void Sample(float progress, int distance, float tileWidth, float tileHeight, float stageHeight,
            out float horizontal, out float arc, out float scale)
        {
            horizontal = Mathf.SmoothStep(0, 1, progress);
            arc = Mathf.Sin(horizontal * Mathf.PI) * Mathf.Clamp(tileWidth * .55f, 18, 78);
            scale = 1;
            if (distance <= 1) return;

            const float clearance = 8;
            float flyingHeight = Mathf.Min(tileHeight, stageHeight / 2 - tileHeight / 2 - 2 * clearance);
            float lift = Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1 - progress) / .2f);
            arc = ((tileHeight + flyingHeight) / 2 + clearance) * lift;
            scale = Mathf.Lerp(1, flyingHeight / tileHeight, lift);
            // Complete the lift before crossing the intervening tiles.
            horizontal = Mathf.SmoothStep(0, 1, (progress - .17f) / .66f);
        }
    }
}

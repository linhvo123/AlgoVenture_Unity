using UnityEngine;

namespace AlgoVenture.Features.Learning
{
    internal readonly struct ArrayTileLift
    {
        private const float LiftDuration = .7f;
        private readonly float _delay;
        private readonly float _stagger;

        internal int FirstSlot { get; }
        internal int SlotCount { get; }
        internal float Duration => SlotCount == 0 ? 0 : _delay + (SlotCount - 1) * _stagger + LiftDuration;

        internal ArrayTileLift(int firstSlot, int slotCount, float delay = 0, float stagger = 0)
        {
            FirstSlot = firstSlot;
            SlotCount = slotCount;
            _delay = delay;
            _stagger = stagger;
        }

        internal float Offset(int slot, float elapsed, float tileHeight)
        {
            int index = slot - FirstSlot;
            if (index < 0 || index >= SlotCount) return 0;
            float time = elapsed - _delay - index * _stagger;
            if (time <= 0 || time >= LiftDuration) return 0;
            float lift = Mathf.Sin(Mathf.PI * time / LiftDuration);
            return Mathf.Min(8, tileHeight * .07f) * lift * lift;
        }
    }
}

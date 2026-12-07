using System;
using UnityEngine;

namespace AlgoVenture.UI
{
    public sealed class ScreenRouter : MonoBehaviour
    {
        [SerializeField] private UiScreen[] screens;
        public string CurrentId { get; private set; }

        public void Show(string screenId, Action<UiScreen, UiScreen> transition = null)
        {
            int matches = 0;
            UiScreen previous = null, next = null;
            foreach (UiScreen screen in screens)
            {
                if (!screen) continue;
                if (screen.Id == CurrentId) previous = screen;
                if (screen.Id != screenId) continue;
                next = screen;
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException($"Screen '{screenId}' must be registered exactly once.");
            bool animate = transition != null && previous && previous != next;
            foreach (UiScreen screen in screens)
                if (screen && (!animate || screen != previous)) screen.SetVisible(screen == next);
            CurrentId = screenId;
            if (animate) transition(previous, next);
        }
    }
}

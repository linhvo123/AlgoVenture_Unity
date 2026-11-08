using System;
using UnityEngine;

namespace AlgoVenture.UI
{
    public sealed class ScreenRouter : MonoBehaviour
    {
        [SerializeField] private UiScreen[] screens;
        public string CurrentId { get; private set; }

        public void Show(string screenId)
        {
            int matches = 0;
            foreach (UiScreen screen in screens) if (screen && screen.Id == screenId) matches++;
            if (matches != 1) throw new InvalidOperationException($"Screen '{screenId}' must be registered exactly once.");
            foreach (UiScreen screen in screens) if (screen) screen.SetVisible(screen.Id == screenId);
            CurrentId = screenId;
        }
    }
}

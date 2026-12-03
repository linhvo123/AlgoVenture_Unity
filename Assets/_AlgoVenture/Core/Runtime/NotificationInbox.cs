using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class NotificationInbox
    {
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
        private readonly HashSet<string> _received = new(StringComparer.Ordinal);
        private readonly HashSet<(string Owner, string Id)> _aiRecommendations = new();
        private bool _hasBaseline;

        public bool ObserveAi(string owner, string id) =>
            !string.IsNullOrEmpty(owner) && !string.IsNullOrEmpty(id) && _aiRecommendations.Add((owner, id));

        public string Owner { get; private set; }
        public IEnumerable<string> Seen => _seen;

        public void SetOwner(string owner, IEnumerable<string> seen = null)
        {
            if (Owner == owner) return;
            Owner = owner;
            _seen.Clear();
            _received.Clear();
            _hasBaseline = false;
            if (seen != null) _seen.UnionWith(seen);
        }

        public (int Unread, bool PlaySound, bool SeenChanged) Update(IEnumerable<string> visibleKeys, bool open, bool feedReady)
        {
            int unread = 0;
            bool newItem = false, seenChanged = false;
            var keys = new HashSet<string>(visibleKeys, StringComparer.Ordinal);
            foreach (string key in keys)
            {
                if (feedReady && _received.Add(key) && !_seen.Contains(key)) newItem = true;
                if (open) seenChanged |= _seen.Add(key);
                else if (!_seen.Contains(key)) unread++;
            }
            bool playSound = _hasBaseline && newItem;
            _hasBaseline |= feedReady;
            return (unread, playSound, seenChanged);
        }

        public static string Key(GameNotification item)
        {
            if (item.IsMap)
                return string.IsNullOrEmpty(item.AttemptId)
                    ? $"map:{item.Kind}:{item.LessonId}:{item.Level}"
                    : AttemptKey(item.AttemptId);
            return item.IsCompleted
                ? $"assignment:{item.AssignmentId}"
                : $"timeout:{item.AssignmentId}:{item.LessonId}:{item.AttemptId}";
        }

        public static string AttemptKey(string attemptId) => "attempt:" + attemptId.ToLowerInvariant();

        public static string JourneyKey(LessonLaunch lesson) =>
            $"journey:{lesson.LessonId}:{lesson.Mode}:{lesson.DifficultyLevel}:{lesson.AssignmentStage}";
    }
}

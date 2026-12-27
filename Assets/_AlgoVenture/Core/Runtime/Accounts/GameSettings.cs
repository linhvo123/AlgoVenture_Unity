using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class MaintenanceState
    {
        public bool Enabled { get; set; }
        public string Reason { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? EstimatedEndAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }

    public sealed class GameSettings
    {
        public string PlatformName { get; set; } = "AlgoVenture";
        public bool Maintenance { get; set; }
        public MaintenanceState MaintenanceState { get; set; }
        public Dictionary<string, string> TopicNames { get; set; } = new();
        public Dictionary<string, bool> AchievementAvailability { get; set; } = new();
        public bool CanEarnAchievement(string id) => AchievementAvailability?.GetValueOrDefault(id) == true;
        public string TopicName(string id, string fallback) => TopicNames?.GetValueOrDefault(id) ?? fallback;
    }
}

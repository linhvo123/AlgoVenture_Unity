using System;
using System.Collections.Generic;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class GameState
    {
        public bool? LeaderboardEnabled { get; set; }
        public Dictionary<string, bool> Completed { get; set; }
        public string[] UnlockedTopicIds { get; set; }
        public string[] UnlockedLessonIds { get; set; }
        public string[] MapEasyPassedLessonIds { get; set; }
        public Dictionary<string, string[]> MapPassedDifficulties { get; set; }
        public Dictionary<string, Dictionary<int, int>> MapBestStars { get; set; }
        public string NewlyUnlockedLessonId { get; set; }
        public string NewlyUnlockedTopicId { get; set; }
        public Dictionary<string, int[]> LinkedLevels { get; set; }
        public Dictionary<string, string[]> MixedDifficulties { get; set; }
        public Dictionary<string, int> MapCourseStages { get; set; }
        public string[] BubbleDifficulties { get; set; }
        public Guid? GuestBubbleTrialId { get; set; }
        public BubbleNextAction BubbleNextAction { get; set; }
        public bool SelectionStarted { get; set; }
        public LessonRule[] LessonRules { get; set; }
        public OfficialAttemptScore AttemptScore { get; set; }
        public EarnedAchievement[] Achievements { get; set; }
        public EarnedAchievement[] NewAchievements { get; set; }
        public ProfileResponse Profile { get; set; }
    }
    internal sealed class ProfileResponse
    {
        public string Name { get; set; }
        public string Avatar { get; set; }
        public string AvatarImage { get; set; }
        public string[] PracticeDays { get; set; }
    }
}

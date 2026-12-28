using System;
using System.Collections.Generic;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal abstract class MapProgressResponse
    {
        public string[] MapEasyPassedLessonIds { get; set; }
        public Dictionary<string, string[]> MapPassedDifficulties { get; set; }
        public Dictionary<string, Dictionary<int, int>> MapBestStars { get; set; }
        public string[] UnlockedLessonIds { get; set; }
        public string[] UnlockedTopicIds { get; set; }
        public string NewlyUnlockedLessonId { get; set; }
        public string NewlyUnlockedTopicId { get; set; }

        internal void ApplyMapProgress(ProgressService progress)
        {
            progress.ApplyServerMapDifficulties(MapPassedDifficulties);
            progress.ApplyServerMapBestStars(MapBestStars);
            progress.ApplyServerMapProgress(MapEasyPassedLessonIds, UnlockedLessonIds, UnlockedTopicIds);
        }

        internal void ApplyUnlock(ProgressService progress, Guid attemptId) =>
            progress.ApplyServerMapUnlock(attemptId, NewlyUnlockedLessonId, NewlyUnlockedTopicId);
    }
}

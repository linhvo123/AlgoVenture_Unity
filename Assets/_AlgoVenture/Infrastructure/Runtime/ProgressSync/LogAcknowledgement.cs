using System.Collections.Generic;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class LogAcknowledgement
    {
        public string[] MapEasyPassedLessonIds { get; set; }
        public Dictionary<string, string[]> MapPassedDifficulties { get; set; }
        public Dictionary<string, Dictionary<int, int>> MapBestStars { get; set; }
        public string[] UnlockedLessonIds { get; set; }
        public string[] UnlockedTopicIds { get; set; }
        public string NewlyUnlockedLessonId { get; set; }
        public string NewlyUnlockedTopicId { get; set; }
        public int AcknowledgedSequence { get; set; }
        public int? ClientTimeScore { get; set; }
    }
}

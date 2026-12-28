using System;

namespace AlgoVenture.Core
{
    internal static class GuestBubbleProgress
    {
        internal static ProgressSnapshot StartTrial(ProgressSnapshot current, out Guid id)
        {
            if (Guid.TryParse(current.guestBubbleTrialId, out id) && id != Guid.Empty) return null;
            id = Guid.NewGuid();
            var next = current.Copy();
            next.guestBubbleTrialId = id.ToString("D");
            return next;
        }

        internal static bool HasRegistrationData(ProgressSnapshot snapshot) =>
            snapshot.bubbleLevels != 0 || !string.IsNullOrEmpty(snapshot.guestBubbleTrialId);

        internal static bool MatchesTrial(ProgressSnapshot snapshot, Guid id) =>
            Guid.TryParse(snapshot.guestBubbleTrialId, out var active) && active == id;

        internal static int BestStars(ProgressSnapshot snapshot, MapProgressState map, string lessonId, int level)
        {
            if (level is < 0 or > 2) return 0;
            if (map.TryGetBestStars(lessonId, level, out int stars)) return stars;
            return lessonId == "bubble" && snapshot.guestBubbleBestStars is { Length: 3 } guest ? guest[level] : 0;
        }

        internal static ProgressSnapshot CompleteLevel(ProgressSnapshot current, MapProgressState map,
            int level, bool recordGuestPractice, int stars)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            int completed = current.bubbleLevels | (1 << level);
            bool markLesson = (level == 0 || level == 2) && !current.completedLessonIds.Contains("bubble");
            string day = recordGuestPractice ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !current.guestPracticeDays.Contains(day);
            bool recordStars = recordGuestPractice && stars is >= 1 and <= 3 && stars > BestStars(current, map, "bubble", level);
            if (completed == current.bubbleLevels && !markLesson && !recordDay && !recordStars) return null;
            ProgressSnapshot next = current.Copy();
            next.bubbleLevels = completed;
            if (markLesson) next.completedLessonIds.Add("bubble");
            if (recordDay) next.guestPracticeDays.Add(day);
            if (recordStars) next.guestBubbleBestStars[level] = stars;
            return next;
        }
    }
}

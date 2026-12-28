using System;

namespace AlgoVenture.Core
{
    internal static class GuestProfileProgress
    {
        internal static long NewAchievements(long current, long eligible, GameSettings settings)
        {
            long earned = 0;
            for (int i = 0; i < AchievementCatalog.Definitions.Count; i++)
            {
                long flag = 1L << i;
                if ((eligible & flag) != 0 && settings?.CanEarnAchievement(AchievementCatalog.Definitions[i].Id) == true)
                    earned |= flag;
            }
            return earned & ~current;
        }

        internal static ProgressSnapshot UpdateProfile(ProgressSnapshot current, string name, string avatarImage)
        {
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (!PlayerProfile.IsValidAvatar(avatarImage)) throw new ArgumentException("Ảnh đại diện không hợp lệ.", nameof(avatarImage));
            name = name.Trim();
            avatarImage ??= "";
            if (current.guestName == name && current.guestAvatarImage == avatarImage) return null;
            ProgressSnapshot next = current.Copy();
            next.guestName = name;
            next.guestAvatarImage = avatarImage;
            return next;
        }

        internal static ProgressSnapshot CompleteLesson(ProgressSnapshot current, string lessonId,
            bool recordGuestPractice, out bool newlyCompleted)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("Lesson ID is required.", nameof(lessonId));
            newlyCompleted = !current.completedLessonIds.Contains(lessonId);
            string day = recordGuestPractice ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !current.guestPracticeDays.Contains(day);
            if (!newlyCompleted && !recordDay) return null;
            var next = current.Copy();
            if (newlyCompleted) next.completedLessonIds.Add(lessonId);
            if (recordDay) next.guestPracticeDays.Add(day);
            return next;
        }
    }
}

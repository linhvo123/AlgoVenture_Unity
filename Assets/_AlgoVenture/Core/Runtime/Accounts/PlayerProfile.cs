using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AlgoVenture.Core
{
    public sealed class PlayerProfile
    {
        private static readonly Regex AvatarFormat = new Regex(
            @"\Adata:image/(jpeg|png|webp);base64,[A-Za-z0-9+/=]+\z", RegexOptions.CultureInvariant);

        public string Name { get; }
        public bool HasCustomName { get; }
        public string Avatar { get; }
        public string AvatarImage { get; }
        public IReadOnlyList<string> PracticeDays { get; }

        public PlayerProfile(string name, string avatar, string avatarImage, IEnumerable<string> practiceDays)
        {
            HasCustomName = !string.IsNullOrWhiteSpace(name);
            Name = HasCustomName ? name : "Nhà thám hiểm";
            Avatar = avatar == "buta" ? avatar : "fox";
            AvatarImage = IsValidAvatar(avatarImage) ? avatarImage : null;
            PracticeDays = Array.AsReadOnly(practiceDays?.Where(IsPracticeDay).Distinct().OrderBy(day => day, StringComparer.Ordinal).ToArray()
                ?? Array.Empty<string>());
        }

        public static bool IsValidAvatar(string image) =>
            string.IsNullOrEmpty(image) || (image.Length <= 500000 && AvatarFormat.IsMatch(image));

        public static bool IsPracticeDay(string day) =>
            DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

        public int CurrentStreak(DateTime today)
        {
            var days = new HashSet<string>(PracticeDays, StringComparer.Ordinal);
            var cursor = today.Date;
            if (!days.Contains(DayKey(cursor)) && cursor > DateTime.MinValue) cursor = cursor.AddDays(-1);
            int streak = 0;
            while (days.Contains(DayKey(cursor)))
            {
                streak++;
                if (cursor == DateTime.MinValue) break;
                cursor = cursor.AddDays(-1);
            }
            return streak;
        }

        public bool HasThreeDayStreak() => LongestStreak() >= 3;

        public int LongestStreak()
        {
            int streak = 0;
            int longest = 0;
            DateTime? previous = null;
            foreach (string day in PracticeDays)
            {
                var current = DateTime.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                streak = previous.HasValue && (current - previous.Value).Days == 1 ? streak + 1 : 1;
                longest = Math.Max(longest, streak);
                previous = current;
            }
            return longest;
        }

        internal static string DayKey(DateTime value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}

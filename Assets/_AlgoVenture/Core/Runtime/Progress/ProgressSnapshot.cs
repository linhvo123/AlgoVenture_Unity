using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    [Serializable]
    public sealed class ProgressSnapshot
    {
        public const int CurrentVersion = 1;
        public int schemaVersion = CurrentVersion;
        public string guestName = "";
        public string guestAvatarImage = "";
        public List<string> guestPracticeDays = new List<string>();
        public long guestAchievementFlags; // Giữ khóa lưu của bốn huy hiệu ban đầu.
        public bool soundEnabled = true;
        public int bubbleLevels;
        public int[] guestBubbleBestStars = new int[3];
        public string guestBubbleTrialId;
        public BubbleNextAction bubbleNextAction;
        public bool selectionStarted;
        public int selectionLevels;
        public int insertionLevels;
        public int mergeLevels;
        public int quickLevels;
        public int searchLevels;
        public int linkedConstructionStages;
        public int linkedTraversalStages;
        public int linkedSearchStages;
        public int linkedInsertionStages;
        public int linkedDeletionStages;
        public int linkedReversalStages;
        // Dùng hai bit độ khó cục bộ cho mỗi thao tác. Mức Hard được lưu dưới dạng bài đã hoàn thành.
        public int stackLevels;
        public int queueLevels;
        public int mixedStackLevels;
        public int mixedQueueLevels;
        public int graphLevels;
        public List<string> completedLessonIds = new List<string>();

        public ProgressSnapshot Copy() => new ProgressSnapshot
        {
            schemaVersion = schemaVersion,
            guestName = guestName,
            guestAvatarImage = guestAvatarImage ?? "",
            guestPracticeDays = new List<string>(guestPracticeDays ?? new List<string>()),
            guestAchievementFlags = guestAchievementFlags,
            soundEnabled = soundEnabled,
            bubbleLevels = bubbleLevels,
            guestBubbleBestStars = guestBubbleBestStars is { Length: 3 } stars ? (int[])stars.Clone() : new int[3],
            guestBubbleTrialId = guestBubbleTrialId,
            bubbleNextAction = bubbleNextAction,
            selectionStarted = selectionStarted,
            selectionLevels = selectionLevels,
            insertionLevels = insertionLevels,
            mergeLevels = mergeLevels,
            quickLevels = quickLevels,
            searchLevels = searchLevels,
            linkedConstructionStages = linkedConstructionStages,
            linkedTraversalStages = linkedTraversalStages,
            linkedSearchStages = linkedSearchStages,
            linkedInsertionStages = linkedInsertionStages,
            linkedDeletionStages = linkedDeletionStages,
            linkedReversalStages = linkedReversalStages,
            stackLevels = stackLevels,
            queueLevels = queueLevels,
            mixedStackLevels = mixedStackLevels,
            mixedQueueLevels = mixedQueueLevels,
            graphLevels = graphLevels,
            completedLessonIds = new List<string>(completedLessonIds ?? new List<string>())
        };

        public void RetireGuestTrial(Guid id)
        {
            if (!Guid.TryParse(guestBubbleTrialId, out var active) || active != id) return;
            guestBubbleTrialId = null;
            bubbleLevels = 0;
            guestBubbleBestStars = new int[3];
            bubbleNextAction = null;
            completedLessonIds.Remove("bubble");
        }

        public void Validate()
        {
            if (schemaVersion <= 0) throw new FormatException("Invalid progress schema.");
            if (schemaVersion != CurrentVersion)
                throw new NotSupportedException($"Unsupported progress schema: {schemaVersion}. Expected {CurrentVersion}.");
            if (guestName == null || guestName.Length > 24 || completedLessonIds == null ||
                bubbleLevels < 0 || bubbleLevels > 7 || selectionLevels < 0 || selectionLevels > 7 ||
                insertionLevels < 0 || insertionLevels > 7 || mergeLevels < 0 || mergeLevels > 7 ||
                quickLevels < 0 || quickLevels > 7 || searchLevels < 0 || searchLevels > 15 ||
                linkedConstructionStages is < 0 or > 7 || linkedTraversalStages is < 0 or > 7 ||
                linkedSearchStages is < 0 or > 7 || linkedInsertionStages is < 0 or > 7 ||
                linkedDeletionStages is < 0 or > 7 || linkedReversalStages is < 0 or > 7 || stackLevels < 0 || stackLevels > 63 ||
                queueLevels < 0 || queueLevels > 63 || mixedStackLevels is < 0 or > 7 ||
                mixedQueueLevels is < 0 or > 7 || graphLevels < 0 || graphLevels > 511)
                throw new FormatException("Invalid progress data.");
            if ((guestAchievementFlags & ~AchievementCatalog.AllFlags) != 0 ||
                !PlayerProfile.IsValidAvatar(guestAvatarImage) ||
                (guestPracticeDays != null && !guestPracticeDays.TrueForAll(PlayerProfile.IsPracticeDay)))
                throw new FormatException("Invalid guest profile.");
            if (guestBubbleBestStars != null && (guestBubbleBestStars.Length is not (0 or 3) ||
                Array.Exists(guestBubbleBestStars, stars => stars is < 0 or > 3)))
                throw new FormatException("Invalid guest Bubble rating.");
            var unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in completedLessonIds)
                if (string.IsNullOrWhiteSpace(id) || !unique.Add(id)) throw new FormatException("Invalid completed lesson ID.");
        }
    }
}

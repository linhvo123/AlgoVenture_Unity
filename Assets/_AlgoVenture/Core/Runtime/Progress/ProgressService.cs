using System;
using System.Collections.Generic;
using System.IO;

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

    public interface IProgressStore
    {
        ProgressSnapshot Load();
        void Save(ProgressSnapshot snapshot);
    }

    public interface IRecoverableProgressStore : IProgressStore
    {
        bool SaveReset { get; }
        void RecordRetirement(Guid trial);
    }

    public sealed class ProgressService
    {
        private readonly IProgressStore _store;
        private ProgressSnapshot _snapshot;
        private Guid? _pendingGuestRetirement;
        private Dictionary<string, LessonRule> _lessonRules;
        private readonly Dictionary<(string Lesson, int Level), int> _mapBestStars = new();
        public string GuestName => _snapshot.guestName;
        public PlayerProfile GuestProfile => new PlayerProfile(
            _snapshot.guestName, "fox", _snapshot.guestAvatarImage, _snapshot.guestPracticeDays);
        public bool SoundEnabled => _snapshot.soundEnabled;
        public bool LocalSaveReset => _store is IRecoverableProgressStore { SaveReset: true };
        public long LocalAchievementFlags => _snapshot.guestAchievementFlags;

        public long RecordLocalAchievements(long eligible, GameSettings settings)
        {
            long updated = LocalAchievementFlags;
            for (int i = 0; i < AchievementCatalog.Definitions.Count; i++)
            {
                long flag = 1L << i;
                if ((eligible & flag) != 0 && settings?.CanEarnAchievement(AchievementCatalog.Definitions[i].Id) == true)
                    updated |= flag;
            }
            long earned = updated & ~LocalAchievementFlags;
            if (earned == 0) return 0;
            var next = _snapshot.Copy();
            next.guestAchievementFlags = updated;
            Commit(next, notify: false);
            return earned;
        }
        public int CompletedCount => _snapshot.completedLessonIds.Count;
        public int NextBubbleLevel => FirstUnclearedDifficulty("bubble", minimum: LessonDifficulty("bubble", 0)) ?? 2;
        public BubbleNextAction BubbleNextAction => _snapshot.bubbleNextAction;
        public bool SelectionStarted => _snapshot.selectionStarted || IsSelectionLevelCompleted(0) ||
            IsSelectionLevelCompleted(1) || IsSelectionLevelCompleted(2) || IsCompleted("selection");

        public void MarkSelectionStarted()
        {
            if (_snapshot.selectionStarted) return;
            var next = _snapshot.Copy();
            next.selectionStarted = true;
            Commit(next);
        }

        public void SetBubbleNextAction(BubbleNextAction action)
        {
            if (_snapshot.bubbleNextAction?.attemptId == action?.attemptId) return;
            var next = _snapshot.Copy();
            next.bubbleNextAction = action;
            Commit(next);
        }
        public int NextSelectionLevel => NextSortLevel(_snapshot.selectionLevels);
        public int NextInsertionLevel => NextSortLevel(_snapshot.insertionLevels);
        public int NextMergeLevel => NextSortLevel(_snapshot.mergeLevels);
        public int NextQuickLevel => NextSortLevel(_snapshot.quickLevels);

        private static int NextSortLevel(int levels)
        {
            for (int level = 0; level <= 2; level++)
                if (!IsLevelCompleted(levels, level)) return level;
            return 0;
        }

        public event Action Changed;

        public ProgressService(IProgressStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _snapshot = store.Load() ?? throw new FormatException("Progress store returned no snapshot.");
            _snapshot.Validate();
            _snapshot = _snapshot.Copy();
        }

        public bool IsCompleted(string lessonId) => _snapshot.completedLessonIds.Contains(lessonId);

        // Các quyền mở khóa này thuộc phiên đang đăng nhập. Máy chủ khôi phục các chủ đề đã mở khóa sau mỗi lần đăng nhập.
        private readonly HashSet<string> _earnedTopicIds = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, string> _topicUnlockAttempts = new();
        private readonly Dictionary<Guid, string> _lessonUnlockAttempts = new();
        private HashSet<string> _mapEasyPassed = new(StringComparer.Ordinal);
        private HashSet<string> _mapUnlockedLessons;
        private readonly HashSet<(string Lesson, int Level)> _verifiedMapDifficulties = new();

        public bool HasEarnedTopicAccess(string topicId) => topicId != null && _earnedTopicIds.Contains(topicId);
        public bool HasServerMapProgress => _mapUnlockedLessons != null;
        public bool HasPassedMapEasy(string lessonId) => _mapEasyPassed.Contains(lessonId);

        public bool HasVerifiedMapDifficulty(string lessonId, int level) =>
            level == 0 && HasPassedMapEasy(lessonId) || _verifiedMapDifficulties.Contains((lessonId, level));
        public bool HasMapLessonAccess(string lessonId) => _mapUnlockedLessons?.Contains(lessonId) == true;
        public IReadOnlyCollection<string> UnlockedMapLessons => (IReadOnlyCollection<string>)_mapUnlockedLessons ?? Array.Empty<string>();
        public IReadOnlyCollection<string> UnlockedMapTopics => _earnedTopicIds;

        public void ApplyServerMapProgress(IEnumerable<string> easyPassedLessonIds, IEnumerable<string> unlockedLessonIds,
            IEnumerable<string> unlockedTopicIds)
        {
            if (easyPassedLessonIds == null || unlockedLessonIds == null || unlockedTopicIds == null) return;
            var passed = new HashSet<string>(easyPassedLessonIds, StringComparer.Ordinal);
            // Yêu cầu gửi trước có thể trả về sau một lượt thắng đã xác minh. Nó không được ghi đè kết quả thắng đó.
            if (!_mapEasyPassed.IsSubsetOf(passed)) return;
            var unlocked = new HashSet<string>(unlockedLessonIds, StringComparer.Ordinal);
            var topics = new HashSet<string>(unlockedTopicIds, StringComparer.Ordinal);
            if (_mapUnlockedLessons != null && _mapEasyPassed.SetEquals(passed) && _mapUnlockedLessons.SetEquals(unlocked) &&
                _earnedTopicIds.SetEquals(topics)) return;
            _mapEasyPassed = passed;
            _mapUnlockedLessons = unlocked;
            _earnedTopicIds.Clear();
            _earnedTopicIds.UnionWith(topics);
            Changed?.Invoke();
        }

        public string UnlockedLessonForAttempt(Guid attempt) => _lessonUnlockAttempts.GetValueOrDefault(attempt);

        public void ApplyServerMapUnlock(Guid attempt, string lessonId, string topicId)
        {
            if (attempt == Guid.Empty || string.IsNullOrEmpty(lessonId) || _lessonUnlockAttempts.ContainsKey(attempt)) return;
            _lessonUnlockAttempts[attempt] = lessonId;
            if (!string.IsNullOrEmpty(topicId)) _topicUnlockAttempts[attempt] = topicId;
            Changed?.Invoke();
        }

        public string UnlockedTopicForAttempt(Guid attempt) => _topicUnlockAttempts.GetValueOrDefault(attempt);

        public void ApplyServerMapDifficulties(IReadOnlyDictionary<string, string[]> difficulties)
        {
            if (difficulties == null) return;
            bool changed = false;
            foreach (var entry in difficulties)
                foreach (var difficulty in entry.Value ?? Array.Empty<string>())
                    if (difficulty is "easy" or "medium" or "hard")
                        changed |= _verifiedMapDifficulties.Add((entry.Key, difficulty == "easy" ? 0 : difficulty == "medium" ? 1 : 2));
            if (changed) Changed?.Invoke();
        }

        public void ApplyServerMapBestStars(IReadOnlyDictionary<string, Dictionary<int, int>> ratings)
        {
            if (ratings == null) return;
            bool changed = false;
            foreach (var lesson in ratings)
            {
                if (lesson.Value == null) continue;
                foreach (var rating in lesson.Value)
                {
                    var key = (lesson.Key, rating.Key - 1);
                    if (rating.Key is < 1 or > 3 || rating.Value is < 1 or > 3 ||
                        rating.Value <= _mapBestStars.GetValueOrDefault(key)) continue;
                    _mapBestStars[key] = rating.Value;
                    changed = true;
                }
            }
            if (changed) Changed?.Invoke();
        }

        public int MapBestStars(string lessonId, int level)
        {
            if (level is < 0 or > 2) return 0;
            if (_mapBestStars.TryGetValue((lessonId, level), out int stars)) return stars;
            return lessonId == "bubble" && _snapshot.guestBubbleBestStars is { Length: 3 } guest ? guest[level] : 0;
        }

        public bool IsMapRoundCleared(string lessonId, int level)
        {
            if (level == 0) return HasPassedMapEasy(lessonId);
            return ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => true,
                ChallengeProgression.Kind.SelectableDifficulties => IsSelectableDifficultyCleared(lessonId, level),
                ChallengeProgression.Kind.SequentialStages => IsCompleted(lessonId) ||
                    (lessonId.StartsWith("linked-", StringComparison.Ordinal)
                        ? IsLinkedStageCompleted(lessonId, level + 1)
                        : ClearedMapCourseStages(lessonId) > level),
                _ => true
            };
        }

        public bool HasClearedAllLessonRounds(string lessonId) => ChallengeProgression.ForLesson(lessonId) switch
        {
            ChallengeProgression.Kind.SelectableDifficulties =>
                IsSelectableDifficultyCleared(lessonId, 0) && IsSelectableDifficultyCleared(lessonId, 1) &&
                IsSelectableDifficultyCleared(lessonId, 2),
            ChallengeProgression.Kind.SequentialStages => IsCompleted(lessonId) || ClearedMapCourseStages(lessonId) >= 3 ||
                (lessonId.StartsWith("linked-", StringComparison.Ordinal) && IsLinkedStageCompleted(lessonId, 1) &&
                    IsLinkedStageCompleted(lessonId, 2) && IsLinkedStageCompleted(lessonId, 3)),
            _ => IsCompleted(lessonId)
        };

        public bool CanStartMapRound(string lessonId, int level) =>
            level is >= 0 and <= 2 && (ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => level == 0,
                ChallengeProgression.Kind.SelectableDifficulties => CanSelectDifficulty(lessonId, level),
                ChallengeProgression.Kind.SequentialStages => level == 0 || CanSelectDifficulty(lessonId, level),
                _ => false
            });

        public int? FirstUnclearedDifficulty(string lessonId, int? except = null, int minimum = 0)
        {
            for (int level = minimum; level < 3; level++)
            {
                if (level == except) continue;
                if (!IsSelectableDifficultyCleared(lessonId, level)) return level;
            }
            return null;
        }

        private IReadOnlyDictionary<string, int> _mapCourseStages;

        public void ApplyServerCourseStages(IReadOnlyDictionary<string, int> stages)
        {
            bool changed = _mapCourseStages?.Count != stages?.Count;
            if (!changed && stages != null)
                foreach (var pair in stages)
                    if (!_mapCourseStages.TryGetValue(pair.Key, out int old) || old != pair.Value) { changed = true; break; }
            _mapCourseStages = stages;
            if (changed) Changed?.Invoke();
        }

        public bool HasMapCourse(string lessonId) => _mapCourseStages?.ContainsKey(lessonId) == true;

        public int ClearedMapCourseStages(string lessonId) =>
            _mapCourseStages != null && _mapCourseStages.TryGetValue(lessonId, out int stages) ? stages : 0;

        public bool OffersDifficultyChoice(string lessonId) => MapDifficultyCount(lessonId) > 0;

        public int MapDifficultyCount(string lessonId) => ChallengeProgression.ForLesson(lessonId) switch
        {
            ChallengeProgression.Kind.SingleStage => 1,
            ChallengeProgression.Kind.SelectableDifficulties => 3,
            ChallengeProgression.Kind.SequentialStages when lessonId.StartsWith("linked-", StringComparison.Ordinal) ||
                HasMapCourse(lessonId) => 3,
            _ => 0
        };

        public bool IsDifficultyCleared(string lessonId, int level)
        {
            if (level is < 0 or > 2) return false;
            return ChallengeProgression.ForLesson(lessonId) switch
            {
                ChallengeProgression.Kind.SingleStage => level == 0 && (HasPassedMapEasy(lessonId) || IsCompleted(lessonId)),
                ChallengeProgression.Kind.SelectableDifficulties => IsSelectableDifficultyCleared(lessonId, level),
                ChallengeProgression.Kind.SequentialStages when lessonId.StartsWith("linked-", StringComparison.Ordinal) =>
                    IsLinkedStageCompleted(lessonId, level + 1) || level == 0 && HasPassedMapEasy(lessonId),
                ChallengeProgression.Kind.SequentialStages =>
                    IsCompleted(lessonId) || ClearedMapCourseStages(lessonId) > level || level == 0 && HasPassedMapEasy(lessonId),
                _ => false
            };
        }

        public bool CanSelectDifficulty(string lessonId, int level)
        {
            if (level < 0 || level >= MapDifficultyCount(lessonId)) return false;
            int minimum = ChallengeProgression.ForLesson(lessonId) == ChallengeProgression.Kind.SelectableDifficulties
                ? LessonDifficulty(lessonId, 0) : 0;
            for (int prerequisite = minimum; prerequisite < level; prerequisite++)
                if (!IsDifficultyCleared(lessonId, prerequisite)) return false;
            return true;
        }

        private bool IsSelectableDifficultyCleared(string lessonId, int level) =>
            HasVerifiedMapDifficulty(lessonId, level) || (lessonId switch
        {
            "bubble" => IsBubbleLevelCompleted(level),
            "selection" => IsSelectionLevelCompleted(level),
            "insertion" => IsInsertionLevelCompleted(level),
            "merge" => IsMergeLevelCompleted(level),
            "quick" => IsQuickLevelCompleted(level),
            "linear" => IsSearchLevelCompleted(SearchKind.Linear, level),
            "binary" => IsSearchLevelCompleted(SearchKind.Binary, level),
            "stack-mixed" => (_snapshot.mixedStackLevels & (1 << level)) != 0,
            "queue-mixed" => (_snapshot.mixedQueueLevels & (1 << level)) != 0,
            _ when GraphLessonData.TryGetLesson(lessonId, out var graph) => IsGraphLevelCompleted(graph, level),
            _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
        });

        public bool IsBubbleLevelCompleted(int level) => IsLevelCompleted(_snapshot.bubbleLevels, level);
        public bool IsSelectionLevelCompleted(int level) => IsLevelCompleted(_snapshot.selectionLevels, level);
        public bool IsInsertionLevelCompleted(int level) => IsLevelCompleted(_snapshot.insertionLevels, level);
        public bool IsMergeLevelCompleted(int level) => IsLevelCompleted(_snapshot.mergeLevels, level);
        public bool IsQuickLevelCompleted(int level) => IsLevelCompleted(_snapshot.quickLevels, level);

        private static bool IsLevelCompleted(int levels, int level) => (levels & LevelBit(level)) != 0;

        private static int LevelBit(int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return 1 << level;
        }

        public int NextSearchLevel(SearchKind kind) => !IsSearchLevelCompleted(kind, 0) ? 0 :
            !IsSearchLevelCompleted(kind, 1) ? 1 : !IsSearchLevelCompleted(kind, 2) ? 2 : 0;

        public bool IsSearchLevelCompleted(SearchKind kind, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            return level == 2 ? IsCompleted(kind == SearchKind.Linear ? "linear" : "binary")
                : (_snapshot.searchLevels & (1 << ((int)kind * 2 + level))) != 0;
        }

        public void CompleteSearchLevel(SearchKind kind, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (level == 2)
            {
                if (!guest) throw new InvalidOperationException("Account completion requires server confirmation.");
                CompleteLesson(kind == SearchKind.Linear ? "linear" : "binary", recordGuestPractice: true);
                return;
            }
            if (IsSearchLevelCompleted(kind, level)) return;
            var next = _snapshot.Copy();
            next.searchLevels |= 1 << ((int)kind * 2 + level);
            Commit(next);
        }

        public void ApplyLessonRules(LessonRule[] rules)
        {
            if (rules == null) return;
            var next = new Dictionary<string, LessonRule>(StringComparer.Ordinal);
            foreach (var rule in rules)
                if (!string.IsNullOrEmpty(rule?.Id)) next[rule.Id] = rule;

            bool changed = _lessonRules == null || _lessonRules.Count != next.Count;
            if (!changed)
                foreach (var (id, rule) in next)
                {
                    changed |= !_lessonRules.TryGetValue(id, out var previous) || rule.Published != previous.Published ||
                        rule.Name != previous.Name || rule.Difficulty != previous.Difficulty ||
                        EffectiveSortOrder(rule) != EffectiveSortOrder(previous) ||
                        rule.TimeLimit != previous.TimeLimit ||
                        System.Linq.Enumerable.Any(System.Linq.Enumerable.Range(0, 3), level =>
                            GetDifficultyTimeLimitOverride(rule, level) != GetDifficultyTimeLimitOverride(previous, level)) ||
                        rule.HintsAllowed != previous.HintsAllowed ||
                        !System.Linq.Enumerable.SequenceEqual(rule.StarThresholds ?? Array.Empty<int>(),
                            previous.StarThresholds ?? Array.Empty<int>()) ||
                        !System.Linq.Enumerable.SequenceEqual(rule.Prerequisites ?? Array.Empty<string>(),
                            previous.Prerequisites ?? Array.Empty<string>());
                }
            _lessonRules = next;
            if (changed) Changed?.Invoke();
        }

        public string LessonName(string id, string fallback) =>
            !string.IsNullOrWhiteSpace(id) && _lessonRules?.GetValueOrDefault(id)?.Name is string name && name.Length > 0 ? name : fallback;

        public int LessonDifficulty(string id, int fallback) => _lessonRules?.GetValueOrDefault(id)?.Difficulty switch
        {
            "Easy" => 0,
            "Medium" => 1,
            "Hard" => 2,
            _ => fallback
        };

        public int LessonStartingDifficulty(string id, int nextLevel)
        {
            int minimum = LessonDifficulty(id, 0);
            if (ChallengeProgression.ForLesson(id) != ChallengeProgression.Kind.SelectableDifficulties ||
                nextLevel >= minimum && (nextLevel != 0 || !HasPassedMapEasy(id)))
                return nextLevel;
            return FirstUnclearedDifficulty(id, minimum: minimum) ?? minimum;
        }

        public int LessonTimeLimit(string id, int fallback, int difficulty = -1)
        {
            var rule = _lessonRules?.GetValueOrDefault(id);
            int? limit = GetDifficultyTimeLimitOverride(rule, difficulty) ?? rule?.TimeLimit;
            return limit is >= 10 and <= 86400 ? limit.Value : fallback;
        }

        private static int? GetDifficultyTimeLimitOverride(LessonRule rule, int difficulty)
        {
            string key = difficulty switch { 0 => "easy", 1 => "medium", 2 => "hard", _ => null };
            return key != null && rule?.TimeLimitsByDifficulty?.TryGetValue(key, out int limit) == true &&
                limit is >= 10 and <= 86400 ? limit : null;
        }

        private static string EffectiveSortOrder(LessonRule rule) => rule?.SortOrder ?? "random";

        public string LessonSortOrder(string id) => EffectiveSortOrder(_lessonRules?.GetValueOrDefault(id));

        public bool LessonHintsAllowed(string id) => _lessonRules?.GetValueOrDefault(id)?.HintsAllowed ?? true;

        public int[] LessonStarThresholds(string id) =>
            _lessonRules?.GetValueOrDefault(id)?.StarThresholds is { Length: 3 } points &&
            points[0] > 0 && points[0] < points[1] && points[1] < points[2] ? (int[])points.Clone() : null;

        public bool LessonPublished(string id) => _lessonRules == null || _lessonRules.GetValueOrDefault(id)?.Published == true;

        public bool CanPlayLesson(string id, IEnumerable<string> prerequisites)
        {
            if (!LessonPublished(id) || !HasCompletedAllPrerequisites(prerequisites)) return false;
            var serverPrerequisites = _lessonRules?.GetValueOrDefault(id)?.Prerequisites;
            return serverPrerequisites == null || HasCompletedAllPrerequisites(serverPrerequisites);
        }

        public bool IsLinkedConstructionStageCompleted(int stage) => IsLinkedStageCompleted("linked-list", stage);
        public int NextLinkedConstructionStage => NextLinkedStage("linked-list");
        public void CompleteGuestLinkedConstructionStage(int stage) => CompleteGuestLinkedStage("linked-list", stage);

        public bool IsLinkedStageCompleted(string lessonId, int stage)
        {
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            int stages = lessonId switch
            {
                "linked-list" => _snapshot.linkedConstructionStages,
                LinkedTraversal.LessonId => _snapshot.linkedTraversalStages,
                LinkedTraversal.SearchLessonId => _snapshot.linkedSearchStages,
                LinkedInsertion.LessonId => _snapshot.linkedInsertionStages,
                LinkedInsertion.DeletionLessonId => _snapshot.linkedDeletionStages,
                LinkedReversal.LessonId => _snapshot.linkedReversalStages,
                _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
            };
            return IsCompleted(lessonId) || (stages & (1 << (stage - 1))) != 0;
        }

        public int NextLinkedStage(string lessonId)
        {
            for (int stage = 1; stage <= 3; stage++)
                if (!IsLinkedStageCompleted(lessonId, stage)) return stage;
            return 1;
        }

        public void CompleteGuestLinkedStage(string lessonId, int stage)
        {
            if (IsLinkedStageCompleted(lessonId, stage)) return;
            if (stage > 1 && !IsLinkedStageCompleted(lessonId, stage - 1))
                throw new InvalidOperationException("The previous stage must be complete.");
            var next = _snapshot.Copy();
            int bit = 1 << (stage - 1);
            int stages = lessonId switch
            {
                LinkedTraversal.LessonId => next.linkedTraversalStages |= bit,
                LinkedTraversal.SearchLessonId => next.linkedSearchStages |= bit,
                LinkedInsertion.LessonId => next.linkedInsertionStages |= bit,
                LinkedInsertion.DeletionLessonId => next.linkedDeletionStages |= bit,
                LinkedReversal.LessonId => next.linkedReversalStages |= bit,
                _ => next.linkedConstructionStages |= bit
            };
            if (stages == 7)
            {
                next.completedLessonIds.Add(lessonId);
                string day = PlayerProfile.DayKey(VietnamTime.Today);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
            }
            Commit(next);
        }

        public bool IsCollectionLevelCompleted(CollectionOperation lesson, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            return level == 2 ? IsCompleted(id) : (CollectionLevels(lesson) & CollectionLevelBit(lesson, level)) != 0;
        }

        public int NextCollectionLevel(CollectionOperation lesson) => !IsCollectionLevelCompleted(lesson, 0) ? 0 :
            !IsCollectionLevelCompleted(lesson, 1) ? 1 : !IsCollectionLevelCompleted(lesson, 2) ? 2 : 0;

        public void CompleteCollectionLevel(CollectionOperation lesson, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            var next = _snapshot.Copy();
            if (level < 2)
            {
                int previous = CollectionLevels(lesson);
                int updated = previous | CollectionLevelBit(lesson, level);
                if (previous == updated) return;
                if (CollectionExercise.IsQueue(lesson)) next.queueLevels = updated;
                else next.stackLevels = updated;
            }
            else
            {
                string day = PlayerProfile.DayKey(VietnamTime.Today);
                if (!IsCompleted(id)) next.completedLessonIds.Add(id);
                if (!next.guestPracticeDays.Contains(day)) next.guestPracticeDays.Add(day);
                if (next.completedLessonIds.Count == _snapshot.completedLessonIds.Count &&
                    next.guestPracticeDays.Count == _snapshot.guestPracticeDays.Count) return;
            }
            Commit(next);
        }

        public bool IsMixedCollectionLevelCompleted(string lessonId, int level)
        {
            if (level is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(level));
            int completed = lessonId switch
            {
                "stack-mixed" => _snapshot.mixedStackLevels,
                "queue-mixed" => _snapshot.mixedQueueLevels,
                _ => throw new ArgumentOutOfRangeException(nameof(lessonId))
            };
            // Hồ sơ cũ có thể ghi nhận bài đã hoàn thành mà không có xác nhận riêng cho mức Hard.
            return level == 0 && HasPassedMapEasy(lessonId) || (completed & (1 << level)) != 0 ||
                (completed & 4) == 0 && IsCompleted(lessonId);
        }

        public int NextMixedCollectionLevel(string lessonId, int minimum)
        {
            if (minimum is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(minimum));
            for (int level = minimum; level <= 2; level++)
                if (!IsMixedCollectionLevelCompleted(lessonId, level)) return level;
            return minimum;
        }

        public void ApplyServerMixedLevels(IReadOnlyDictionary<string, string[]> difficulties)
        {
            // Backend cũ có thể không trả mô hình dữ liệu này. Khi đó, giữ trạng thái cục bộ được xác minh gần nhất.
            if (difficulties == null) return;
            var stack = MixedLevelMask(difficulties, "stack-mixed");
            var queue = MixedLevelMask(difficulties, "queue-mixed");
            if (_snapshot.mixedStackLevels == stack && _snapshot.mixedQueueLevels == queue) return;
            var next = _snapshot.Copy();
            next.mixedStackLevels = stack;
            next.mixedQueueLevels = queue;
            Commit(next);
        }

        private static int MixedLevelMask(IReadOnlyDictionary<string, string[]> difficulties, string lessonId)
        {
            int mask = 0;
            if (!difficulties.TryGetValue(lessonId, out var levels) || levels == null) return mask;
            foreach (string level in levels) mask |= level switch { "easy" => 1, "medium" => 2, "hard" => 4, _ => 0 };
            return mask;
        }

        private int CollectionLevels(CollectionOperation lesson) =>
            CollectionExercise.IsQueue(lesson) ? _snapshot.queueLevels : _snapshot.stackLevels;

        private static int CollectionLevelBit(CollectionOperation lesson, int level) =>
            1 << (((int)lesson % 3) * 2 + level);

        public bool IsGraphLevelCompleted(GraphLessonKind lesson, int level)
        {
            if (lesson == GraphLessonKind.Basics)
            {
                bool completed = IsCompleted(GraphLessonData.LessonId(lesson));
                bool won = (_snapshot.graphLevels & GraphLevelBit(lesson, level)) != 0;
                // Các phiên bản cũ ghi nhận hoàn thành bài sau bàn đầu tiên của phiên bản gốc.
                return level == 0 ? won || completed : level == 1 ? won : won && completed;
            }
            if (level == 2) return IsCompleted(GraphLessonData.LessonId(lesson));
            return (_snapshot.graphLevels & GraphLevelBit(lesson, level)) != 0;
        }

        public int NextGraphLevel(GraphLessonKind lesson) =>
            !IsGraphLevelCompleted(lesson, 0) ? 0 : !IsGraphLevelCompleted(lesson, 1) ? 1 :
            !IsGraphLevelCompleted(lesson, 2) ? 2 : 0;

        public void CompleteGraphPractice(GraphLessonKind lesson, int level)
        {
            int nextLevels = _snapshot.graphLevels | GraphLevelBit(lesson, level);
            if (nextLevels == _snapshot.graphLevels) return;
            var next = _snapshot.Copy();
            next.graphLevels = nextLevels;
            Commit(next);
        }

        private static int GraphLevelBit(GraphLessonKind lesson, int level)
        {
            if (lesson == GraphLessonKind.Basics)
            {
                if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
                return 1 << (6 + level);
            }
            if (lesson < GraphLessonKind.Bfs || lesson > GraphLessonKind.Dijkstra) throw new ArgumentOutOfRangeException(nameof(lesson));
            if (level < 0 || level > 1) throw new ArgumentOutOfRangeException(nameof(level));
            return 1 << (((int)lesson - 1) * 2 + level);
        }

        /// <summary>Giữ tương thích với mã gọi cũ. Dùng HasCompletedAllPrerequisites để kiểm tra bài tiên quyết.</summary>
        public bool CanPlay(IEnumerable<string> prerequisites) => HasCompletedAllPrerequisites(prerequisites);

        /// <summary>Chỉ kiểm tra các bài tiên quyết đã truyền vào. Dùng CanPlayLesson để xét cả quy tắc phát hành.</summary>
        public bool HasCompletedAllPrerequisites(IEnumerable<string> prerequisites)
        {
            if (prerequisites == null) throw new ArgumentNullException(nameof(prerequisites));
            foreach (string id in prerequisites) if (!IsCompleted(id)) return false;
            return true;
        }

        public void SetGuestName(string name) => SetGuestProfile(name, _snapshot.guestAvatarImage);

        public void SetGuestProfile(string name, string avatarImage)
        {
            string error = AccountValidator.ValidateName(name);
            if (error != null) throw new ArgumentException(error, nameof(name));
            if (!PlayerProfile.IsValidAvatar(avatarImage)) throw new ArgumentException("Ảnh đại diện không hợp lệ.", nameof(avatarImage));
            name = name.Trim();
            avatarImage ??= "";
            if (GuestName == name && _snapshot.guestAvatarImage == avatarImage) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.guestName = name;
            next.guestAvatarImage = avatarImage;
            Commit(next);
        }

        // Chỉ gọi sau khi luật chơi đã chấp nhận một lượt thắng thực tế của bài.
        public bool CompleteLesson(string lessonId, bool recordGuestPractice = false)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) throw new ArgumentException("Lesson ID is required.", nameof(lessonId));
            bool completed = IsCompleted(lessonId);
            string day = recordGuestPractice ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            if (completed && !recordDay) return false;
            ProgressSnapshot next = _snapshot.Copy();
            if (!completed) next.completedLessonIds.Add(lessonId);
            if (recordDay) next.guestPracticeDays.Add(day);
            Commit(next);
            return !completed;
        }

        public void SetSoundEnabled(bool enabled)
        {
            if (SoundEnabled == enabled) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.soundEnabled = enabled;
            Commit(next);
        }

        public Guid StartGuestBubbleTrial()
        {
            if (Guid.TryParse(_snapshot.guestBubbleTrialId, out var id) && id != Guid.Empty) return id;
            id = Guid.NewGuid();
            var next = _snapshot.Copy();
            next.guestBubbleTrialId = id.ToString("D");
            Commit(next);
            return id;
        }

        public GuestBubbleTrial GuestBubbleTrialForRegistration()
        {
            if (_snapshot.bubbleLevels == 0 && string.IsNullOrEmpty(_snapshot.guestBubbleTrialId)) return null;
            return new GuestBubbleTrial(StartGuestBubbleTrial(), _snapshot.bubbleLevels);
        }

        public void RetireGuestBubbleTrial(Guid id)
        {
            if (Guid.TryParse(_snapshot.guestBubbleTrialId, out var active) && active == id)
            {
                // The server has already accepted the trial. Never reuse it, even if persistence fails.
                _snapshot.RetireGuestTrial(id);
                _pendingGuestRetirement = id;
            }
            if (_pendingGuestRetirement.HasValue) Commit(_snapshot);
        }

        public void CompleteBubbleLevel(int level, bool recordGuestPractice = true, int stars = 0)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            int completed = _snapshot.bubbleLevels | (1 << level);
            bool markLesson = (level == 0 || level == 2) && !IsCompleted("bubble");
            string day = recordGuestPractice ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            bool recordStars = recordGuestPractice && stars is >= 1 and <= 3 && stars > MapBestStars("bubble", level);
            if (completed == _snapshot.bubbleLevels && !markLesson && !recordDay && !recordStars) return;
            ProgressSnapshot next = _snapshot.Copy();
            next.bubbleLevels = completed;
            if (markLesson) next.completedLessonIds.Add("bubble");
            if (recordDay) next.guestPracticeDays.Add(day);
            if (recordStars) next.guestBubbleBestStars[level] = stars;
            Commit(next);
        }

        public void ApplyServerCompletions(IEnumerable<string> lessonIds, IEnumerable<int> linkedConstructionStages = null,
            IEnumerable<int> linkedTraversalStages = null, IEnumerable<int> linkedSearchStages = null,
            IEnumerable<int> linkedInsertionStages = null, IEnumerable<int> linkedDeletionStages = null,
            IEnumerable<int> linkedReversalStages = null, IEnumerable<string> bubbleDifficulties = null)
        {
            var completed = new List<string>(lessonIds);
            completed.Sort(StringComparer.Ordinal);
            var next = _snapshot.Copy();
            next.completedLessonIds = completed;
            next.linkedConstructionStages = ServerStages("linked-list", linkedConstructionStages, next.linkedConstructionStages);
            next.linkedTraversalStages = ServerStages(LinkedTraversal.LessonId, linkedTraversalStages, next.linkedTraversalStages);
            next.linkedSearchStages = ServerStages(LinkedTraversal.SearchLessonId, linkedSearchStages, next.linkedSearchStages);
            next.linkedInsertionStages = ServerStages(LinkedInsertion.LessonId, linkedInsertionStages, next.linkedInsertionStages);
            next.linkedDeletionStages = ServerStages(LinkedInsertion.DeletionLessonId, linkedDeletionStages, next.linkedDeletionStages);
            next.linkedReversalStages = ServerStages(LinkedReversal.LessonId, linkedReversalStages, next.linkedReversalStages);
            // Máy chủ cũ chỉ trả trạng thái hoàn thành bài Bubble, vốn tương ứng với mức Hard.
            if (bubbleDifficulties == null)
                next.bubbleLevels = (next.bubbleLevels & 3) | (completed.Contains("bubble") ? 4 : 0);
            else
            {
                int confirmed = 0;
                foreach (string difficulty in bubbleDifficulties)
                    confirmed |= difficulty switch { "easy" => 1, "medium" => 2, "hard" => 4, _ => 0 };
                next.bubbleLevels = (next.bubbleLevels & 3) | confirmed;
            }
            next.selectionLevels = (next.selectionLevels & 3) | (completed.Contains("selection") ? 4 : 0);
            next.insertionLevels = (next.insertionLevels & 3) | (completed.Contains("insertion") ? 4 : 0);
            next.mergeLevels = (next.mergeLevels & 3) | (completed.Contains("merge") ? 4 : 0);
            next.quickLevels = (next.quickLevels & 3) | (completed.Contains("quick") ? 4 : 0);
            if (next.bubbleLevels == _snapshot.bubbleLevels &&
                next.selectionLevels == _snapshot.selectionLevels &&
                next.insertionLevels == _snapshot.insertionLevels &&
                next.mergeLevels == _snapshot.mergeLevels &&
                next.quickLevels == _snapshot.quickLevels &&
                next.linkedConstructionStages == _snapshot.linkedConstructionStages &&
                next.linkedTraversalStages == _snapshot.linkedTraversalStages &&
                next.linkedSearchStages == _snapshot.linkedSearchStages &&
                next.linkedInsertionStages == _snapshot.linkedInsertionStages &&
                next.linkedDeletionStages == _snapshot.linkedDeletionStages &&
                next.linkedReversalStages == _snapshot.linkedReversalStages &&
                _snapshot.completedLessonIds.Count == completed.Count &&
                _snapshot.completedLessonIds.TrueForAll(completed.Contains)) return;
            Commit(next);

            int ServerStages(string id, IEnumerable<int> stages, int previous)
            {
                if (completed.Contains(id)) return 7;
                if (stages == null) return previous;
                int mask = 0;
                foreach (int stage in stages)
                    if (stage is >= 1 and <= 3) mask |= 1 << (stage - 1);
                return mask;
            }
        }

        public void CompleteSelectionLevel(int level, bool guest) => CompleteSortLevel("selection", level, guest);
        public void CompleteInsertionLevel(int level, bool guest) => CompleteSortLevel("insertion", level, guest);
        public void CompleteMergeLevel(int level, bool guest) => CompleteSortLevel("merge", level, guest);
        public void CompleteQuickLevel(int level, bool guest) => CompleteSortLevel("quick", level, guest);

        private void CompleteSortLevel(string lesson, int level, bool guest)
        {
            int bit = LevelBit(level);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            int previous = SortLevels(_snapshot, lesson);
            int levels = previous | bit;
            bool markLesson = level == 2 && !IsCompleted(lesson);
            string day = level == 2 ? PlayerProfile.DayKey(VietnamTime.Today) : null;
            bool recordDay = day != null && !_snapshot.guestPracticeDays.Contains(day);
            if (levels == previous && !markLesson && !recordDay) return;

            var next = _snapshot.Copy();
            SortLevels(next, lesson) = levels;
            if (markLesson) next.completedLessonIds.Add(lesson);
            if (recordDay) next.guestPracticeDays.Add(day);
            Commit(next);
        }

        private static ref int SortLevels(ProgressSnapshot snapshot, string lesson)
        {
            switch (lesson)
            {
                case "selection": return ref snapshot.selectionLevels;
                case "insertion": return ref snapshot.insertionLevels;
                case "merge": return ref snapshot.mergeLevels;
                case "quick": return ref snapshot.quickLevels;
                default: throw new ArgumentOutOfRangeException(nameof(lesson));
            }
        }

        private void Commit(ProgressSnapshot next, bool notify = true)
        {
            next.Validate();
            // Retry before any new guest save can rotate the transferred ID into the backup.
            bool retryReceipt = false;
            if (_pendingGuestRetirement is Guid retired && _store is IRecoverableProgressStore store)
            {
                try { store.RecordRetirement(retired); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    // The receipt path alone may be blocked. Save the cleaned snapshot first so the
                    // regular save below rotates it into the backup without reviving the old trial.
                    _store.Save(_snapshot.Copy());
                    retryReceipt = true;
                }
            }
            _store.Save(next.Copy()); // Lưu xuống đĩa trước để lỗi ghi không làm lượt thắng được ghi nhận chỉ trong bộ nhớ.
            if (!retryReceipt) _pendingGuestRetirement = null;
            _snapshot = next;
            if (notify) Changed?.Invoke();
        }
    }
}

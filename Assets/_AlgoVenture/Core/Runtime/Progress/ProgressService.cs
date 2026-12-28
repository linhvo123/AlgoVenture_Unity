using System;
using System.Collections.Generic;
using System.IO;

namespace AlgoVenture.Core
{
    public sealed class ProgressService
    {
        private readonly IProgressStore _store;
        private ProgressSnapshot _snapshot;
        private Guid? _pendingGuestRetirement;
        private readonly LessonRuleSet _rules = new();
        private readonly MapProgressState _map = new();

        // Luôn đọc bản lưu hiện tại sau mỗi lần Commit.
        private LocalLessonProgress Local => new(_snapshot, _map);
        private MapDifficultyRules Difficulties => new(Local, _map, _rules);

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
        public int NextSelectionLevel => Local.NextSelectionLevel;
        public int NextInsertionLevel => Local.NextInsertionLevel;
        public int NextMergeLevel => Local.NextMergeLevel;
        public int NextQuickLevel => Local.NextQuickLevel;

        public event Action Changed;

        public ProgressService(IProgressStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _snapshot = store.Load() ?? throw new FormatException("Progress store returned no snapshot.");
            _snapshot.Validate();
            _snapshot = _snapshot.Copy();
        }

        public bool IsCompleted(string lessonId) => Local.IsCompleted(lessonId);

        // Các quyền mở khóa này thuộc phiên đang đăng nhập. Máy chủ khôi phục các chủ đề đã mở khóa sau mỗi lần đăng nhập.
        public bool HasEarnedTopicAccess(string topicId) => _map.HasEarnedTopicAccess(topicId);
        public bool HasServerMapProgress => _map.HasServerMapProgress;
        public bool HasPassedMapEasy(string lessonId) => _map.HasPassedMapEasy(lessonId);
        public bool HasVerifiedMapDifficulty(string lessonId, int level) => _map.HasVerifiedMapDifficulty(lessonId, level);
        public bool HasMapLessonAccess(string lessonId) => _map.HasMapLessonAccess(lessonId);
        public IReadOnlyCollection<string> UnlockedMapLessons => _map.UnlockedMapLessons;
        public IReadOnlyCollection<string> UnlockedMapTopics => _map.UnlockedMapTopics;
        public string UnlockedLessonForAttempt(Guid attempt) => _map.UnlockedLessonForAttempt(attempt);
        public string UnlockedTopicForAttempt(Guid attempt) => _map.UnlockedTopicForAttempt(attempt);
        public bool HasMapCourse(string lessonId) => _map.HasMapCourse(lessonId);
        public int ClearedMapCourseStages(string lessonId) => _map.ClearedMapCourseStages(lessonId);

        public void ApplyServerMapProgress(IEnumerable<string> easyPassedLessonIds, IEnumerable<string> unlockedLessonIds,
            IEnumerable<string> unlockedTopicIds)
        {
            if (_map.ApplyServerMapProgress(easyPassedLessonIds, unlockedLessonIds, unlockedTopicIds)) Changed?.Invoke();
        }

        public void ApplyServerMapUnlock(Guid attempt, string lessonId, string topicId)
        {
            if (_map.ApplyServerMapUnlock(attempt, lessonId, topicId)) Changed?.Invoke();
        }

        public void ApplyServerMapDifficulties(IReadOnlyDictionary<string, string[]> difficulties)
        {
            if (_map.ApplyServerMapDifficulties(difficulties)) Changed?.Invoke();
        }

        public void ApplyServerMapBestStars(IReadOnlyDictionary<string, Dictionary<int, int>> ratings)
        {
            if (_map.ApplyServerMapBestStars(ratings)) Changed?.Invoke();
        }

        public void ApplyServerCourseStages(IReadOnlyDictionary<string, int> stages)
        {
            if (_map.ApplyServerCourseStages(stages)) Changed?.Invoke();
        }

        public int MapBestStars(string lessonId, int level)
        {
            if (level is < 0 or > 2) return 0;
            if (_map.TryGetBestStars(lessonId, level, out int stars)) return stars;
            return lessonId == "bubble" && _snapshot.guestBubbleBestStars is { Length: 3 } guest ? guest[level] : 0;
        }

        public bool IsMapRoundCleared(string lessonId, int level) => Difficulties.IsMapRoundCleared(lessonId, level);
        public bool HasClearedAllLessonRounds(string lessonId) => Difficulties.HasClearedAllLessonRounds(lessonId);
        public bool CanStartMapRound(string lessonId, int level) => Difficulties.CanStartMapRound(lessonId, level);
        public int? FirstUnclearedDifficulty(string lessonId, int? except = null, int minimum = 0) =>
            Difficulties.FirstUnclearedDifficulty(lessonId, except, minimum);
        public bool OffersDifficultyChoice(string lessonId) => Difficulties.OffersDifficultyChoice(lessonId);
        public int MapDifficultyCount(string lessonId) => Difficulties.MapDifficultyCount(lessonId);
        public bool IsDifficultyCleared(string lessonId, int level) =>
            Difficulties.IsDifficultyCleared(lessonId, level);
        public bool CanSelectDifficulty(string lessonId, int level) =>
            Difficulties.CanSelectDifficulty(lessonId, level);

        public bool IsBubbleLevelCompleted(int level) => Local.IsBubbleLevelCompleted(level);
        public bool IsSelectionLevelCompleted(int level) => Local.IsSelectionLevelCompleted(level);
        public bool IsInsertionLevelCompleted(int level) => Local.IsInsertionLevelCompleted(level);
        public bool IsMergeLevelCompleted(int level) => Local.IsMergeLevelCompleted(level);
        public bool IsQuickLevelCompleted(int level) => Local.IsQuickLevelCompleted(level);
        public int NextSearchLevel(SearchKind kind) => Local.NextSearchLevel(kind);
        public bool IsSearchLevelCompleted(SearchKind kind, int level) => Local.IsSearchLevelCompleted(kind, level);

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
            if (_rules.Apply(rules)) Changed?.Invoke();
        }

        public string LessonName(string id, string fallback) => _rules.LessonName(id, fallback);
        public int LessonDifficulty(string id, int fallback) => _rules.LessonDifficulty(id, fallback);
        public int LessonTimeLimit(string id, int fallback, int difficulty = -1) =>
            _rules.LessonTimeLimit(id, fallback, difficulty);
        public string LessonSortOrder(string id) => _rules.LessonSortOrder(id);
        public bool LessonHintsAllowed(string id) => _rules.LessonHintsAllowed(id);
        public int[] LessonStarThresholds(string id) => _rules.LessonStarThresholds(id);
        public bool LessonPublished(string id) => _rules.LessonPublished(id);

        public int LessonStartingDifficulty(string id, int nextLevel) =>
            Difficulties.LessonStartingDifficulty(id, nextLevel);

        public bool CanPlayLesson(string id, IEnumerable<string> prerequisites)
        {
            if (!LessonPublished(id) || !HasCompletedAllPrerequisites(prerequisites)) return false;
            var serverPrerequisites = _rules.Prerequisites(id);
            return serverPrerequisites == null || HasCompletedAllPrerequisites(serverPrerequisites);
        }

        public bool IsLinkedConstructionStageCompleted(int stage) => IsLinkedStageCompleted("linked-list", stage);
        public int NextLinkedConstructionStage => NextLinkedStage("linked-list");
        public void CompleteGuestLinkedConstructionStage(int stage) => CompleteGuestLinkedStage("linked-list", stage);

        public bool IsLinkedStageCompleted(string lessonId, int stage) =>
            Local.IsLinkedStageCompleted(lessonId, stage);
        public int NextLinkedStage(string lessonId) => Local.NextLinkedStage(lessonId);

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

        public bool IsCollectionLevelCompleted(CollectionOperation lesson, int level) =>
            Local.IsCollectionLevelCompleted(lesson, level);
        public int NextCollectionLevel(CollectionOperation lesson) => Local.NextCollectionLevel(lesson);

        public void CompleteCollectionLevel(CollectionOperation lesson, int level, bool guest)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            string id = CollectionExercise.LessonId(lesson);
            if (level == 2 && !guest) throw new InvalidOperationException("Account completion requires server confirmation.");

            var next = _snapshot.Copy();
            if (level < 2)
            {
                int previous = Local.CollectionLevels(lesson);
                int updated = previous | LocalLessonProgress.CollectionLevelBit(lesson, level);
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

        public bool IsMixedCollectionLevelCompleted(string lessonId, int level) =>
            Local.IsMixedCollectionLevelCompleted(lessonId, level);
        public int NextMixedCollectionLevel(string lessonId, int minimum) =>
            Local.NextMixedCollectionLevel(lessonId, minimum);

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

        public bool IsGraphLevelCompleted(GraphLessonKind lesson, int level) =>
            Local.IsGraphLevelCompleted(lesson, level);
        public int NextGraphLevel(GraphLessonKind lesson) => Local.NextGraphLevel(lesson);

        public void CompleteGraphPractice(GraphLessonKind lesson, int level)
        {
            int nextLevels = _snapshot.graphLevels | LocalLessonProgress.GraphLevelBit(lesson, level);
            if (nextLevels == _snapshot.graphLevels) return;
            var next = _snapshot.Copy();
            next.graphLevels = nextLevels;
            Commit(next);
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
            int bit = LocalLessonProgress.LevelBit(level);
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

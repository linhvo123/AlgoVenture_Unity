using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum AttemptSyncState { Unknown, LocalPending, Syncing, Confirmed, Rejected, RetryRequired }

    public sealed class OfficialAttemptScore
    {
        public string ClientAttemptId { get; set; }
        public long ConfigurationVersion { get; set; }
        public int ValidMoves { get; set; }
        public int VerifiedErrors { get; set; }
        public int? Score { get; set; }
        public int? TimeScore { get; set; }
        public int Stars { get; set; }
    }

    public sealed class EarnedAchievement
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Icon { get; set; }
    }

    public enum AchievementMetric { Account, Lessons, Topics, Topic, Track, Map, Streak, Server, Sandbox }

    public sealed class AchievementDefinition
    {
        public readonly string Id, Name, Description, Key;
        public readonly AchievementMetric Metric;
        public readonly int Target;

        public AchievementDefinition(string id, string name, string description, AchievementMetric metric, int target, string key = null)
        {
            Id = id;
            Name = name;
            Description = description;
            Metric = metric;
            Target = target;
            Key = key;
        }
    }

    public static class AchievementCatalog
    {
        public const long First = 1, Region = 2, Streak = 4, All = 8;

        // The first four positions are retained for existing local saves. Append new awards.
        public static IReadOnlyList<AchievementDefinition> Definitions { get; } = Array.AsReadOnly(new AchievementDefinition[]
        {
            new("first", "Bước đầu tiên", "Vượt thử thách đầu tiên.", AchievementMetric.Lessons, 1),
            new("region", "Người chinh phục", "Hoàn thành tất cả bài học trong một chủ đề.", AchievementMetric.Topics, 1),
            new("streak", "Bền bỉ", "Hoàn thành thử thách trong 3 ngày liên tiếp.", AchievementMetric.Streak, 3),
            new("all", "Nhà khám phá", "Hoàn thành toàn bộ bài học trên bản đồ.", AchievementMetric.Map, 1),
            new("account", "Hồ sơ đầu tiên", "Tạo tài khoản và đăng nhập vào game.", AchievementMetric.Account, 1),
            new("lessons-5", "Năm thử thách", "Hoàn thành 5 bài học khác nhau trên bản đồ.", AchievementMetric.Lessons, 5),
            new("lessons-10", "Mười thử thách", "Hoàn thành 10 bài học khác nhau trên bản đồ.", AchievementMetric.Lessons, 10),
            new("lessons-20", "Hai mươi thử thách", "Hoàn thành 20 bài học khác nhau trên bản đồ.", AchievementMetric.Lessons, 20),
            new("lessons-30", "Ba mươi thử thách", "Hoàn thành 30 bài học khác nhau trên bản đồ.", AchievementMetric.Lessons, 30),
            new("topics-3", "Ba vùng tri thức", "Hoàn thành toàn bộ bài học của 3 chủ đề khác nhau.", AchievementMetric.Topics, 3),
            new("topic-array", "Bậc thầy Array", "Hoàn thành toàn bộ bài học của chủ đề Array.", AchievementMetric.Topic, 0, "array"),
            new("topic-linked", "Bậc thầy Linked List", "Hoàn thành toàn bộ bài học của chủ đề Linked List.", AchievementMetric.Topic, 0, "linked"),
            new("topic-stack", "Bậc thầy Stack", "Hoàn thành toàn bộ bài học của chủ đề Stack.", AchievementMetric.Topic, 0, "stack"),
            new("topic-queue", "Bậc thầy Queue", "Hoàn thành toàn bộ bài học của chủ đề Queue.", AchievementMetric.Topic, 0, "queue"),
            new("topic-tree", "Bậc thầy Tree", "Hoàn thành toàn bộ bài học của chủ đề Tree.", AchievementMetric.Topic, 0, "tree"),
            new("topic-graph", "Bậc thầy Graph", "Hoàn thành toàn bộ bài học của chủ đề Graph.", AchievementMetric.Topic, 0, "graph"),
            new("sorting-master", "Bậc thầy sắp xếp", "Hoàn thành Bubble, Selection, Insertion, Merge và Quick Sort.", AchievementMetric.Track, 0, "sort"),
            new("search-master", "Bậc thầy tìm kiếm", "Hoàn thành Linear Search và Binary Search.", AchievementMetric.Track, 0, "search"),
            new("matrix-master", "Bậc thầy ma trận", "Hoàn thành cả 5 bài ma trận và duyệt lưới.", AchievementMetric.Track, 0, "matrix"),
            new("streak-2", "Hai ngày liền", "Hoàn thành thử thách trong 2 ngày liên tiếp.", AchievementMetric.Streak, 2),
            new("streak-7", "Một tuần bền bỉ", "Hoàn thành thử thách trong 7 ngày liên tiếp.", AchievementMetric.Streak, 7),
            new("streak-14", "Hai tuần bền bỉ", "Hoàn thành thử thách trong 14 ngày liên tiếp.", AchievementMetric.Streak, 14),
            new("streak-30", "Ba mươi ngày liền", "Hoàn thành thử thách trong 30 ngày liên tiếp.", AchievementMetric.Streak, 30),
            new("class-join", "Vào lớp", "Tham gia một lớp học.", AchievementMetric.Server, 1),
            new("assignment-first", "Bài giao đầu tiên", "Hoàn thành toàn bộ bài học trong một bộ thử thách được giao.", AchievementMetric.Server, 1),
            new("assignments-5", "Năm bộ bài giao", "Hoàn thành 5 bộ thử thách được giao khác nhau.", AchievementMetric.Server, 5),
            new("quiz-first", "Nộp quiz đầu tiên", "Nộp một bài trắc nghiệm của lớp.", AchievementMetric.Server, 1),
            new("quiz-perfect", "Quiz hoàn hảo", "Trả lời đúng tất cả câu hỏi trong một bài trắc nghiệm của lớp.", AchievementMetric.Server, 1),
            new("three-stars", "Ba sao", "Đạt 3 sao trong một lượt chơi được máy chủ xác nhận.", AchievementMetric.Server, 1),
            new("practice-first", "Luyện thêm", "Hoàn thành một bài luyện bổ sung Bubble Sort được máy chủ xác nhận.", AchievementMetric.Server, 1),
            new("sandbox-first", "Thử tài Sandbox", "Trả lời đủ 10 câu trong một lượt thử thách Sandbox trên thiết bị này.", AchievementMetric.Sandbox, 0),
            new("sandbox-perfect", "Sandbox hoàn hảo", "Trả lời đúng cả 10 câu trong một lượt thử thách Sandbox trên thiết bị này.", AchievementMetric.Sandbox, 10)
        });

        private static readonly IReadOnlyDictionary<string, AchievementDefinition> ServerDefinitions =
            Definitions.Where(item => item.Metric != AchievementMetric.Sandbox).ToDictionary(item => item.Id);

        public static long AllFlags => (1L << Definitions.Count) - 1;

        private static readonly IReadOnlyDictionary<string, string[]> Tracks = new Dictionary<string, string[]>
        {
            ["sort"] = new[] { "bubble", "selection", "insertion", "merge", "quick" },
            ["search"] = new[] { "linear", "binary" },
            ["matrix"] = new[] { "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs" }
        };

        public static long EligibleMap(int completed, int total, IReadOnlyCollection<string> topicsCompleted,
            int longestStreak, Func<string, bool> isComplete) =>
            FlagsFor(badge => badge.Metric switch
            {
                AchievementMetric.Lessons => completed >= badge.Target,
                AchievementMetric.Topics => topicsCompleted.Count >= badge.Target,
                AchievementMetric.Topic => topicsCompleted.Contains(badge.Key),
                AchievementMetric.Track => Tracks[badge.Key].All(isComplete),
                AchievementMetric.Map => total > 0 && completed == total,
                AchievementMetric.Streak => longestStreak >= badge.Target,
                _ => false
            });

        public static long EligibleSandbox(int total, int submitted, int correct) =>
            total == 10 && submitted == total
                ? FlagsFor(badge => badge.Metric == AchievementMetric.Sandbox && (badge.Target == 0 || correct >= badge.Target))
                : 0;

        private static long FlagsFor(Func<AchievementDefinition, bool> qualifies)
        {
            long flags = 0;
            for (int i = 0; i < Definitions.Count; i++)
                if (qualifies(Definitions[i])) flags |= 1L << i;
            return flags;
        }

        public static EarnedAchievement[] FromServer(IEnumerable<EarnedAchievement> awards)
        {
            if (awards == null) return Array.Empty<EarnedAchievement>();
            var result = new List<EarnedAchievement>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var award in awards)
            {
                if (award?.Id == null || !ServerDefinitions.TryGetValue(award.Id, out var definition) || !seen.Add(award.Id)) continue;
                result.Add(new EarnedAchievement
                {
                    Id = definition.Id, Name = definition.Name, Description = definition.Description, Icon = definition.Id
                });
            }
            return result.ToArray();
        }
    }

    public sealed class ServerAttemptResult
    {
        public string ClientAttemptId { get; set; }
        public string LessonId { get; set; }
        public string Status { get; set; }
        public OfficialAttemptScore AttemptScore { get; set; }
        public EarnedAchievement[] NewAchievements { get; set; }
    }

    public interface IAttemptResults
    {
        IReadOnlyList<EarnedAchievement> Achievements { get; }
        ServerAttemptResult RecentResult { get; }
        ServerAttemptResult ResultFor(Guid attemptId);
        AttemptSyncState SyncStateFor(Guid attemptId);
        string TakeAchievementNotice();
    }
}

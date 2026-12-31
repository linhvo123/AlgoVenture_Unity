namespace AlgoVenture.Core
{
    public sealed class LessonRule
    {
        public const string MaintenanceNotice = "Màn chơi đang bảo trì. Tiến độ đã ghi nhận được giữ nguyên.";
        public string SortOrder { get; set; }
        public string Id { get; set; }
        public bool Published { get; set; }
        public string Name { get; set; }
        public string Difficulty { get; set; }
        public string[] Prerequisites { get; set; }
        public int? TimeLimit { get; set; }
        public int[] StarThresholds { get; set; }
        public System.Collections.Generic.Dictionary<string, int> TimeLimitsByDifficulty { get; set; }
        public bool? HintsAllowed { get; set; }
    }
}

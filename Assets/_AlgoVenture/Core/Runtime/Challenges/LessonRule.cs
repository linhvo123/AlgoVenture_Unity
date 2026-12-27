namespace AlgoVenture.Core
{
    public sealed class LessonRule
    {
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

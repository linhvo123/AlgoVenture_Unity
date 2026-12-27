namespace AlgoVenture.Core
{
    public enum LeaderboardPeriod { Weekly, AllTime }

    public sealed class LeaderboardResult
    {
        public LeaderboardEntry[] Entries { get; set; }
        public LeaderboardEntry Player { get; set; }
    }

    public sealed class LeaderboardEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Avatar { get; set; }
        public string AvatarImage { get; set; }
        public string Color { get; set; }
        public int Rank { get; set; }
        public long Score { get; set; }
        public int Climb { get; set; }
        public bool IsPlayer { get; set; }
    }
}

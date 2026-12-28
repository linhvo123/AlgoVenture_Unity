using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Accounts
{
    internal sealed class LeaderboardService
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;

        internal LeaderboardService(IGameApi api, AccountSession sessions)
        {
            _api = api;
            _sessions = sessions;
        }

        public async Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation)
        {
            var session = _sessions.Require("Đăng nhập để xem bảng xếp hạng.", 401);
            string query = period switch
            {
                LeaderboardPeriod.Weekly => "weekly",
                LeaderboardPeriod.AllTime => "all-time",
                _ => throw new ArgumentOutOfRangeException(nameof(period))
            };
            var result = await _api.SendAsync<LeaderboardResult>("GET", "/leaderboard?period=" + query, session, null, cancellation);
            _sessions.CheckCurrent(session);
            if (result?.Entries == null || result.Entries.Any(entry => !ValidRanking(entry)) ||
                (result.Player != null && !ValidRanking(result.Player)))
                throw new GameServiceException("Máy chủ trả về bảng xếp hạng không hợp lệ.");
            return result;
        }

        private static bool ValidRanking(LeaderboardEntry entry) => entry != null && entry.Rank > 0 && entry.Score >= 0 &&
            !string.IsNullOrWhiteSpace(entry.Id) && !string.IsNullOrWhiteSpace(entry.Name);
    }
}

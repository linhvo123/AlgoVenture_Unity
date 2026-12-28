using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class ChallengeRequestSender
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;
        private readonly ChallengeRequestStore _requests;

        internal ChallengeRequestSender(IGameApi api, AccountSession sessions, ChallengeRequestStore requests)
        {
            _api = api;
            _sessions = sessions;
            _requests = requests;
        }

        internal AuthSession RequireSession() => _sessions.Require("Hãy đăng nhập để nhận đề.");

        internal string PendingPath(string assignmentId, string lessonId, int stage = 1) =>
            _requests.PathFor(assignmentId, lessonId, stage);

        // Giữ khóa khi chưa rõ kết quả. Chỉ bỏ khóa sau khi kiểm tra đủ đề hoặc máy chủ từ chối dứt khoát.
        internal async Task<T> SendChallengeAsync<T>(string url, string pending, AuthSession session, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (pending != null) url += "&clientRequestId=" + ChallengeRequestStore.GetOrCreate(pending);
            try
            {
                var challenge = await _api.SendAsync<T>("POST", url, session, null, cancellation);
                cancellation.ThrowIfCancellationRequested();
                _sessions.CheckCurrent(session);
                return challenge;
            }
            catch (GameServiceException error) when (pending != null && RejectedChallengeRequest(error))
            {
                ChallengeRequestStore.Retire(pending);
                throw;
            }
        }

        internal static void AcceptChallenge(string pending, int elapsedMs, int limitSeconds)
        {
            if (elapsedMs < 0 || (elapsedMs > 0 && (pending == null || elapsedMs >= (long)limitSeconds * 1000)))
                throw new GameServiceException("Thời gian của lượt chơi không hợp lệ.");
            ChallengeRequestStore.Retire(pending);
        }

        private static bool RejectedChallengeRequest(GameServiceException error) =>
            error.StatusCode == 409 && error.Code == "CHALLENGE_UNAVAILABLE";

        internal static string ExerciseQuery(string exerciseId) =>
            string.IsNullOrEmpty(exerciseId) ? "" : "&exerciseId=" + Uri.EscapeDataString(exerciseId);
    }
}

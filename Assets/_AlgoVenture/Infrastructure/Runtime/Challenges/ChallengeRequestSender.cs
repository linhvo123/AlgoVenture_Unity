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
            _requests.PendingPathFor(assignmentId, lessonId, stage);

        internal int StageFor(string assignmentId, string lessonId, int fallback = 1) =>
            _requests.StageFor(assignmentId, lessonId, fallback);

        // Existing issued courses without a classroomStage still contain all three rounds.
        internal bool ValidCourse(string assignmentId, string lessonId, int classroomStage, int[] limits) =>
            classroomStage == 0 ? ChallengeTimeLimits.ValidStages(limits) :
            classroomStage is >= 1 and <= 3 && !string.IsNullOrEmpty(assignmentId) && limits == null &&
            classroomStage == StageFor(assignmentId, lessonId);

        // Giữ mã yêu cầu đến khi đã lưu lượt kết thúc hoặc nhận từ chối dứt khoát từ máy chủ.
        internal async Task<(T Challenge, ChallengeRequestStore.PendingRequest Pending)> SendChallengeAsync<T>(
            string url, string pendingPath, AuthSession session, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var pending = new ChallengeRequestStore.PendingRequest(pendingPath);
            if (pending.IsAssigned) url += "&clientRequestId=" + pending.Id;
            try
            {
                var challenge = await _api.SendAsync<T>("POST", url, session, null, cancellation);
                cancellation.ThrowIfCancellationRequested();
                _sessions.CheckCurrent(session);
                return (challenge, pending);
            }
            catch (GameServiceException error) when (pending.IsAssigned && RejectedChallengeRequest(error)
                && !cancellation.IsCancellationRequested && !_sessions.Invalidated && ReferenceEquals(_sessions.Current, session))
            {
                pending.Retire();
                throw;
            }
        }

        internal void AcceptResumable(ChallengeRequestStore.PendingRequest pending, Guid id) =>
            _requests.Accept(pending, id);

        internal void AcceptResumable(ChallengeRequestStore.PendingRequest pending, Guid id, int elapsedMs, int limitSeconds)
        {
            ValidateElapsed(pending, elapsedMs, limitSeconds);
            AcceptResumable(pending, id);
        }

        private static void ValidateElapsed(ChallengeRequestStore.PendingRequest pending, int elapsedMs, int limitSeconds)
        {
            if (elapsedMs < 0 || (elapsedMs > 0 && (!pending.IsAssigned || elapsedMs >= (long)limitSeconds * 1000)))
                throw new GameServiceException("Thời gian của lượt chơi không hợp lệ.");
        }

        private static bool RejectedChallengeRequest(GameServiceException error) =>
            error.StatusCode == 409 && error.Code is "CHALLENGE_UNAVAILABLE" or "CHALLENGE_VERSION_CHANGED";

        internal static string ExerciseQuery(string exerciseId) =>
            string.IsNullOrEmpty(exerciseId) ? "" : "&exerciseId=" + Uri.EscapeDataString(exerciseId);
    }
}

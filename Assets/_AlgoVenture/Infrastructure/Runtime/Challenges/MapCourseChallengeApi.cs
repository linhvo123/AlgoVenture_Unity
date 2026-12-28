using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Challenges
{
    internal sealed class MapCourseChallengeApi
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;

        internal MapCourseChallengeApi(IGameApi api, AccountSession sessions)
        {
            _api = api;
            _sessions = sessions;
        }

        internal async Task<LessonChallenge> LoadMapCourseAsync(AuthSession session, string lessonId,
            int? stage, string exerciseId, CancellationToken cancellation)
        {
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId);
            if (stage.HasValue) query += "&stage=" + stage.Value;
            var challenge = await _api.SendAsync<LessonChallenge>("POST", "/me/map-course-challenges" + query + ChallengeRequestSender.ExerciseQuery(exerciseId), session, null, cancellation);
            _sessions.CheckCurrent(session);
            if (!ValidMapCourseChallenge(lessonId, challenge) || stage.HasValue && challenge.MapStage != stage.Value)
                throw new GameServiceException("Đề chặng trả về không hợp lệ.");
            return challenge;
        }

        private static bool ValidMapCourseChallenge(string lessonId, LessonChallenge challenge)
        {
            if (challenge == null || challenge.MapStage is < 1 or > 3 || challenge.StageTimeLimits == null ||
                !ChallengeTimeLimits.ValidStages(challenge.StageTimeLimits) ||
                challenge.TimeLimitSeconds != challenge.TimeLimitForStage(challenge.MapStage - 1) ||
                !Guid.TryParse(challenge.ClientAttemptId, out var id) || id == Guid.Empty ||
                challenge.PreviousValidMoves < 0 || challenge.PreviousErrors < 0) return false;
            if (MatrixExercise.TryGetAlgorithm(lessonId, out _)) return challenge.Boards?.Length == 3;
            if (challenge.Rounds?.Length != 3 || challenge.Rounds.Any(round => round?.Nodes == null)) return false;
            return lessonId is "tree-dfs" or "tree-bfs"
                ? challenge.TreeActionVersion == LessonChallenge.ManualTreeActionVersion &&
                    TreeLessonRound.ValidTraversalChallenge(lessonId == "tree-bfs", challenge.Rounds)
                : challenge.Rounds.All(round => round.Tasks != null && round.LayoutSlots != null);
        }
    }
}

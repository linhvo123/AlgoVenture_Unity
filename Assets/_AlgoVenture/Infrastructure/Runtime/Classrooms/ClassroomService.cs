using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class ClassroomService
    {
        private readonly LearnerApi _learner;
        private readonly Action _requestRefresh;

        internal ClassroomService(LearnerApi learner, Action requestRefresh)
        {
            _learner = learner;
            _requestRefresh = requestRefresh;
        }

        public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) =>
            _learner.SendAsync<LearnerClassroom[]>(_learner.RequireSession(), "GET", "/classes", null, cancellation);

        public async Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation)
        {
            var classroom = await _learner.SendAsync<LearnerClassroom>(_learner.RequireSession(), "POST", "/classes/join", new { code }, cancellation);
            _requestRefresh();
            return classroom;
        }

        public Task LeaveClassroomAsync(string classroomId, CancellationToken cancellation) =>
            _learner.SendAsync<object>(_learner.RequireSession(), "DELETE", LearnerApi.ClassroomPath(classroomId), null, cancellation);

        public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) =>
            _learner.AssignmentsAsync(_learner.RequireSession(), classroomId, cancellation);

        public async Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation)
        {
            var rows = await _learner.SendAsync<GameNotification[]>(_learner.RequireSession(), "GET",
                "/game-notifications", null, cancellation);
            if (rows == null) throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return rows.Where(row => row?.IsSupported == true).ToArray();
        }

        public Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation) =>
            _learner.SendAsync<ChallengeSetFeedback>(_learner.RequireSession(), "GET",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback", null, cancellation);

        public Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation) =>
            _learner.SendAsync<BubbleReplay>(_learner.RequireSession(), "POST",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback/bubble-replay", null, cancellation);
    }
}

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

        public Task<DepartedClass[]> LoadClassHistoryAsync(CancellationToken cancellation) =>
            _learner.SendAsync<DepartedClass[]>(_learner.RequireSession(), "GET", "/class-history", null, cancellation);

        public async Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation)
        {
            var classroom = await _learner.SendAsync<LearnerClassroom>(_learner.RequireSession(), "POST", "/classes/join", new { code }, cancellation);
            _requestRefresh();
            return classroom;
        }

        public Task LeaveClassroomAsync(ClassroomLeaveConfirmation confirmation, CancellationToken cancellation) =>
            _learner.SendAsync<object>(_learner.RequireSession(), "DELETE", LearnerApi.ClassroomPath(confirmation.ClassroomId),
                null, cancellation, confirmation.WorkHeader);

        public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) =>
            _learner.AssignmentsAsync(_learner.RequireSession(), classroomId, cancellation);

        public async Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation)
        {
            var session = _learner.RequireSession();
            if (session.Role is not ("LEARNER" or "INSTRUCTOR")) return Array.Empty<GameNotification>();
            var rows = await _learner.SendAsync<GameNotification[]>(session, "GET",
                "/game-notifications", null, cancellation);
            if (rows == null) throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return rows.Where(row => row?.IsSupported == true &&
                (session.Role == "LEARNER" || row.Kind == "MAINTENANCE")).ToArray();
        }

        public Task MarkNoticeReadAsync(string id, CancellationToken cancellation)
        {
            var session = _learner.RequireSession();
            if (session.Role is not ("LEARNER" or "INSTRUCTOR"))
                throw new GameServiceException("Tài khoản không có quyền đọc thông báo.", 403);
            return _learner.SendAsync<object>(session, "POST",
                "/game-notifications/" + Uri.EscapeDataString(id) + "/read", null, cancellation);
        }

        public Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation) =>
            _learner.SendAsync<ChallengeSetFeedback>(_learner.RequireSession(), "GET",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback", null, cancellation);

        public Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation) =>
            _learner.SendAsync<BubbleReplay>(_learner.RequireSession(), "POST",
                "/assignments/" + Uri.EscapeDataString(assignmentId) + "/challenge-feedback/bubble-replay", null, cancellation);
    }
}

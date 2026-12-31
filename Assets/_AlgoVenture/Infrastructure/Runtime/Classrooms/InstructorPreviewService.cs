using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class InstructorPreviewService : IInstructorPreview
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;

        internal InstructorPreviewService(IGameApi api, AccountSession sessions)
        {
            _api = api;
            _sessions = sessions;
        }

        public bool CanPreviewAssignments => _sessions.Current?.Role == "INSTRUCTOR";

        public Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation) =>
            SendPreviewAsync<LearnerClassroom[]>("/classes", cancellation);

        public Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string classId, CancellationToken cancellation) =>
            SendPreviewAsync<ClassroomAssignment[]>("/classes/" + Uri.EscapeDataString(classId) + "/assignments", cancellation);

        public Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation) =>
            SendPreviewAsync<AssignmentPreview>("/assignments/" + Uri.EscapeDataString(assignmentId), cancellation);

        public Task<AssignmentPreview> LoadStagePreviewAsync(string assignmentId, string lessonId, int stage,
            CancellationToken cancellation) =>
            SendPreviewAsync<AssignmentPreview>("/assignments/" + Uri.EscapeDataString(assignmentId) +
                "?lessonId=" + Uri.EscapeDataString(lessonId) +
                "&stage=" + stage.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellation);

        private async Task<T> SendPreviewAsync<T>(string path, CancellationToken cancellation)
        {
            if (!CanPreviewAssignments) throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.", 403);
            var session = _sessions.Current;
            var result = await _api.SendAsync<T>("GET", "/instructor-preview" + path, session, null, cancellation);
            _sessions.CheckCurrent(session);
            return result;
        }
    }
}

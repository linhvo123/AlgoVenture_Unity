using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class InstructorPreviewService : IInstructorPreview
    {
        private readonly IGameApi _api;
        private readonly Func<AuthSession> _current;

        internal InstructorPreviewService(IGameApi api, Func<AuthSession> current)
        {
            _api = api;
            _current = current;
        }

        public bool CanPreviewAssignments => _current()?.Role == "INSTRUCTOR";

        public Task<LearnerClassroom[]> LoadPreviewClassesAsync(CancellationToken cancellation) =>
            SendPreviewAsync<LearnerClassroom[]>("/classes", cancellation);

        public Task<ClassroomAssignment[]> LoadPreviewAssignmentsAsync(string classId, CancellationToken cancellation) =>
            SendPreviewAsync<ClassroomAssignment[]>("/classes/" + Uri.EscapeDataString(classId) + "/assignments", cancellation);

        public Task<AssignmentPreview> LoadAssignmentPreviewAsync(string assignmentId, CancellationToken cancellation) =>
            SendPreviewAsync<AssignmentPreview>("/assignments/" + Uri.EscapeDataString(assignmentId), cancellation);

        private async Task<T> SendPreviewAsync<T>(string path, CancellationToken cancellation)
        {
            if (!CanPreviewAssignments) throw new GameServiceException("Chỉ giảng viên được xem thử bài giao.", 403);
            var session = _current();
            var result = await _api.SendAsync<T>("GET", "/instructor-preview" + path, session, null, cancellation);
            if (!ReferenceEquals(session, _current())) throw new OperationCanceledException();
            return result;
        }
    }
}

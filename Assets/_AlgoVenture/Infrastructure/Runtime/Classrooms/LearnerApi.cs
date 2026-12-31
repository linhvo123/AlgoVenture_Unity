using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class LearnerApi
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;

        internal LearnerApi(IGameApi api, AccountSession sessions)
        {
            _api = api;
            _sessions = sessions;
        }

        internal AuthSession RequireSession() => _sessions.Require("Hãy đăng nhập để mở lớp học.", 401);

        internal Task<ClassroomAssignment[]> AssignmentsAsync(AuthSession session, string classroomId,
            CancellationToken cancellation) =>
            SendAsync<ClassroomAssignment[]>(session, "GET", ClassroomAssignmentsPath(classroomId), null, cancellation);

        internal static string ClassroomPath(string classroomId) => "/classes/" + Uri.EscapeDataString(classroomId);
        private static string ClassroomAssignmentsPath(string classroomId) => ClassroomPath(classroomId) + "/assignments";

        internal async Task<T> SendAsync<T>(AuthSession session, string method, string path, object body,
            CancellationToken cancellation, string leaveWork = null)
        {
            _sessions.CheckCurrent(session);
            var result = await _api.SendAsync<T>(method, path, session, body, cancellation, "/api/learner", leaveWork: leaveWork);
            _sessions.CheckCurrent(session);
            return result;
        }
    }
}

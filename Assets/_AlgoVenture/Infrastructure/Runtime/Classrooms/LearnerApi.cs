using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class LearnerApi
    {
        private readonly IGameApi _api;
        private readonly Func<AuthSession> _current;
        private readonly Func<AuthSession> _require;

        internal LearnerApi(IGameApi api, Func<AuthSession> current, Func<AuthSession> require)
        {
            _api = api;
            _current = current;
            _require = require;
        }

        internal AuthSession RequireSession() => _require();

        internal Task<ClassroomAssignment[]> AssignmentsAsync(AuthSession session, string classroomId,
            CancellationToken cancellation) =>
            SendAsync<ClassroomAssignment[]>(session, "GET", ClassroomAssignmentsPath(classroomId), null, cancellation);

        internal static string ClassroomPath(string classroomId) => "/classes/" + Uri.EscapeDataString(classroomId);
        private static string ClassroomAssignmentsPath(string classroomId) => ClassroomPath(classroomId) + "/assignments";

        internal async Task<T> SendAsync<T>(AuthSession session, string method, string path, object body,
            CancellationToken cancellation)
        {
            if (!ReferenceEquals(_current(), session)) throw new OperationCanceledException();
            var result = await _api.SendAsync<T>(method, path, session, body, cancellation, "/api/learner");
            if (!ReferenceEquals(_current(), session)) throw new OperationCanceledException();
            return result;
        }
    }
}

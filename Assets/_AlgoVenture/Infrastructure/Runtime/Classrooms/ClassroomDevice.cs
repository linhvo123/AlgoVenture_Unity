using System;
using System.Collections.Generic;
using System.IO;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Challenges;

namespace AlgoVenture.Infrastructure.Classrooms
{
    // One installation per service. The ID outlives login sessions. It is not an authentication credential.
    internal sealed class ClassroomDevice
    {
        private readonly string _path;
        private string _id;
        private LessonLaunch _active;

        internal ClassroomDevice(string root, string serverKey) =>
            _path = Path.Combine(root, "configuration", serverKey, "classroom-installation.id");

        internal string Id
        {
            get
            {
                if (_id != null) return _id;
                try
                {
                    // Reuse the atomic, cross-window get-or-create operation. Never rotate corrupt data silently.
                    var id = ChallengeRequestStore.GetOrCreate(_path);
                    if (id == Guid.Empty) throw new FormatException();
                    return _id = id.ToString("D");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
                {
                    throw new GameServiceException("Không thể xác nhận thiết bị. Hãy kiểm tra bộ nhớ và thử lại.");
                }
            }
        }

        internal void Bind(LessonLaunch launch) => _active = launch;

        // These are the scene revisions shipped with this client, never values copied from the server.
        // When replacing an incompatible lesson, pin its new revision in this build only.
        private static readonly Dictionary<string, int> SceneVersions = new(StringComparer.Ordinal);

        internal static int SceneVersionForRequest(string path)
        {
            if (path.StartsWith("/me/bubble-challenges?", StringComparison.Ordinal))
                return SceneVersions.GetValueOrDefault("bubble", 1);
            foreach (string part in path.Split('?', '&'))
                if (part.StartsWith("lessonId=", StringComparison.Ordinal))
                    return SceneVersions.GetValueOrDefault(Uri.UnescapeDataString(part.Substring("lessonId=".Length)), 1);
            return 1;
        }

        internal int StageFor(string assignmentId, string lessonId, int fallback) =>
            _active?.AssignmentId == assignmentId && _active?.LessonId == lessonId
                ? _active.AssignmentStage : fallback;

        internal int? StageForRequest(string path)
        {
            if (_active?.AssignmentId == null) return null;
            foreach (string part in path.Split('?', '&'))
                if (part == "assignmentId=" + Uri.EscapeDataString(_active.AssignmentId)) return _active.AssignmentStage;
            return null;
        }
    }
}

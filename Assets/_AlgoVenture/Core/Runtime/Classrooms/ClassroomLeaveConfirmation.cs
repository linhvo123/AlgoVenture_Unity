using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    /// <summary>The exact work shown to the learner before leaving. Never extend it during confirmation.</summary>
    public sealed class ClassroomLeaveConfirmation
    {
        public string ClassroomId { get; }
        public IReadOnlyList<(string Title, bool Completed)> Work { get; }
        public string WorkHeader { get; }

        public ClassroomLeaveConfirmation(LearnerClassroom classroom, ClassroomAssignment[] assignments)
        {
            if (string.IsNullOrWhiteSpace(classroom?.Id) || !classroom.CanLeave || assignments == null)
                throw Unavailable();

            ClassroomId = classroom.Id;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var work = new List<(string Title, bool Completed)>();
            foreach (var item in assignments)
            {
                // Missing data (including an older server) cannot authorize automatic submissions.
                if (item?.ClassroomId != ClassroomId || !item.SubmitOnLeave.HasValue)
                    throw Unavailable();
                if (!item.InProgress) continue;
                if (string.IsNullOrWhiteSpace(item.Title) || string.IsNullOrWhiteSpace(item.Id) ||
                    item.Id == "none" || item.Id.Any(c => c <= ' ' || c >= 127 || c == ',') || !ids.Add(item.Id))
                    throw Unavailable();
                work.Add((item.Title, item.Completed == true));
            }
            Work = work.AsReadOnly();
            WorkHeader = ids.Count == 0 ? "none" : string.Join(",", ids.OrderBy(id => id, StringComparer.Ordinal));
        }

        private static GameServiceException Unavailable() =>
            new("Chưa xác minh được các bài đang làm. Hãy tải lại danh sách bài trước khi rời lớp.");
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;
using AlgoVenture.Infrastructure.ProgressSync;
using Newtonsoft.Json;

namespace AlgoVenture.Infrastructure.Classrooms
{
    // This is a private, per-account recovery file, not an upload queue. Reopening the server session
    // must first prove that the attempt is still active on this installation.
    internal sealed class ClassroomDraftStore
    {
        private sealed class Draft
        {
            public string AssignmentId { get; set; }
            public string DeviceId { get; set; }
            public long BaseRevision { get; set; }
            public long Revision { get; set; }
            public ClassroomQuizResponse[] Answers { get; set; }
            public bool Submitted { get; set; }
            public bool Abandon { get; set; }
        }

        private readonly Func<string> _directory;
        private readonly ClassroomDevice _device;
        private readonly PendingAttemptStore _files;

        internal ClassroomDraftStore(Func<string> directory, ClassroomDevice device, PendingAttemptStore files)
        {
            _directory = directory;
            _device = device;
            _files = files;
        }

        private string FileFor(Guid id) => Path.Combine(_directory(), id + ".quiz-draft");
        private static Draft Read(string path) => File.Exists(path)
            ? JsonConvert.DeserializeObject<Draft>(File.ReadAllText(path), GameJson.Json) : null;
        private void Write(string path, Draft draft) =>
            _files.PersistSnapshot(path, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(draft, GameJson.Json)));
        private static bool Unavailable(Exception e) =>
            e is IOException or UnauthorizedAccessException or JsonException or GameServiceException;

        internal bool Save(ClassroomQuizAttempt attempt, long acknowledgedRevision)
        {
            if (_directory() == null) return false;
            try
            {
                var snapshot = attempt.Submission ?? attempt.Snapshot();
                string path = FileFor(attempt.ClientAttemptId);
                var current = Read(path);
                if (current != null && (current.Revision > snapshot.Revision || current.Submitted && attempt.Submission == null))
                    return false;
                Write(path, new Draft {
                    AssignmentId = attempt.Assignment.Id, DeviceId = _device.Id, Revision = snapshot.Revision,
                    BaseRevision = acknowledgedRevision, Submitted = attempt.Submission != null, Abandon = snapshot.Abandon,
                    Answers = snapshot.Answers.Select(answer => new ClassroomQuizResponse {
                        QuestionId = answer.QuestionId, SelectedOptionIds = answer.SelectedOptionIds.ToArray()
                    }).ToArray()
                });
                return true;
            }
            catch (Exception error) when (Unavailable(error)) { return false; }
        }

        internal ClassroomQuizAttempt Restore(ClassroomAssignment quiz, ClassroomQuizSession session) =>
            Restore(quiz, session, out _);

        internal ClassroomQuizAttempt Restore(ClassroomAssignment quiz, ClassroomQuizSession session, out bool needsReview)
        {
            needsReview = false;
            if (_directory() == null || session?.Submission != null || session == null) return null;
            try
            {
                string path = FileFor(session.ClientAttemptId);
                var saved = Read(path);
                if (saved == null || saved.DeviceId != _device.Id || saved.AssignmentId != quiz.Id) return null;
                // A request may have committed while a newer edit was stored locally, with its
                // acknowledgement lost. An intermediate server revision must not erase that edit.
                if (session.Revision < saved.BaseRevision) return null;
                if (saved.Revision < session.Revision || saved.Revision == session.Revision && !saved.Submitted)
                {
                    needsReview = saved.Submitted;
                    File.Delete(path);
                    return null;
                }
                var restored = new ClassroomQuizAttempt(quiz, new ClassroomQuizSession {
                    ClientAttemptId = session.ClientAttemptId, Revision = saved.Revision,
                    Answers = saved.Answers
                });
                // Two windows may have selected different answers at the same revision. Compare
                // validated snapshots in presentation order, including questions cleared locally.
                if (saved.Revision == session.Revision)
                {
                    var server = new ClassroomQuizAttempt(quiz, session);
                    var pending = restored.Snapshot().Answers;
                    var current = server.Snapshot().Answers;
                    for (int i = 0; i < current.Count; i++)
                    {
                        if (current[i].SelectedOptionIds.SequenceEqual(pending[i].SelectedOptionIds)) continue;
                        needsReview = true;
                        File.Delete(path);
                        return server;
                    }
                }
                if (saved.Submitted) restored.PrepareSubmission(saved.Abandon);
                return restored;
            }
            catch (Exception error) when (Unavailable(error)) { return null; }
        }

        internal void Acknowledge(Guid id, long revision)
        {
            if (_directory() == null) return;
            try
            {
                string path = FileFor(id);
                var saved = Read(path);
                if (saved == null) return;
                if (revision == long.MaxValue || saved.Revision <= revision && !saved.Submitted) File.Delete(path);
                else if (saved.BaseRevision < revision)
                {
                    saved.BaseRevision = revision;
                    Write(path, saved);
                }
            }
            catch (Exception error) when (Unavailable(error)) { /* A later receipt still wins over any local draft. */ }
        }
    }
}

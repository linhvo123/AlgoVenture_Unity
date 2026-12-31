using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class ClassroomQuizService
    {
        private readonly LearnerApi _learner;
        private readonly Action _requestRefresh;
        private readonly ClassroomDevice _device;
        private readonly ServerClock _clock;

        internal ClassroomQuizService(LearnerApi learner, Action requestRefresh, ClassroomDevice device, ServerClock clock)
        {
            _learner = learner;
            _requestRefresh = requestRefresh;
            _device = device;
            _clock = clock;
        }

        public async Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId, CancellationToken cancellation)
        {
            var results = await _learner.SendAsync<ClassroomQuizResult[]>(_learner.RequireSession(), "GET",
                QuizPath(quizId) + "/attempts", null, cancellation);
            if (results == null || results.Any(result => !ValidQuizResult(result, quizId))) throw InvalidData();
            return results;
        }

        public async Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
            CancellationToken cancellation)
        {
            // Read-only details can be available after closing. Do not request a session here.
            var quiz = await _learner.SendAsync<ClassroomAssignment>(_learner.RequireSession(), "GET",
                QuizPath(quizId), null, cancellation);
            if (quiz?.Kind != "quiz" || quiz.Id != quizId || quiz.ClassroomId != classroomId) throw InvalidData();
            if (!quiz.AnswersPublished || quiz.IsCanceled) quiz.Questions = null;
            return quiz;
        }

        public Task<ClassroomQuizSession> StartAsync(string quizId, CancellationToken cancellation) =>
            RequestSessionAsync(quizId, "POST", "/start", new { deviceId = _device.Id }, cancellation);

        public Task<ClassroomQuizSession> SaveDraftAsync(string quizId, ClassroomQuizSubmission draft,
            CancellationToken cancellation) => RequestSessionAsync(quizId, "PUT", "/draft", Payload(draft), cancellation);

        private async Task<ClassroomQuizSession> RequestSessionAsync(string quizId, string method, string suffix, object body,
            CancellationToken cancellation)
        {
            var result = await _learner.SendAsync<ClassroomQuizSession>(_learner.RequireSession(), method,
                QuizPath(quizId) + suffix, body, cancellation);
            if (result == null || (result.Submission != null ? !ValidQuizResult(result.Submission, quizId)
                : result.ClientAttemptId == Guid.Empty || result.Revision < 0 ||
                  !DateTimeOffset.TryParse(result.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
                throw InvalidData();
            if (DateTimeOffset.TryParse(result.ServerTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var now))
                _clock.Calibrate(now, precise: true);
            if (result.Submission != null) _requestRefresh();
            return result;
        }

        public async Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
            CancellationToken cancellation)
        {
            var result = await _learner.SendAsync<ClassroomQuizResult>(_learner.RequireSession(), "POST",
                QuizPath(quizId) + "/attempts", Payload(submission), cancellation);
            if (!ValidQuizResult(result, quizId)) throw InvalidData();
            _requestRefresh();
            return result;
        }

        private object Payload(ClassroomQuizSubmission snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            return new
            {
                deviceId = _device.Id,
                snapshot.ClientAttemptId,
                snapshot.Revision,
                snapshot.Abandon,
                answers = snapshot.Answers.Select(answer => new { answer.QuestionId, answer.SelectedOptionIds }).ToArray()
            };
        }

        private static bool ValidQuizResult(ClassroomQuizResult result, string quizId)
        {
            if (result == null || result.AssignmentId != quizId || string.IsNullOrWhiteSpace(result.Id) ||
                result.Points is not (>= 0 and <= 100) || result.CorrectCount < 0 || result.CorrectCount > result.Total)
                return false;
            // A recovered receipt may have a verified numeric score but no question snapshot.
            return result.Total > 0 || (result.Total == 0 && result.Score.HasValue && result.Answers?.Length is null or 0);
        }

        private static string QuizPath(string quizId) => "/assignments/" + Uri.EscapeDataString(quizId);
        private static GameServiceException InvalidData() => new("Máy chủ trả về dữ liệu không hợp lệ.");
    }
}

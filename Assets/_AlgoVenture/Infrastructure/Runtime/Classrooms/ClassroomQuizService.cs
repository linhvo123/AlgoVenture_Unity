using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Classrooms
{
    internal sealed class ClassroomQuizService
    {
        private readonly LearnerApi _learner;
        private readonly Action _requestRefresh;

        internal ClassroomQuizService(LearnerApi learner, Action requestRefresh)
        {
            _learner = learner;
            _requestRefresh = requestRefresh;
        }

        public async Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId, CancellationToken cancellation)
        {
            var results = await _learner.SendAsync<ClassroomQuizResult[]>(_learner.RequireSession(), "GET",
                QuizPath(quizId) + "/attempts", null, cancellation);
            if (results == null || results.Any(result => !ValidQuizResult(result, quizId)))
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return results;
        }

        public async Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
            CancellationToken cancellation)
        {
            var session = _learner.RequireSession();
            var assignments = await _learner.AssignmentsAsync(session, classroomId, cancellation);
            if (assignments == null) throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            // Danh sách bài giao đang hoạt động là nguồn xác định trạng thái chính thức. Endpoint chi tiết cũng có thể trả về bài kiểm tra đã đóng.
            if (!assignments.Any(assignment => assignment != null && assignment.Id == quizId && assignment.IsUnarchivedQuiz))
                throw QuizUnavailable();

            var quiz = await _learner.SendAsync<ClassroomAssignment>(session, "GET", QuizPath(quizId), null, cancellation);
            if (quiz == null) throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            if (!quiz.IsUnarchivedQuiz || quiz.Id != quizId || quiz.ClassroomId != classroomId)
                throw QuizUnavailable();
            return quiz;
        }

        public async Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
            CancellationToken cancellation)
        {
            if (submission == null) throw new ArgumentNullException(nameof(submission));
            // Thử lại với cùng ID có thể nhận được kết quả đã lưu, kể cả khi bài kiểm tra đã đóng.
            var result = await _learner.SendAsync<ClassroomQuizResult>(_learner.RequireSession(), "POST",
                QuizPath(quizId) + "/attempts", submission, cancellation);
            if (!ValidQuizResult(result, quizId))
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            _requestRefresh();
            return result;
        }

        private static bool ValidQuizResult(ClassroomQuizResult result, string quizId) =>
            result != null && result.AssignmentId == quizId && !string.IsNullOrEmpty(result.Id) && result.Total >= 1 &&
            result.CorrectCount >= 0 && result.CorrectCount <= result.Total && result.ScorePercent is >= 0 and <= 100;

        private static string QuizPath(string quizId) => "/assignments/" + Uri.EscapeDataString(quizId);

        private static GameServiceException QuizUnavailable() =>
            new GameServiceException("Bài trắc nghiệm chưa mở hoặc đã đóng.", 409);
    }
}

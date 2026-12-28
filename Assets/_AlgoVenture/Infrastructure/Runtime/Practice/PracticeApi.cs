using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Practice
{
    internal sealed class PracticeApi : IKnowledgeState
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;
        private readonly Func<Task> _sync;
        private readonly Func<bool> _hasPendingEvidence;

        internal PracticeApi(IGameApi api, AccountSession sessions, Func<Task> sync, Func<bool> hasPendingEvidence)
        {
            _api = api;
            _sessions = sessions;
            _sync = sync;
            _hasPendingEvidence = hasPendingEvidence;
        }

        public async Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble")
        {
            var session = _sessions.Require("Hãy đăng nhập để xem bài luyện.");
            string query = "?lessonId=" + Uri.EscapeDataString(lessonId ?? "bubble");
            if (assignmentId != null)
            {
                if (!Guid.TryParse(assignmentId, out var assignment) || assignment == Guid.Empty)
                    throw new ArgumentException("Invalid assignment ID.", nameof(assignmentId));
                query += "&assignmentId=" + Uri.EscapeDataString(assignment.ToString("D"));
            }
            var response = await _api.SendAsync<PracticeExercisesResponse>("GET", "/me/practice/exercises" + query,
                session, null, cancellation);
            _sessions.CheckCurrent(session);
            if (response?.Exercises == null || response.Exercises.Any(exercise => exercise == null ||
                string.IsNullOrWhiteSpace(exercise.Id) || string.IsNullOrWhiteSpace(exercise.LessonId) ||
                (exercise.CandidateKind == "review_state" ? exercise.InputSnapshot == null : exercise.Input == null) || exercise.Version < 1))
                throw new GameServiceException("Máy chủ trả về danh sách bài luyện không hợp lệ.");
            return response.Exercises;
        }

        public async Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId,
            CancellationToken cancellation, string lessonId = "bubble")
        {
            if (clientRequestId == Guid.Empty) throw new ArgumentException("Invalid request ID.", nameof(clientRequestId));
            var session = _sessions.Require("Hãy đăng nhập để nhận đề xuất.");
            if (assignmentId != null && (!Guid.TryParse(assignmentId, out var assignment) || assignment == Guid.Empty))
                throw new ArgumentException("Invalid assignment ID.", nameof(assignmentId));
            await _sync();
            cancellation.ThrowIfCancellationRequested();
            _sessions.CheckCurrent(session);
            // Các bản bị từ chối đã được tách khỏi hàng đợi và không thể đồng bộ lại.
            if (_hasPendingEvidence())
                throw new GameServiceException("Cần đồng bộ nhật ký học tập trước khi nhận đề xuất.");
            var response = await _api.SendAsync<PracticeRecommendation>("POST", "/me/practice/recommendations", session,
                new { clientRequestId = clientRequestId.ToString("D"), assignmentId, lessonId = lessonId ?? "bubble" }, cancellation);
            _sessions.CheckCurrent(session);
            if (response == null || !Guid.TryParse(response.Id, out var recommendationId) || recommendationId == Guid.Empty ||
                response.Status is not ("ready" or "insufficient_history" or "model_not_ready" or "temporarily_unavailable") ||
                response.Status == "ready" && (string.IsNullOrWhiteSpace(response.ExerciseId) ||
                    !response.PredictedCorrectness.HasValue || double.IsNaN(response.PredictedCorrectness.Value) ||
                    double.IsInfinity(response.PredictedCorrectness.Value) || response.PredictedCorrectness.Value < 0 ||
                    response.PredictedCorrectness.Value > 1))
                throw new GameServiceException("Máy chủ trả về đề xuất không hợp lệ.");
            return response;
        }

        public async Task<NextPlaySuggestion> LoadNextPlayAsync(CancellationToken cancellation)
        {
            var session = _sessions.Current;
            if (session == null || session.Role != "LEARNER") return null;
            var suggestion = await _api.SendAsync<NextPlaySuggestion>("GET", "/me/next-play", session, null, cancellation);
            _sessions.CheckCurrent(session);
            return suggestion;
        }

        public async Task<KnowledgeState> LoadKnowledgeStateAsync(CancellationToken cancellation, string lessonId = "bubble")
        {
            var session = _sessions.Require("Hãy đăng nhập để xem kết quả luyện tập.");
            var state = await _api.SendAsync<KnowledgeState>("GET", "/me/knowledge-state?lessonId=" + Uri.EscapeDataString(lessonId),
                session, null, cancellation);
            _sessions.CheckCurrent(session);
            if (state == null || state.SchemaVersion != 1 || state.LessonId != lessonId || state.ObservationCount < 0 ||
                state.KnowledgeComponents == null || state.KnowledgeComponents.Any(row => row == null ||
                    string.IsNullOrWhiteSpace(row.KcId) || row.ObservationCount < 0 || row.CorrectCount < 0 ||
                    row.CorrectCount > row.ObservationCount || !Valid(row.ObservedCorrectnessRate) ||
                    !Valid(row.PredictedCorrectnessMean) || !Valid(row.PredictedCorrectnessMin) || !Valid(row.PredictedCorrectnessMax)))
                throw new GameServiceException("Máy chủ trả về thống kê luyện tập không hợp lệ.");
            return state;
        }

        private static bool Valid(double? value) => !value.HasValue || AdaptivePractice.Probability(value.Value);

        private sealed class PracticeExercisesResponse
        {
            public PracticeExercise[] Exercises { get; set; }
        }
    }
}

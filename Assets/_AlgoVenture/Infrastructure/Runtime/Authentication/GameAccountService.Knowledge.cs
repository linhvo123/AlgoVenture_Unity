using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IKnowledgeState, ILevelRecommendations
    {
        private const string LevelAdviceSuffix = ".level-advice.pending.json";
        private LevelRecommendation _lastLevelAdvice;

        private void QueueLevelRecommendation(Guid attempt, string lesson, string difficulty, string assignment, string outcome)
        {
            if (CanJoinClassrooms && FeatureEnabled("adaptive") && assignment == null && difficulty == "easy" && outcome == "completed" &&
                ChallengeProgression.ForLesson(lesson) == ChallengeProgression.Kind.SelectableDifficulties)
                WritePending(attempt.ToString("D") + LevelAdviceSuffix, lesson);
        }

        public async Task<LevelRecommendation> GetLevelRecommendationAsync(Guid easyAttempt, CancellationToken cancellation)
        {
            if (!CanJoinClassrooms || !FeatureEnabled("adaptive") || easyAttempt == Guid.Empty) return null;
            var session = _session;
            if (_lastLevelAdvice != null && _lastLevelAdvice.OwnerAccountId == session.UserId && Guid.TryParse(_lastLevelAdvice.AttemptId, out var saved) &&
                saved == easyAttempt) return _lastLevelAdvice;
            LevelRecommendation advice;
            try
            {
                advice = await SendAsync<LevelRecommendation>("POST", "/me/completion-recommendations/" + easyAttempt,
                    session, cancellation: cancellation);
            }
            catch (GameServiceException error) when (error.StatusCode == 404) { return null; }
            if (!ReferenceEquals(session, _session)) throw new OperationCanceledException();
            if (!FeatureEnabled("adaptive")) return null;
            if (advice?.IsPlayable != true || Guid.Parse(advice.AttemptId) != easyAttempt)
                throw new GameServiceException("Máy chủ trả về đề xuất độ khó không hợp lệ.");
            advice.OwnerAccountId = session.UserId;
            return _lastLevelAdvice = advice;
        }

        public async Task<LevelRecommendation[]> LoadPendingLevelRecommendationsAsync(CancellationToken cancellation)
        {
            if (!CanJoinClassrooms || !FeatureEnabled("adaptive")) return Array.Empty<LevelRecommendation>();
            var session = _session;
            var pending = await SendAsync<LevelRecommendation[]>("GET", "/me/completion-recommendations/pending",
                session, cancellation: cancellation);
            if (!ReferenceEquals(session, _session)) throw new OperationCanceledException();
            if (!FeatureEnabled("adaptive")) return Array.Empty<LevelRecommendation>();
            var valid = (pending ?? Array.Empty<LevelRecommendation>()).Where(row => row?.IsPlayable == true).ToArray();
            foreach (var row in valid) row.OwnerAccountId = session.UserId;
            return valid;
        }

        public async Task<KnowledgeState> LoadKnowledgeStateAsync(CancellationToken cancellation, string lessonId = "bubble")
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để xem kết quả luyện tập.");
            if (RequiresSignIn()) throw new GameServiceException(SignInAgain, 401);
            var state = await SendAsync<KnowledgeState>("GET", "/me/knowledge-state?lessonId=" + Uri.EscapeDataString(lessonId),
                session, null, cancellation);
            if (!ReferenceEquals(_session, session)) throw new OperationCanceledException();
            if (state == null || state.SchemaVersion != 1 || state.LessonId != lessonId || state.ObservationCount < 0 ||
                state.KnowledgeComponents == null || state.KnowledgeComponents.Any(row => row == null ||
                    string.IsNullOrWhiteSpace(row.KcId) || row.ObservationCount < 0 || row.CorrectCount < 0 ||
                    row.CorrectCount > row.ObservationCount || !Valid(row.ObservedCorrectnessRate) ||
                    !Valid(row.PredictedCorrectnessMean) || !Valid(row.PredictedCorrectnessMin) || !Valid(row.PredictedCorrectnessMax)))
                throw new GameServiceException("Máy chủ trả về thống kê luyện tập không hợp lệ.");
            return state;
        }

        private static bool Valid(double? value) => !value.HasValue || AdaptivePractice.Probability(value.Value);
    }
}

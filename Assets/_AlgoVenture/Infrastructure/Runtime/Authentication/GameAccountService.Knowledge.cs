using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IKnowledgeState
    {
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

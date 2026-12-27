using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IChallengeFeedbackAccount
    {
        Task<GameNotification[]> LoadGameNotificationsAsync(CancellationToken cancellation);
        Task<ChallengeSetFeedback> LoadChallengeFeedbackAsync(string assignmentId, CancellationToken cancellation);
        Task<BubbleReplay> RecommendChallengeReplayAsync(string assignmentId, CancellationToken cancellation);
    }
}

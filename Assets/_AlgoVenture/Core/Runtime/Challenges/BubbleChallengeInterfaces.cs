using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IBubbleDifficultyChallenges
    {
        Task<BubbleChallenge> IssueMapBubbleChallengeAsync(int level, CancellationToken cancellation, bool adaptiveWarmup = false);
    }

    public interface IPendingBubbleChallenge
    {
        bool HasPendingBubbleChallenge(string assignmentId);
    }
}

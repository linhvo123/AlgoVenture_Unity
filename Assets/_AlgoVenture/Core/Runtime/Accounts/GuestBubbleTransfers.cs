using System;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IGuestBubbleTransfers
    {
        Guid? RegisteredGuestTrialId { get; }
        void SaveGuestBubbleAttempt(BubbleAttempt attempt);
        Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
            GuestBubbleTrial trial, CancellationToken cancellation);
    }

    public sealed class GuestBubbleTrial
    {
        public Guid Id { get; }
        public int CompletedLevels { get; }

        public GuestBubbleTrial(Guid id, int completedLevels)
        {
            Id = id;
            CompletedLevels = completedLevels;
        }
    }
}

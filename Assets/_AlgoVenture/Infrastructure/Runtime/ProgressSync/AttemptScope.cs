using System;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    // Capture the actual sign-in, even when the same user signs in twice.
    internal readonly struct AttemptScope
    {
        internal AuthSession Session { get; }
        internal string Directory { get; }
        internal Guid? GuestTrialId { get; }

        internal AttemptScope(AuthSession session, string directory, Guid? guestTrialId)
        {
            Session = session;
            Directory = directory;
            GuestTrialId = guestTrialId;
        }
    }
}

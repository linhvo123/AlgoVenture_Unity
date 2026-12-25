namespace AlgoVenture.Core
{
    public static class AccountRefreshPolicy
    {
        public const float FallbackSeconds = 10f;
        // A safety snapshot covers changes that have no database trigger.
        public const float ReconcileSeconds = 300f;

        public static float AssignmentInterval(bool healthy, System.DateTimeOffset? cutoff, System.DateTimeOffset now)
        {
            if (!healthy || !cutoff.HasValue || cutoff.Value <= now) return FallbackSeconds;
            return (float)System.Math.Min(60, (cutoff.Value - now).TotalSeconds);
        }
    }

    // Only invalidation hints cross this boundary. Data still comes from authorized HTTP calls.
    public interface IAccountStream
    {
        bool StreamHealthy { get; }
        int DataRevision { get; }
        bool HasReactivationNotice { get; }
        void AcknowledgeReactivation();
    }
}

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class LogAcknowledgement : MapProgressResponse
    {
        public int AcknowledgedSequence { get; set; }
        public int? ClientTimeScore { get; set; }
    }
}

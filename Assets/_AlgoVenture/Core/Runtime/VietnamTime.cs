using System;

namespace AlgoVenture.Core
{
    public static class VietnamTime
    {
        private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

        public static DateTimeOffset FromInstant(DateTimeOffset value) => value.ToOffset(Offset);

        public static DateTime Today => FromInstant(DateTimeOffset.UtcNow).Date;
    }
}

using System;

namespace AlgoVenture.Core
{
    public sealed class GameServiceException : Exception
    {
        public long StatusCode { get; }

        public string Code { get; }
        public static bool IsAccountLock(string code) => code is "ACCOUNT_DEACTIVATED" or "ACCOUNT_SUSPENDED";

        public GameServiceException(string message, long statusCode = 0, string code = null) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }
}

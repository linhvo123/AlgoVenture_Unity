using System;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IAccountVerification
    {
        Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation);
        Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation);
        Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation);
    }

    public sealed class PasswordResetGrant
    {
        public string Token { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IAccountVerification
    {
        Task<EmailChallenge> StartRegistrationAsync(string email, CancellationToken cancellation);
        Task<EmailChallenge> ResendRegistrationAsync(Guid id, CancellationToken cancellation);
        Task VerifyRegistrationAsync(Guid id, string otp, string fullName, string password, CancellationToken cancellation);
        Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation);
        Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation);
        Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation);
    }

    public interface IAccountPasswordChange
    {
        Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellation);
    }

    public sealed class EmailChallenge
    {
        public Guid RegistrationId { get; set; }
        public string MaskedEmail { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public int ResendAfterSeconds { get; set; }
    }

    public sealed class PasswordResetGrant
    {
        public string Token { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }
}

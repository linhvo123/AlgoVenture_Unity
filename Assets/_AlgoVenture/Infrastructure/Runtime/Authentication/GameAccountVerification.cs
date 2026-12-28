using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountVerification, IAccountCredentialChange
    {
        public Task<EmailChallenge> StartRegistrationAsync(string email, CancellationToken cancellation) =>
            Verification.StartRegistrationAsync(email, cancellation);

        public Task<EmailChallenge> ResendRegistrationAsync(Guid id, CancellationToken cancellation) =>
            Verification.ResendRegistrationAsync(id, cancellation);

        public Task<Guid?> VerifyRegistrationAsync(Guid id, string otp, string fullName, string password, CancellationToken cancellation,
            string username = null, GuestBubbleTrial guestTrial = null) =>
            Verification.VerifyRegistrationAsync(id, otp, fullName, password, cancellation, username, guestTrial);

        public Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation) =>
            Verification.RequestResetCodeAsync(email, resend, cancellation);

        public Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation) =>
            Verification.VerifyResetCodeAsync(email, otp, cancellation);

        public Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation) =>
            Verification.ResetPasswordAsync(token, newPassword, cancellation);

        public Task<CredentialChallenge> RequestCurrentEmailCodeAsync(string email, CancellationToken cancellation) =>
            Verification.RequestCurrentEmailCodeAsync(email, cancellation);

        public Task VerifyCurrentEmailCodeAsync(Guid challengeId, string otp, CancellationToken cancellation) =>
            Verification.VerifyCurrentEmailCodeAsync(challengeId, otp, cancellation);

        public Task<CredentialChallenge> RequestNewEmailCodeAsync(Guid challengeId, string email, CancellationToken cancellation) =>
            Verification.RequestNewEmailCodeAsync(challengeId, email, cancellation);

        public Task<CredentialChallenge> RequestPasswordChangeAsync(CancellationToken cancellation) =>
            Verification.RequestPasswordChangeAsync(cancellation);

        public Task ChangeEmailAsync(Guid challengeId, string otp, CancellationToken cancellation) =>
            Verification.ChangeEmailAsync(challengeId, otp, cancellation);

        public Task<PasswordResetGrant> VerifyPasswordChangeAsync(Guid challengeId, string otp, CancellationToken cancellation) =>
            Verification.VerifyPasswordChangeAsync(challengeId, otp, cancellation);

        public Task ChangePasswordAsync(string token, string newPassword, string confirmation, CancellationToken cancellation) =>
            Verification.ChangePasswordAsync(token, newPassword, confirmation, cancellation);
    }
}

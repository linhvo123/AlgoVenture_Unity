using System;
using System.Threading;
using System.Threading.Tasks;

namespace AlgoVenture.Core
{
    public interface IAccountVerification
    {
        Task<EmailChallenge> StartRegistrationAsync(string email, CancellationToken cancellation);
        Task<EmailChallenge> ResendRegistrationAsync(Guid id, CancellationToken cancellation);
        Task<Guid?> VerifyRegistrationAsync(Guid id, string otp, string fullName, string password, CancellationToken cancellation,
            string username = null, GuestBubbleTrial guestTrial = null);
        Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation);
        Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation);
        Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation);
    }

    public interface IAccountCredentialChange
    {
        Task<CredentialChallenge> RequestCurrentEmailCodeAsync(string email, CancellationToken cancellation);
        Task VerifyCurrentEmailCodeAsync(Guid challengeId, string otp, CancellationToken cancellation);
        Task<CredentialChallenge> RequestNewEmailCodeAsync(Guid challengeId, string email, CancellationToken cancellation);
        Task ChangeEmailAsync(Guid challengeId, string otp, CancellationToken cancellation);
        Task<CredentialChallenge> RequestPasswordChangeAsync(CancellationToken cancellation);
        Task<PasswordResetGrant> VerifyPasswordChangeAsync(Guid challengeId, string otp, CancellationToken cancellation);
        Task ChangePasswordAsync(string token, string newPassword, string confirmation, CancellationToken cancellation);
    }

    public interface IAccountGoogleLogin
    {
        Task<bool> IsGoogleLoginAvailableAsync(CancellationToken cancellation);
        Task<GoogleLoginResult> LoginWithGoogleAsync(CancellationToken cancellation);
        Task<AuthSession> CompleteGoogleLoginAsync(GoogleOnboardingGrant grant, GoogleProfileForm profile, CancellationToken cancellation);
    }

    public interface IAccountGoogleRedirect
    {
        bool HasGoogleCallback { get; }
    }

    public sealed class CredentialChallenge
    {
        public Guid ChallengeId { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public int ResendAfterSeconds { get; set; }
    }

    public sealed class GoogleLoginResult
    {
        public bool Redirecting { get; set; }
        public AuthSession Session { get; set; }
        public GoogleOnboardingGrant Onboarding { get; set; }
    }

    public sealed class GoogleOnboardingGrant
    {
        public string Token { get; set; }
        public string Email { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }

    public sealed class GoogleProfileForm
    {
        public string Username { get; set; }
        public string FullName { get; set; }
        public string Password { get; set; }
        public string DateOfBirth { get; set; }
        public string Phone { get; set; }
        public string Address { get; set; }
        public GuestBubbleTrial GuestTrial { get; set; }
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

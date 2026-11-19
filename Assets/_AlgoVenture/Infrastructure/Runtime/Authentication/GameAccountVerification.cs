using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountVerification, IAccountPasswordChange, IAccountUsername
    {
        public async Task<EmailChallenge> StartRegistrationAsync(string email, CancellationToken cancellation) =>
            ValidateChallenge(await PostVerificationAsync<EmailChallenge>("/registrations", new { email }, cancellation));

        public async Task<EmailChallenge> ResendRegistrationAsync(Guid id, CancellationToken cancellation) =>
            ValidateChallenge(await PostVerificationAsync<EmailChallenge>($"/registrations/{id:D}/resend", null, cancellation));

        public async Task<Guid?> VerifyRegistrationAsync(Guid id, string otp, string fullName, string password, CancellationToken cancellation,
            string username = null, GuestBubbleTrial guestTrial = null)
        {
            var result = await PostVerificationAsync<RegistrationReceipt>("/registrations/verify",
                new { registrationId = id, otp, fullName, password, username, guestTrial }, cancellation);
            return result?.GuestBubbleTrialId;
        }

        public async Task<string> RequestResetCodeAsync(string email, bool resend, CancellationToken cancellation)
        {
            var result = await PostVerificationAsync<VerificationNotice>(
                resend ? "/password-reset-otp-resends" : "/password-reset-otp-requests", new { email }, cancellation);
            return result.Message;
        }

        public async Task<PasswordResetGrant> VerifyResetCodeAsync(string email, string otp, CancellationToken cancellation)
        {
            var grant = await PostVerificationAsync<PasswordResetGrant>("/password-reset-otp-verifications", new { email, otp }, cancellation);
            if (string.IsNullOrWhiteSpace(grant.Token) || grant.ExpiresAt <= DateTimeOffset.UtcNow)
                throw new GameServiceException("Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
            return grant;
        }

        public async Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation)
        {
            await PostVerificationAsync<object>("/password-resets", new { token, newPassword }, cancellation);
        }

        public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để đổi mật khẩu.");
            await SendAsync<object>("POST", "/auth/change-password", session, new { currentPassword, newPassword }, cancellation);
        }

        public async Task<string> GetUsernameAsync(CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để xem tên đăng nhập.");
            return (await SendAsync<UsernameResponse>("GET", "/auth/username", session, null, cancellation)).Username;
        }

        public async Task<string> ChangeUsernameAsync(string username, CancellationToken cancellation)
        {
            var session = _session ?? throw new GameServiceException("Hãy đăng nhập để đổi tên đăng nhập.");
            return (await SendAsync<UsernameResponse>("PUT", "/auth/username", session, new { username }, cancellation)).Username;
        }

        private async Task<T> PostVerificationAsync<T>(string path, object body, CancellationToken cancellation)
        {
            // These shared account endpoints use Spring's CSRF cookie/header pair. Game JWTs stay on /api/game.
            var csrf = await SendAsync<CsrfResponse>("GET", "/csrf", null, null, cancellation, "/api/auth");
            if (!string.Equals(csrf.HeaderName, "X-XSRF-TOKEN", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(csrf.Token) || csrf.Token.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return await SendAsync<T>("POST", path, null, body, cancellation, "/api/auth", csrf.Token);
        }

        private static EmailChallenge ValidateChallenge(EmailChallenge challenge)
        {
            if (challenge.RegistrationId == Guid.Empty || string.IsNullOrWhiteSpace(challenge.MaskedEmail) ||
                challenge.ExpiresAt <= DateTimeOffset.UtcNow || challenge.ResendAfterSeconds < 0)
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return challenge;
        }

        private sealed class VerificationNotice { public string Message { get; set; } }
        private sealed class RegistrationReceipt { public Guid? GuestBubbleTrialId { get; set; } }
        private sealed class UsernameResponse { public string Username { get; set; } }

        private sealed class CsrfResponse
        {
            public string HeaderName { get; set; }
            public string Token { get; set; }
        }
    }
}

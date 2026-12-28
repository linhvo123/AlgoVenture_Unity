using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal sealed class VerificationApi : IAccountVerification, IAccountCredentialChange
    {
        private readonly IGameApi _api;
        private readonly ServerClock _clock;
        private readonly AccountSession _sessions;

        internal VerificationApi(IGameApi api, ServerClock clock, AccountSession sessions)
        {
            _api = api;
            _clock = clock;
            _sessions = sessions;
        }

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
            if (string.IsNullOrWhiteSpace(grant.Token) || grant.ExpiresAt <= _clock.Now)
                throw new GameServiceException("Phiên đặt lại mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
            return grant;
        }

        public async Task ResetPasswordAsync(string token, string newPassword, CancellationToken cancellation)
        {
            await PostVerificationAsync<object>("/password-resets", new { token, newPassword }, cancellation);
        }

        public Task<CredentialChallenge> RequestCurrentEmailCodeAsync(string email, CancellationToken cancellation) =>
            RequestCredentialCodeAsync("/auth/email-change/code-requests", new { email }, cancellation);

        public async Task VerifyCurrentEmailCodeAsync(Guid challengeId, string otp, CancellationToken cancellation)
        {
            await PostCredentialAsync<object>("/auth/email-change/code-verifications", new { challengeId, otp }, cancellation);
        }

        public Task<CredentialChallenge> RequestNewEmailCodeAsync(Guid challengeId, string email, CancellationToken cancellation) =>
            RequestCredentialCodeAsync("/auth/email-change/new-code-requests", new { challengeId, email }, cancellation);

        public Task<CredentialChallenge> RequestPasswordChangeAsync(CancellationToken cancellation) =>
            RequestCredentialCodeAsync("/auth/password-change/code-requests", null, cancellation);

        private async Task<CredentialChallenge> RequestCredentialCodeAsync(string path, object body, CancellationToken cancellation)
        {
            var challenge = await PostCredentialAsync<CredentialChallenge>(path, body, cancellation);
            if (challenge.ChallengeId == Guid.Empty || challenge.ExpiresAt <= _clock.Now || challenge.ResendAfterSeconds < 0)
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return challenge;
        }

        public async Task ChangeEmailAsync(Guid challengeId, string otp, CancellationToken cancellation)
        {
            await PostCredentialAsync<object>("/auth/email-change", new { challengeId, otp }, cancellation);
        }

        public async Task<PasswordResetGrant> VerifyPasswordChangeAsync(Guid challengeId, string otp, CancellationToken cancellation)
        {
            var grant = await PostCredentialAsync<PasswordResetGrant>("/auth/password-change/code-verifications",
                new { challengeId, otp }, cancellation);
            if (string.IsNullOrWhiteSpace(grant.Token) || grant.ExpiresAt <= _clock.Now)
                throw new GameServiceException("Phiên đổi mật khẩu đã hết hạn. Vui lòng yêu cầu mã mới.");
            return grant;
        }

        public async Task ChangePasswordAsync(string token, string newPassword, string confirmation, CancellationToken cancellation)
        {
            await PostCredentialAsync<object>("/auth/change-password", new { token, newPassword, confirmation }, cancellation);
        }

        private Task<T> PostCredentialAsync<T>(string path, object body, CancellationToken cancellation)
        {
            var session = _sessions.Current ?? throw new GameServiceException("Hãy đăng nhập để tiếp tục.");
            return _api.SendAsync<T>("POST", path, session, body, cancellation);
        }

        private async Task<T> PostVerificationAsync<T>(string path, object body, CancellationToken cancellation)
        {
            // Các endpoint tài khoản dùng chung sử dụng cặp cookie và header CSRF của Spring. JWT của game chỉ dùng cho /api/game.
            var csrf = await _api.SendAsync<CsrfResponse>("GET", "/csrf", null, null, cancellation, "/api/auth");
            if (!string.Equals(csrf.HeaderName, "X-XSRF-TOKEN", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(csrf.Token) || csrf.Token.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return await _api.SendAsync<T>("POST", path, null, body, cancellation, "/api/auth", csrf.Token);
        }

        internal EmailChallenge ValidateChallenge(EmailChallenge challenge)
        {
            if (challenge.RegistrationId == Guid.Empty || string.IsNullOrWhiteSpace(challenge.MaskedEmail) ||
                challenge.ExpiresAt <= _clock.Now || challenge.ResendAfterSeconds < 0)
                throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
            return challenge;
        }

        private sealed class VerificationNotice { public string Message { get; set; } }
        private sealed class RegistrationReceipt { public Guid? GuestBubbleTrialId { get; set; } }

        private sealed class CsrfResponse
        {
            public string HeaderName { get; set; }
            public string Token { get; set; }
        }
    }
}

using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Http;

namespace AlgoVenture.Infrastructure.Authentication
{
    internal sealed class AuthenticationApi
    {
        private readonly IGameApi _api;
        private readonly ServerClock _clock;

        internal AuthenticationApi(IGameApi api, ServerClock clock)
        {
            _api = api;
            _clock = clock;
        }

        public Task<AuthSession> LoginAsync(string identifier, string password, CancellationToken cancellation)
        {
            string value = identifier.Trim();
            object credentials = value.Contains("@") ? new { email = value, password } : new { username = value, password };
            return AuthenticateAsync("/auth/login", credentials, cancellation);
        }

        public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) =>
            RegisterWithGuestTrialAsync(name, email, password, null, cancellation);

        public Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
            GuestBubbleTrial trial, CancellationToken cancellation) =>
            AuthenticateAsync("/auth/register", new { email, password, fullName = name, guestTrial = trial }, cancellation);

        private async Task<AuthSession> AuthenticateAsync(string path, object body, CancellationToken cancellation)
        {
            AuthResponse response;
            try { response = await _api.SendAsync<AuthResponse>("POST", path, null, body, cancellation); }
            catch (GameServiceException error) when (error.StatusCode > 0 && !GameServiceException.IsAccountLock(error.Code))
            {
                string message = error.StatusCode switch
                {
                    400 => "Thông tin chưa hợp lệ. Kiểm tra các trường và thử lại.",
                    401 when path == "/auth/login" => "Email, tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản đã bị khóa.",
                    401 => "Phiên đăng nhập đã hết hạn.",
                    403 => "Tài khoản không có quyền truy cập game hoặc đã bị khóa.",
                    409 => "Email này đã được đăng ký. Hãy đăng nhập hoặc dùng email khác.",
                    429 => "Bạn đã thử quá nhiều lần. Vui lòng đợi rồi thử lại.",
                    _ => "Máy chủ đang gặp sự cố. Vui lòng thử lại sau."
                };
                throw new GameServiceException(message, error.StatusCode);
            }
            return ReadSession(response);
        }

        internal AuthSession ReadSession(AuthResponse response)
        {
            long now = _clock.Now.ToUnixTimeMilliseconds();
            if (!TryNormalizeUserId(response.UserId, out string userId) || string.IsNullOrWhiteSpace(response.FullName) ||
                string.IsNullOrWhiteSpace(response.Token) || response.TokenType != "Bearer" ||
                response.Role is not ("ADMIN" or "INSTRUCTOR" or "LEARNER") ||
                response.ExpiresIn <= 0 || response.ExpiresIn > long.MaxValue - now)
                throw new GameServiceException("Máy chủ trả về phiên đăng nhập không hợp lệ.");
            long expiresAt = Math.Min(now + response.ExpiresIn, response.ExpiresAt ?? long.MaxValue);
            if (expiresAt <= now) throw new GameServiceException("Máy chủ trả về phiên đăng nhập đã hết hạn.");
            return new AuthSession(userId, response.FullName, response.Token, expiresAt, response.Role);
        }

        internal static bool TryNormalizeUserId(string value, out string userId)
        {
            // ID đã chuẩn hóa giữ đường dẫn lưu tài khoản ổn định và loại bỏ những giá trị có thể trở thành đoạn đường dẫn.
            if (Guid.TryParseExact(value, "D", out Guid uuid) && uuid != Guid.Empty)
            {
                userId = uuid.ToString("D");
                return true;
            }
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long legacyId) && legacyId > 0)
            {
                userId = legacyId.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            userId = null;
            return false;
        }
    }
}

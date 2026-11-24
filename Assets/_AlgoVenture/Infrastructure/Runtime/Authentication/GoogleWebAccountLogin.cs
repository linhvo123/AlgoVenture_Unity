#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using Newtonsoft.Json;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGoogleRedirect
    {
        private const string WebGooglePath = GooglePath + "/web";

        [DllImport("__Internal")] private static extern int AV_GoogleHasCallback();
        [DllImport("__Internal")] private static extern string AV_GoogleTakeCallback();
        [DllImport("__Internal")] private static extern string AV_GoogleRandomSecret();
        [DllImport("__Internal")] private static extern int AV_GoogleRedirect(string url, string attempt);

        public bool HasGoogleCallback => AV_GoogleHasCallback() == 1;

        private Task<WebGoogleOptions> GetWebGoogleOptionsAsync(CancellationToken cancellation) =>
            SendAsync<WebGoogleOptions>("GET", WebGooglePath, null, null, cancellation);

        private bool SupportsWebGoogle(WebGoogleOptions options) =>
            !string.IsNullOrWhiteSpace(options.ClientId) &&
            string.Equals(options.RedirectUri, _apiBase + "/google-callback.html", StringComparison.Ordinal);

        private async Task<GoogleLoginResult> LoginWithWebGoogleAsync(CancellationToken cancellation)
        {
            if (HasGoogleCallback)
            {
                var callback = JsonConvert.DeserializeObject<WebGoogleCallback>(AV_GoogleTakeCallback() ?? "{}");
                if (callback?.Code == null)
                    throw new GameServiceException(callback?.Cancelled == true
                        ? "Bạn đã hủy đăng nhập Google."
                        : "Phiên đăng nhập Google đã hết hạn. Vui lòng thử lại.");
                return ReadGoogleResult(await SendAsync<AuthResponse>("POST", WebGooglePath, null,
                    new { callback.Code, callback.Nonce, callback.Verifier }, cancellation));
            }

            var options = await GetWebGoogleOptionsAsync(cancellation);
            if (!SupportsWebGoogle(options))
                throw new GameServiceException("Đăng nhập Google trên web chưa được cấu hình.");
            var attempt = new
            {
                state = AV_GoogleRandomSecret(), nonce = AV_GoogleRandomSecret(),
                verifier = AV_GoogleRandomSecret(), expiresAt = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeMilliseconds()
            };
            if (attempt.state == null || attempt.nonce == null || attempt.verifier == null)
                throw new GameServiceException("Trình duyệt chưa hỗ trợ đăng nhập Google.");

            using var sha = SHA256.Create();
            string challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(attempt.verifier)));
            string url = "https://accounts.google.com/o/oauth2/v2/auth?" +
                "response_type=code&scope=openid%20email&prompt=select_account&code_challenge_method=S256" +
                "&client_id=" + Uri.EscapeDataString(options.ClientId) +
                "&redirect_uri=" + Uri.EscapeDataString(options.RedirectUri) +
                "&state=" + attempt.state + "&nonce=" + attempt.nonce + "&code_challenge=" + challenge;
            cancellation.ThrowIfCancellationRequested();
            if (AV_GoogleRedirect(url, JsonConvert.SerializeObject(attempt)) != 1)
                throw new GameServiceException("Trình duyệt chưa cho phép mở trang đăng nhập Google.");
            return new GoogleLoginResult { Redirecting = true };
        }

        private sealed class WebGoogleOptions
        {
            public string ClientId { get; set; }
            public string RedirectUri { get; set; }
        }

        private sealed class WebGoogleCallback
        {
            public string Code { get; set; }
            public string Nonce { get; set; }
            public string Verifier { get; set; }
            public bool Cancelled { get; set; }
        }
    }
}
#endif

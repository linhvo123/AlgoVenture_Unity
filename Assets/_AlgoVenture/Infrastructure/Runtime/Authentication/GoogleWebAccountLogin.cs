#if UNITY_WEBGL && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGoogleRedirect
    {
        private const string WebGooglePath = GooglePath + "/web";

        [DllImport("__Internal")] private static extern int AV_GoogleHasCallback();
        [DllImport("__Internal")] private static extern string AV_GoogleTakeCallback();
        [DllImport("__Internal")] private static extern string AV_GoogleRandomSecret();
        [DllImport("__Internal")] private static extern int AV_GoogleOpenPopup(string url, string state);
        [DllImport("__Internal")] private static extern string AV_GooglePollPopup();
        [DllImport("__Internal")] private static extern void AV_GoogleClosePopup();

        public bool HasGoogleCallback => AV_GoogleHasCallback() == 1;

        private Task<WebGoogleOptions> GetWebGoogleOptionsAsync(CancellationToken cancellation) =>
            SendAsync<WebGoogleOptions>("GET", WebGooglePath, null, null, cancellation);

        private bool SupportsWebGoogle(WebGoogleOptions options) =>
            !string.IsNullOrWhiteSpace(options.ClientId) &&
            string.Equals(options.RedirectUri, _apiBase + "/google-callback.html", StringComparison.Ordinal);

        private async Task<GoogleLoginResult> LoginWithWebGoogleAsync(CancellationToken cancellation)
        {
            // Thẻ trình duyệt quay về từ bản cũ vẫn có thể hoàn tất lượt đăng nhập đã bắt đầu trong chính thẻ đó.
            var callback = HasGoogleCallback
                ? JsonConvert.DeserializeObject<WebGoogleCallback>(AV_GoogleTakeCallback() ?? "{}")
                : await RequestWebGoogleCodeAsync(cancellation);
            if (callback?.Error == "connection_failed")
                throw new GameServiceException("Không kết nối được máy chủ. Hãy kiểm tra kết nối và thử lại.");
            if (callback?.Error == "not_configured")
                throw new GameServiceException("Đăng nhập Google trên web chưa được cấu hình.");
            if (callback?.Error == "invalid_response")
                throw new GameServiceException("Không thể nhận kết quả từ Google. Vui lòng thử lại.");
            if (string.IsNullOrEmpty(callback?.Code))
                throw new GameServiceException(callback?.Cancelled == true || callback?.Error == "access_denied"
                    ? "Bạn đã hủy đăng nhập Google."
                    : "Phiên đăng nhập Google đã hết hạn. Vui lòng thử lại.");
            return ReadGoogleResult(await SendAsync<AuthResponse>("POST", WebGooglePath, null,
                new { callback.Code, callback.Nonce, callback.Verifier }, cancellation));
        }

        private async Task<WebGoogleCallback> RequestWebGoogleCodeAsync(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            string stateToken = AV_GoogleRandomSecret(), nonce = AV_GoogleRandomSecret(), verifier = AV_GoogleRandomSecret();
            if (stateToken == null || nonce == null || verifier == null)
                throw new GameServiceException("Trình duyệt chưa hỗ trợ đăng nhập Google.");
            string state = "popup." + stateToken;
            using var sha = SHA256.Create();
            string challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            string url = _apiBase + "/google-callback.html#popup=start&state=" + state +
                "&nonce=" + nonce + "&challenge=" + challenge;
            if (AV_GoogleOpenPopup(url, state) == 0)
                throw new GameServiceException("Trình duyệt đã chặn cửa sổ Google. Hãy cho phép cửa sổ bật lên rồi thử lại.");
            try
            {
                var deadline = DateTimeOffset.UtcNow.AddMinutes(5);
                while (DateTimeOffset.UtcNow < deadline)
                {
                    cancellation.ThrowIfCancellationRequested();
                    string reply = AV_GooglePollPopup();
                    if (reply != null)
                    {
                        var result = JsonConvert.DeserializeObject<WebGoogleCallback>(reply);
                        result.Nonce = nonce;
                        result.Verifier = verifier;
                        return result;
                    }
                    await Awaitable.NextFrameAsync(cancellation);
                }
                throw new GameServiceException("Phiên đăng nhập Google đã hết hạn. Vui lòng thử lại.");
            }
            finally { AV_GoogleClosePopup(); }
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
            public string Error { get; set; }
        }
    }
}
#endif

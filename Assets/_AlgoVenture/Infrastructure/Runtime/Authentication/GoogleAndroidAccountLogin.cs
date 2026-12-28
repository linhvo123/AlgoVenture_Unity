#if UNITY_ANDROID && !UNITY_EDITOR
using System;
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
        private const string AndroidGooglePath = GooglePath + "/web";
        private const string AndroidGoogleAttempt = "algoventure.google.android.attempt";
        private const string CallbackPrefix = "algoventure://google/callback?";

        public bool HasGoogleCallback => MatchesAndroidCallback(Application.absoluteURL, ReadAndroidAttempt());

        private Task<AndroidGoogleOptions> GetAndroidGoogleOptionsAsync(CancellationToken cancellation) =>
            _api.SendAsync<AndroidGoogleOptions>("GET", AndroidGooglePath, null, null, cancellation);

        private static bool SupportsAndroidGoogle(AndroidGoogleOptions options) =>
            !string.IsNullOrWhiteSpace(options.ClientId) &&
            Uri.TryCreate(options.RedirectUri, UriKind.Absolute, out var redirect) &&
            (redirect.Scheme == Uri.UriSchemeHttps || (redirect.Scheme == Uri.UriSchemeHttp && redirect.IsLoopback)) &&
            redirect.AbsolutePath == "/google-callback.html" &&
            string.IsNullOrEmpty(redirect.UserInfo) && string.IsNullOrEmpty(redirect.Query) &&
            string.IsNullOrEmpty(redirect.Fragment);

        private async Task<GoogleLoginResult> LoginWithAndroidGoogleAsync(CancellationToken cancellation)
        {
            var attempt = ReadAndroidAttempt();
            if (MatchesAndroidCallback(Application.absoluteURL, attempt))
                return await CompleteAndroidGoogleCallbackAsync(Application.absoluteURL, attempt, cancellation);

            var options = await GetAndroidGoogleOptionsAsync(cancellation);
            if (!SupportsAndroidGoogle(options))
                throw new GameServiceException("Đăng nhập Google trên Android chưa được cấu hình.");

            attempt = new AndroidAttempt("android." + NewGoogleSecret(), NewGoogleSecret(), NewGoogleSecret(),
                DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeMilliseconds());
            PlayerPrefs.SetString(AndroidGoogleAttempt, JsonConvert.SerializeObject(attempt));
            PlayerPrefs.Save();

            using var sha = SHA256.Create();
            string challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(attempt.Verifier)));
            string url = "https://accounts.google.com/o/oauth2/v2/auth?" +
                "response_type=code&scope=openid%20email&prompt=select_account&code_challenge_method=S256" +
                "&client_id=" + Uri.EscapeDataString(options.ClientId) +
                "&redirect_uri=" + Uri.EscapeDataString(options.RedirectUri) +
                "&state=" + attempt.State + "&nonce=" + attempt.Nonce + "&code_challenge=" + challenge;

            var callback = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            void ReceiveCallback(string incoming)
            {
                if (MatchesAndroidCallback(incoming, attempt)) callback.TrySetResult(incoming);
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            using var stop = deadline.Token.Register(() => callback.TrySetCanceled());
            Application.deepLinkActivated += ReceiveCallback;
            try
            {
                deadline.Token.ThrowIfCancellationRequested();
                Application.OpenURL(url);
                return await CompleteAndroidGoogleCallbackAsync(await callback.Task, attempt, deadline.Token);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                throw new GameServiceException("Đăng nhập Google đã hết thời gian chờ. Vui lòng thử lại.");
            }
            finally
            {
                Application.deepLinkActivated -= ReceiveCallback;
                ClearAndroidAttempt();
            }
        }

        private async Task<GoogleLoginResult> CompleteAndroidGoogleCallbackAsync(
            string callback, AndroidAttempt attempt, CancellationToken cancellation)
        {
            ClearAndroidAttempt();
            string query = callback.Substring(CallbackPrefix.Length);
            string error = QueryValue(query, "error");
            string code = QueryValue(query, "code");
            if (error != null || string.IsNullOrEmpty(code) || code.Length > 2048)
                throw new GameServiceException(error == "access_denied"
                    ? "Bạn đã hủy đăng nhập Google."
                    : "Không thể nhận kết quả từ Google. Vui lòng thử lại.");
            return ReadGoogleResult(await _api.SendAsync<AuthResponse>("POST", AndroidGooglePath, null,
                new { code, attempt.Nonce, attempt.Verifier }, cancellation));
        }

        private static bool MatchesAndroidCallback(string callback, AndroidAttempt attempt) =>
            attempt != null && !string.IsNullOrEmpty(attempt.State) &&
            attempt.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() &&
            callback != null && callback.StartsWith(CallbackPrefix, StringComparison.Ordinal) &&
            string.Equals(QueryValue(callback.Substring(CallbackPrefix.Length), "state"), attempt.State, StringComparison.Ordinal);

        private static AndroidAttempt ReadAndroidAttempt()
        {
            try { return JsonConvert.DeserializeObject<AndroidAttempt>(PlayerPrefs.GetString(AndroidGoogleAttempt)); }
            catch (JsonException) { return null; }
        }

        private static void ClearAndroidAttempt()
        {
            if (!PlayerPrefs.HasKey(AndroidGoogleAttempt)) return;
            PlayerPrefs.DeleteKey(AndroidGoogleAttempt);
            PlayerPrefs.Save();
        }

        private sealed class AndroidGoogleOptions
        {
            public string ClientId { get; set; }
            public string RedirectUri { get; set; }
        }

        private sealed class AndroidAttempt
        {
            public AndroidAttempt(string state, string nonce, string verifier, long expiresAt)
            {
                State = state;
                Nonce = nonce;
                Verifier = verifier;
                ExpiresAt = expiresAt;
            }

            public string State { get; }
            public string Nonce { get; }
            public string Verifier { get; }
            public long ExpiresAt { get; }
        }
    }
}
#endif

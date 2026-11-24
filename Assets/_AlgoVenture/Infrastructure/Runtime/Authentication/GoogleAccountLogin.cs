using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using UnityEngine;

namespace AlgoVenture.Infrastructure.Authentication
{
    public sealed partial class GameAccountService : IAccountGoogleLogin
    {
        private const string GooglePath = "/auth/google";

        public async Task<bool> IsGoogleLoginAvailableAsync(CancellationToken cancellation)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            var status = await SendAsync<GoogleOptions>("GET", GooglePath, null, null, cancellation);
            return !string.IsNullOrWhiteSpace(status.ClientId);
#elif UNITY_WEBGL
            return SupportsWebGoogle(await GetWebGoogleOptionsAsync(cancellation));
#elif UNITY_ANDROID
            return SupportsAndroidGoogle(await GetAndroidGoogleOptionsAsync(cancellation));
#else
            return await Task.FromResult(false);
#endif
        }

        public async Task<GoogleLoginResult> LoginWithGoogleAsync(CancellationToken cancellation)
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            var options = await SendAsync<GoogleOptions>("GET", GooglePath, null, null, cancellation);
            if (string.IsNullOrWhiteSpace(options.ClientId))
                throw new GameServiceException("Đăng nhập Google chưa được cấu hình.");

            string verifier = NewGoogleSecret();
            string state = NewGoogleSecret();
            string nonce = NewGoogleSecret();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));

            var listener = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                listener.Start();
                using var stop = deadline.Token.Register(listener.Stop);
                string redirectUri = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/google/callback";
                using var sha = SHA256.Create();
                string challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
                string url = "https://accounts.google.com/o/oauth2/v2/auth?" +
                    "response_type=code&scope=openid%20email&prompt=select_account&code_challenge_method=S256" +
                    "&client_id=" + Uri.EscapeDataString(options.ClientId) +
                    "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                    "&state=" + state + "&nonce=" + nonce + "&code_challenge=" + challenge;
                string callbackPage = Resources.Load<TextAsset>("GoogleLoginCallback").text;
                Application.OpenURL(url);
                string code = await WaitForGoogleCodeAsync(listener, new Uri(redirectUri), state, callbackPage, deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                var response = await SendAsync<AuthResponse>("POST", GooglePath, null,
                    new { code, verifier, nonce, redirectUri }, deadline.Token);
                return ReadGoogleResult(response);
            }
            catch (Exception error) when (deadline.IsCancellationRequested &&
                (error is OperationCanceledException or SocketException or ObjectDisposedException or InvalidOperationException))
            {
                cancellation.ThrowIfCancellationRequested();
                throw new GameServiceException("Đăng nhập Google đã hết thời gian chờ. Vui lòng thử lại.");
            }
            catch (SocketException)
            {
                throw new GameServiceException("Không mở được kết nối đăng nhập Google trên máy này.");
            }
            finally { listener.Stop(); }
#elif UNITY_WEBGL
            return await LoginWithWebGoogleAsync(cancellation);
#elif UNITY_ANDROID
            return await LoginWithAndroidGoogleAsync(cancellation);
#else
            await Task.CompletedTask;
            throw new GameServiceException("Đăng nhập Google chưa hỗ trợ nền tảng này.");
#endif
        }

        public async Task<AuthSession> CompleteGoogleLoginAsync(GoogleOnboardingGrant grant, GoogleProfileForm profile,
            CancellationToken cancellation) =>
            ReadSession(await SendAsync<AuthResponse>("POST", GooglePath + "/onboarding", null,
                new { onboardingToken = grant.Token, profile }, cancellation));

        private static GoogleLoginResult ReadGoogleResult(AuthResponse response)
        {
            if (string.IsNullOrWhiteSpace(response.OnboardingToken))
                return new GoogleLoginResult { Session = ReadSession(response) };
            if (string.IsNullOrWhiteSpace(response.Email) || !response.OnboardingExpiresAt.HasValue ||
                response.OnboardingExpiresAt.Value <= DateTimeOffset.UtcNow)
                throw new GameServiceException("Phiên thiết lập tài khoản đã hết hạn. Hãy đăng nhập lại bằng Google.");
            return new GoogleLoginResult { Onboarding = new GoogleOnboardingGrant
            {
                Token = response.OnboardingToken,
                Email = response.Email,
                ExpiresAt = response.OnboardingExpiresAt.Value
            }};
        }

#if UNITY_EDITOR || UNITY_STANDALONE
        private static async Task<string> WaitForGoogleCodeAsync(
            TcpListener listener, Uri redirect, string expectedState, string callbackPage, CancellationToken cancellation)
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                using var client = await listener.AcceptTcpClientAsync();
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                using var close = requestTimeout.Token.Register(client.Close);
                try
                {
                    var stream = client.GetStream();
                    var (target, acceptLanguage) = await ReadCallbackRequestAsync(stream, redirect.Authority, requestTimeout.Token);
                    var response = ParseCallback(target, redirect, expectedState);
                    string language = GoogleCallbackPage.SelectLanguage(acceptLanguage);
                    string reply = GoogleCallbackPage.Render(callbackPage, language, response.valid, response.code != null);
                    var bytes = Encoding.UTF8.GetBytes(reply);
                    var header = Encoding.ASCII.GetBytes(
                        (response.valid ? "HTTP/1.1 200 OK" : "HTTP/1.1 400 Bad Request") +
                        "\r\nContent-Type: text/html; charset=utf-8\r\nContent-Language: " + language +
                        "\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'" +
                        "\r\nCache-Control: no-store" +
                        "\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: " + bytes.Length + "\r\n\r\n");
                    await stream.WriteAsync(header, 0, header.Length, requestTimeout.Token);
                    await stream.WriteAsync(bytes, 0, bytes.Length, requestTimeout.Token);
                    if (response.valid)
                        return response.code ?? throw new GameServiceException("Bạn đã hủy đăng nhập Google.");
                }
                catch (Exception error) when (error is System.IO.IOException or ObjectDisposedException or OperationCanceledException)
                {
                    cancellation.ThrowIfCancellationRequested();
                    // Ignore closed connections and wait for the actual browser redirect.
                }
            }
        }

        private static async Task<(string target, string acceptLanguage)> ReadCallbackRequestAsync(
            NetworkStream stream, string host, CancellationToken cancellation)
        {
            var buffer = new byte[8192];
            int length = 0;
            while (length < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer, length, buffer.Length - length, cancellation);
                if (read == 0) break;
                length += read;
                string request = Encoding.ASCII.GetString(buffer, 0, length);
                int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0) continue;

                var lines = request.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
                var requestLine = lines[0].Split(' ');
                var hostHeaders = lines.Skip(1).Where(line => line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)).ToArray();
                string target = requestLine.Length == 3 && requestLine[0] == "GET" &&
                    hostHeaders.Length == 1 && string.Equals(hostHeaders[0].Substring(5).Trim(), host, StringComparison.Ordinal)
                    ? requestLine[1] : null;
                const string languageHeader = "Accept-Language:";
                string acceptLanguage = string.Join(",", lines.Skip(1)
                    .Where(line => line.StartsWith(languageHeader, StringComparison.OrdinalIgnoreCase))
                    .Select(line => line.Substring(languageHeader.Length)));
                return (target, acceptLanguage);
            }
            return (null, "");
        }

        private static (bool valid, string code) ParseCallback(string target, Uri redirect, string expectedState)
        {
            if (target == null || !target.StartsWith(redirect.AbsolutePath + "?", StringComparison.Ordinal)) return (false, null);
            int query = target.IndexOf('?');
            string state = QueryValue(target.Substring(query + 1), "state");
            if (!string.Equals(state, expectedState, StringComparison.Ordinal)) return (false, null);
            string code = QueryValue(target.Substring(query + 1), "code");
            string error = QueryValue(target.Substring(query + 1), "error");
            if (!string.IsNullOrEmpty(error)) return (true, null);
            return !string.IsNullOrEmpty(code) && code.Length <= 2048 ? (true, code) : (false, null);
        }

#endif

        private static string QueryValue(string query, string name)
        {
            var matches = query.Split('&').Where(param => param.StartsWith(name + "=", StringComparison.Ordinal)).ToArray();
            return matches.Length == 1 ? Uri.UnescapeDataString(matches[0].Substring(name.Length + 1).Replace('+', ' ')) : null;
        }

        private static string NewGoogleSecret()
        {
            var bytes = new byte[32];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            return Base64Url(bytes);
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private sealed class GoogleOptions { public string ClientId { get; set; } }
    }
}

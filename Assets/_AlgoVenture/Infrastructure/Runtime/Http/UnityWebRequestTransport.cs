using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace AlgoVenture.Infrastructure.Http
{
    internal sealed class UnityWebRequestTransport
    {
        private readonly string _baseUrl;

        internal UnityWebRequestTransport(string baseUrl) => _baseUrl = baseUrl;

        internal readonly struct Response
        {
            internal readonly long Status;
            internal readonly bool Success, ConnectionError;
            internal readonly string Body, Date;

            internal Response(UnityWebRequest request)
            {
                Status = request.responseCode;
                Success = request.result == UnityWebRequest.Result.Success;
                ConnectionError = request.result == UnityWebRequest.Result.ConnectionError;
                Body = request.downloadHandler.text;
                Date = request.GetResponseHeader("Date");
            }
        }

        internal async Task<Response> SendAsync(string method, string apiPrefix, string path,
            AuthSession session, byte[] payload, string csrfToken, CancellationToken cancellation)
        {
            if (!Uri.TryCreate(_baseUrl, UriKind.Absolute, out var address) ||
                (address.Scheme != Uri.UriSchemeHttps &&
                    !(address.Scheme == Uri.UriSchemeHttp && (address.IsLoopback || Application.isEditor || Debug.isDebugBuild))) ||
                !string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query) ||
                !string.IsNullOrEmpty(address.Fragment))
                throw new GameServiceException("Hãy cấu hình địa chỉ máy chủ HTTPS hoặc localhost trong AppConfig.");
            using var request = new UnityWebRequest(_baseUrl + apiPrefix + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15,
                redirectLimit = 0
            };
            if (session != null) request.SetRequestHeader("Authorization", "Bearer " + session.AccessToken);
            if (csrfToken != null)
            {
                request.SetRequestHeader("X-XSRF-TOKEN", csrfToken);
                // UnityWebRequest gửi cookie XSRF-TOKEN nhận được từ yêu cầu GET trước đó.
            }
            if (payload != null)
            {
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.SetRequestHeader("Content-Type", "application/json");
            }
            var operation = request.SendWebRequest();
            while (!operation.isDone) await Awaitable.NextFrameAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return new Response(request);
        }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Classrooms;
using UnityEngine;
using UnityEngine.Networking;

namespace AlgoVenture.Infrastructure.Http
{
    internal sealed class UnityWebRequestTransport
    {
        private readonly string _baseUrl;

        private readonly ClassroomDevice _device;

        internal UnityWebRequestTransport(string baseUrl, ClassroomDevice device)
        {
            _baseUrl = baseUrl;
            _device = device;
        }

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
            AuthSession session, byte[] payload, string csrfToken, CancellationToken cancellation, bool classroomEvidence,
            string leaveWork)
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
            if (leaveWork != null && apiPrefix == "/api/learner" && method == "DELETE")
                request.SetRequestHeader("X-Classroom-Leave-Work", leaveWork);
            if (session != null && apiPrefix == "/api/game")
            {
                bool assigned = path.Contains("assignmentId=");
                bool stagePreview = path.StartsWith("/instructor-preview/assignments/", StringComparison.Ordinal)
                    && path.Contains("?lessonId=");
                if (assigned || classroomEvidence)
                    request.SetRequestHeader("X-Classroom-Device", _device.Id);
                // A preview needs the shipped scene revision, but never starts a learner session.
                if (assigned || stagePreview)
                    request.SetRequestHeader("X-Classroom-Scene-Version",
                        ClassroomDevice.SceneVersionForRequest(path).ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (assigned && method == "POST" && _device.StageForRequest(path) is int stage)
                    request.SetRequestHeader("X-Classroom-Stage", stage.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (assigned && path.StartsWith("/me/assignment-lesson-access?", StringComparison.Ordinal) &&
                    path.Contains("&starting=true"))
                    request.SetRequestHeader("X-Classroom-Playing", "true");
            }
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

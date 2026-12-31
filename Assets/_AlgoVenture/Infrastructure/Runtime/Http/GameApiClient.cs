using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Configuration;
using AlgoVenture.Infrastructure.ProgressSync;
using Newtonsoft.Json;

namespace AlgoVenture.Infrastructure.Http
{
    internal sealed class GameApiClient : IGameApi
    {
        private readonly UnityWebRequestTransport _transport;
        private readonly ServerClock _clock;
        private readonly AccountSession _sessions;
        private readonly GameConfigurationService _configuration;

        internal GameApiClient(UnityWebRequestTransport transport, ServerClock clock,
            AccountSession sessions, GameConfigurationService configuration)
        {
            _transport = transport;
            _clock = clock;
            _sessions = sessions;
            _configuration = configuration;
        }

        internal const string PendingConnectionError = "PENDING_CONNECTION_ERROR";

        internal static bool RetryableUpload(string method, string path, bool connectionError, long responseCode) =>
            connectionError && responseCode <= 0 &&
            (method == "PUT" && path.StartsWith("/me/learning-attempts/", StringComparison.Ordinal) ||
             method == "POST" && path == "/me/completions");

        public async Task<T> SendAsync<T>(string method, string path, AuthSession session, object body = null,
            CancellationToken cancellation = default, string apiPrefix = "/api/game", string csrfToken = null, string leaveWork = null)
        {
            cancellation.ThrowIfCancellationRequested();
            if (_configuration.Settings.Maintenance && !GameConfigurationService.ReadableDuringMaintenance(method, path, apiPrefix))
                throw new GameServiceException("Game đang bảo trì. Vui lòng quay lại sau.", 503, "MAINTENANCE");
            if (session != null && session.ExpiresAtUnixMs <= _clock.Now.ToUnixTimeMilliseconds())
            {
                _sessions.Invalidate(session, AccountSession.SignInAgain);
                throw new GameServiceException(AccountSession.SignInAgain, 401);
            }
            var payload = body == null ? null : Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body, GameJson.Json));
            bool classroomEvidence = body is GameplayAttemptLog { AssignmentId: not null } or
                BubbleAttemptLog { AssignmentId: not null } or PendingCompletion { AssignmentId: not null };
            var response = await _transport.SendAsync(method, apiPrefix, path, session, payload, csrfToken, cancellation, classroomEvidence, leaveWork);
            cancellation.ThrowIfCancellationRequested();
            if (!response.Success)
            {
                if (apiPrefix == "/api/game" && RetryableUpload(method, path, response.ConnectionError, response.Status))
                    throw new GameServiceException("Không kết nối được máy chủ. Hãy kiểm tra kết nối và thử lại.",
                        response.Status, PendingConnectionError);
                ApiError error = null;
                try { error = JsonConvert.DeserializeObject<ApiError>(response.Body, GameJson.Json); }
                catch (JsonException) { }
                string message = ErrorMessage(error);
                if (response.Status == 503 && error?.Code == "MAINTENANCE")
                {
                    _configuration.EnterMaintenance(error.Maintenance, message);
                }
                bool accountLocked = GameServiceException.IsAccountLock(error?.Code);
                if (session != null && (response.Status == 401 || (response.Status == 403 && accountLocked)))
                {
                    message = accountLocked ? message ?? AccountSession.SignInAgain : AccountSession.SignInAgain;
                    _sessions.Invalidate(session, message);
                }
                throw new GameServiceException(message ?? (response.Status == 0
                    ? "Không kết nối được máy chủ. Hãy kiểm tra kết nối và thử lại."
                    : $"Máy chủ từ chối yêu cầu ({response.Status})."), response.Status, error?.Code);
            }
            // Registration and reset can run before the first sync-status response.
            // Use the HTTP clock only until a precise server time is available.
            if (DateTimeOffset.TryParseExact(response.Date, "r",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var responseTime))
                _clock.Calibrate(responseTime, precise: false);
            if (response.Status == 204) return default;
            try
            {
                var value = JsonConvert.DeserializeObject<T>(response.Body, GameJson.Json);
                if (value != null) return value;
            }
            catch (JsonException) { }
            throw new GameServiceException("Máy chủ trả về dữ liệu không hợp lệ.");
        }

        internal static string ErrorMessage(ApiError error)
        {
            if (error?.Errors == null) return error?.Message;
            foreach (var (field, detail) in error.Errors)
                if (!string.IsNullOrWhiteSpace(detail) && error.Message == $"{field}: {detail}")
                    return detail;
            return error.Message;
        }

        internal sealed class ApiError
        {
            public MaintenanceState Maintenance { get; set; }
            public string Message { get; set; }
            public string Code { get; set; }
            public Dictionary<string, string> Errors { get; set; }
        }
    }
}

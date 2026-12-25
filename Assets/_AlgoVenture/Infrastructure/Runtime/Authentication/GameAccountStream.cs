using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Net.WebSockets;
using System.Text;
#endif

namespace AlgoVenture.Infrastructure.Authentication
{
    [Flags]
    public enum AccessRefresh
    {
        None = 0, Settings = 1, Features = 2, Rules = 4, Progress = 8,
        All = Settings | Features | Rules | Progress
    }

    public sealed partial class GameAccountService : IAccountStream
    {
        private CancellationTokenSource _stream;
        private static readonly System.Diagnostics.Stopwatch StreamClock = System.Diagnostics.Stopwatch.StartNew();
        private static double Now => StreamClock.Elapsed.TotalSeconds;
        private double _retryAt, _lastFrame;
        private float _backoff = 1;
        private string _configVersion, _personalVersion;
        private Guid _notice;
        private Guid _shown;
        private bool _ready;

        public bool StreamHealthy => _ready && Now - _lastFrame < 9;
        public int DataRevision { get; private set; }
        public bool HasReactivationNotice => _notice != Guid.Empty && _notice != _shown && StreamHealthy;
        public void AcknowledgeReactivation() => _shown = _notice;

        public void StopAccountStream()
        {
            var old = _stream;
            _stream = null;
            _ready = false;
            AccessRefreshPending = AccessRefresh.None;
            ProgressRefreshPending = false;
            _notice = _shown = Guid.Empty;
            _configVersion = _personalVersion = null;
            _retryAt = 0;
            _backoff = 1;
#if !UNITY_WEBGL || UNITY_EDITOR
            // Locally initiated logout: detach the old session first. Its receive loop
            // can finish the handshake without delaying login or accepting stale frames.
            if (old != null && !old.IsCancellationRequested && _receiving?.State == WebSocketState.Open)
            {
                old.CancelAfter(TimeSpan.FromSeconds(2));
                _ = CloseSessionAsync(_receiving, old.Token);
                return;
            }
#endif
            old?.Cancel();
        }

        // Called on the Unity main thread, including during scene transitions.
        public void TickAccountStream()
        {
            if (_session == null || _reauthenticate || RequiresSignIn()) return;
            double now = Now;
            if (_stream != null)
            {
                if (now - _lastFrame > 25 || (_ready && !StreamHealthy)) _stream.Cancel();
                return;
            }
            if (now < _retryAt) return;
            _lastFrame = now;
            _stream = new CancellationTokenSource();
            _ = WatchAccountAsync(_session, _stream);
        }

        [UnityEngine.Scripting.Preserve]
        private sealed class StreamTicket
        {
            [Newtonsoft.Json.JsonProperty("ticket")] public string Ticket { get; set; }
        }

        private async Task WatchAccountAsync(AuthSession owner, CancellationTokenSource lifetime)
        {
            var ct = lifetime.Token;
            try
            {
                var ticket = await SendAsync<StreamTicket>("POST", "/me/account-ticket", owner, null, ct);
                ct.ThrowIfCancellationRequested();
                if (!Guid.TryParseExact(ticket?.Ticket, "D", out Guid key)) return;
                var address = new UriBuilder(_apiBase + "/api/game/account-stream");
                address.Scheme = address.Scheme == "https" ? "wss" : "ws";
                string protocol = "ticket." + key.ToString("D");
                await ListenAsync(address.Uri.AbsoluteUri, protocol, lifetime);
            }
            catch (OperationCanceledException) { }
            catch (GameServiceException) { /* SendAsync handles revoked and expired sessions. */ }
            catch (Exception ex)
            {
                // A proxy or an older server may reject upgrades. Never log handshake credentials.
                if (Debug.isDebugBuild) Debug.LogWarning("Account stream unavailable: " + ex.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_stream, lifetime))
                {
                    _stream = null;
                    _ready = false;
                    _retryAt = Now + _backoff * UnityEngine.Random.Range(.8f, 1.2f);
                    _backoff = Mathf.Min(_backoff * 2, 60);
                }
                lifetime.Dispose();
            }
        }

        private string ReceiveState(CancellationTokenSource lifetime, string packet)
        {
            if (_stream != lifetime || lifetime.IsCancellationRequested) return null;
            if (packet == "deactivated" || packet == "revoked")
            {
                InvalidateSession(_session, packet == "deactivated"
                    ? "Tài khoản của bạn đã bị vô hiệu hóa. Vui lòng liên hệ giảng viên hoặc quản trị viên." : SignInAgain);
                return null;
            }
            var fields = packet.Split(':');
            if (fields.Length != 4 || fields[0] != "state" || string.IsNullOrEmpty(fields[1])
                || !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                throw new FormatException();
            _lastFrame = Now;
            _backoff = 1;
            AccessRefreshPending |= _ready ? ChangedDomains(_configVersion, fields[1]) : AccessRefresh.All;
            if (!_ready || _personalVersion != fields[2])
            {
                DataRevision++;
                ProgressRefreshPending = true;
            }
            _configVersion = fields[1];
            _personalVersion = fields[2];
            _ready = true;
            _notice = fields[3].Length == 0 ? Guid.Empty : Guid.ParseExact(fields[3], "D");
            return _notice != Guid.Empty && _notice == _shown ? "ack:" + _notice.ToString("D") : null;
        }

        // The server orders shared_cache_versions by domain. Unknown layouts
        // (including an older server) must fall back to the complete snapshot.
        private static AccessRefresh ChangedDomains(string previous, string current)
        {
            if (previous == current) return AccessRefresh.None;
            var old = previous?.Split('-');
            var next = current.Split('-');
            if (old?.Length != 4 || next.Length != 4) return AccessRefresh.All;
            var changes = AccessRefresh.None;
            if (old[0] != next[0]) changes |= AccessRefresh.Settings | AccessRefresh.Progress; // achievements
            if (old[1] != next[1]) changes |= AccessRefresh.Rules; // algorithms
            if (old[2] != next[2]) changes |= AccessRefresh.Features;
            if (old[3] != next[3]) changes |= AccessRefresh.Settings;
            return changes;
        }

        private AccessRefresh AccessRefreshPending;
        private bool ProgressRefreshPending;

        public AccessRefresh TakeAccessRefresh()
        {
            var changed = AccessRefreshPending;
            AccessRefreshPending = AccessRefresh.None;
            return changed;
        }

        public bool TakeProgressRefresh()
        {
            bool changed = ProgressRefreshPending;
            ProgressRefreshPending = false;
            return changed;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int AVStreamOpen(string url, string protocol);
        [DllImport("__Internal")] private static extern string AVStreamRead(int handle);
        [DllImport("__Internal")] private static extern void AVStreamAck(int handle, string value);
        [DllImport("__Internal")] private static extern void AVStreamClose(int handle);

        private async Task ListenAsync(string url, string protocol, CancellationTokenSource lifetime)
        {
            int handle = AVStreamOpen(url, protocol);
            if (handle == 0) return;
            try
            {
                while (!lifetime.IsCancellationRequested)
                {
                    await Awaitable.NextFrameAsync(lifetime.Token);
                    var frame = AVStreamRead(handle);
                    if (frame == "closed") break;
                    if (string.IsNullOrEmpty(frame)) continue;
                    string reply = ReceiveState(lifetime, frame);
                    if (reply != null) AVStreamAck(handle, reply);
                }
            }
            finally { AVStreamClose(handle); }
        }
#else
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        private ClientWebSocket _receiving;

        private static async Task CloseSessionAsync(ClientWebSocket socket, CancellationToken token)
        {
            try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", token); }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (WebSocketException) { socket.Abort(); }
        }

        private async Task ListenAsync(string url, string protocol, CancellationTokenSource lifetime)
        {
            using var socket = new ClientWebSocket();
            socket.Options.AddSubProtocol("av1");
            socket.Options.AddSubProtocol(protocol);
            var token = lifetime.Token;
            using var abort = token.Register(socket.Abort);
            await socket.ConnectAsync(new Uri(url), token);
            if (socket.SubProtocol != "av1") return;
            var buffer = new byte[512];
            int used = 0;
            while (!token.IsCancellationRequested)
            {
                // CloseOutputAsync can run concurrently with a receive, but not with an ACK send.
                _receiving = socket;
                WebSocketReceiveResult frame;
                try { frame = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, used, buffer.Length-used), token); }
                finally { if (_receiving == socket) _receiving = null; }
                if (frame.MessageType == WebSocketMessageType.Close)
                {
                    // Revocation cancels the session token. Keep the reply independent so
                    // logout takes effect immediately without aborting the peer's handshake.
                    abort.Dispose();
                    if ((int?)frame.CloseStatus == 4001)
                        ReceiveState(lifetime, frame.CloseStatusDescription == "deactivated" ? "deactivated" : "revoked");
                    if (socket.State == WebSocketState.CloseReceived)
                    {
                        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        using var timeout = deadline.Token.Register(socket.Abort);
                        await socket.CloseOutputAsync(frame.CloseStatus ?? WebSocketCloseStatus.Empty,
                            frame.CloseStatusDescription, deadline.Token);
                    }
                    return;
                }
                if (frame.MessageType != WebSocketMessageType.Text) return;
                used += frame.Count;
                if (used == buffer.Length) return;
                if (!frame.EndOfMessage) continue;
                string reply = ReceiveState(lifetime, StrictUtf8.GetString(buffer, 0, used));
                used = 0;
                if (reply != null)
                    await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(reply)), WebSocketMessageType.Text, true, token);
            }
        }
#endif
    }
}

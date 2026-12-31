using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public abstract class AccountApiFixture
    {
        private TcpListener _listener;
        protected bool RequestWaiting => _listener.Pending();
        protected GameAccountService Account { get; private set; }
        private CancellationTokenSource _timeout;
        protected CancellationToken Token => _timeout.Token;
        protected string Root { get; private set; }

        [SetUp]
        public void SetUp()
        {
            _timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Root = Path.Combine(Path.GetTempPath(), "av-account-" + Guid.NewGuid().ToString("N"));
            Account = new GameAccountService("http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port, Root);
            ReplaceSession();
        }

        protected void ReplaceSession() =>
            Account.Sessions.Replace(new AuthSession("42", "Player", "test-session"));

        [TearDown]
        public void TearDown()
        {
            _timeout.Cancel();
            _listener.Stop();
            _timeout.Dispose();
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }

        protected IEnumerator Run(Task scenario)
        {
            while (!scenario.IsCompleted && !Token.IsCancellationRequested) yield return null;
            Assert.That(scenario.IsCompleted, Is.True, "Timed out waiting for an expected API request.");
            scenario.GetAwaiter().GetResult();
        }

        // Reply only after the request has arrived, so a test can change sessions while it is in flight.
        protected async Task<string> Reply(string expected, string json, string status = "200 OK",
            Action beforeReply = null, bool authenticated = true, bool dropResponse = false, string expectedLeaveWork = null)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            StringAssert.StartsWith(expected + " ", await reader.ReadLineAsync());
            int length = 0;
            bool bearer = false;
            string leaveWork = null;
            string sceneVersion = null;
            bool preview = expected.StartsWith("GET /api/game/instructor-preview/assignments/", StringComparison.Ordinal);
            while (await reader.ReadLineAsync() is { Length: > 0 } header)
            {
                if (preview)
                    Assert.IsFalse(header.StartsWith("X-Classroom-Device:", StringComparison.OrdinalIgnoreCase)
                        || header.StartsWith("X-Classroom-Playing:", StringComparison.OrdinalIgnoreCase));
                if (header.StartsWith("X-Classroom-Leave-Work:", StringComparison.OrdinalIgnoreCase))
                    leaveWork = header.Substring("X-Classroom-Leave-Work:".Length).Trim();
                if (header.StartsWith("X-Classroom-Scene-Version:", StringComparison.OrdinalIgnoreCase))
                    sceneVersion = header.Substring("X-Classroom-Scene-Version:".Length).Trim();
                if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    length = int.Parse(header.Substring("Content-Length:".Length));
                if (header.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.That(header, Is.EqualTo("Authorization: Bearer test-session").IgnoreCase);
                    bearer = true;
                }
            }
            Assert.That(bearer, Is.EqualTo(authenticated));
            Assert.That(leaveWork, Is.EqualTo(expectedLeaveWork));
            if (expected.Contains("/api/game/") && expected.Contains("assignmentId=") || preview && expected.Contains("?lessonId="))
                Assert.That(int.TryParse(sceneVersion, out int version) && version > 0, Is.True, "Missing scene version");
            else if (preview) Assert.That(sceneVersion, Is.Null);
            // All request fixtures use ASCII only.
            var body = new char[length];
            if (length != 0) Assert.That(await reader.ReadBlockAsync(body, 0, length), Is.EqualTo(length));
            beforeReply?.Invoke();
            if (dropResponse) return new string(body);
            var bytes = Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/json\r\n" +
                $"Connection: close\r\nContent-Length: {Encoding.UTF8.GetByteCount(json)}\r\n\r\n{json}");
            await stream.WriteAsync(bytes, 0, bytes.Length);
            return new string(body);
        }
    }
}

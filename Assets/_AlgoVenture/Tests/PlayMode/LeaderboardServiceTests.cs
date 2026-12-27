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
using UnityEngine;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class LeaderboardServiceTests
    {
        private static AuthSession Session(string id = "me") => new(id, "QA", "local-test");

        [Test]
        public void GuestExpiredSessionInvalidPeriodAndCancellationFailBeforeSending()
        {
            var account = new GameAccountService("http://127.0.0.1:0", Application.temporaryCachePath);
            Task<LeaderboardResult> Load(LeaderboardPeriod period = LeaderboardPeriod.Weekly,
                CancellationToken token = default) => account.LoadLeaderboardAsync(period, token);

            void Unauthorized() =>
                Assert.That((Load().Exception?.GetBaseException() as GameServiceException)?.StatusCode, Is.EqualTo(401));

            Unauthorized();
            LessonMember.Set(account, "_session", Session());
            Assert.That(Load((LeaderboardPeriod)2).Exception?.GetBaseException(), Is.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(Load(token: new CancellationToken(true)).IsCanceled, Is.True);
            LessonMember.Set(account, "_session", new AuthSession("me", "QA", "expired", 0));
            Unauthorized();
        }

        // Serve a single response only after observing the actual UnityWebRequest.
        private static IEnumerator Request(LeaderboardPeriod period, string json, Action<Task<LeaderboardResult>> verify,
            AuthSession replacement = null)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                var url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
                var account = new GameAccountService(url, Application.temporaryCachePath);
                LessonMember.Set(account, "_session", Session());
                var accept = listener.AcceptTcpClientAsync();
                var result = account.LoadLeaderboardAsync(period, timeout.Token);
                while (!accept.IsCompleted && !result.IsCompleted && !timeout.IsCancellationRequested) yield return null;
                Assert.That(accept.IsCompleted, Is.True, result.Exception?.Message);
                using var client = accept.GetAwaiter().GetResult();
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                bool authenticated = false;
                string query = period == LeaderboardPeriod.Weekly ? "weekly" : "all-time";
                for (int line = 0; ; line++)
                {
                    var read = reader.ReadLineAsync();
                    while (!read.IsCompleted && !timeout.IsCancellationRequested) yield return null;
                    Assert.That(read.IsCompleted, Is.True, "Request headers timed out");
                    string header = read.GetAwaiter().GetResult();
                    if (string.IsNullOrEmpty(header)) break;
                    if (line == 0) StringAssert.StartsWith("GET /api/game/leaderboard?period=" + query + " ", header);
                    if (header.Equals("Authorization: Bearer local-test", StringComparison.OrdinalIgnoreCase)) authenticated = true;
                }
                Assert.That(authenticated, Is.True);
                if (replacement != null) LessonMember.Set(account, "_session", replacement);
                string response = json == null
                    ? "HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\n" +
                      $"Content-Length: {Encoding.UTF8.GetByteCount(json)}\r\n\r\n{json}";
                var bytes = Encoding.UTF8.GetBytes(response);
                stream.Write(bytes, 0, bytes.Length);
                while (!result.IsCompleted && !timeout.IsCancellationRequested) yield return null;
                Assert.That(timeout.IsCancellationRequested, Is.False);
                verify(result);
            }
            finally
            {
                timeout.Cancel();
                listener.Stop();
            }
        }

        [UnityTest]
        public IEnumerator LeaderboardLoadsBothPeriodsAndDiscardsResponsesFromPreviousSessions()
        {
            const string empty = "{\"entries\":[]}";
            yield return Request(LeaderboardPeriod.Weekly, empty, task =>
                Assert.That(task.GetAwaiter().GetResult().Entries, Is.Empty));
            yield return Request(LeaderboardPeriod.AllTime, @"{""entries"":[{""id"":""1"",""name"":""Ánh"",""rank"":1}]}",
                task => Assert.That(task.GetAwaiter().GetResult().Entries[0].Score, Is.Zero));
            foreach (string id in new[] { "me", "other" })
                yield return Request(LeaderboardPeriod.Weekly, empty, task => Assert.That(task.IsCanceled, Is.True), Session(id));
        }

        [UnityTest]
        public IEnumerator LeaderboardRejectsNoContentUnlessTheSessionWasReplaced()
        {
            yield return Request(LeaderboardPeriod.Weekly, null, task =>
                Assert.That(task.Exception?.GetBaseException(), Is.TypeOf<GameServiceException>()));
            yield return Request(LeaderboardPeriod.AllTime, null, task =>
                Assert.That(task.IsCanceled, Is.True), Session());
        }

        [UnityTest]
        public IEnumerator LeaderboardValidatesBothRankingsAndPersonalRow()
        {
            void Rejected(Task<LeaderboardResult> task) =>
                Assert.That(task.Exception?.GetBaseException(), Is.TypeOf<GameServiceException>());
            foreach (var body in new[] { "{", "null", "{}", "{\"entries\":null}", "{\"entries\":[null]}" })
                yield return Request(LeaderboardPeriod.Weekly, body, Rejected);
            foreach (var entry in new[]
            {
                @"{""id"":"" "",""name"":""QA"",""rank"":1}",
                @"{""id"":""me"",""name"":"""",""rank"":1}",
                @"{""id"":""me"",""name"":""QA"",""rank"":0}",
                @"{""id"":""me"",""name"":""QA"",""rank"":-1}",
                @"{""id"":""me"",""name"":""QA"",""rank"":1,""score"":-1}"
            })
            {
                yield return Request(LeaderboardPeriod.AllTime, "{\"entries\":[" + entry + "]}", Rejected);
                yield return Request(LeaderboardPeriod.AllTime, "{\"entries\":[],\"player\":" + entry + "}", Rejected);
            }
        }
    }
}

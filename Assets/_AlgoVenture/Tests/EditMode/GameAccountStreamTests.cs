using System;
using System.IO;
using System.Reflection;
using System.Threading;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class GameAccountStreamTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameAccountService _account;

        // Inject the connection owner without a real login or any HTTP traffic.
        private CancellationTokenSource Connect()
        {
            var owner = new CancellationTokenSource();
            typeof(GameAccountService).GetField("_session", Private).SetValue(_account,
                new AuthSession(Guid.NewGuid().ToString(), "Test", "unused"));
            typeof(GameAccountService).GetField("_stream", Private).SetValue(_account, owner);
            return owner;
        }

        private string Receive(CancellationTokenSource owner, string frame) =>
            (string)typeof(GameAccountService).GetMethod("ReceiveState", Private)
                .Invoke(_account, new object[] { owner, frame });

        [SetUp]
        public void Reset() => _account = new GameAccountService("http://127.0.0.1:58971", Path.GetTempPath());

        [Test]
        public void StableHeartbeatsDoNotReloadTheMapAndAcknowledgementCanBeRetried()
        {
            using var connection = Connect();
            var id = Guid.NewGuid();
            string frame = "state:1-2-3:8:" + id;
            Assert.IsNull(Receive(connection, frame));
            Assert.IsTrue(_account.HasReactivationNotice);
            Assert.AreEqual(AccessRefresh.All, _account.TakeAccessRefresh());
            Assert.IsTrue(_account.TakeProgressRefresh());
            var revision = _account.DataRevision;
            _account.AcknowledgeReactivation();
            Assert.AreEqual("ack:" + id, Receive(connection, frame));
            Assert.IsFalse(_account.HasReactivationNotice);
            Assert.AreEqual(AccessRefresh.None, _account.TakeAccessRefresh());
            Assert.IsFalse(_account.TakeProgressRefresh());
            Assert.AreEqual(revision, _account.DataRevision);
            Receive(connection, "state:1-2-4:8:");
            Assert.AreEqual(AccessRefresh.All, _account.TakeAccessRefresh());
            Assert.IsFalse(_account.TakeProgressRefresh());
            Receive(connection, "state:1-2-4:9:");
            Assert.IsTrue(_account.TakeProgressRefresh());
            Assert.AreEqual(revision + 1, _account.DataRevision);
            _account.StopAccountStream();
            Assert.IsFalse(_account.StreamHealthy);
        }

        [Test]
        public void OnlyChangedDomainsRefreshAndRapidChangesAccumulate()
        {
            using var connection = Connect();
            Receive(connection, "state:1-1-1-1:3:");
            Assert.AreEqual(AccessRefresh.All, _account.TakeAccessRefresh());
            Assert.True(_account.TakeProgressRefresh());
            Receive(connection, "state:1-1-1-2:3:");
            Assert.AreEqual(AccessRefresh.Settings, _account.TakeAccessRefresh());
            Receive(connection, "state:1-1-2-2:3:");
            Assert.AreEqual(AccessRefresh.Features, _account.TakeAccessRefresh());
            Receive(connection, "state:1-2-2-2:3:");
            Receive(connection, "state:1-2-3-2:3:");
            Assert.AreEqual(AccessRefresh.Rules | AccessRefresh.Features, _account.TakeAccessRefresh());
            Assert.False(_account.TakeProgressRefresh());
            Receive(connection, "state:2-2-3-2:3:");
            Assert.AreEqual(AccessRefresh.Settings | AccessRefresh.Progress, _account.TakeAccessRefresh());
            Receive(connection, "state:2-2-3-2:4:");
            Assert.AreEqual(AccessRefresh.None, _account.TakeAccessRefresh());
            Assert.True(_account.TakeProgressRefresh());
        }

        [Test]
        public void AssignmentRecheckNeverSleepsPastDeadline()
        {
            var now = DateTimeOffset.UtcNow;
            Assert.AreEqual(60f, AccountRefreshPolicy.AssignmentInterval(true, now.AddHours(1), now));
            Assert.AreEqual(3f, AccountRefreshPolicy.AssignmentInterval(true, now.AddSeconds(3), now));
            Assert.AreEqual(10f, AccountRefreshPolicy.AssignmentInterval(false, now.AddHours(1), now));
            Assert.AreEqual(10f, AccountRefreshPolicy.AssignmentInterval(true, null, now));
        }

        [Test]
        public void RevocationIsScopedToTheCurrentConnectionAndFiresOnce()
        {
            int count = 0;
            _account.SessionInvalidated += _ => count++;
            using var previous = Connect();
            _account.StopAccountStream();
            using var current = Connect();
            Receive(previous, "deactivated");
            Assert.AreEqual(0, count);
            Receive(current, "deactivated");
            Receive(current, "deactivated");
            Assert.AreEqual(1, count);
            Assert.IsTrue(current.IsCancellationRequested);
        }
    }
}

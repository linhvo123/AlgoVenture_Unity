using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class LeaderboardContractTests
    {
        private static JsonSerializerSettings WireSettings => (JsonSerializerSettings)typeof(GameAccountService)
            .GetField("Json", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);

        [Test]
        public void AccountExposesBothPeriodsAndTheSameRankingTypes()
        {
            Assert.That(Enum.GetNames(typeof(LeaderboardPeriod)), Is.EqualTo(new[] { "Weekly", "AllTime" }));
            Assert.That((int)LeaderboardPeriod.Weekly, Is.Zero);
            Assert.That((int)LeaderboardPeriod.AllTime, Is.EqualTo(1));
            foreach (var type in new[] { typeof(LeaderboardPeriod), typeof(LeaderboardResult), typeof(LeaderboardEntry) })
            {
                Assert.That(type.Assembly, Is.EqualTo(typeof(IAccountGame).Assembly));
                Assert.That(type.Namespace, Is.EqualTo("AlgoVenture.Core"));
            }
            var account = typeof(IAccountGame);
            var enabled = account.GetProperty(nameof(IAccountGame.LeaderboardEnabled));
            Assert.That(enabled.DeclaringType, Is.EqualTo(account));
            Assert.That(enabled.PropertyType, Is.EqualTo(typeof(bool)));
            Assert.That(enabled.CanWrite, Is.False);
            var load = account.GetMethod(nameof(IAccountGame.LoadLeaderboardAsync));
            Assert.That(load.DeclaringType, Is.EqualTo(account));
            Assert.That(load.ReturnType, Is.EqualTo(typeof(Task<LeaderboardResult>)));
            Assert.That(load.GetParameters().Select(p => p.ParameterType),
                Is.EqualTo(new[] { typeof(LeaderboardPeriod), typeof(CancellationToken) }));
            Assert.That(typeof(LeaderboardResult).GetProperty(nameof(LeaderboardResult.Entries)).PropertyType,
                Is.EqualTo(typeof(LeaderboardEntry[])));
            Assert.That(typeof(LeaderboardEntry).GetProperty(nameof(LeaderboardEntry.Score)).PropertyType,
                Is.EqualTo(typeof(long)));
        }

        [Test]
        public void ServerPeriodIsIgnoredAndPersonalRankingCanBeOutsideTheList()
        {
            const string payload = @"{""period"":""weekly"",""entries"":[
                {""id"":""a"",""name"":""Ánh"",""avatar"":""fox"",""avatarImage"":""image"",
                 ""color"":""#a6e6d1"",""rank"":1,""score"":2147483648,""climb"":-2,""isPlayer"":false}],
                ""player"":{""id"":""b"",""name"":""Bình"",""rank"":101,""score"":0,""isPlayer"":true}}";
            var board = JsonConvert.DeserializeObject<LeaderboardResult>(payload, WireSettings);
            Assert.That(board.Entries.Single().Score, Is.EqualTo(2147483648L));
            Assert.That(board.Player.Id, Is.EqualTo("b"));
            Assert.That(board.Player.IsPlayer, Is.True);
            Assert.That(board.Player.Rank, Is.EqualTo(101));
            var output = JObject.Parse(JsonConvert.SerializeObject(board, WireSettings));
            Assert.That(output["period"], Is.Null);
            Assert.That(JToken.DeepEquals(output["entries"], JObject.Parse(payload)["entries"]), Is.True);
            Assert.That(output["player"]["isPlayer"].Value<bool>(), Is.True);
            Assert.That(output["player"]["avatarImage"], Is.Null);
        }

        [TestCase(@"{""entries"":[]}")]
        [TestCase(@"{""entries"":[],""player"":null}")]
        public void EmptyRankingDoesNotRequireAPersonalRow(string payload)
        {
            var board = JsonConvert.DeserializeObject<LeaderboardResult>(payload, WireSettings);
            Assert.That(board.Entries, Is.Empty);
            Assert.That(board.Player, Is.Null);
            Assert.That(JsonConvert.SerializeObject(board, WireSettings), Is.EqualTo(@"{""entries"":[]}"));
        }
    }
}

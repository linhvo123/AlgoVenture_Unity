using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AdaptivePracticeSceneTests
    {
        // Deliberately allow out-of-order replies even after the caller cancels.
        private sealed class RankingAccount : GameplaySceneTelemetryTests.TestAccount, IAccountGame
        {
            public readonly List<(LeaderboardPeriod Period, CancellationToken Token,
                TaskCompletionSource<LeaderboardResult> Reply)> Requests = new();
            public bool Enabled = true;
            public bool ShowXp = true;
            public void ToggleRanking(bool enabled)
            {
                Enabled = enabled;
                NotifySyncChanged();
            }
            bool IAccountGame.LeaderboardEnabled => Enabled;
            bool IAccountGame.FeatureEnabled(string id) => id switch
            {
                "xp" => ShowXp,
                "leaderboard" => Enabled,
                _ => true
            };

            Task<LeaderboardResult> IAccountGame.LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation)
            {
                var reply = new TaskCompletionSource<LeaderboardResult>();
                Requests.Add((period, cancellation, reply));
                return reply.Task;
            }
        }

        private static LeaderboardResult Rankings(int count)
        {
            return new LeaderboardResult
            {
                Entries = Enumerable.Range(1, count).Select(i => new LeaderboardEntry
                {
                    Id = i.ToString(), Name = "Ánh " + i, Rank = i, Score = 2147483649L - i
                }).ToArray(),
                Player = count == 0 ? null : new LeaderboardEntry { Id = "me", Name = "Bình", Rank = 101, IsPlayer = true }
            };
        }

        private static Button RankingButton(LeaderboardScreen view, string field) => (Button)LessonMember.Get(view, field);

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator LeaderboardMobileTabTracksFeatureChanges([Values(false, true)] bool landscape)
        {
            var (width, height) = landscape ? (844, 390) : (390, 844);
            using var phone = new ReviewPhone(width, height, 160);
            phone.ApplyDisplayMetrics(width, height);
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            var account = new RankingAccount();
            map.Initialize(Services(account));
            Canvas.ForceUpdateCanvases();
            yield return null;
            var nav = (RectTransform)LessonMember.Get(map, "_bottomNav");
            Assert.That(nav, Is.Not.Null);
            var button = nav.Find("Xếp hạng").GetComponent<Button>();
            Assert.That(button.isActiveAndEnabled, Is.True);
            button.onClick.Invoke();
            Assert.That(account.Requests.Count, Is.EqualTo(1));
            account.ToggleRanking(false);
            Assert.That(account.Requests[0].Token.IsCancellationRequested, Is.True);
            account.Requests[0].Reply.SetResult(Rankings(1));
            yield return null;
            Assert.That(LessonMember.Get(map, "_leaderboard"), Is.Null);
            button.onClick.Invoke();
            Assert.That(account.Requests.Count, Is.EqualTo(1));
            account.ToggleRanking(true);
            button.onClick.Invoke();
            Assert.That(account.Requests.Count, Is.EqualTo(2));
            account.Requests[1].Reply.SetResult(Rankings(3));
            yield return null;
            ((LeaderboardScreen)LessonMember.Get(map, "_leaderboard")).Close();
        }
#endif

        [UnityTest]
        public IEnumerator LeaderboardRejectsStaleRepliesAndCancelsOnBack()
        {
            yield return SceneManager.LoadSceneAsync("Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity");
            var account = new RankingAccount();
            var map = Object.FindAnyObjectByType<WorldMapFlow>();
            map.Initialize(Services(account));
            yield return null;
            var open = (Button)LessonMember.Get(map, "_leaderboardAction");
            account.Enabled = false;
            open.onClick.Invoke();
            account.Enabled = true;
            account.IsSignedIn = false;
            open.onClick.Invoke();
            Assert.That(account.Requests, Is.Empty);
            account.IsSignedIn = true;
            open.onClick.Invoke();
            open.onClick.Invoke();
            var view = (LeaderboardScreen)LessonMember.Get(map, "_leaderboard");
            Assert.That(view, Is.Not.Null);
            RankingButton(view, "_weekly").onClick.Invoke();
            Assert.That(account.Requests.Count, Is.EqualTo(1));
            RankingButton(view, "_allTime").onClick.Invoke();
            RankingButton(view, "_weekly").onClick.Invoke();
            Assert.That(account.Requests.Select(r => r.Period), Is.EqualTo(new[]
                { LeaderboardPeriod.Weekly, LeaderboardPeriod.AllTime, LeaderboardPeriod.Weekly }));
            Assert.That(account.Requests.Take(2).All(r => r.Token.IsCancellationRequested), Is.True);
            var latest = Rankings(8);
            account.Requests[2].Reply.SetResult(latest);
            account.Requests[1].Reply.SetException(new GameServiceException("stale", 404));
            account.Requests[0].Reply.SetResult(Rankings(0));
            yield return null;
            Assert.That(LessonMember.Get(view, "_result"), Is.SameAs(latest));
            Assert.That(LessonMember.Get(view, "_state").ToString(), Is.EqualTo("Ready"));
            RankingButton(view, "_nextPage").onClick.Invoke();
            RankingButton(view, "_allTime").onClick.Invoke();
            Assert.That(LessonMember.Get(view, "_page"), Is.EqualTo(0));
            RankingButton(view, "_backButton").onClick.Invoke();
            Assert.That(account.Requests[3].Token.IsCancellationRequested, Is.True);
            account.Requests[3].Reply.SetResult(Rankings(1));
            yield return null;
            Assert.That(LessonMember.Get(map, "_leaderboard"), Is.Null);
        }

        [UnityTest]
        public IEnumerator LeaderboardPagesAndPersonalRow([Values(0, 1, 2, 3, 7, 8, 100)] int count)
        {
            var account = new RankingAccount();
            var host = new GameObject("Ranking test", typeof(RectTransform), typeof(Canvas));
            bool bilingual = GameLanguage.BilingualEnabled;
            bool english = GameLanguage.IsEnglish;
            try
            {
                ((RectTransform)host.transform).sizeDelta = count % 2 == 0 ? new Vector2(390, 844) : new Vector2(1366, 768);
                var view = LeaderboardScreen.Create(host.transform, Services(account), TMP_Settings.defaultFontAsset, () => { }, () => Task.CompletedTask);
                account.Requests.Single().Reply.SetResult(Rankings(count));
                yield return null;
                var rows = (RectTransform)LessonMember.Get(view, "_rows");
                var dock = (RectTransform)LessonMember.Get(view, "_dock");
                var podium = (RectTransform)LessonMember.Get(view, "_podium");
                var next = RankingButton(view, "_nextPage");
                var previous = RankingButton(view, "_previousPage");
                Assert.That(dock.gameObject.activeSelf, Is.EqualTo(count > 0));
                Assert.That(previous.interactable, Is.False);
                Assert.That(next.interactable, Is.EqualTo(count > 7));
                Assert.That(rows.childCount, Is.EqualTo(Math.Clamp(count, 1, 7)));
                if (count == 0) Assert.That(rows.Find("Empty rankings"), Is.Not.Null);
                else Assert.That(dock.Find("Player card"), Is.Not.Null);
                for (int i = 1; i <= 3; i++)
                    Assert.That(podium.Find("Pedestal " + i) != null, Is.EqualTo(i <= count));
                if (count > 7)
                {
                    next.onClick.Invoke();
                    yield return null;
                    Assert.That(rows.Find("Rank 8"), Is.Not.Null);
                    Assert.That(next.interactable, Is.EqualTo(count > 14));
                    Assert.That(previous.interactable, Is.True);
                    previous.onClick.Invoke();
                }
                account.ShowXp = false;
                view.RefreshFeatures();
                Assert.That(((TMP_Text)LessonMember.Get(view, "_points")).gameObject.activeSelf, Is.False);
                GameLanguage.SetBilingualEnabled(true);
                var title = (TMP_Text)LessonMember.Get(view, "_title");
                GameLanguage.Select(false);
                Assert.That(title.text, Is.EqualTo("Xếp hạng học viên"));
                GameLanguage.Select(true);
                Assert.That(title.text, Is.EqualTo("Learner leaderboard"));
                Assert.That(account.Requests.Count, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(host);
                GameLanguage.Select(english);
                GameLanguage.SetBilingualEnabled(bilingual);
            }
        }

        [UnityTest]
        public IEnumerator LeaderboardHandlesServiceErrors([Values(401, 403, 404, 503)] int code)
        {
            var host = new GameObject("Ranking test", typeof(RectTransform), typeof(Canvas));
            var account = new RankingAccount();
            int signIns = 0;
            try
            {
                ((RectTransform)host.transform).sizeDelta = new Vector2(844, 390);
                var view = LeaderboardScreen.Create(host.transform, Services(account), TMP_Settings.defaultFontAsset, () => { },
                    () => { signIns++; return Task.CompletedTask; });
                Assert.That(LessonMember.Get(view, "_state").ToString(), Is.EqualTo("Loading"));
                account.Requests.Single().Reply.SetException(new GameServiceException("QA", code));
                yield return null;
                var action = RankingButton(view, "_statusAction");
                Assert.That(LessonMember.Get(view, "_state").ToString(),
                    Is.EqualTo(code == 404 ? "Disabled" : code == 503 ? "Failed" : "Guest"));
                Assert.That(action.gameObject.activeSelf, Is.EqualTo(code != 404));
                if (code != 404) action.onClick.Invoke();
                Assert.That(signIns, Is.EqualTo(code is 401 or 403 ? 1 : 0));
                if (code == 503)
                {
                    account.Requests[1].Reply.SetResult(Rankings(1));
                    yield return null;
                    Assert.That(LessonMember.Get(view, "_state").ToString(), Is.EqualTo("Ready"));
                }
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}

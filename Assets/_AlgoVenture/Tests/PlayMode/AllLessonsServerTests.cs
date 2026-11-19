using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class AllLessonsServerTests : IPrebuildSetup, IPostBuildCleanup
    {
        public void Setup() => new LinkedConstructionServerTests().Setup();
        public void Cleanup() => new LinkedConstructionServerTests().Cleanup();
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly string[] Lessons = {
            "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
            "stack-push", "stack-pop", "stack-peek", "stack-mixed", "queue-enqueue", "queue-dequeue", "queue-peek", "queue-mixed",
            "linked-list", "linked-traversal", "linked-search", "linked-insertion", "linked-deletion", "linked-reversal",
            "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete",
            "graph-basics", "bfs", "dfs", "dijkstra", "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs"
        };

        [UnityTest, Explicit("Requires the disposable test backend at 127.0.0.1:18081.")]
        public IEnumerator EveryLessonSavesAndUnlocksItsSuccessor()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-all-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string fixtureProxy = Environment.GetEnvironmentVariable("ALGOVENTURE_SCORING_PROXY");
            string api = fixtureProxy ?? "http://127.0.0.1:18081";
            bool verifyOffline = !string.IsNullOrEmpty(fixtureProxy);
            Guid scoredAttempt = Guid.Empty;
            var missingResults = new List<string>();
            var account = new GameAccountService(api, directory);
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
            bool background = Application.runInBackground;
            GameObject canvas = null;
            try
            {
                Application.runInBackground = true;
                string suffix = Guid.NewGuid().ToString("N");
                string email = "allgameqa-" + suffix + "@example.test";
                string password = "Lesson-QA1!" + suffix;
                var login = SignIn(services, account, email, password);
                yield return Wait(() => login.IsCompleted, "Sign in");
                login.GetAwaiter().GetResult();
                services.Progress.SetSoundEnabled(false);
                canvas = new GameObject("Lesson route verification", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioListener));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                foreach (string id in Lessons)
                {
                    Debug.Log("[Lesson verification] Starting " + id);
                    var screen = new GameObject(id, typeof(RectTransform));
                    var rect = (RectTransform)screen.transform;
                    rect.SetParent(canvas.transform, false);
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    yield return null;
                    var lesson = Open(screen, id, services);
                    bool linked = id.StartsWith("linked-");
                    bool tree = TreeLessonRound.TryGetLesson(id, out _);
                    bool matrix = MatrixExercise.TryGetAlgorithm(id, out _);
                    bool mixed = CollectionMixedExercise.Supports(id);
                    bool graph = GraphLessonData.TryGetLesson(id, out _);
                    if (!mixed && !linked && !tree && !matrix && !graph && !CollectionExercise.OperationFor(id).HasValue)
                        Invoke(lesson, "StartChallenge", 2);
                    yield return Ready(lesson, id);
                    bool offlineInsertion = verifyOffline && id == "insertion";
                    if (offlineInsertion)
                    {
                        scoredAttempt = Get<Guid>(lesson, "_attempt");
                        yield return SetFixtureConnectivity(fixtureProxy, online: false);
                    }
                    // All moves use the real rule model and all submissions use the real lesson's save method.
                    if (linked)
                    {
                        for (int stage = 1; stage <= 3; stage++)
                        {
                            yield return Ready(lesson, id);
                            lesson.enabled = false;
                            SolveLinked(lesson, id);
                            Invoke(lesson, "ShowWin");
                            int acceptedStage = stage;
                            yield return Wait(() => services.Progress.IsLinkedStageCompleted(id, acceptedStage), id + " stage " + stage, account);
                            if (stage < 3)
                            {
                                var next = Get<Button>(Get<object>(lesson, "_result"), "_next");
                                Assert.That(next.interactable, Is.True, id + " next stage disabled");
                                next.onClick.Invoke();
                            }
                        }
                    }
                    else if (tree)
                    {
                        Guid attempt = Get<Guid>(lesson, "_attempt");
                        for (int round = 0; round < 3; round++)
                        {
                            lesson.enabled = false;
                            if (round == 1 && !verifyOffline)
                            {
                                Invoke(lesson, "StartRound", round, true);
                                Assert.That(Get<Guid>(lesson, "_attempt"), Is.EqualTo(attempt), "Replay lost the issued multi-round challenge");
                            }
                            var state = Get<TreeLessonRound>(lesson, "_state");
                            int guard = 0;
                            while (!state.Finished)
                            {
                                Assert.That(++guard, Is.LessThan(120), id);
                                Invoke(lesson, "Attempt", state.Expected, null);
                                if (Get<TreeMove?>(lesson, "_move").HasValue) Invoke(lesson, "Land");
                            }
                            if (round < 2) Invoke(lesson, "Advance");
                        }
                    }
                    else
                    {
                        lesson.enabled = false;
                        if (matrix) SolveMatrix(lesson);
                        else if (mixed)
                        {
                            Set(lesson, "_focused", true);
                            for (int level = 0; level < 3; level++)
                            {
                                yield return Ready(lesson, id);
                                lesson.enabled = false;
                                Assert.That(Get<CollectionMixedExercise>(lesson, "_board").Level, Is.EqualTo(level));
                                Guid roundId = Get<Guid>(lesson, "_attempt");
                                SolveMixed(lesson);
                                Set(lesson, "_calloutElapsed", .72f);
                                Invoke(lesson, "Update");
                                yield return Wait(() => account.SyncStateFor(roundId) == AttemptSyncState.Confirmed,
                                    id + " " + level + " completion", account);
                                if (level < 2)
                                    Get<Button>(Get<object>(lesson, "_result"), "_next").onClick.Invoke();
                            }
                        }
                        else if (graph)
                        {
                            for (int level = 0; level < 3; level++)
                            {
                                if (level > 0)
                                {
                                    Invoke(lesson, "StartChallenge", level);
                                    yield return Ready(lesson, id);
                                    lesson.enabled = false;
                                }
                                Assert.That(Get<int>(lesson, "_level"), Is.EqualTo(level), id);
                                Solve(lesson, id);
                                Invoke(lesson, "StartWin");
                                Invoke(lesson, "SaveWin");
                            }
                        }
                        else
                        {
                            Solve(lesson, id);
                            Invoke(lesson, id == "selection" ? "Win" : id == "bubble" ? "Finish" : "SaveWin");
                        }
                    }
                    if (offlineInsertion)
                    {
                        yield return Wait(() => account.SyncStateFor(scoredAttempt) == AttemptSyncState.RetryRequired,
                            "Insertion waiting for a connection", account);
                        Invoke(lesson, "ShowResult");
                        var result = Get<object>(lesson, "_result");
                        Assert.That(Get<TMP_Text>(result, "_metric").text, Is.Empty, "Unconfirmed score was displayed");
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".completion.pending.json",
                            SearchOption.AllDirectories), Has.Length.EqualTo(1));
                        var disconnect = services.SignOutAsync();
                        yield return Wait(() => disconnect.IsCompleted, "Close original account while offline");
                        disconnect.GetAwaiter().GetResult();
                        yield return SetFixtureConnectivity(fixtureProxy, online: true);

                        var otherAccount = new GameAccountService(api, directory);
                        var other = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), otherAccount, new Audio());
                        var otherLogin = SignIn(other, otherAccount, Guid.NewGuid().ToString("N") + "@example.test", password);
                        yield return Wait(() => otherLogin.IsCompleted, "Open another account");
                        otherLogin.GetAwaiter().GetResult();
                        Assert.That(otherAccount.SyncStateFor(scoredAttempt), Is.EqualTo(AttemptSyncState.Unknown));
                        var otherClose = other.SignOutAsync();
                        yield return Wait(() => otherClose.IsCompleted, "Close the other account");
                        otherClose.GetAwaiter().GetResult();

                        account = new GameAccountService(api, directory);
                        services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
                        var reconnect = LogIn(services, account, email, password);
                        yield return Wait(() => reconnect.IsCompleted, "Reopen the original account");
                        reconnect.GetAwaiter().GetResult();
                        var flush = account.SyncAsync();
                        yield return Wait(() => flush.IsCompleted, "Replay stored attempt", account);
                        flush.GetAwaiter().GetResult();
                        var official = account.ResultFor(scoredAttempt);
                        Assert.That(account.SyncStateFor(scoredAttempt), Is.EqualTo(AttemptSyncState.Confirmed));
                        Assert.That(official, Is.Not.Null);
                        Assert.That(official.AttemptScore, Is.Not.Null);
                        Assert.That(official.AttemptScore.VerifiedErrors, Is.EqualTo(1));
                        Assert.That(official.AttemptScore.Score, Is.EqualTo(80 * official.AttemptScore.ValidMoves - 25));
                        Set(lesson, "_account", account);
                        Invoke(lesson, "ShowResult");
                        Assert.That(Get<TMP_Text>(result, "_metric").text, Does.Contain(official.AttemptScore.Score.ToString()));
                        var stars = Get<Image[]>(result, "_stars");
                        Assert.That(stars.Count(star => !star.sprite.name.Contains("empty", StringComparison.OrdinalIgnoreCase)),
                            Is.EqualTo(official.AttemptScore.Stars));
                    }
                    yield return Wait(() => services.Progress.IsCompleted(id) && string.IsNullOrEmpty(account.SyncStatus),
                        id + " completion and synchronization", account);
                    if (verifyOffline)
                    {
                        string field = id == "bubble" ? "_officialResultAttempt" :
                            id == "selection" || id.StartsWith("stack-") || id.StartsWith("queue-") ? "_attemptId" : "_attempt";
                        Guid attemptId = Get<Guid>(lesson, field);
                        var result = account.ResultFor(attemptId)?.AttemptScore;
                        if (result == null) missingResults.Add(id);
                        else
                        {
                            Debug.Log($"[Official result] {id}: {result.Score?.ToString() ?? "stars-only"}, {result.Stars} stars");
                            if (id is "selection" or "merge" or "quick")
                            {
                                Invoke(lesson, "ShowResult");
                                var screenResult = Get<object>(lesson, "_result");
                                Assert.That(Get<TMP_Text>(screenResult, "_metric").text, Does.Contain(result.Score.ToString()), id);
                                Assert.That(Get<TMP_Text>(screenResult, "_sync").text, Does.Contain("đã xác nhận"), id);
                            }
                        }
                    }
                    Debug.Log("[Lesson verification] Accepted " + id);
                    UnityEngine.Object.DestroyImmediate(screen);
                }
                if (verifyOffline)
                {
                    Assert.That(missingResults, Is.Empty, "Missing server results: " + string.Join(", ", missingResults));
                    Assert.That(account.TakeAchievementNotice(), Does.Contain("Bước đầu tiên"));
                }
                var refresh = account.SyncAsync(refresh: true);
                yield return Wait(() => refresh.IsCompleted, "Reload progress", account);
                refresh.GetAwaiter().GetResult();
                foreach (string id in Lessons) Assert.That(services.Progress.IsCompleted(id), Is.True, id + " was not persisted");

                var logout = services.SignOutAsync();
                yield return Wait(() => logout.IsCompleted, "Sign out", account);
                logout.GetAwaiter().GetResult();
                Assert.That(account.IsSignedIn, Is.False);

                var freshAccount = new GameAccountService(api, verifyOffline ? directory : Path.Combine(directory, "fresh-client"));
                var freshServices = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(),
                    freshAccount, new Audio());
                var relogin = LogIn(freshServices, freshAccount, email, password);
                yield return Wait(() => relogin.IsCompleted, "Sign in again", freshAccount);
                relogin.GetAwaiter().GetResult();
                foreach (string id in Lessons)
                    Assert.That(freshServices.Progress.IsCompleted(id), Is.True, id + " was lost after signing in again");
                if (verifyOffline)
                {
                    Assert.That(freshAccount.Achievements, Has.Some.Property("Id").EqualTo("first"));
                    Assert.That(freshAccount.RecentResult?.ClientAttemptId, Is.EqualTo(scoredAttempt.ToString("D")));
                    VerifyProfileLayout(canvas.transform, freshServices, mobile: false);
                }
                var closeFresh = freshServices.SignOutAsync();
                yield return Wait(() => closeFresh.IsCompleted, "Sign out fresh client", freshAccount);
                closeFresh.GetAwaiter().GetResult();
            }
            finally
            {
                if (canvas) UnityEngine.Object.DestroyImmediate(canvas);
                Application.runInBackground = background;
                string owned = Path.GetFullPath(directory);
                string prefix = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "av-all-");
                if (owned.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Directory.Exists(owned)) Directory.Delete(owned, true);
            }
        }

        [TestCase(1609, 1000, false)]
        [TestCase(1280, 720, false)]
        [TestCase(390, 720, true)]
        [TestCase(320, 568, true)]
        public void PlayerProfileFitsWithoutScrolling(int width, int height, bool mobile)
        {
            var canvas = new GameObject("Profile layout verification", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var stage = new GameObject("Profile stage", typeof(RectTransform)).GetComponent<RectTransform>();
            stage.SetParent(canvas.transform, false);
            stage.sizeDelta = new Vector2(width, height);
            try
            {
                Canvas.ForceUpdateCanvases();
                var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(),
                    new GameplaySceneTelemetryTests.TestAccount { IsSignedIn = false }, new Audio());
                VerifyProfileLayout(stage, services, mobile);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private static void VerifyProfileLayout(Transform parent, ApplicationServices services, bool mobile)
        {
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            catalog.topics = new[] { new TopicDefinition {
                id = "sorting", title = "Sorting", lessons = new[] {
                    new LessonDefinition { id = "insertion", title = "Insertion Sort", hasPlayableContent = true }
                }
            } };
            var type = typeof(CurriculumCatalog).Assembly.GetType(
                "AlgoVenture.Features.WorldMap.PlayerProfileScreen", true);
            MonoBehaviour profile = null;
            try
            {
                profile = (MonoBehaviour)type.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { parent, services, catalog,
                        TMP_Settings.defaultFontAsset, TMP_Settings.defaultFontAsset,
                        (Func<LessonDefinition, Task>)(_ => Task.CompletedTask),
                        (Func<Task>)(() => Task.CompletedTask), (Action)(() => { }) });
                Invoke(profile, "Show");
                Canvas.ForceUpdateCanvases();
                Assert.That(profile.GetComponentInChildren<ScrollRect>(true), Is.Null);
                Assert.That(profile.GetComponentsInChildren<TMP_Text>(true)
                    .Any(label => label.text.StartsWith("Insertion Sort:", StringComparison.OrdinalIgnoreCase)), Is.False);

                if (mobile)
                {
                    type.GetField("_mobileProfile", Fields).SetValue(profile, true);
                    Assert.That(type.GetMethod("LayoutMobile", Fields).Invoke(profile, null), Is.True);
                }
                var window = Get<RectTransform>(profile, "_window");
                AssertInside(window, Get<RectTransform>(profile, "_content"));

                Get<Button[]>(profile, "_badges")[0].onClick.Invoke();
                var details = Get<RectTransform>(profile, "_badgeDetailCard");
                Assert.That(details.gameObject.activeSelf, Is.True);
                if (mobile)
                {
                    type.GetField("_mobileProfile", Fields).SetValue(profile, true);
                    type.GetMethod("LayoutMobile", Fields).Invoke(profile, null);
                }
                AssertInside(window, details);

                Get<Button>(profile, "_nextBadges").onClick.Invoke();
                Assert.That(Get<TMP_Text>(profile, "_badgePageText").text, Does.StartWith("2/"));
                Assert.That(details.gameObject.activeSelf, Is.False);
            }
            finally
            {
                if (profile) UnityEngine.Object.DestroyImmediate(profile.gameObject);
                UnityEngine.Object.DestroyImmediate(catalog);
            }
        }

        private static void AssertInside(RectTransform window, RectTransform content)
        {
            var corners = new Vector3[4];
            content.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                Vector3 point = window.InverseTransformPoint(corner);
                Assert.That(point.x, Is.InRange(window.rect.xMin - .01f, window.rect.xMax + .01f));
                Assert.That(point.y, Is.InRange(window.rect.yMin - .01f, window.rect.yMax + .01f));
            }
        }

        internal static MonoBehaviour Open(GameObject screen, string id, ApplicationServices services, LessonLaunch launch = null)
        {
            string name = id switch {
                "bubble" => "BubbleLesson", "selection" => "SelectionLesson", "insertion" => "InsertionLesson",
                "merge" => "MergeLesson", "quick" => "QuickLesson", "linear" or "binary" => "SearchLesson",
                "linked-list" => "LinkedConstructionLesson", "linked-traversal" or "linked-search" => "LinkedTraversalLesson",
                "linked-insertion" or "linked-deletion" or "linked-reversal" => "LinkedInsertionLesson",
                "stack-mixed" or "queue-mixed" => "CollectionMixedLesson",
                _ when id.StartsWith("stack-") || id.StartsWith("queue-") => "CollectionLesson",
                _ when TreeLessonRound.TryGetLesson(id, out _) => "TreeLesson",
                _ when MatrixExercise.TryGetAlgorithm(id, out _) => "MatrixLesson", _ => "GraphLesson"
            };
            var type = typeof(LinkedConstructionLesson).Assembly.GetType("AlgoVenture.Features.Learning." + name, true);
            var lesson = (MonoBehaviour)screen.AddComponent(type);
            var open = type.GetMethod("Open", Fields);
            object Arg(ParameterInfo parameter)
            {
                var t = parameter.ParameterType;
                if (t == typeof(ApplicationServices)) return services;
                if (t == typeof(LessonLaunch)) return launch ?? new LessonLaunch(id, id, LearningMode.Challenge);
                if (t == typeof(LearningMode)) return LearningMode.Challenge;
                if (t == typeof(TMP_FontAsset)) return TMP_Settings.defaultFontAsset;
                if (t == typeof(Sprite)) return null;
                if (t == typeof(Action)) return (Action)(() => { });
                if (t == typeof(string)) return parameter.Name == "title" ? id : null;
                if (t == typeof(CollectionOperation)) return Enum.GetValues(typeof(CollectionOperation)).Cast<CollectionOperation>().Single(op => CollectionExercise.LessonId(op) == id);
                if (t == typeof(TreeLessonKind)) { TreeLessonRound.TryGetLesson(id, out var kind); return kind; }
                if (t == typeof(GraphLessonKind)) { GraphLessonData.TryGetLesson(id, out var kind); return kind; }
                throw new InvalidOperationException(t.Name);
            }
            open.Invoke(lesson, open.GetParameters().Select(Arg).ToArray());
            return lesson;
        }

        private static IEnumerator Ready(MonoBehaviour lesson, string id) => Wait(() =>
            !(lesson.GetComponent<LessonChallengeLoader>()?.Loading ?? false) &&
            (id != "linked-list" || !Get<bool>(lesson, "_loadingChallenge")) &&
            (id != "bubble" || !Get<bool>(lesson, "_waitingForChallenge")), id + " challenge");

        internal static void Solve(MonoBehaviour lesson, string id)
        {
            if (id == "bubble")
            {
                var model = Get<BubbleSort>(lesson, "_model"); var log = Get<BubbleAttempt>(lesson, "_attempt");
                int ms = 0;
                while (!model.Finished)
                {
                    if (log != null) log.Move(model, model.Items[model.Pair].Id, model.Pair + 1, "mouse", ms += 100);
                    else model.Move(model.Items[model.Pair].Id, model.Pair + 1);
                }
                Set(lesson, "_elapsed", (ms + 100) / 1000f);
            }
            else if (id == "selection")
            {
                var model = Get<SelectionSort>(lesson, "_model");
                while (!model.Finished)
                {
                    int best = model.Items.Skip(model.SettledCount)
                        .OrderBy(item => model.Order == SortDirection.Descending ? -item.Value : item.Value).First().Id;
                    Assert.That(model.Place(best, model.SettledCount), Is.EqualTo(SelectionPlacement.Correct));
                }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "insertion")
            {
                var model = Get<InsertionSort>(lesson, "_state");
                if (!model.Finished)
                {
                    int key = model.NextItem.Id, origin = model.Cursor;
                    Invoke(lesson, "Act", (key + 1) % model.Items.Count, null);
                    Invoke(lesson, "Act", key, null);
                    Set(lesson, "_motion", -1f);
                    Invoke(lesson, "Act", key, origin);
                    Assert.That(model.Key, Is.Null);
                }
                int remaining = 128;
                while (!model.Finished)
                {
                    Assert.That(remaining--, Is.GreaterThan(0), "Insertion Sort did not advance");
                    Set(lesson, "_motion", -1f);
                    Invoke(lesson, "Act", model.NextItem.Id, null);
                }
            }
            else if (id == "merge")
            {
                var model = Get<MergeSort>(lesson, "_model");
                var child = model.Root.Left;
                Assert.That(model.Place(0, child.Id, 0), Is.EqualTo(MergeMove.Placed));
                Assert.That(model.Place(0, model.Root.Id, 0), Is.EqualTo(MergeMove.Undone));
                while (!model.Finished)
                {
                    if (model.Phase == MergePhase.Split) Assert.That(model.Split(model.Groups.First(model.CanSplit)), Is.True);
                    else { var group = model.Groups.First(group => model.Expected(group).HasValue); Assert.That(model.Place(model.Expected(group).Value.Id, group.Id, group.Items.Count), Is.EqualTo(MergeMove.Placed)); }
                }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "quick")
            {
                var model = Get<QuickSort>(lesson, "_model");
                while (!model.Finished)
                {
                    int pivot = model.Order[model.Start]; model.Move(pivot, QuickLane.Equal);
                    Assert.That(model.Move(pivot, QuickLane.Source), Is.True);
                    pivot = model.Order[model.Start + model.Count - 1]; model.Move(pivot, QuickLane.Equal);
                    foreach (int item in model.Order.Skip(model.Start).Take(model.Count).Where(item => item != pivot).ToArray()) Assert.That(model.Move(item, model.Compare(item)), Is.True);
                    Assert.That(model.CommitPartition(), Is.True);
                }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id is "linear" or "binary")
            {
                var model = Get<SearchRound>(lesson, "_round");
                if (id == "linear") { for (int i = 0; i <= model.TargetIndex; i++) model.Tap(i); model.Tap(model.TargetIndex); }
                else while (!model.Finished)
                {
                    int mid = (model.Low + model.High) / 2; model.Tap(mid); model.Tap(mid);
                    if (!model.Finished) model.Move(model.Values[mid] < model.Target ? SearchBound.Left : SearchBound.Right, model.Values[mid] < model.Target ? mid + 1 : mid - 1);
                }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id.StartsWith("stack-") || id.StartsWith("queue-"))
            {
                var model = Get<CollectionExercise>(lesson, "_state");
                while (!model.Finished) model.Apply(model.NextDemoOperation);
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "graph-basics")
            {
                var model = Get<GraphRoadMission>(lesson, "_roads");
                while (!model.Finished)
                {
                    var reached = model.Reachable();
                    var next = reached.SelectMany(from => model.Board.Vertices
                        .Where(to => !reached.Contains(to.Id)).Select(to => (From: from, To: to.Id, Cost: model.RoadCost(from, to.Id))))
                        .Where(edge => edge.Cost > 0).OrderBy(edge => edge.Cost).First();
                    Assert.That(model.Connect(next.From, next.To), Is.True);
                    Assert.That(model.Cost, Is.LessThanOrEqualTo(model.Budget));
                }
                Assert.That(model.Finished, Is.True);
                RecordProof(lesson, model.CopyActions());
            }
            else if (id is "bfs" or "dfs")
            {
                var model = Get<GraphTraversalExercise>(lesson, "_traversal");
                while (!model.Finished) { Assert.That(model.BeginVisit(model.Next), Is.True); while (model.HasDiscovery) model.DiscoverNext(); }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "dijkstra")
            {
                var model = Get<DijkstraExercise>(lesson, "_dijkstra");
                while (!model.Finished)
                {
                    char next = model.Distance.Where(pair => !model.Settled.Contains(pair.Key)).OrderBy(pair => pair.Value).First().Key;
                    Assert.That(model.TrySettle(next), Is.True); while (model.Pending.HasValue) model.ApplyRelaxation();
                }
                RecordProof(lesson, model.CopyActions());
            }
        }

        internal static void SolveMixed(MonoBehaviour lesson)
        {
            var board = Get<CollectionMixedExercise>(lesson, "_board");
            Invoke(lesson, "Act", board.Peek);
            while (board.Cards.Count > 0)
            {
                int previous = board.Cards.Count;
                Invoke(lesson, "Act", board.Remove);
                Assert.That(board.Cards.Count, Is.EqualTo(previous - 1));
            }
            bool increasing = board.Queue != SortDirection.IsDescending(board.Order);
            var sequence = Enumerable.Range(0, board.Values.Count)
                .OrderBy(id => increasing ? board.Values[id] : -board.Values[id]);
            var trayCards = Get<Image[]>(lesson, "_trayCards");
            foreach (int card in sequence)
            {
                int slot = Array.IndexOf(board.Tray.ToArray(), card);
                trayCards[slot].GetComponent<Button>().onClick.Invoke();
                Invoke(lesson, "Act", board.Add);
            }
            Assert.That(board.Finished, Is.True);
        }

        private static void SolveMatrix(MonoBehaviour lesson)
        {
            var model = Get<MatrixExercise>(lesson, "_round");
            Assert.That(Get<Guid>(lesson, "_attempt"), Is.Not.EqualTo(Guid.Empty), model.Id);
            Invoke(lesson, "OnApplicationFocus", true);
            for (int stage = 0; stage < 3; stage++)
            {
                Assert.That(model.Stage, Is.EqualTo(stage), model.Id);
                while (!model.PhaseComplete)
                {
                    int before = model.CompletedActions;
                    if (model.RequiresBacktrack) Invoke(lesson, "Backtrack");
                    else
                    {
                        if (model.Phase == MatrixPhase.Place)
                            Invoke(lesson, "SelectCard", model.ExpectedCard);
                        Invoke(lesson, "SelectCell", model.ExpectedCell);
                    }
                    Assert.That(model.CompletedActions, Is.EqualTo(before + 1), model.Id + " input");
                    Invoke(lesson, "Tick", 4f);
                }
                if (stage < 2) Invoke(lesson, "Continue");
            }
            Assert.That(model.Finished, Is.True, model.Id);
            Assert.That(model.CopyActions().Where(action => action.Action == "round").Select(action => action.Index),
                Is.EqualTo(new[] { 0, 1, 2 }), model.Id);
            Assert.That(Get<bool>(lesson, "_queued"), Is.True, model.Id);
        }

        private static void SolveLinked(MonoBehaviour lesson, string id)
        {
            if (id == "linked-list")
            {
                var model = Get<LinkedConstruction>(lesson, "_round");
                foreach (LinkedConcept concept in Enum.GetValues(typeof(LinkedConcept)))
                    if (model.Explore) model.Discover(concept); else if (concept != LinkedConcept.Node) model.Place(concept, concept, 0);
                RecordProof(lesson, model.CopyActions());
            }
            else if (id is "linked-traversal" or "linked-search")
            {
                var model = Get<LinkedTraversal>(lesson, "_round");
                for (int i = 0; i <= model.Endpoint; i++) model.Visit(i);
                if (model.IsSearch) model.Visit(model.Endpoint);
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "linked-reversal")
            {
                var model = Get<LinkedReversal>(lesson, "_reversal");
                foreach (int value in model.Values)
                {
                    if (model.Current != value)
                    {
                        model = model.Try(new LinkedReversal.Move(LinkedReversal.Pointer.Curr, value)).State;
                        RecordAction(lesson, "pointer", (int)LinkedReversal.Pointer.Curr, value);
                    }
                    int? previous = model.At(LinkedReversal.Pointer.Prev);
                    var step = model.Try(new LinkedReversal.Move(value, previous));
                    RecordAction(lesson, "link", value, previous ?? 0);
                    Assert.That(step.Error, Is.Null); model = step.State;
                }
                Assert.That(model.Finished, Is.True); Set(lesson, "_reversal", model);
            }
            else
            {
                var model = Get<LinkedInsertion>(lesson, "_round");
                if (model.IsDeletion) foreach (int value in model.RemovalTargets)
                { Assert.That(model.Connect(0, model.Destination(value)).Changed, Is.True); Assert.That(model.Discard(value).Changed, Is.True); }
                else foreach (int value in model.Supply)
                { int before = model.Slots[0], after = model.Slots[1]; model.Place(value, 1); Assert.That(model.Connect(value, after).Changed, Is.True); Assert.That(model.Connect(before, value).Changed, Is.True); }
                Assert.That(model.Finished, Is.True);
                RecordProof(lesson, model.CopyActions());
            }
        }

        private static void RecordProof(MonoBehaviour lesson, IEnumerable<GameplayAction> proof)
        {
            foreach (var move in proof) RecordAction(lesson, move.Action, move.Index, move.Target);
        }

        private static void RecordAction(MonoBehaviour lesson, string action, int index, int? target)
        {
            var telemetry = Get<object>(lesson, "_telemetry");
            var method = telemetry.GetType().GetMethod("Action", Fields, null,
                new[] { typeof(string), typeof(int?), typeof(int?), typeof(bool), typeof(object) }, null);
            method.Invoke(telemetry, new object[] { action, index, target, true, null });
        }

        private static IEnumerator SetFixtureConnectivity(string proxy, bool online)
        {
            using var message = UnityWebRequest.Put(proxy + "/_fixture/network", online ? "online" : "offline");
            yield return message.SendWebRequest();
            Assert.That(message.result, Is.EqualTo(UnityWebRequest.Result.Success), message.error);
        }

        private static IEnumerator Wait(Func<bool> done, string label, IAccountGame account = null)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (!done()) { Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), label + ": " + account?.SyncStatus); yield return null; }
            // Let the frame finish before the caller reads the resulting scene state.
            yield return null;
        }
        private static async Task SignIn(ApplicationServices services, GameAccountService account, string email, string password)
        {
            await account.RegisterAsync("All lessons QA", email, password, CancellationToken.None);
            await LogIn(services, account, email, password);
        }

        private static async Task LogIn(ApplicationServices services, GameAccountService account, string email, string password)
        {
            var session = await account.LoginAsync(email, password, CancellationToken.None);
            Assert.That(session.Role, Is.EqualTo("LEARNER"));
            await services.SignInAsync(session, CancellationToken.None);
        }
        private static T Get<T>(object value, string name) => (T)value.GetType().GetField(name, Fields).GetValue(value);
        private static void Set(object value, string name, object field) => value.GetType().GetField(name, Fields).SetValue(value, field);
        private static void Invoke(object value, string method, params object[] args) => value.GetType().GetMethods(Fields)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(value, args);
        private sealed class MemoryStore : IProgressStore { private ProgressSnapshot _data = new(); public ProgressSnapshot Load() => _data.Copy(); public void Save(ProgressSnapshot data) => _data = data.Copy(); }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

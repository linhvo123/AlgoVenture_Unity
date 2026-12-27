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
    public sealed partial class AllLessonsServerTests : IPrebuildSetup, IPostBuildCleanup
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

        private static CurriculumCatalog LoadTestCatalog()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
#else
            return Resources.Load<CurriculumCatalog>("StageAuditCatalog");
#endif
        }

        [UnityTest, Timeout(600_000), Explicit("Requires an isolated test backend.")]
        public IEnumerator EveryLessonSavesAndUnlocksItsSuccessor()
        {
            string directory = Path.Combine(Path.GetTempPath(), "av-all-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string fixtureProxy = Environment.GetEnvironmentVariable("ALGOVENTURE_SCORING_PROXY");
            string api = fixtureProxy ?? Environment.GetEnvironmentVariable("ALGOVENTURE_TEST_API") ?? "http://127.0.0.1:18081";
            bool verifyOffline = !string.IsNullOrEmpty(fixtureProxy);
            Guid scoredAttempt = Guid.Empty;
            long previousRankedPoints = 0;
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
                var catalog = LoadTestCatalog();
                Assert.That(catalog, Is.Not.Null);
                var route = catalog.topics.SelectMany(topic => topic.lessons).Where(row => row.hasPlayableContent).ToArray();
                Assert.That(route.Select(row => row.id), Is.EquivalentTo(Lessons));
                services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                canvas = new GameObject("Lesson route verification", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioListener));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                for (int index = 0; index < route.Length; index++)
                {
                    var current = route[index];
                    string id = current.id;
                    Assert.That(catalog.CanPlayLesson(services.Progress, current), Is.True, id + " is locked on the map");
                    Debug.Log("[Lesson verification] Starting " + id);
                    var screen = new GameObject(id, typeof(RectTransform));
                    var rect = (RectTransform)screen.transform;
                    rect.SetParent(canvas.transform, false);
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    yield return null;
                    services.SelectLesson(id, id, LearningMode.Challenge, bubbleLevel: 0);
                    var lesson = OpenLearningScreen(screen, services);
                    bool linked = id.StartsWith("linked-");
                    bool tree = TreeLessonRound.TryGetLesson(id, out _);
                    bool matrix = MatrixExercise.TryGetAlgorithm(id, out _);
                    bool mixed = CollectionMixedExercise.Supports(id);
                    bool graph = GraphLessonData.TryGetLesson(id, out _);
                    bool independent = !linked && !tree && !matrix && !mixed && !graph
                        && !CollectionExercise.OperationFor(id).HasValue;
                    yield return Ready(lesson, id);
                    bool offlineInsertion = verifyOffline && id == "insertion";
                    // Mọi thao tác dùng mô hình luật thực tế và mọi lần nộp dùng đúng hàm lưu của bài.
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
                        for (int round = 0; round < 3; round++)
                        {
                            yield return Ready(lesson, id);
                            lesson.enabled = false;
                            Assert.That(Get<int>(lesson, "_round"), Is.EqualTo(round), id);
                            var state = Get<TreeLessonRound>(lesson, "_state");
                            bool bst = id.StartsWith("bst-");
                            var view = Get<object>(lesson, "_view");
                            var comparison = Get<RectTransform>(view, "_comparisonCard");
                            if (bst)
                            {
                                Assert.That(state.Nodes.Count, Is.InRange(5 + 3 * round, 7 + 3 * round), id);
                                AssertTreeNodeLabels(view, _ => "?");
                                Assert.That(comparison.gameObject.activeSelf, Is.False, id);
                            }
                            int guard = 0;
                            while (!state.Finished)
                            {
                                Assert.That(++guard, Is.LessThan(120), id);
                                var move = state.Expected;
                                if (id == "bst-delete") PlayBstDeletionMove(lesson, view, state, move);
                                else Invoke(lesson, "Attempt", move, null);
                                if (Get<TreeMove?>(lesson, "_move").HasValue)
                                {
                                    if (bst)
                                    {
                                        Set(lesson, "_motion", .7f);
                                        Invoke(lesson, "RenderMotion");
                                        Assert.That(comparison.gameObject.activeSelf, Is.False, id);
                                    }
                                    Invoke(lesson, "Land");
                                    if (bst)
                                    {
                                        Assert.That(comparison.gameObject.activeSelf, Is.False, id);
                                        if (guard == 1) AssertTreeNodeLabels(view, slot =>
                                            slot == move.Slot ? state.Nodes[slot].ToString() : "?");
                                    }
                                }
                            }
                            if (round < 2)
                            {
                                if (account.CanResumeMapCourse(id))
                                {
                                    Guid won = Get<Guid>(lesson, "_attempt");
                                    yield return Wait(() => account.SyncStateFor(won) == AttemptSyncState.Confirmed,
                                        id + " stage receipt", account);
                                }
                                Invoke(lesson, "Advance");
                            }
                        }
                    }
                    else
                    {
                        lesson.enabled = false;
                        if (matrix) yield return SolveMatrix(lesson, id, account);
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
                                Invoke(lesson, "AnimateChallengeFeedback", 4f);
                                Invoke(lesson, "AnimateChallengeFeedback", 4f);
                                yield return Wait(() => account.SyncStateFor(roundId) == AttemptSyncState.Confirmed,
                                    id + " " + level + " completion", account);
                                if (level < 2)
                                {
                                    var next = Get<Button>(Get<object>(lesson, "_result"), "_next");
                                    Assert.That(next.gameObject.activeInHierarchy && next.interactable, Is.True,
                                        id + " did not offer the next difficulty after confirmation");
                                    next.onClick.Invoke();
                                }
                            }
                        }
                        else if (graph)
                        {
                            for (int level = 0; level < 3; level++)
                            {
                                if (level > 0)
                                {
                                    var confirmed = account.SyncAsync(refresh: true);
                                    yield return Wait(() => confirmed.IsCompleted, id + " difficulty synchronization");
                                    confirmed.GetAwaiter().GetResult();
                                    int previousLevel = level - 1;
                                    yield return Wait(() => services.Progress.IsMapRoundCleared(id, previousLevel),
                                        id + " verified round " + previousLevel, account);
                                    Invoke(lesson, "StartChallenge", level);
                                    yield return Ready(lesson, id);
                                    lesson.enabled = false;
                                }
                                Assert.That(Get<int>(lesson, "_level"), Is.EqualTo(level), id);
                                if (id is "bfs" or "dfs")
                                    DemoComplexitySceneTests.AssertVerticalTraversal((RectTransform)lesson.transform, id, true,
                                        level == 0 ? Get<GraphTraversalExercise>(lesson, "_traversal").Board : null);
                                if (id == "graph-basics") SolveRoads(lesson, overBudgetDraft: true);
                                else if (id == "bfs" && level > 0) PlayManualBfs(lesson);
                                else if (id == "dfs") PlayStackDfs(lesson);
                                else
                                {
                                    Solve(lesson, id);
                                    if (id == "dijkstra" && level == 2)
                                        Assert.That(Get<DijkstraExercise>(lesson, "_dijkstra").FinalPath().Length, Is.GreaterThanOrEqualTo(3));
                                    Invoke(lesson, "StartWin");
                                }
                            }
                        }
                        else
                        {
                            int levels = independent ? 3 : 1;
                            for (int level = 0; level < levels; level++)
                            {
                                if (independent && level > 0)
                                {
                                    var confirmed = account.SyncAsync(refresh: true);
                                    yield return Wait(() => confirmed.IsCompleted, id + " difficulty synchronization");
                                    confirmed.GetAwaiter().GetResult();
                                    int previousLevel = level - 1;
                                    yield return Wait(() => services.Progress.IsMapRoundCleared(id, previousLevel),
                                        id + " verified round " + previousLevel, account);
                                    Invoke(lesson, "StartChallenge", level);
                                    yield return Ready(lesson, id);
                                    lesson.enabled = false;
                                }
                                if (offlineInsertion && level == 2)
                                {
                                    scoredAttempt = Get<Guid>(lesson, "_attempt");
                                    yield return SetFixtureNetworkMode(fixtureProxy, "offline");
                                }
                                Solve(lesson, id);
                                Invoke(lesson, id == "selection" ? "Win" : id == "bubble" ? "Finish" : "SaveWin");
                            }
                        }
                    }
                    if (offlineInsertion)
                    {
                        yield return Wait(() => account.SyncStateFor(scoredAttempt) == AttemptSyncState.RetryRequired,
                            "Insertion waiting for a connection", account);
                        Invoke(lesson, "ShowResult");
                        var result = Get<object>(lesson, "_result");
                        Assert.That(Get<TMP_Text>(result, "_note").text, Does.Contain("gửi lại"), "Pending result must explain why it is provisional");
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".completion.pending.json",
                            SearchOption.AllDirectories), Has.Length.EqualTo(1));
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".gameplay.pending.json",
                            SearchOption.AllDirectories), Has.Length.EqualTo(1));
                        var disconnect = services.SignOutAsync();
                        yield return Wait(() => disconnect.IsCompleted, "Close original account while offline");
                        disconnect.GetAwaiter().GetResult();
                        // Restart at the crash boundary between committing the log and saving the claim.
                        string claim = Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".completion.pending.json",
                            SearchOption.AllDirectories).Single();
                        File.Delete(claim);
                        yield return SetFixtureNetworkMode(fixtureProxy, "online");

                        var otherAccount = new GameAccountService(api, directory);
                        var other = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), otherAccount, new Audio());
                        var otherLogin = SignIn(other, otherAccount, Guid.NewGuid().ToString("N") + "@example.test", password);
                        yield return Wait(() => otherLogin.IsCompleted, "Open another account");
                        otherLogin.GetAwaiter().GetResult();
                        Assert.That(otherAccount.SyncStateFor(scoredAttempt), Is.EqualTo(AttemptSyncState.Unknown));
                        Assert.That(File.Exists(claim), Is.False, "A different account must not recover the proof.");
                        var otherClose = other.SignOutAsync();
                        yield return Wait(() => otherClose.IsCompleted, "Close the other account");
                        otherClose.GetAwaiter().GetResult();

                        yield return SetFixtureNetworkMode(fixtureProxy, "completion-unavailable");
                        account = new GameAccountService(api, directory);
                        services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(), account, new Audio());
                        var reconnect = LogIn(services, account, email, password);
                        yield return Wait(() => reconnect.IsCompleted, "Reopen the original account");
                        reconnect.GetAwaiter().GetResult();
                        services.FindNextCurriculumLesson = catalog.NextPlayableLesson;
                        services.SelectLesson(id, current.title, LearningMode.Challenge);
                        yield return Wait(() => account.SyncStateFor(scoredAttempt) == AttemptSyncState.RetryRequired,
                            "Completion temporarily unavailable after log upload", account);
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".gameplay.pending.json",
                            SearchOption.AllDirectories), Is.Empty);
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".completion.pending.json",
                            SearchOption.AllDirectories), Has.Length.EqualTo(1));
                        yield return SetFixtureNetworkMode(fixtureProxy, "online");
                        var flush = account.SyncAsync();
                        yield return Wait(() => flush.IsCompleted, "Replay stored attempt", account);
                        flush.GetAwaiter().GetResult();
                        var official = account.ResultFor(scoredAttempt);
                        Assert.That(account.SyncStateFor(scoredAttempt), Is.EqualTo(AttemptSyncState.Confirmed));
                        Assert.That(official, Is.Not.Null);
                        Assert.That(official.AttemptScore, Is.Not.Null);
                        Assert.That(official.AttemptScore.VerifiedErrors, Is.EqualTo(1));
                        Assert.That(official.AttemptScore.TimeScore, Is.InRange(900, 950));
                        Assert.That(official.AttemptScore.Score, Is.EqualTo(official.AttemptScore.TimeScore));
                        Assert.That(services.Progress.IsCompleted("insertion"), Is.True);
                        Assert.That(Directory.GetFiles(directory, scoredAttempt.ToString("D") + ".*.pending.json",
                            SearchOption.AllDirectories), Is.Empty);
                        Set(lesson, "_account", account);
                        Invoke(lesson, "ShowResult");
                        Assert.That(Get<TMP_Text>(result, "_timeScore").text, Is.EqualTo($"Điểm: {official.AttemptScore.TimeScore}"));
                        Assert.That(Get<TMP_Text>(result, "_mistakes").text, Is.EqualTo("Số lỗi: 1"));
                    }
                    yield return Wait(() => services.Progress.IsCompleted(id) && string.IsNullOrEmpty(account.SyncStatus),
                        id + " completion and synchronization", account);
                    var board = account.LoadLeaderboardAsync(LeaderboardPeriod.AllTime, CancellationToken.None);
                    yield return Wait(() => board.IsCompleted, id + " leaderboard");
                    long points = board.GetAwaiter().GetResult().Player.Score;
                    int stageCount = independent || tree || matrix || linked || mixed || graph ? 3 : 1;
                    Assert.That(points - previousRankedPoints, Is.InRange(stageCount * 850L, stageCount * 1000L), id);
                    previousRankedPoints = points;
                    var nextLesson = services.NextMapLesson(stageCount - 1);
                    string expectedNext = index + 1 < route.Length ? route[index + 1].id : null;
                    Assert.That(nextLesson?.LessonId, Is.EqualTo(expectedNext), id + " successor after confirmed completion");
                    Debug.Log("[Lesson verification] Accepted " + id);
                    UnityEngine.Object.DestroyImmediate(screen);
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
                var content = Get<RectTransform>(profile, "_content");
                AssertInside(window, content);
                var contentScale = content.localScale;
                var contentPosition = content.anchoredPosition;
                var windowSize = window.rect.size;
                var windowPosition = window.position;

                var badgeButton = Get<Button[]>(profile, "_badges")[0];
                badgeButton.onClick.Invoke();
                var details = Get<RectTransform>(profile, "_badgeDetailCard");
                Assert.That(details.gameObject.activeSelf, Is.True);
                if (mobile)
                {
                    type.GetField("_mobileProfile", Fields).SetValue(profile, true);
                    type.GetMethod("LayoutMobile", Fields).Invoke(profile, null);
                }
                AssertInside(window, details);
                Assert.That(content.localScale, Is.EqualTo(contentScale));
                Assert.That(content.anchoredPosition, Is.EqualTo(contentPosition));
                Assert.That(window.rect.size, Is.EqualTo(windowSize));
                Assert.That(window.position, Is.EqualTo(windowPosition));

                badgeButton.onClick.Invoke();
                Assert.That(details.gameObject.activeSelf, Is.False);
                Assert.That(content.localScale, Is.EqualTo(contentScale));
                Assert.That(content.anchoredPosition, Is.EqualTo(contentPosition));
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

        private static MonoBehaviour OpenLearningScreen(GameObject screen, ApplicationServices services)
        {
            var entry = screen.AddComponent<LearningSceneEntry>();
            Set(entry, "bubbleHeading", TMP_Settings.defaultFontAsset);
            Set(entry, "bubbleBody", TMP_Settings.defaultFontAsset);
            entry.Initialize(services);
            var content = Get<RectTransform>(entry, "_lessonContent");
            Assert.That(content, Is.Not.Null, services.PendingLesson.LessonId + " did not open through LearningSceneEntry.");
            return content.GetChild(0).GetComponents<MonoBehaviour>()
                .Single(component => component.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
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

        internal static void Solve(MonoBehaviour lesson, string id, bool testInsertionRecovery = true)
        {
            if (id == "bubble")
            {
                var model = Get<BubbleSort>(lesson, "_model"); var log = Get<BubbleAttempt>(lesson, "_attempt");
                int ms = Mathf.FloorToInt(Get<float>(lesson, "_elapsed") * 1000);
                while (!model.Finished)
                {
                    if (log != null) log.Move(model, model.Items[model.Pair].Id, model.Pair + 1, "mouse", ms);
                    else model.Move(model.Items[model.Pair].Id, model.Pair + 1);
                }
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
                if (testInsertionRecovery && !model.Finished)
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
            else if (id == "graph-basics") SolveRoads(lesson, overBudgetDraft: false);
            else if (id is "bfs" or "dfs")
            {
                var model = Get<GraphTraversalExercise>(lesson, "_traversal");
                while (!model.Finished)
                {
                    if (model.TryBacktrack()) continue;
                    char next = model.ManualDepthFirst
                        ? (model.Current == '\0' ? 'A' : model.UnvisitedNeighbors.Min())
                        : model.Next;
                    Assert.That(model.BeginVisit(next), Is.True);
                    while (model.HasDiscovery) model.DiscoverNext();
                }
                RecordProof(lesson, model.CopyActions());
            }
            else if (id == "dijkstra")
            {
                var round = Get<GraphChallengeRound>(lesson, "_round");
                var model = round.Dijkstra;
                while (!model.Finished)
                {
                    char next = model.Distance.Where(pair => !model.Settled.Contains(pair.Key)).OrderBy(pair => pair.Value).First().Key;
                    Assert.That(round.Settle(next), Is.True);
                    while (model.Pending is GraphRelaxation edge)
                    {
                        Assert.That(round.PlaceDijkstraDistance(edge.To, edge.Candidate), Is.True);
                        Assert.That(round.ReviewDijkstraEdge(edge.To, edge.Improves), Is.True);
                    }
                }
            }
        }

        private static void PlayManualBfs(MonoBehaviour lesson)
        {
            var state = Get<GraphTraversalExercise>(lesson, "_traversal");
            Assert.That(state.ManualDiscovery, Is.True);
            var view = Get<object>(lesson, "_view");
            var initial = new Dictionary<char, Vector2>(Get<Dictionary<char, Vector2>>(view, "_points"));
            int actions = 0;
            while (!state.Finished)
            {
                Assert.That(++actions, Is.LessThan(15));
                char next = state.HasDiscovery
                    ? state.Board.From(state.Current).Select(edge => edge.Other(state.Current))
                        .Where(vertex => !state.Visited.Contains(vertex) && !state.Waiting.Contains(vertex)).Max()
                    : state.Next;
                Invoke(lesson, "Vertex", next);
                FinishTraversalAnimation(lesson);
            }
            Assert.That(Get<bool>(lesson, "_won"), Is.True);
            Assert.That(state.CopyActions().Count(step => step.Action == "enqueue"), Is.EqualTo(state.Board.Vertices.Count - 1));
            Assert.That(Get<Dictionary<char, Vector2>>(view, "_points"), Is.EquivalentTo(initial));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void GraphDfsChallengeUsesManualMovesWithoutHints(int level)
        {
            var services = new ApplicationServices(new ProgressService(new MemoryStore()), new Navigation(),
                new UnavailableAuthenticationService(), new Audio());
            var canvas = new GameObject("Graph challenge canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var screen = new GameObject("DFS challenge", typeof(RectTransform));
                var rect = (RectTransform)screen.transform;
                rect.SetParent(canvas.transform, false);
                rect.sizeDelta = new Vector2(800, 480);
                var lesson = Open(screen, "dfs", services);
                Invoke(lesson, "StartChallenge", level);
                PlayStackDfs(lesson);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        internal static void PlayStackDfs(MonoBehaviour lesson)
        {
            var state = Get<GraphTraversalExercise>(lesson, "_traversal");
            Assert.That(state.ManualDepthFirst, Is.True);
            var view = Get<object>(lesson, "_view");
            var initial = new Dictionary<char, Vector2>(Get<Dictionary<char, Vector2>>(view, "_points"));
            Button ButtonNamed(string name) => lesson.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
            var pathAction = ButtonNamed("DFS path action");
            var instruction = Get<TMP_Text>(view, "_notice");
            Assert.That(pathAction.GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("Quay lui"));
            int actions = 0;
            while (!state.Finished)
            {
                Assert.That(++actions, Is.LessThanOrEqualTo(2 * state.Board.Vertices.Count - 1));
                Assert.That(state.Waiting, Is.Unique);
                Assert.That(state.Waiting.Except(state.Visited), Is.Empty);
                Assert.That(pathAction.gameObject.activeSelf, Is.EqualTo(state.Waiting.Count > 1));
                var frame = Get<GraphFrame>(lesson, "_frame");
                var candidates = state.Current == '\0' ? new[] { 'A' } : state.UnvisitedNeighbors.ToArray();
                Assert.That(frame.Focus, Is.Empty);
                Assert.That(instruction.text, Is.EqualTo("Duyệt hết các đỉnh theo chiều sâu."));
                if (state.CanBacktrack)
                {
                    int count = state.Waiting.Count;
                    pathAction.onClick.Invoke();
                    Assert.That(state.Waiting.Count, Is.EqualTo(count - 1));
                }
                else
                {
                    char id = candidates.Max();
                    var button = ButtonNamed("Vertex " + id);
                    Assert.That(button.interactable && button.targetGraphic.raycastTarget, Is.True);
                    button.onClick.Invoke();
                    Assert.That(state.Visited.Last(), Is.EqualTo(id));
                    Assert.That(state.Waiting.Last(), Is.EqualTo(id));
                }
                FinishTraversalAnimation(lesson);
            }
            Assert.That(Get<bool>(lesson, "_won"), Is.True);
            Assert.That(pathAction.gameObject.activeSelf, Is.False);
            Assert.That(state.CopyActions().All(step => step.Action is "visit" or "backtrack"), Is.True);
            Assert.That(Get<Dictionary<char, Vector2>>(view, "_points"), Is.EquivalentTo(initial));
        }

        private static void FinishTraversalAnimation(MonoBehaviour lesson)
        {
            Set(lesson, "_motion", 10f);
            Invoke(lesson, "Update");
        }

        private static void SolveRoads(MonoBehaviour lesson, bool overBudgetDraft)
        {
            var model = Get<GraphRoadMission>(lesson, "_roads");
            var vertices = model.Board.Vertices.Select(vertex => vertex.Id).ToArray();
            var roads = (from fromVertex in vertices from toVertex in vertices
                         where fromVertex < toVertex
                         let cost = model.RoadCost(fromVertex, toVertex)
                         where cost > 0
                         select (From: fromVertex, To: toVertex, Cost: cost)).ToArray();
            var reached = new HashSet<char> { 'A' };
            var solution = new List<(char From, char To, int Cost)>();
            while (reached.Count < vertices.Length)
            {
                var edge = roads.Where(road => reached.Contains(road.From) != reached.Contains(road.To))
                    .OrderBy(road => road.Cost).First();
                solution.Add(edge);
                reached.Add(edge.From);
                reached.Add(edge.To);
            }

            if (!overBudgetDraft)
            {
                foreach (var edge in solution) Assert.That(model.Connect(edge.From, edge.To), Is.True);
                Assert.That(model.Finished, Is.True);
                RecordProof(lesson, model.CopyActions());
                return;
            }

            void Build((char From, char To, int Cost) edge)
            {
                Invoke(lesson, "Vertex", edge.From);
                Invoke(lesson, "Vertex", edge.To);
            }

            // Giữ một đỉnh cô lập cho đến khi bản nháp đã vượt giới hạn.
            var extras = roads.Except(solution).ToArray();
            char isolated = vertices.OrderBy(vertex => extras.Count(edge => edge.From == vertex || edge.To == vertex)).First();
            var detours = extras.Where(edge => edge.From != isolated && edge.To != isolated).ToArray();
            foreach (var edge in detours) Build(edge);
            Assert.That(model.Cost, Is.GreaterThan(model.Budget));
            foreach (var edge in solution) Build(edge);
            Assert.That(model.Reachable().Count, Is.EqualTo(vertices.Length));
            Assert.That(model.Finished, Is.False);

            foreach (var edge in detours)
            {
                Invoke(lesson, "Edge", string.Concat(edge.From, edge.To));
                if (model.Finished) break;
            }
            Assert.That(model.Finished, Is.True);
            Assert.That(model.Cost, Is.LessThanOrEqualTo(model.Budget));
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

        private static IEnumerator SolveMatrix(MonoBehaviour lesson, string id, GameAccountService account)
        {
            bool course = account.CanResumeMapCourse(id);
            for (int stage = 0; stage < 3; stage++)
            {
                yield return Ready(lesson, id);
                lesson.enabled = false;
                Invoke(lesson, "OnApplicationFocus", true);
                var model = Get<MatrixExercise>(lesson, "_round");
                var attempt = Get<Guid>(lesson, "_attempt");
                Assert.That(attempt, Is.Not.EqualTo(Guid.Empty), model.Id);
                Assert.That(model.Stage, Is.EqualTo(stage), model.Id);
                while (!model.PhaseComplete) PlayMatrixMove(lesson, model);
                if (stage < 2)
                {
                    if (course) yield return Wait(() => account.SyncStateFor(attempt) == AttemptSyncState.Confirmed,
                        id + " stage receipt", account);
                    Invoke(lesson, "Continue");
                }
            }
            var final = Get<MatrixExercise>(lesson, "_round");
            Assert.That(final.Finished, Is.True, id);
            Assert.That(final.CopyActions().Where(action => action.Action == "round").Select(action => action.Index),
                Is.EqualTo(course ? new[] { 2 } : new[] { 0, 1, 2 }), id);
            Assert.That(Get<bool>(lesson, "_queued"), Is.True, id);
        }

        internal static void PlayMatrixMove(MonoBehaviour lesson, MatrixExercise model)
        {
            int before = model.CompletedActions;
            if (model.RequiresBacktrack) Invoke(lesson, "Backtrack");
            else
            {
                if (model.Phase == MatrixPhase.Place) Invoke(lesson, "SelectCard", model.ExpectedCard);
                Invoke(lesson, "SelectCell", model.ExpectedCell);
            }
            Assert.That(model.CompletedActions, Is.EqualTo(before + 1), model.Id + " input");
            // Tiến tới phần trình bày tiếp theo mà không cộng thời gian mô phỏng vào đồng hồ của backend đang chạy.
            float elapsed = Get<float>(lesson, "_elapsed");
            Invoke(lesson, "Tick", 4f);
            Set(lesson, "_elapsed", elapsed);
        }

        internal static void SolveLinked(MonoBehaviour lesson, string id)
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

        private static IEnumerator SetFixtureNetworkMode(string proxy, string mode)
        {
            using var message = UnityWebRequest.Put(proxy + "/_fixture/network", mode);
            yield return message.SendWebRequest();
            Assert.That(message.result, Is.EqualTo(UnityWebRequest.Result.Success), message.error);
        }

        private static IEnumerator Wait(Func<bool> done, string label, IAccountGame account = null)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (!done()) { Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), label + ": " + account?.SyncStatus); yield return null; }
            // Đợi khung hình kết thúc rồi đọc trạng thái scene ở nơi gọi.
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
        internal static void PlayBstDeletionMove(MonoBehaviour lesson, object view, TreeLessonRound state, TreeMove move)
        {
            int hole = state.OpenSlots.DefaultIfEmpty(-1).Single();
            if (hole >= 0)
            {
                bool placing = move.Kind == TreeMoveKind.Replace;
                var button = lesson.GetComponentsInChildren<Button>().Single(node => node.name == "Node " + hole);
                var notice = Get<TMP_Text>(view, "_notice");
                string expected = placing ? "Đặt nút thay thế vào ô trống." : "Tìm nút thay thế.";
                Assert.That(notice.text, Is.EqualTo(expected));
                Assert.That(button.interactable, Is.EqualTo(placing));
                Assert.That(button.transform.Find("Value").GetComponent<TMP_Text>().text, Is.EqualTo(placing ? "+" : ""));
                Invoke(lesson, "Node", hole);
                Assert.That(Get<TreeMove?>(lesson, "_move"), Is.Null);
                Assert.That(notice.text, Is.EqualTo(expected));
            }

            switch (move.Kind)
            {
                case TreeMoveKind.Visit:
                    Invoke(lesson, "Node", move.Slot);
                    break;
                case TreeMoveKind.Remove:
                    Invoke(lesson, "Node", move.Slot);
                    Invoke(lesson, "RemoveSelected");
                    break;
                case TreeMoveKind.Replace:
                    Invoke(lesson, "Node", move.Item);
                    Invoke(lesson, "Node", move.Slot);
                    break;
            }
            Assert.That(Get<TreeMove?>(lesson, "_move"), Is.EqualTo(move));
        }

        private static void AssertTreeNodeLabels(object view, Func<int, string> expected)
        {
            var nodes = ((IEnumerable)Get<object>(view, "_nodePool")).Cast<object>()
                .Where(node => Get<Graphic>(node, "Face").gameObject.activeSelf).ToArray();
            Assert.That(nodes, Is.Not.Empty);
            foreach (var node in nodes)
            {
                int slot = Get<int>(Get<object>(node, "Drag"), "Item");
                Assert.That(Get<TMP_Text>(node, "Number").text, Is.EqualTo(expected(slot)), "Node " + slot);
            }
        }

        private static T Get<T>(object value, string name) => (T)LessonMember.Get(value, name);
        private static void Set(object value, string name, object field) => LessonMember.Set(value, name, field);
        private static void Invoke(object value, string method, params object[] args) => value.GetType().GetMethods(Fields)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(value, args);
        private sealed class MemoryStore : IProgressStore { private ProgressSnapshot _data = new(); public ProgressSnapshot Load() => _data.Copy(); public void Save(ProgressSnapshot data) => _data = data.Copy(); }
        private sealed class Navigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class Audio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }
    }
}

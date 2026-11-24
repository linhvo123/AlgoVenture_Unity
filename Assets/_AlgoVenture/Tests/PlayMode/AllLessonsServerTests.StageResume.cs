using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed partial class AllLessonsServerTests
    {
        [UnityTest, Timeout(600_000), Explicit("Run against an isolated backend with ALGOVENTURE_STAGE_QA set.")]
        public IEnumerator PrepareStageResumeAudit()
        {
            string directory = StageAuditDirectory();
            string filter = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_FILTER");
            var selected = string.IsNullOrWhiteSpace(filter) ? Lessons : filter.Split(',');
            var tickets = Path.Combine(directory, "restart-queue.tsv");
            File.WriteAllText(tickets, "");
            using var audit = new StageAudit(directory, "prepare");
            foreach (string id in selected)
            {
                bool singleStage = CollectionExercise.OperationFor(id).HasValue;
                if (singleStage) yield return audit.Run(id, 1, "layout", audit.VerifyStageLayout(id));
                for (int stage = 1; stage <= (singleStage ? 1 : 3); stage++)
                {
                    string key = Guid.NewGuid().ToString("N");
                    yield return audit.Run(id, stage, "prepare", audit.SignIn(id, key, register: true));
                    if (!audit.SignedIn) continue;
                    if (stage > 1)
                        yield return audit.Run(id, stage, "after-win", audit.AfterWin(id, stage));
                    yield return audit.Run(id, stage, "map-reopen", audit.MapReopen(id, stage));
                    yield return audit.Run(id, stage, "retry", audit.Retry(id, stage));
                    yield return audit.Run(id, stage, "restart-setup", audit.PrepareRestart(id, stage, tickets, key));
                }
            }
        }

        [UnityTest, Timeout(600_000), Explicit("Run in a fresh Unity process after PrepareStageResumeAudit.")]
        public IEnumerator VerifyStageResumeAfterRestart()
        {
            string directory = StageAuditDirectory();
            using var audit = new StageAudit(directory, "restart");
            foreach (string line in File.ReadLines(Path.Combine(directory, "restart-queue.tsv")))
            {
                string[] row = line.Split('\t');
                string id = row[0];
                int stage = int.Parse(row[1]);
                yield return audit.Run(id, stage, "app-restart", audit.Restart(id, row[2], stage, row[3]));
                if (stage >= 2 || CollectionExercise.OperationFor(id).HasValue)
                    yield return audit.Run(id, stage, "finish-after-restart", audit.FinishAfterRestart(id, row[2], stage));
            }
        }

        [UnityTest, Explicit("Requires a loopback QA network fixture.")]
        public IEnumerator PendingMapWinSurvivesOutageAndAccountSwitch()
        {
            string proxy = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_PROXY");
            Assert.That(Uri.TryCreate(proxy, UriKind.Absolute, out var endpoint) && endpoint.IsLoopback, Is.True);
            using var audit = new StageAudit(StageAuditDirectory(), "network", proxy);
            yield return SetFixtureNetworkMode(proxy, "online");
            yield return audit.CheckPendingWin(proxy, "linked-list");
            if (Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_CHECK_COURSES") == "1")
                yield return audit.CheckPendingWin(proxy, "matrix");
        }

        [UnityTest, Explicit("Requires an isolated backend that supplies verified Mixed progress.")]
        public IEnumerator MixedProgressReopensOnASecondDevice()
        {
            using var audit = new StageAudit(StageAuditDirectory(), "mixed-device");
            foreach (string id in new[] { "stack-mixed", "queue-mixed" })
                yield return audit.CheckProgressOnSecondDevice(id);
        }

        [UnityTest, Explicit("Requires an isolated backend that supplies resumable courses.")]
        public IEnumerator TreeAndMatrixProgressReopensOnASecondDevice()
        {
            using var audit = new StageAudit(StageAuditDirectory(), "course-device");
            foreach (string id in new[] { "tree-dfs", "bst-delete", "matrix-bfs", "matrix-dfs" })
                yield return audit.CheckProgressOnSecondDevice(id);
        }

        [UnityTest, Explicit("Requires an isolated backend that issues Matrix stages.")]
        public IEnumerator MatrixChallengesRevealVisitedCellsAndConfirmEveryStage()
        {
            using var audit = new StageAudit(StageAuditDirectory(), "matrix-reveal");
            foreach (string id in new[] { "matrix-bfs", "matrix-dfs", "matrix-spiral" })
                yield return audit.VerifyMatrixReveal(id);
        }

        [UnityTest, Explicit("Requires an isolated backend that issues Linked List and Matrix stages.")]
        public IEnumerator LinkedConstructionAndMatrixResultsUseTheCurrentStageTiming()
        {
            using var audit = new StageAudit(StageAuditDirectory(), "stage-result-timing");
            foreach (string id in new[] { "linked-list", "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs" })
                yield return audit.VerifyStageResultTiming(id);
        }

        [UnityTest, Explicit("Requires an isolated backend that issues Graph DFS challenges.")]
        public IEnumerator GraphDfsPlaysAllStagesWithStackAndVisited()
        {
            using var audit = new StageAudit(StageAuditDirectory(), "dfs-stack");
            yield return audit.VerifyDfsStack();
        }

        [UnityTest, Timeout(600_000), Explicit("Requires an isolated backend for the complete results audit.")]
        public IEnumerator AllLessonsAuditResultPanelsAndServerReceipts()
        {
            string directory = StageAuditDirectory();
            string filter = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_FILTER");
            var ids = string.IsNullOrEmpty(filter) ? Lessons : filter.Split(',');
            using var audit = new StageAudit(directory, "all-results");
            foreach (string id in ids)
                yield return audit.Run(id, 1, "audit", audit.AuditResultPanels(id));
            var rows = File.ReadAllLines(Path.Combine(directory, "all-results.tsv")).Skip(1).Select(row => row.Split('\t')).ToArray();
            int expectedStages = ids.Sum(id => CollectionExercise.OperationFor(id).HasValue ? 1 : 3);
            Assert.That(rows.Count(row => row[2] == "win"), Is.EqualTo(expectedStages));
            Assert.That(rows.Count(row => row[2] == "timeout"), Is.EqualTo(expectedStages));
            Assert.That(rows.Count(row => row[2] == "timeout-zero"), Is.EqualTo(expectedStages));
            Assert.That(rows.Count(row => row[3] != "PASS"), Is.Zero, "See all-results.tsv for details.");
        }

        private static string StageAuditDirectory()
        {
            string directory = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_QA");
            Assert.That(directory, Is.Not.Null.And.Not.Empty, "Set ALGOVENTURE_STAGE_QA to a new audit directory.");
            return Directory.CreateDirectory(directory).FullName;
        }

        private sealed class StageAudit : IDisposable, ISceneNavigator
        {
            private readonly string _directory, _report, _api;
            private readonly bool _background;
            private readonly GameObject _canvas;
            private readonly CurriculumCatalog _catalog;
            private readonly LessonDefinition[] _catalogLessons;
            private GameObject _screen;
            private MonoBehaviour _lesson;
            private GameAccountService _account;
            private ApplicationServices _services;
            private AppScene? _destination;
            private int? _actual;
            private string _evidence;
            private bool _invalidResume;

            public StageAudit(string directory, string phase, string proxy = null)
            {
                _directory = directory;
                _report = Path.Combine(directory, phase + ".tsv");
                File.WriteAllText(_report, "Lesson\tStage\tScenario\tStatus\tActualStage\tEvidence\n");
                _api = proxy ?? Environment.GetEnvironmentVariable("ALGOVENTURE_TEST_API");
                Assert.That(Uri.TryCreate(_api, UriKind.Absolute, out var uri) && uri.IsLoopback, Is.True,
                    "The stage audit creates accounts and requires a local QA backend.");
#if UNITY_EDITOR
                _catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CurriculumCatalog>(
                    "Assets/_AlgoVenture/Features/WorldMap/Data/Curriculum_Main.asset");
#else
                _catalog = Resources.Load<CurriculumCatalog>("StageAuditCatalog");
#endif
                Assert.That(_catalog, Is.Not.Null, "The stage audit needs the project's curriculum asset.");
                if (Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_WINDOWS") == "1")
                    Assert.That(Application.platform, Is.EqualTo(RuntimePlatform.WindowsPlayer));
                _catalogLessons = _catalog.topics.SelectMany(topic => topic.lessons).Where(lesson => lesson.hasPlayableContent).ToArray();
                Assert.That(_catalogLessons.Select(lesson => lesson.id), Is.EquivalentTo(Lessons));
                _background = Application.runInBackground;
                Application.runInBackground = true;
                _canvas = new GameObject("Stage resume audit", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioListener));
                _canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            }

            public bool SignedIn => _services?.IsSignedIn == true;
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene)
            {
                _destination = scene;
                return Task.CompletedTask;
            }

            public IEnumerator Run(string id, int stage, string scenario, IEnumerator work)
            {
                _actual = null;
                _evidence = "";
                _invalidResume = false;
                Exception error = null;
                bool productCheck = scenario is "after-win" or "map-reopen" or "retry" or "app-restart";
                var steps = new Stack<IEnumerator>();
                steps.Push(work);
                while (steps.Count > 0)
                {
                    var step = steps.Peek();
                    bool more;
                    try { more = step.MoveNext(); }
                    catch (Exception failure) { error = failure; break; }
                    if (!more) steps.Pop();
                    else if (step.Current is IEnumerator nested) steps.Push(nested);
                    else yield return step.Current;
                }
                foreach (var step in steps) (step as IDisposable)?.Dispose();
                string status = error != null ? "BLOCKED" : productCheck && (_actual != stage || _invalidResume) ? "FAIL" : "PASS";
                if (error != null) _evidence += " " + error.GetBaseException().Message;
                Write(id, stage, scenario, status, _actual, _evidence);
                Close();
            }

            public IEnumerator VerifyStageLayout(string id)
            {
                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                yield return Open(id);
                PlayCollectionToWin();
                var accepted = Get<Guid>(_lesson, "_attemptId");
                _lesson.enabled = true;
                yield return Wait(() => _account.SyncStateFor(accepted) == AttemptSyncState.Confirmed, id + " completion", _account);
                yield return Wait(() => ResultOpen, id + " victory result", _account);
                _lesson.enabled = false;
                Assert.That(ResultButton("_next").gameObject.activeInHierarchy, Is.False);
                _evidence = "Single-stage map route. Completion confirmed and no next-stage button.";
                for (int stage = 2; stage <= 3; stage++)
                    foreach (string scenario in new[] { "after-win", "map-reopen", "retry", "app-restart" })
                        Write(id, stage, scenario, "N/A", null, _evidence);
            }

            private void PlayCollectionToWin()
            {
                var state = Get<CollectionExercise>(_lesson, "_state");
                for (int move = 0; !state.Finished && move < state.TotalSteps; move++)
                {
                    var operation = state.NextDemoOperation;
                    Invoke(_lesson, "Act", operation);
                    Assert.That(Get<CollectionOperation?>(_lesson, "_action"), Is.EqualTo(operation));
                    Invoke(_lesson, "Land", operation);
                }
                Assert.That(state.Finished, Is.True);
            }

            public IEnumerator SignIn(string id, string key, bool register, string profileRoot = "p")
            {
                Close();
                // GameAccountService already isolates progress by server and user ID under this root.
                string profile = Path.Combine(_directory, profileRoot);
                _account = new GameAccountService(_api, profile);
                _services = new ApplicationServices(new ProgressService(new MemoryStore()), this, _account, new Audio());
                string email = "stageresume-" + key + "@example.test";
                string password = "StageResume1!" + key;
                if (register)
                {
                    var registration = _account.RegisterAsync("Stage resume QA", email, password, CancellationToken.None);
                    yield return Wait(() => registration.IsCompleted, "Register QA account");
                    registration.GetAwaiter().GetResult();
                    SeedPrerequisites(id, registration.Result.UserId);
                }
                var login = LogIn(_services, _account, email, password);
                yield return Wait(() => login.IsCompleted, "Open QA account");
                login.GetAwaiter().GetResult();
                _services.Progress.SetSoundEnabled(false);
            }

            private void SeedPrerequisites(string id, string accountId)
            {
                var prior = _catalogLessons.TakeWhile(lesson => lesson.id != id)
                    .Where(lesson => !CollectionMixedExercise.Supports(lesson.id)).Select(lesson => lesson.id).ToArray();
                if (prior.Length == 0) return;
                Assert.That(Guid.TryParse(accountId, out _), Is.True);
                string psql = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_PSQL");
                string seed = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_SEED");
                Assert.That(File.Exists(psql) && File.Exists(seed), Is.True, "Missing stage audit seed tools.");
                string pgPort = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_PGPORT") ?? "55475";
                string pgDatabase = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_PGDATABASE") ?? "postgres";
                string pgUser = Environment.GetEnvironmentVariable("ALGOVENTURE_STAGE_PGUSER") ?? "postgres";
                using var process = Process.Start(new ProcessStartInfo(psql,
                    $"-X -q -h 127.0.0.1 -p {pgPort} -U {pgUser} -d {pgDatabase} -v ON_ERROR_STOP=1 " +
                    $"-v qa_user={accountId} -v qa_target={id} -v qa_prerequisites={string.Join(",", prior)} -f \"{seed}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
                Assert.That(process.WaitForExit(5000) && process.ExitCode == 0, Is.True, "Could not seed QA prerequisites.");
            }

            public IEnumerator AfterWin(string id, int stage)
            {
                yield return Reach(id, stage - 1);
                yield return WinStage(id, stage - 1);
                string before = CheckpointFlags(id, stage - 1);
                _evidence = "Victory displayed before advancing. " + ProgressEvidence(before);
                LessonConfirmationSceneTests.Confirm(ResultButton("_map"));
                Assert.That(_destination, Is.EqualTo(AppScene.WorldMap));
                yield return Open(id);
                Observe(id, stage, before);
            }

            public IEnumerator MapReopen(string id, int stage)
            {
                yield return Reach(id, stage);
                yield return PlayPartial(id);
                string before = CheckpointFlags(id, stage - 1);
                LessonConfirmationSceneTests.Confirm(BackButton());
                Assert.That(_destination, Is.EqualTo(AppScene.WorldMap));
                yield return Open(id);
                Observe(id, stage, before);
            }

            public IEnumerator Retry(string id, int stage)
            {
                yield return Reach(id, stage);
                var originalAttempt = _account.CanResumeMapCourse(id) ? CurrentAttempt(id) : Guid.Empty;
                string before = CheckpointFlags(id, stage - 1);
                Set(_lesson, "_elapsed", 1_000_000f);
                Invoke(_lesson, "Update");
                yield return Wait(() => ResultOpen, id + " timeout result", _account);
                string title = Get<TMP_Text>(Result, "_title").text;
                Assert.That(title, Does.StartWith("Hết"), "Expected the timeout result, got " + title);
                yield return Wait(() => ResultButton("_retry").interactable, id + " retry button", _account);
                _evidence = title;
                LessonConfirmationSceneTests.Confirm(ResultButton("_retry"));
                yield return LessonReady(id);
                Assert.That(ResultOpen, Is.False, "Retry left the result open.");
                if (originalAttempt != Guid.Empty)
                    Assert.That(CurrentAttempt(id), Is.Not.EqualTo(originalAttempt), "Retry needs a freshly issued stage.");
                Observe(id, stage, before);
            }

            public IEnumerator PrepareRestart(string id, int stage, string tickets, string key)
            {
                yield return Reach(id, stage);
                yield return PlayPartial(id);
                string before = CheckpointFlags(id, stage - 1);
                _evidence = ProgressEvidence(before);
                // Run the same quit callbacks for each independent profile before the second process opens it.
                _lesson.gameObject.SendMessage("OnApplicationQuit", SendMessageOptions.DontRequireReceiver);
                File.AppendAllText(tickets, $"{id}\t{stage}\t{key}\t{before}\n");
            }

            public IEnumerator Restart(string id, string key, int stage, string before)
            {
                yield return SignIn(id, key, register: false);
                yield return Open(id);
                Observe(id, stage, before);
            }

            public IEnumerator FinishAfterRestart(string id, string key, int stage)
            {
                yield return SignIn(id, key, register: false);
                yield return Open(id);
                Assert.That(Stage, Is.EqualTo(stage), id + " reopened at the wrong stage.");
                bool singleStage = CollectionExercise.OperationFor(id).HasValue;
                if (!singleStage && stage == 2)
                {
                    yield return WinStage(id, 2);
                    yield return AdvanceAfterWin(id, 2);
                }
                Guid attempt = CurrentAttempt(id);
                Assert.That(attempt, Is.Not.EqualTo(Guid.Empty), id);
                if (singleStage)
                {
                    Solve(_lesson, id);
                    Invoke(_lesson, "SaveWin");
                }
                else yield return WinStage(id, 3);
                var flush = _account.SyncAsync();
                yield return Wait(() => flush.IsCompleted, id + " upload", _account);
                flush.GetAwaiter().GetResult();
                Assert.That(_account.SyncStateFor(attempt), Is.EqualTo(AttemptSyncState.Confirmed), _account.SyncStatus);
                Assert.That(_services.Progress.IsCompleted(id), Is.True, id + " completion");
                var score = _account.ResultFor(attempt)?.AttemptScore;
                Assert.That(score, Is.Not.Null, id + " official score");
                Assert.That(score.Stars, Is.InRange(1, 3), id);
                _evidence = $"Backend confirmed attempt {attempt:D}; score={score.TimeScore}; stars={score.Stars}.";
            }

            public IEnumerator CheckPendingWin(string proxy, string id)
            {
                string original = Guid.NewGuid().ToString("N");
                yield return SignIn(id, original, register: true);
                yield return Open(id);
                Assert.That(Stage, Is.EqualTo(1), id);
                yield return SetFixtureNetworkMode(proxy, "completion-unavailable");
                yield return WinStage(id, 1);
                var attempt = CurrentAttempt(id);
                var resolve = _account.ResolvePendingMapWinsAsync(id, CancellationToken.None);
                yield return Wait(() => resolve.IsCompleted, id + " recoverable outage");
                Assert.Throws<GameServiceException>(() => resolve.GetAwaiter().GetResult());
                Assert.That(_account.HasPendingMapWin(id), Is.True, "Keep evidence on disk after the outage.");
                Assert.That(_account.SyncStateFor(attempt), Is.EqualTo(AttemptSyncState.RetryRequired));
                Assert.That(CheckpointFlags(id, 1), Is.EqualTo("0"));
                var logout = _services.SignOutAsync();
                yield return Wait(() => logout.IsCompleted, "Original sign out");
                logout.GetAwaiter().GetResult();

                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                Assert.That(_account.HasPendingMapWin(id), Is.False, "Another learner cannot see the pending win.");
                yield return Open(id);
                Assert.That(Stage, Is.EqualTo(1), id);

                yield return SetFixtureNetworkMode(proxy, "online");
                yield return SignIn(id, original, register: false);
                yield return Open(id);
                Assert.That(Stage, Is.EqualTo(2), id);
                Assert.That(CheckpointFlags(id, 1), Is.EqualTo("1"));
                Assert.That(_account.HasPendingMapWin(id), Is.False);
            }

            public IEnumerator CheckProgressOnSecondDevice(string id)
            {
                string key = Guid.NewGuid().ToString("N");
                yield return SignIn(id, key, register: true);
                yield return Reach(id, 2);
                yield return SignIn(id, key, register: false, profileRoot: "d");
                yield return Open(id);
                Assert.That(Stage, Is.EqualTo(2), id);
                Assert.That(CheckpointFlags(id, 1), Is.EqualTo("1"));
                Assert.That(_services.Progress.IsCompleted(id), Is.False);
            }

            public IEnumerator VerifyMatrixReveal(string id)
            {
                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                yield return Open(id);
                for (int stage = 1; stage <= 3; stage++)
                {
                    Assert.That(Stage, Is.EqualTo(stage), id);
                    var model = Get<MatrixExercise>(_lesson, "_round");
                    var view = Get<object>(_lesson, "_view");
                    var cells = Get<Button[]>(view, "_cells");
                    Assert.That(model.CompletedActions, Is.Zero);
                    AssertMatrixReveal();

                    // The last cell is selectable but not a legal first step in any of these lessons.
                    Assert.That(model.Goal, Is.Not.EqualTo(model.ExpectedCell));
                    Click(cells[model.Goal]);
                    Assert.That(model.CompletedActions, Is.Zero);
                    Assert.That(model.Mistakes, Is.EqualTo(1));
                    AssertMatrixReveal();

                    Guid attempt = CurrentAttempt(id);
                    for (int move = 0; !model.PhaseComplete; move++)
                    {
                        Assert.That(move, Is.LessThan(200), id);
                        PlayMatrixMove(_lesson, model);
                        AssertMatrixReveal();
                    }
                    yield return Wait(() => ResultOpen && _account.SyncStateFor(attempt) == AttemptSyncState.Confirmed,
                        id + " stage " + stage + " receipt", _account);
                    var score = _account.ResultFor(attempt)?.AttemptScore;
                    Assert.That(score?.TimeScore, Is.Not.Null, id);
                    Assert.That(score.Stars, Is.InRange(1, 3), id);
                    Assert.That(_services.Progress.IsCompleted(id), Is.EqualTo(stage == 3));
                    Write(id, stage, "reveal-and-confirm", "PASS", Stage,
                        $"Backend confirmed {attempt:D}, score={score.TimeScore}, stars={score.Stars}.");
                    if (stage < 3) yield return AdvanceAfterWin(id, stage);
                }
            }

            public IEnumerator VerifyStageResultTiming(string id)
            {
                const float activeSeconds = .25f;
                bool linked = id == "linked-list";
                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                yield return Open(id);
                for (int stage = 1; stage <= 3; stage++)
                {
                    Assert.That(Stage, Is.EqualTo(stage), id);
                    float limit = Get<float>(_lesson, "_timeLimit");
                    if (!linked && stage == 3)
                    {
                        MakeMatrixMistake();
                        Set(_lesson, "_elapsed", limit);
                        Invoke(_lesson, "Tick", 0f);
                        Assert.That(Get<TMP_Text>(Result, "_title").text, Is.EqualTo("Hết giờ!"));
                        AssertResultTiming((int)limit);
                        Assert.That(ResultStatistic("Bước đúng / sai"), Is.EqualTo("0 / 1"), id);
                        Write(id, stage, "timeout-timing", "PASS", Stage, "Only the current stage's mistake is displayed.");
                        LessonConfirmationSceneTests.Confirm(ResultButton("_retry"));
                        yield return LessonReady(id);
                        Assert.That(Stage, Is.EqualTo(stage), id);
                    }

                    int errors = linked ? stage - 1 : stage == 3 ? 0 : stage;
                    if (linked && errors > 0)
                    {
                        var tail = ((IEnumerable)Get<object>(_lesson, "_targets")).Cast<object>()
                            .First(target => Get<LinkedConcept>(target, "Concept") == LinkedConcept.Tail);
                        for (int i = 0; i < errors; i++) Invoke(_lesson, "Place", LinkedConcept.Head, tail);
                        Assert.That(Get<LinkedConstruction>(_lesson, "_round").Mistakes, Is.EqualTo(errors));
                    }
                    if (!linked)
                    {
                        for (int i = 0; i < errors; i++) MakeMatrixMistake();
                        Assert.That(Get<MatrixExercise>(_lesson, "_round").Mistakes, Is.EqualTo(errors));
                    }

                    Set(_lesson, "_elapsed", activeSeconds);
                    Guid attempt = CurrentAttempt(id);
                    yield return WinStage(id, stage);
                    yield return Wait(() => _account.SyncStateFor(attempt) == AttemptSyncState.Confirmed,
                        id + " stage " + stage + " receipt", _account);
                    int penaltyPercent = errors == 0 ? 0 : errors == 1 ? 5 : 15;
                    int seconds = (int)(activeSeconds + limit * penaltyPercent / 100);
                    AssertResultTiming(seconds);
                    if (linked) Assert.That(ResultStatistic("Lỗi cần sửa"), Is.EqualTo(errors.ToString()), id);
                    else
                    {
                        int correct = Get<MatrixExercise>(_lesson, "_round").CompletedActions;
                        Assert.That(ResultStatistic("Bước đúng / sai"), Is.EqualTo($"{correct} / {errors}"), id);
                        Assert.That(ResultStatistic("Bước đã thực hiện"), Is.EqualTo((correct + errors).ToString()), id);
                    }
                    Write(id, stage, "win-timing", "PASS", Stage, $"{seconds}s, {errors} mistakes, backend confirmed {attempt:D}.");
                    if (stage < 3) yield return AdvanceAfterWin(id, stage);
                }
            }

            private void MakeMatrixMistake()
            {
                var model = Get<MatrixExercise>(_lesson, "_round");
                int mistakes = model.Mistakes;
                int wrong = Enumerable.Range(0, model.CellCount).First(cell => cell != model.ExpectedCell && !model.IsWall(cell));
                if (model.Phase == MatrixPhase.Place) Invoke(_lesson, "SelectCard", model.ExpectedCard);
                Invoke(_lesson, "SelectCell", wrong);
                Assert.That(model.Mistakes, Is.EqualTo(mistakes + 1));
                float elapsed = Get<float>(_lesson, "_elapsed");
                Invoke(_lesson, "Tick", 1f);
                Set(_lesson, "_elapsed", elapsed);
            }

            private void AssertResultTiming(int seconds) => Assert.That(Get<TMP_Text>(Result, "_time").text,
                Is.EqualTo($"Thời gian: {seconds / 60:00}:{seconds % 60:00}"));

            private string ResultStatistic(string label) => Get<List<(TextMeshProUGUI Label, TextMeshProUGUI Value)>>(Result, "_rows")
                .Single(row => row.Label.text == label).Value.text;

            public IEnumerator AuditResultPanels(string id)
            {
                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                yield return Open(id);
                bool single = CollectionExercise.OperationFor(id).HasValue;
                int lastStage = single ? 1 : 3;
                for (int stage = 1; stage <= lastStage; stage++)
                {
                    Assert.That(Stage, Is.EqualTo(stage), id);
                    int limit = Convert.ToInt32(_lesson.GetType().GetProperty("TimeLimit", Fields)?.GetValue(_lesson) ??
                        _lesson.GetType().GetField("_timeLimit", Fields)?.GetValue(_lesson) ?? Get<int>(_lesson, "_limit"));
                    yield return AuditTimeout(id, stage, limit, mistakes: 2);
                    yield return AuditTimeout(id, stage, limit, mistakes: 0);
                    int mistakes = single || stage == 3 ? 0 : stage;
                    int errorsAfterRetry = AuditMistakes(mistakes);
                    Set(_lesson, "_elapsed", .25f);
                    Invoke(_lesson, "Update");
                    Guid won = CurrentAttempt(id);
                    if (single)
                    {
                        PlayCollectionToWin();
                        _lesson.enabled = true;
                        yield return Wait(() => ResultOpen, id + " victory", _account);
                        _lesson.enabled = false;
                    }
                    else yield return WinStage(id, stage, testInsertionRecovery: false);
                    int penaltyPercent = mistakes == 0 ? 0 : mistakes == 1 ? 5 : 15;
                    int expectedUsed = (int)(Get<float>(_lesson, "_elapsed") + limit * penaltyPercent / 100f);
                    var winIssues = ResultIssues(limit, expectedUsed, mistakes);
                    if (errorsAfterRetry != 0) winIssues.Add($"Retry opened with {errorsAfterRetry} carried-over errors.");
                    yield return CheckSavedLog(won, "completed", winIssues);
                    CheckResultMistakes(mistakes, winIssues);
                    if (stage == lastStage && (_account.SyncStateFor(won) != AttemptSyncState.Confirmed || !_services.Progress.IsCompleted(id)))
                        winIssues.Add("Backend did not confirm the finished lesson.");
                    WriteResultAudit(id, stage, "win", winIssues);
                    if (stage < lastStage) yield return AdvanceAfterWin(id, stage);
                }
            }

            private IEnumerator AuditTimeout(string id, int stage, int limit, int mistakes)
            {
                int errorsAtStart = AuditMistakes(mistakes);
                Set(_lesson, "_elapsed", limit * (mistakes == 0 ? 1f : .85f) + .25f);
                Guid attempt = CurrentAttempt(id);
                Invoke(_lesson, "Update");
                yield return Wait(() => ResultOpen, id + " timeout", _account);
                var issues = ResultIssues(limit, limit, mistakes);
                if (errorsAtStart != 0) issues.Add($"Stage opened with {errorsAtStart} carried-over errors.");
                if (!Get<TMP_Text>(Result, "_title").text.StartsWith("Hết", StringComparison.Ordinal))
                    issues.Add("Expected a timeout title.");
                yield return CheckSavedLog(attempt, "timed_out", issues);
                WriteResultAudit(id, stage, mistakes == 0 ? "timeout-zero" : "timeout", issues);
                yield return Wait(() => ResultButton("_retry").interactable, id + " retry after timeout", _account);
                LessonConfirmationSceneTests.Confirm(ResultButton("_retry"));
                yield return LessonReady(id);
                Assert.That(Stage, Is.EqualTo(stage), id);
            }

            // Exercise the view with controlled local counters. The server receives the real actions from the solver.
            private int AuditMistakes(int mistakes)
            {
                var field = _lesson.GetType().GetField("_mistakes", Fields);
                if (field != null)
                {
                    int original = (int)field.GetValue(_lesson);
                    field.SetValue(_lesson, mistakes);
                    return original;
                }
                foreach (string name in new[] { "_round", "_model", "_state", "_board" })
                {
                    var state = _lesson.GetType().GetField(name, Fields)?.GetValue(_lesson);
                    if (state is BubbleSort bubble)
                    {
                        // Bubble checks the recorded mistakes before accepting a timeout reached through penalties.
                        int originalMistakes = bubble.Mistakes;
                        int target = Enumerable.Range(0, bubble.SettledFrom).First(cell => cell != bubble.Pair && cell != bubble.Pair + 1);
                        var attempt = Get<BubbleAttempt>(_lesson, "_attempt");
                        for (int i = originalMistakes; i < mistakes; i++)
                            Assert.That(attempt.Move(bubble, bubble.Items[bubble.Pair].Id, target, "mouse", 0),
                                Is.EqualTo(BubbleMoveResult.Incorrect));
                        return originalMistakes;
                    }
                    var counter = state?.GetType().GetProperty("Mistakes", Fields);
                    if (counter == null) continue;
                    int original = (int)counter.GetValue(state);
                    counter.SetValue(state, mistakes);
                    return original;
                }
                throw new InvalidOperationException("No mistake counter found for " + _lesson.GetType().Name);
            }

            private List<string> ResultIssues(int limit, int expectedUsed, int expectedMistakes)
            {
                var issues = new List<string>();
                string used = Get<TMP_Text>(Result, "_time").text;
                var clock = _screen.GetComponentsInChildren<TMP_Text>(true)
                    .Select(label => Regex.Match(label.text ?? "", @"Còn lại\s*<b>(\d+):(\d+)</b>"))
                    .FirstOrDefault(match => match.Success);
                int remaining = clock == null ? -1 : int.Parse(clock.Groups[1].Value) * 60 + int.Parse(clock.Groups[2].Value);
                if (used != $"Thời gian: {expectedUsed / 60:00}:{expectedUsed % 60:00}")
                    issues.Add($"{used}, expected {expectedUsed}s used.");
                if (remaining != limit - expectedUsed)
                    issues.Add($"Clock {remaining}s, expected {limit - expectedUsed}s remaining.");
                int errorsShown = CheckResultMistakes(expectedMistakes, issues);
                _evidence = $"{used}; {remaining}s on clock; error rows={errorsShown}; expected local errors={expectedMistakes}.";
                return issues;
            }

            private int CheckResultMistakes(int expectedMistakes, List<string> issues)
            {
                int errorsShown = 0;
                var rows = Get<List<(TextMeshProUGUI Label, TextMeshProUGUI Value)>>(Result, "_rows");
                foreach (var row in rows.Take(Get<int>(Result, "_rowCount")))
                {
                    if (!Regex.IsMatch(row.Label.text, "lỗi|sai|lần thử lại", RegexOptions.IgnoreCase)) continue;
                    errorsShown++;
                    string value = row.Value.text.Split('/').Last().Trim();
                    if (value != expectedMistakes.ToString())
                        issues.Add($"{row.Label.text} = {row.Value.text}, expected {expectedMistakes} errors.");
                }
                if (errorsShown != 1) issues.Add($"Expected one error row, found {errorsShown}.");
                return errorsShown;
            }

            private IEnumerator CheckSavedLog(Guid attempt, string status, List<string> issues)
            {
                var flush = _account.SyncAsync();
                yield return Wait(() => flush.IsCompleted, "Upload audited result", _account);
                flush.GetAwaiter().GetResult();
                using var request = UnityWebRequest.Get(_api + "/api/game/me/learning-attempts/" + attempt.ToString("D"));
                request.SetRequestHeader("Authorization", "Bearer " + Get<AuthSession>(_account, "_session").AccessToken);
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                    issues.Add($"Backend log check returned HTTP {request.responseCode}.");
                else
                {
                    string actual = (string)JObject.Parse(request.downloadHandler.text)["status"];
                    if (!string.Equals(actual, status, StringComparison.OrdinalIgnoreCase))
                        issues.Add($"Backend log status {actual}, expected {status}.");
                    else _evidence += $" Backend saved {status} ({attempt:D}).";
                }
            }

            private void WriteResultAudit(string id, int stage, string scenario, List<string> issues) =>
                Write(id, stage, scenario, issues.Count == 0 ? "PASS" : "FAIL", Stage,
                    _evidence + " " + string.Join(" ", issues));

            public IEnumerator VerifyDfsStack()
            {
                const string id = "dfs";
                yield return SignIn(id, Guid.NewGuid().ToString("N"), register: true);
                yield return Open(id);
                for (int stage = 1; stage <= 3; stage++)
                {
                    Assert.That(Stage, Is.EqualTo(stage));
                    var traversal = Get<GraphTraversalExercise>(_lesson, "_traversal");
                    var content = (RectTransform)_lesson.transform;
                    DemoComplexitySceneTests.AssertVerticalTraversal(content, $"DFS stage {stage}", showsPending: true);
                    Guid attempt = CurrentAttempt(id);
                    if (stage == 2)
                    {
                        Click(content.GetComponentsInChildren<Button>().Single(button => button.name == "Vertex A"));
                        FinishTraversalAnimation(_lesson);
                        Set(_lesson, "_elapsed", 1_000_000f);
                        Invoke(_lesson, "Update");
                        yield return Wait(() => ResultOpen, id + " timeout result", _account);
                        Assert.That(Get<TMP_Text>(Result, "_title").text, Does.StartWith("Hết"));
                        var timeoutIssues = new List<string>();
                        _evidence = "The attempt timed out after visiting A.";
                        yield return CheckSavedLog(attempt, "timed_out", timeoutIssues);
                        Assert.That(timeoutIssues, Is.Empty);
                        Write(id, stage, "timeout", "PASS", Stage, _evidence);
                        yield return Wait(() => ResultButton("_retry").interactable, id + " retry", _account);
                        LessonConfirmationSceneTests.Confirm(ResultButton("_retry"));
                        yield return LessonReady(id);
                        Assert.That(Stage, Is.EqualTo(stage));
                        var retryAttempt = CurrentAttempt(id);
                        Assert.That(retryAttempt, Is.Not.EqualTo(attempt));
                        traversal = Get<GraphTraversalExercise>(_lesson, "_traversal");
                        Assert.That(traversal.Visited, Is.Empty);
                        Assert.That(traversal.Waiting, Is.Empty);
                        attempt = retryAttempt;
                        Write(id, stage, "retry", "PASS", Stage, $"A new attempt was issued with empty Stack and Visited ({attempt:D}).");
                        char wrong = traversal.Board.Vertices.First(vertex => vertex.Id != 'A').Id;
                        Click(content.GetComponentsInChildren<Button>().Single(button => button.name == "Vertex " + wrong));
                        Assert.That(traversal.Visited, Is.Empty);
                        Assert.That(traversal.Waiting, Is.Empty);
                        Assert.That(Get<int>(_lesson, "_mistakes"), Is.EqualTo(1));
                        FinishTraversalAnimation(_lesson);
                    }
                    if (stage == 3)
                    {
                        Click(content.GetComponentsInChildren<Button>().Single(button => button.name == "Vertex A"));
                        FinishTraversalAnimation(_lesson);
                        char next = traversal.UnvisitedNeighbors.First(vertex => traversal.Board.From(vertex)
                            .Any(edge => edge.Other(vertex) != 'A'));
                        Click(content.GetComponentsInChildren<Button>().Single(button => button.name == "Vertex " + next));
                        FinishTraversalAnimation(_lesson);
                        var before = traversal.Visited.ToArray();
                        Click(content.GetComponentsInChildren<Button>().Single(button => button.name == "DFS path action"));
                        Assert.That(traversal.Visited, Is.EqualTo(before));
                        Assert.That(traversal.Current, Is.EqualTo(next));
                        Assert.That(Get<int>(_lesson, "_mistakes"), Is.EqualTo(1));
                        FinishTraversalAnimation(_lesson);
                    }
                    PlayStackDfs(_lesson);
                    AssertDfsResult(traversal);
                    FinishTraversalAnimation(_lesson);
                    yield return Wait(() => ResultOpen, id + " result", _account);
                    var rails = content.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == "Traversal rails");
                    Assert.That(rails.Find("Memory label").GetComponent<TMP_Text>().text, Is.EqualTo("Stack"));
                    Assert.That(rails.Find("Output label").GetComponent<TMP_Text>().text, Is.EqualTo("Visited"));
                    Assert.That(content.GetComponentsInChildren<Button>(true).Any(button => button.name == "DFS path action" && button.gameObject.activeSelf), Is.False);
                    Assert.That(rails.GetComponentsInChildren<RectTransform>().Count(rect => rect.name.StartsWith("Visited ", StringComparison.Ordinal)),
                        Is.EqualTo(traversal.Visited.Count));
                    var issues = new List<string>();
                    _evidence = "Graph vertices extend the active path. The backtrack button pops an exhausted vertex.";
                    yield return CheckSavedLog(attempt, "completed", issues);
                    Assert.That(issues, Is.Empty);
                    yield return CheckDfsActionLog(attempt, traversal, stage != 1);
                    if (stage == 3)
                        Assert.That(_account.SyncStateFor(attempt), Is.EqualTo(AttemptSyncState.Confirmed));
                    Write(id, stage, "stack-and-visited", "PASS", Stage, _evidence);
                    if (stage < 3) yield return AdvanceAfterWin(id, stage);
                }
            }

            private void AssertDfsResult(GraphTraversalExercise traversal)
            {
                var visits = traversal.Visited.ToArray();
                var expected = new List<GameplayAction>();
                var seen = new HashSet<char>();
                void Walk(char vertex)
                {
                    seen.Add(vertex);
                    expected.Add(new GameplayAction { Action = "visit", Index = vertex - 'A' });
                    foreach (char next in visits)
                        if (!seen.Contains(next) && traversal.Board.From(vertex).Any(edge => edge.Other(vertex) == next))
                            Walk(next);
                    if (seen.Count < visits.Length)
                        expected.Add(new GameplayAction { Action = "backtrack", Index = vertex - 'A' });
                }

                Assert.That(visits, Is.EquivalentTo(traversal.Board.Vertices.Select(vertex => vertex.Id)));
                Walk('A');
                Assert.That(traversal.CopyActions().Select(action => (action.Action, action.Index)),
                    Is.EqualTo(expected.Select(action => (action.Action, action.Index))));
            }

            private IEnumerator CheckDfsActionLog(Guid attempt, GraphTraversalExercise traversal, bool expectedRejected)
            {
                using var request = UnityWebRequest.Get(_api + "/api/game/me/learning-attempts/" + attempt.ToString("D"));
                request.SetRequestHeader("Authorization", "Bearer " + Get<AuthSession>(_account, "_session").AccessToken);
                yield return request.SendWebRequest();
                Assert.That(request.result, Is.EqualTo(UnityWebRequest.Result.Success));
                var actions = JObject.Parse(request.downloadHandler.text)["events"].Select(entry => entry["event"])
                    .Where(entry => (string)entry["kind"] == "action").ToArray();
                var accepted = actions.Where(entry => (string)entry["clientOutcome"] == "accepted");
                Assert.That(accepted.Select(entry => ((string)entry["action"], (int?)entry["index"])),
                    Is.EqualTo(traversal.CopyActions().Select(action => (action.Action, (int?)action.Index))));
                Assert.That(actions.Count(entry => (string)entry["clientOutcome"] == "rejected"), Is.EqualTo(expectedRejected ? 1 : 0));
                _evidence += $" Log: {actions.Length} actions; Visited: {string.Join(" → ", traversal.Visited)}.";
            }

            private void AssertMatrixReveal()
            {
                var model = Get<MatrixExercise>(_lesson, "_round");
                var view = Get<object>(_lesson, "_view");
                var cells = Get<Button[]>(view, "_cells");
                for (int i = 0; i < model.CellCount; i++)
                {
                    bool revealed = model.IsDone(i) || (model.IsWalk && i == model.Start);
                    string label = model.IsWall(i) ? "×" : !revealed ? "?" :
                        model.IsWalk ? ((char)('A' + i)).ToString() : model.ValueAt(i).ToString();
                    Assert.That(cells[i].GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(label), $"{model.Id}, cell {i}");
                }
                Assert.That(Get<Image>(view, "_goalIcon").gameObject.activeSelf,
                    Is.EqualTo(model.IsWalk && model.IsDone(model.Goal)), model.Id + " goal marker");

                if (model.Algorithm != MatrixAlgorithm.DepthFirst) return;
                var stack = Get<Button[]>(view, "_frontier");
                for (int slot = 0; slot < model.Frontier.Count; slot++)
                {
                    int cell = model.Frontier[model.Frontier.Count - 1 - slot];
                    string label = model.IsDone(cell) || cell == model.Start ? ((char)('A' + cell)).ToString() : "?";
                    if (stack[slot].gameObject.activeSelf)
                        Assert.That(stack[slot].GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo(label));
                }
            }

            private Guid CurrentAttempt(string lessonId)
            {
                if (lessonId == "bubble") return Guid.Parse(Get<BubbleAttempt>(_lesson, "_attempt").ClientAttemptId);
                return _lesson.GetType().GetField("_attemptId", Fields)?.GetValue(_lesson) is Guid id
                    ? id : Get<Guid>(_lesson, "_attempt");
            }

            private IEnumerator Open(string id)
            {
                Close();
                _destination = null;
                var definition = _catalogLessons.Single(lesson => lesson.id == id);
                var mapObject = new GameObject("World map route", typeof(RectTransform), typeof(WorldMapFlow));
                mapObject.transform.SetParent(_canvas.transform, false);
                var map = mapObject.GetComponent<WorldMapFlow>();
                Set(map, "catalog", _catalog);
                Set(map, "_services", _services);
                try
                {
                    var open = (Task)typeof(WorldMapFlow).GetMethod("OpenLesson", Fields).Invoke(map,
                        new object[] { definition, LearningMode.Challenge, null, false, null, null });
                    yield return Wait(() => open.IsCompleted, id + " map route", _account);
                    open.GetAwaiter().GetResult();
                    Assert.That(_destination, Is.EqualTo(AppScene.Learning), id + " was not opened by the map.");
                    _destination = null;
                }
                finally
                {
                    Set(map, "_services", null);
                    Object.DestroyImmediate(mapObject);
                }
                _screen = new GameObject("Learning scene", typeof(RectTransform), typeof(LearningSceneEntry));
                var rect = (RectTransform)_screen.transform;
                rect.SetParent(_canvas.transform, false);
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var entry = _screen.GetComponent<LearningSceneEntry>();
                Set(entry, "bubbleHeading", TMP_Settings.defaultFontAsset);
                Set(entry, "bubbleBody", TMP_Settings.defaultFontAsset);
                entry.Initialize(_services);
                var content = Get<RectTransform>(entry, "_lessonContent");
                Assert.That(content, Is.Not.Null, id + " did not open through LearningSceneEntry.");
                _lesson = content.GetChild(0).GetComponents<MonoBehaviour>()
                    .Single(component => component.GetType().Name.EndsWith("Lesson", StringComparison.Ordinal));
                yield return LessonReady(id);
            }

            private IEnumerator LessonReady(string id)
            {
                yield return Ready(_lesson, id);
                _lesson.enabled = false;
                var focus = _lesson.GetType().GetMethod("OnApplicationFocus", Fields);
                focus?.Invoke(_lesson, new object[] { true });
                SetIfPresent("_background", false);
                SetIfPresent("_appPaused", false);
                SetIfPresent("_applicationPaused", false);
                if (id is "linear" or "binary") Set(_lesson, "_intro", 100f);
                if (id == "linked-search") Set(_lesson, "_introTime", 100f);
            }

            private void SetIfPresent(string name, object value) => _lesson.GetType().GetField(name, Fields)?.SetValue(_lesson, value);

            private IEnumerator Reach(string id, int target)
            {
                yield return Open(id);
                while (Stage < target)
                {
                    int current = Stage;
                    yield return WinStage(id, current);
                    yield return AdvanceAfterWin(id, current);
                }
                Assert.That(Stage, Is.EqualTo(target), id + " could not enter the target stage.");
            }

            private IEnumerator AdvanceAfterWin(string id, int stage)
            {
                if (id == "bubble")
                {
                    yield return Wait(() => _services.Progress.NextBubbleLevel >= stage, id + " saved difficulty", _account);
                    yield return Open(id);
                }
                else
                {
                    var next = ResultButton("_next");
                    yield return Wait(() => next.gameObject.activeInHierarchy && next.interactable, id + " next stage", _account);
                    Click(next);
                    yield return LessonReady(id);
                }
                Assert.That(Stage, Is.EqualTo(stage + 1), id + " did not advance.");
            }

            private IEnumerator WinStage(string id, int stage, bool testInsertionRecovery = true)
            {
                bool linked = id.StartsWith("linked-", StringComparison.Ordinal);
                if (linked)
                {
                    SolveLinked(_lesson, id);
                    Invoke(_lesson, "ShowWin");
                }
                else if (TreeLessonRound.TryGetLesson(id, out _))
                {
                    var state = Get<TreeLessonRound>(_lesson, "_state");
                    for (int moves = 0; !state.Finished; moves++)
                    {
                        Assert.That(moves, Is.LessThan(120), id);
                        PlayTreeMove(id, state);
                    }
                    Invoke(_lesson, "ShowResult");
                }
                else if (MatrixExercise.TryGetAlgorithm(id, out _))
                {
                    var state = Get<MatrixExercise>(_lesson, "_round");
                    for (int moves = 0; !state.PhaseComplete; moves++)
                    {
                        Assert.That(moves, Is.LessThan(200), id);
                        PlayMatrixMove(_lesson, state);
                    }
                }
                else if (CollectionMixedExercise.Supports(id))
                {
                    SolveMixed(_lesson);
                    Invoke(_lesson, "AnimateChallengeFeedback", 4f);
                    Invoke(_lesson, "AnimateChallengeFeedback", 4f);
                }
                else
                {
                    bool graph = GraphLessonData.TryGetLesson(id, out _);
                    if (stage > 1 && id == "bfs") PlayManualBfs(_lesson);
                    else if (id == "dfs") PlayStackDfs(_lesson);
                    else Solve(_lesson, id, testInsertionRecovery);
                    if (graph)
                    {
                        if (!Get<bool>(_lesson, "_won")) Invoke(_lesson, "StartWin");
                        FinishTraversalAnimation(_lesson);
                    }
                    else
                    {
                        Invoke(_lesson, id == "bubble" ? "Finish" : id == "selection" ? "Win" : "SaveWin");
                        Invoke(_lesson, "ShowResult");
                    }
                }
                yield return Wait(() => ResultOpen, id + " victory result", _account);
            }

            private void PlayTreeMove(string id, TreeLessonRound state)
            {
                var move = state.Expected;
                if (id == "bst-delete") PlayBstDeletionMove(_lesson, Get<object>(_lesson, "_view"), state, move);
                else Invoke(_lesson, "Attempt", move, null);
                if (Get<TreeMove?>(_lesson, "_move").HasValue) Invoke(_lesson, "Land");
            }

            private IEnumerator PlayPartial(string id)
            {
                if (TreeLessonRound.TryGetLesson(id, out _))
                    PlayTreeMove(id, Get<TreeLessonRound>(_lesson, "_state"));
                else if (_lesson is MatrixLesson)
                    PlayMatrixMove(_lesson, Get<MatrixExercise>(_lesson, "_round"));
                else if (CollectionExercise.OperationFor(id).HasValue)
                {
                    var state = Get<CollectionExercise>(_lesson, "_state");
                    // A peek challenge is won with its first valid action.
                    if (state.TotalSteps > 1) Invoke(_lesson, "Act", state.NextDemoOperation);
                }
                else switch (id)
                {
                    case "bubble":
                        var bubble = Get<BubbleSort>(_lesson, "_model");
                        var preview = BubbleSort.Challenge(bubble.Items.Select(item => item.Value).ToArray(), bubble.Order);
                        preview.Move(preview.Items[preview.Pair].Id, preview.Pair + 1);
                        if (!preview.Finished)
                            Invoke(_lesson, "Move", bubble.Items[bubble.Pair].Id, bubble.Pair + 1, "mouse");
                        Assert.That(bubble.Finished, Is.False, "Bubble was completed before interruption.");
                        break;
                    case "selection":
                        var selection = Get<SelectionSort>(_lesson, "_model");
                        int best = selection.Items.OrderBy(item => selection.Order == SortDirection.Descending ? -item.Value : item.Value).First().Id;
                        Invoke(_lesson, "Attempt", best, 0, false);
                        break;
                    case "insertion":
                        Invoke(_lesson, "Act", Get<InsertionSort>(_lesson, "_state").NextItem.Id, null);
                        break;
                    case "merge":
                        var merge = Get<MergeSort>(_lesson, "_model");
                        Invoke(_lesson, "Split", merge.Root.Id);
                        break;
                    case "quick":
                        var quick = Get<QuickSort>(_lesson, "_model");
                        Invoke(_lesson, "Place", quick.Order[quick.Start + quick.Count - 1], QuickLane.Equal);
                        break;
                    case "linear":
                    case "binary":
                        var search = Get<SearchRound>(_lesson, "_round");
                        Invoke(_lesson, "TapCard", id == "linear" ? 0 : (search.Low + search.High) / 2);
                        break;
                    case "linked-list":
                        bool explore = Get<LinkedConstruction>(_lesson, "_round").Explore;
                        var target = ((IEnumerable)Get<object>(_lesson, "_targets")).Cast<object>().First(item =>
                            Get<Button>(item, "Button").gameObject.activeInHierarchy &&
                            (explore || Get<LinkedConcept>(item, "Concept") == LinkedConcept.Head));
                        if (explore) Invoke(_lesson, "TapTarget", target);
                        else Invoke(_lesson, "Place", LinkedConcept.Head, target);
                        break;
                    case "linked-traversal":
                    case "linked-search":
                        Invoke(_lesson, "Visit", 0);
                        break;
                    case "linked-insertion":
                        Invoke(_lesson, "Place", Get<LinkedInsertion>(_lesson, "_round").Supply[0], 1, Vector2.zero);
                        break;
                    case "linked-deletion":
                        var deletion = Get<LinkedInsertion>(_lesson, "_round");
                        Invoke(_lesson, "Connect", 0, deletion.Destination(deletion.RemovalTargets.First()));
                        break;
                    case "linked-reversal":
                        var reversal = Get<LinkedReversal>(_lesson, "_reversal");
                        var pick = _lesson.GetType().GetNestedType("Pick", System.Reflection.BindingFlags.NonPublic);
                        Invoke(_lesson, "Select", Enum.Parse(pick, "Link"), reversal.Current.Value);
                        Invoke(_lesson, "ApplyReversalDrop", -1);
                        break;
                    case "stack-mixed":
                    case "queue-mixed":
                        Invoke(_lesson, "Act", Get<CollectionMixedExercise>(_lesson, "_board").Peek);
                        break;
                    case "graph-basics":
                        var roads = Get<GraphRoadMission>(_lesson, "_roads");
                        char to = roads.Board.Vertices.Select(vertex => vertex.Id).First(vertex => roads.RoadCost('A', vertex) > 0);
                        Invoke(_lesson, "Connect", 'A', to);
                        break;
                    case "bfs":
                    case "dfs":
                        Invoke(_lesson, "Vertex", Get<GraphTraversalExercise>(_lesson, "_traversal").Next);
                        break;
                    case "dijkstra":
                        Invoke(_lesson, "Vertex", 'A');
                        break;
                }
                _lesson.enabled = true;
                yield return null;
                yield return null;
                _lesson.enabled = false;
                Assert.That(ResultOpen, Is.False, id + " completed before interruption.");
            }

            private int Stage => _lesson switch
            {
                { } when _lesson.GetType().Name == "TreeLesson" => Get<int>(_lesson, "_round") + 1,
                MatrixLesson => Get<MatrixExercise>(_lesson, "_round").Stage + 1,
                LinkedConstructionLesson => Get<LinkedConstruction>(_lesson, "_round").Stage,
                LinkedTraversalLesson => Get<LinkedTraversal>(_lesson, "_round").Stage,
                LinkedInsertionLesson => (int)_lesson.GetType().GetProperty("Stage", Fields).GetValue(_lesson),
                { } when _lesson.GetType().Name == "CollectionLesson" => 1,
                _ => Get<int>(_lesson, "_level") + 1,
            };

            private object Result => _lesson.GetType().GetField("_result", Fields)?.GetValue(_lesson)
                ?? Get<object>(Get<object>(_lesson, "_view"), "_result");
            private bool ResultOpen => (bool)Result.GetType().GetProperty("IsOpen", Fields).GetValue(Result);
            private Button ResultButton(string field) => Get<Button>(Result, field);

            private Button BackButton()
            {
                if (_lesson is SearchLesson) return Get<Button>(_lesson, "_mapBack");
                return (_lesson.GetType().GetField("_back", Fields)?.GetValue(_lesson) as Button)
                    ?? Get<Button>(Get<object>(_lesson, "_view"), "_back");
            }

            private static void Click(Button button)
            {
                Assert.That(button.gameObject.activeInHierarchy && button.interactable, Is.True, button.name);
                button.onClick.Invoke();
            }

            private void Observe(string id, int expected, string before)
            {
                _actual = Stage;
                if (id is "matrix-bfs" or "matrix-dfs" or "matrix-spiral") AssertMatrixReveal();
                string after = CheckpointFlags(id, expected - 1);
                bool demo = _lesson.GetType().GetField("_demo", Fields)?.GetValue(_lesson) is true;
                _invalidResume = demo || before.Where((value, level) => value == '1' && after[level] != '1').Any();
                _evidence += $" Before flags={before}; " + ProgressEvidence(after);
                if (demo) _evidence += "; returned to demo mode";
            }

            private string CheckpointFlags(string id, int previous)
            {
                var p = _services.Progress;
                return string.Concat(Enumerable.Range(0, previous).Select(level => id switch
                {
                    "bubble" => Mark(p.IsBubbleLevelCompleted(level)),
                    "selection" => Mark(p.IsSelectionLevelCompleted(level)),
                    "insertion" => Mark(p.IsInsertionLevelCompleted(level)),
                    "merge" => Mark(p.IsMergeLevelCompleted(level)),
                    "quick" => Mark(p.IsQuickLevelCompleted(level)),
                    "linear" => Mark(p.IsSearchLevelCompleted(SearchKind.Linear, level)),
                    "binary" => Mark(p.IsSearchLevelCompleted(SearchKind.Binary, level)),
                    _ when CollectionMixedExercise.Supports(id) => Mark(p.IsMixedCollectionLevelCompleted(id, level)),
                    _ when _account.CanResumeMapCourse(id) => Mark(_account.ClearedMapCourseStages(id) > level),
                    _ when id.StartsWith("linked-", StringComparison.Ordinal) => Mark(p.IsLinkedStageCompleted(id, level + 1)),
                    _ when GraphLessonData.TryGetLesson(id, out var graph) => Mark(p.IsGraphLevelCompleted(graph, level)),
                    _ => "?",
                }));
            }

            private string ProgressEvidence(string flags) =>
                $"Prior stage flags={flags}; sync={_account.SyncStatus}";

            private static string Mark(bool value) => value ? "1" : "0";

            private void Write(string id, int stage, string scenario, string status, int? actual, string evidence)
            {
                string singleLine = evidence.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
                string row = $"{id}\t{stage}\t{scenario}\t{status}\t{actual}\t{singleLine}";
                File.AppendAllText(_report, row + "\n");
                Debug.Log("STAGE-AUDIT " + row);
            }

            private void Close()
            {
                if (_screen) Object.DestroyImmediate(_screen);
                _screen = null;
                _lesson = null;
            }

            public void Dispose()
            {
                Close();
                Object.DestroyImmediate(_canvas);
                Application.runInBackground = _background;
            }
        }
    }
}

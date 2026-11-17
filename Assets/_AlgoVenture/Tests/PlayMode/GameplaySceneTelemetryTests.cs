using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed class GameplaySceneTelemetryTests
    {
        private GameObject _listener;
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_listener) Object.Destroy(_listener);
            yield return null;
        }

        private const string Scene = "Assets/_AlgoVenture/Features/Learning/Scenes/03_Learning.unity";
        private static readonly string[] Lessons = {
            "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
            "stack-push", "stack-pop", "stack-peek", "queue-enqueue", "queue-dequeue", "queue-peek",
            "linked-list", "linked-traversal", "linked-search", "linked-insertion", "linked-deletion", "linked-reversal",
            "tree-basics", "tree-dfs", "tree-bfs", "bst-search", "bst-insert", "bst-delete",
            "matrix", "matrix-transpose", "matrix-spiral", "matrix-bfs", "matrix-dfs", "graph-basics", "bfs", "dfs", "dijkstra"
        };

        [UnityTest]
        public IEnumerator AssignedCollectionUsesIssuedDifficultyEvenWithEasyLocalPreset()
        {
            _listener = new GameObject("Assigned telemetry audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var account = new TestAccount();
            var progress = new ProgressService(new MemoryProgress());
            progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = "stack-push", Published = true, Difficulty = "Easy" } });
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            string assignment = Guid.NewGuid().ToString("D");
            services.SelectLesson("stack-push", "Stack Push", LearningMode.Challenge, assignment);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;
            var log = account.Attempts.Values.Single().Log;
            Assert.That(log.ServerChallengeId, Is.EqualTo(account.Issued.ToString("D")));
            Assert.That(log.Difficulty, Is.EqualTo("hard"));
            Assert.That(log.Source, Is.EqualTo("classroom"));
            Assert.That(log.AssignmentId, Is.EqualTo(assignment));
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            Assert.That(log.Events.Last().Kind, Is.EqualTo("abandoned"));
        }

        [UnityTest]
        public IEnumerator StackAssignmentsApplyIssuedDeckDifficultyAndTimer()
        {
            _listener = new GameObject("Stack assignment audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (var operation in new[] { CollectionOperation.Push, CollectionOperation.Pop, CollectionOperation.Peek })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var deck = new[] { -8, 12, 12 };
                var account = new TestAccount { CollectionDeck = deck, CollectionDifficulty = "medium", CollectionTimeLimit = 45 };
                var lesson = CollectionExercise.LessonId(operation);
                string assignment = Guid.NewGuid().ToString("D");
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = lesson, Published = true, TimeLimit = 120 } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge, assignment);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "CollectionLesson");
                Assert.That(Field(controller, "_deck"), Is.EqualTo(deck));
                Assert.That(Field(controller, "_level"), Is.EqualTo(1));
                Assert.That(Field(controller, "_timeLimit"), Is.EqualTo(45));
                Assert.That(account.Attempts.Values.Single().Log.Difficulty, Is.EqualTo("medium"));

                Set(controller, "_focused", true);
                Set(controller, "_elapsed", 45f);
                yield return null;
                Assert.That(account.Attempts.Values.Single().Log.Events.Last().Kind, Is.EqualTo("timed_out"));
                Assert.That(account.CompletedAssignment, Is.Null);

                Call(controller, "StartChallenge", 1);
                var exercise = (CollectionExercise)Field(controller, "_state");
                while (!exercise.Finished) Call(controller, "Land", exercise.NextDemoOperation);
                Assert.That(account.CompletedAssignment, Is.EqualTo(assignment));
            }
        }

        [UnityTest]
        public IEnumerator EverySignedInControllerCapturesActualInputAndSceneLeave()
        {
            var listener = _listener = new GameObject("Telemetry test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(listener);
            TestAccount previous = null;
            foreach (string lesson in Lessons)
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                if (previous != null)
                {
                    if (previous.Bubble != null) Assert.That(previous.Bubble.Log.Events.Last().Kind, Is.EqualTo("abandoned"));
                    else Assert.That(previous.Attempts.Values.Last().Log.Events.Last().Kind, Is.EqualTo("abandoned"));
                }
                var account = new TestAccount();
                var progress = new ProgressService(new MemoryProgress());
                // A returning player can start directly on Hard and receive a server-issued challenge.
                progress.ApplyServerCompletions(new[] { lesson });
                progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = lesson, Published = true, Difficulty = "Hard" } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == Controller(lesson));
                ExerciseInput(controller, lesson);
                yield return null;
                if (lesson == "bubble")
                {
                    Assert.That(account.Bubble, Is.Not.Null, lesson);
                    Assert.That(account.Bubble.Log.Events.Any(item => item.Kind == "move"), Is.True, lesson);
                }
                else
                {
                    Assert.That(account.Attempts.Count, Is.EqualTo(1), lesson);
                    var attempt = account.Attempts.Values.Single();
                    Assert.That(attempt.OwnerUserId, Is.EqualTo(account.AccountId), lesson);
                    Assert.That(attempt.Log.Events.Any(item => item.Kind == "action"), Is.True, lesson);
                    Assert.That(attempt.Log.InputSnapshot, Is.Not.Null, lesson);
                    Assert.That(attempt.Log.ServerChallengeId, Is.EqualTo(account.Issued.ToString("D")), lesson);
                    bool matrix = MatrixExercise.TryGetAlgorithm(lesson, out _);
                    Assert.That(attempt.Log.Difficulty, Is.EqualTo(matrix || lesson.StartsWith("linked-") ? "easy" : "hard"), lesson);
                    if (matrix) Assert.That(attempt.ClientAttemptId, Is.EqualTo(attempt.Log.ServerChallengeId), lesson);
                }
                previous = account;
            }
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            Assert.That(previous.Attempts.Values.Single().Log.Events.Last().Kind, Is.EqualTo("abandoned"));
            Object.Destroy(listener);
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        private static string Controller(string id) => id switch {
            "bubble" => "BubbleLesson", "selection" => "SelectionLesson", "insertion" => "InsertionLesson", "merge" => "MergeLesson", "quick" => "QuickLesson",
            "linear" or "binary" => "SearchLesson", "linked-list" => "LinkedConstructionLesson", "linked-traversal" or "linked-search" => "LinkedTraversalLesson",
            "linked-insertion" or "linked-deletion" or "linked-reversal" => "LinkedInsertionLesson",
            _ when id.StartsWith("tree-") || id.StartsWith("bst-") => "TreeLesson",
            _ when id.StartsWith("matrix") => "MatrixLesson",
            "graph-basics" or "bfs" or "dfs" or "dijkstra" => "GraphLesson", _ => "CollectionLesson"
        };

        private static void ExerciseInput(MonoBehaviour controller, string lesson)
        {
            switch (lesson)
            {
                case "bubble": Call(controller, "Move", 0, 1, "mouse"); break;
                case "selection": Call(controller, "Attempt", 2, 0, false); break;
                case "insertion": Call(controller, "Act", 0, null); break;
                case "merge":
                    var merge = (MergeSort)Field(controller, "_model");
                    Call(controller, "Place", 0, (merge.Root.Right.Id, 0)); break;
                case "quick": Call(controller, "Place", 0, QuickLane.Small); break;
                case "linear": case "binary":
                    Set(controller, "_intro", 100f);
                    Call(controller, "TapCard", 2); break;
                case "linked-list":
                    var targets = (IEnumerable)Field(controller, "_targets");
                    Call(controller, "TapTarget", targets.Cast<object>().First()); break;
                case "linked-traversal": case "linked-search":
                    Set(controller, "_introTime", 100f);
                    Call(controller, "Visit", 2); break;
                case "linked-insertion": Call(controller, "Place", 2, 99, Vector2.zero); break;
                case "linked-deletion": Call(controller, "Discard", 8, Vector2.zero); break;
                case "linked-reversal":
                    var pick = controller.GetType().GetField("_pick", BindingFlags.NonPublic | BindingFlags.Instance);
                    pick.SetValue(controller, Enum.Parse(pick.FieldType, "Link"));
                    Set(controller, "_selection", 8);
                    Call(controller, "ApplyReversalDrop", 8); break;
                case "graph-basics": Call(controller, "Vertex", 'A'); Call(controller, "Vertex", 'C'); break;
                case "bfs": case "dfs": case "dijkstra": Call(controller, "Vertex", 'C'); break;
                default:
                    if (lesson.StartsWith("tree-") || lesson.StartsWith("bst-")) Call(controller, "Attempt", new TreeMove(TreeMoveKind.Visit, 1), null);
                    else if (lesson == "matrix-transpose") Call(controller, "PlaceCard", 0, 1, Vector2.zero);
                    else if (lesson.StartsWith("matrix")) Call(controller, "VisitCell", 1);
                    else Call(controller, "Act", ((CollectionExercise)Field(controller, "_state")).Lesson);
                    break;
            }
        }

        private static object Field(object value, string name) => value.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value);
        private static void Set(object value, string name, object field) => value.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(value, field);
        private static void Call(object value, string name, params object[] arguments) => value.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(value, arguments);
        private sealed class MemoryProgress : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class NoNavigation : ISceneNavigator { public bool IsLoading => false; public Task NavigateAsync(AppScene scene) => Task.CompletedTask; }
        private sealed class SilentAudio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }

        private sealed class TestAccount : IAccountGame
        {
            public Guid Issued { get; } = Guid.NewGuid();
            public int[] CollectionDeck { get; set; } = new[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            public string CollectionDifficulty { get; set; } = "hard";
            public int CollectionTimeLimit { get; set; } = 300;
            public string CompletedAssignment { get; private set; }
            public Dictionary<string, GameplayAttempt> Attempts { get; } = new();
            public BubbleAttempt Bubble { get; private set; }
            public bool IsSignedIn => true;
            public string AccountId => "synthetic-controller-test";
            public bool CanJoinClassrooms => true;
            public bool LeaderboardEnabled => true;
            public GameSettings Settings { get; } = new();
            public string SyncStatus => null;
            public PlayerProfile Profile => null;
            public event Action SyncChanged { add { } remove { } }
            public event Action ProfileChanged { add { } remove { } }
            public event Action<string> SessionInvalidated { add { } remove { } }
            public bool FeatureEnabled(string id) => true;
            public Task RefreshSettingsAsync(CancellationToken cancellation) => Task.CompletedTask;
            public Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ProgressService> OpenAsync(AuthSession session, CancellationToken cancellation) => throw new NotSupportedException();
            public Task CloseAsync() => Task.CompletedTask;
            public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) => Task.FromResult(new BubbleChallenge { ClientAttemptId = Issued.ToString(), Input = new[] { 4, 1, 3, 2, 5 }, Difficulty = "hard", TimeLimitSeconds = 300 });
            public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) => Task.FromResult(new SearchChallenge { ClientAttemptId = Issued.ToString(), Input = new[] { 1, 2, 3, 4, 5, 6, 7 }, Target = 6 });
            public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId, CancellationToken cancellation) => Task.FromResult(new CollectionChallenge
            {
                ClientAttemptId = Issued.ToString(), Input = CollectionDeck, Difficulty = CollectionDifficulty, TimeLimitSeconds = CollectionTimeLimit
            });
            public Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) => Task.FromResult(new SortChallenge { ClientAttemptId = Issued.ToString(), Input = new[] { 4, 1, 3, 2, 5 }, Difficulty = "hard", TimeLimitSeconds = 300 });
            public Task<Guid> IssueLinkedRouteChallengeAsync(string lesson, int stage, string assignmentId, CancellationToken cancellation) => Task.FromResult(Issued);
            public Task<Guid> IssueTreeTraversalChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) => Task.FromResult(Issued);
            public Task<Guid> IssueGraphChallengeAsync(GraphLessonKind lesson, int level, string assignmentId, CancellationToken cancellation) => Task.FromResult(Issued);
            public Task<TreeWorkChallenge> IssueTreeWorkChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation)
            {
                TreeLessonRound.TryGetLesson(lesson, out var kind);
                var rounds = Enumerable.Range(0, 3).Select(round => {
                    var state = TreeLessonRound.Create(kind, round, false, new System.Random(42 + round));
                    return new TreeWorkRound {
                        Nodes = kind == TreeLessonKind.Basics ? (Dictionary<int, int>)Field(state, "_reference") : new Dictionary<int, int>(state.Nodes),
                        Tasks = kind == TreeLessonKind.Basics ? Array.Empty<int>() : (int[])Field(state, "_targets"),
                        LayoutSlots = kind == TreeLessonKind.Basics ? Array.Empty<int>() : (int[])Field(state, "_layout") };
                }).ToArray();
                return Task.FromResult(new TreeWorkChallenge { ClientAttemptId = Issued.ToString(), Rounds = rounds });
            }
            public async Task<LessonChallenge> IssueLessonChallengeAsync(string lesson, int level,
                string assignmentId, CancellationToken cancellation)
            {
                var challenge = new LessonChallenge { ClientAttemptId = Issued.ToString("D") };
                if (lesson is "selection" or "insertion" or "merge" or "quick")
                {
                    var sort = await IssueSortChallengeAsync(lesson, assignmentId, cancellation);
                    challenge.Input = sort.Input;
                    challenge.Difficulty = sort.Difficulty;
                    challenge.TimeLimitSeconds = sort.TimeLimitSeconds;
                }
                else if (lesson is "linear" or "binary")
                {
                    var search = await IssueSearchChallengeAsync(lesson == "linear" ? SearchKind.Linear : SearchKind.Binary,
                        assignmentId, cancellation);
                    challenge.Input = search.Input;
                    challenge.Target = search.Target;
                }
                else if (lesson.StartsWith("stack-") || lesson.StartsWith("queue-"))
                {
                    var collection = await IssueCollectionChallengeAsync(default, assignmentId, cancellation);
                    challenge.Input = collection.Input;
                    challenge.Difficulty = collection.Difficulty;
                    challenge.TimeLimitSeconds = collection.TimeLimitSeconds;
                }
                else if (MatrixExercise.TryGetAlgorithm(lesson, out var algorithm))
                {
                    var matrix = new MatrixExercise(42, algorithm);
                    challenge.Boards = new MatrixChallengeBoard[3];
                    for (int stage = 0; stage < challenge.Boards.Length; stage++)
                    {
                        challenge.Boards[stage] = JsonConvert.DeserializeObject<MatrixChallengeBoard>(
                            JsonConvert.SerializeObject(matrix.InputSnapshot()));
                        while (!matrix.PhaseComplete) matrix.StepCorrect();
                        matrix.Advance();
                    }
                }
                else if (lesson == "tree-basics" || lesson.StartsWith("bst-"))
                {
                    var work = await IssueTreeWorkChallengeAsync(lesson, assignmentId, cancellation);
                    challenge.Rounds = work.Rounds.Select(round => new TreeChallengeRound
                    {
                        Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots
                    }).ToArray();
                }
                return challenge;
            }
            public Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
                CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId,
                CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
                CancellationToken cancellation) => throw new NotSupportedException();
            public void Queue(BubbleAttempt attempt) => Bubble = attempt;
            public void QueueGameplayAttempt(GameplayAttempt attempt) => Attempts[attempt.ClientAttemptId] = attempt;
            public void QueueCompletion(Guid attemptId, string lessonId, string assignmentId = null, int stage = 1, GameplayAction[] actions = null) => CompletedAssignment = assignmentId;
            public bool IsAssignmentAttemptAccepted(Guid attemptId) => CompletedAssignment != null;
            public Task SyncAsync(bool refresh = false) => Task.CompletedTask;
            public Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation) => Task.CompletedTask;
            public Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation) => Task.CompletedTask;
            public Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation) => Task.CompletedTask;
            public Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) => throw new NotSupportedException();
            public Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation) => throw new NotSupportedException();
            public Task LeaveClassroomAsync(string classroomId, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble") => throw new NotSupportedException();
            public Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId, CancellationToken cancellation, string lessonId = "bubble") => throw new NotSupportedException();
        }
    }
}

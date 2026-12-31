using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.UI;
using Newtonsoft.Json;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AlgoVenture.Tests
{
    public sealed class GameplaySceneTelemetryTests : IPrebuildSetup, IPostBuildCleanup
    {
        private const string StartSceneKey = "GameplaySceneTelemetryTests.StartScene";
        private const string NoSavedStartScene = "<unset>";
        private GameObject _listener;
        private Camera _testCamera;
        private RenderTexture _testTarget;

        public void Setup()
        {
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetString(StartSceneKey, NoSavedStartScene) != NoSavedStartScene) return;
            var previous = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
            UnityEditor.SessionState.SetString(StartSceneKey, UnityEditor.AssetDatabase.GetAssetPath(previous));
            // Chạy scene của trình kiểm thử trước Bootstrap thông thường của dự án.
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(SceneManager.GetActiveScene().path);
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            string previous = UnityEditor.SessionState.GetString(StartSceneKey, NoSavedStartScene);
            if (previous == NoSavedStartScene) return;
            UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene =
                UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(previous);
            UnityEditor.SessionState.EraseString(StartSceneKey);
#endif
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_listener) Object.Destroy(_listener);
            if (_testCamera)
            {
                _testCamera.targetTexture = null;
                Object.Destroy(_testCamera.gameObject);
            }
            if (_testTarget) Object.Destroy(_testTarget);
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
        public IEnumerator LinkedSearchUsesTheIssuedBoardTargetAndLogAtEveryStage()
        {
            foreach (var (stage, endpoint) in new[] { (1, 0), (2, 3), (3, 6) })
            {
                string lessonId = LinkedTraversal.SearchLessonId;
                var input = Enumerable.Range(stage * 10 + 10, stage + 4).Reverse().ToArray();
                int target = input[endpoint];
                var account = new TestAccount { LinkedSearchInput = input, LinkedSearchTarget = target };
                var progress = new ProgressService(new MemoryProgress());
                progress.SetSoundEnabled(false);
                for (int completed = 1; completed < stage; completed++)
                    progress.CompleteGuestLinkedStage(lessonId, completed);
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lessonId, "Tìm trong danh sách liên kết", LearningMode.Challenge);
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
                yield return null;

                var lesson = Object.FindAnyObjectByType<LinkedTraversalLesson>();
                Call(lesson, "OnApplicationFocus", true);
                var round = (LinkedTraversal)Field(lesson, "_round");
                Assert.That(round.Values, Is.EqualTo(input));
                Assert.That(round.Endpoint, Is.EqualTo(endpoint));
                Set(lesson, "_introTime", 1f);
                Call(lesson, "RenderSearchIntro");
                Assert.That(((TMP_Text)Field(lesson, "_introValue")).text, Is.EqualTo(target.ToString()));

                Set(lesson, "_introTime", 100f);
                for (int index = 0; index <= endpoint; index++)
                {
                    Call(lesson, "Visit", index);
                    Set(lesson, "_turning", -1);
                }
                Call(lesson, "Visit", endpoint);
                Assert.That(round.Finished, Is.True);
                var log = account.Attempts.Values.Single().Log;
                Assert.That(log.Stage, Is.EqualTo(stage));
                Assert.That(log.InputSnapshot["values"].ToObject<int[]>(), Is.EqualTo(input));
                Assert.That(log.InputSnapshot["target"].ToObject<int>(), Is.EqualTo(target));
                Assert.That(log.Events[^2].Action, Is.EqualTo("claim"));
                Assert.That(log.Events[^2].Index, Is.EqualTo(endpoint));
                Assert.That(log.Events[^1].Kind, Is.EqualTo("completed"));
                Assert.That(account.QueuedCompletions, Is.EqualTo(1), "The accepted claim must save before its animation.");
                Assert.That((bool)Field(Field(lesson, "_result"), "IsOpen"), Is.False);
                Call(lesson, "ShowWin");
                Assert.That(account.QueuedCompletions, Is.EqualTo(1), "Opening the result must not save again.");
            }
        }

        [UnityTest]
        public IEnumerator LinkedListDragOutsideCancelsAndOnlyWrongTargetsCostPoints()
        {
            _listener = new GameObject("Linked List drag audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string id in new[] { LinkedInsertion.LessonId, LinkedInsertion.DeletionLessonId, LinkedReversal.LessonId })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var progress = new ProgressService(new MemoryProgress());
                var account = new TestAccount();
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(id, id, LearningMode.Challenge);
                Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
                yield return null;

                var lesson = Object.FindAnyObjectByType<LinkedInsertionLesson>();
                Call(lesson, "OnApplicationFocus", true);
                Canvas.ForceUpdateCanvases();
                var model = (LinkedInsertion)Field(lesson, "_round");
                var reversal = (LinkedReversal)Field(lesson, "_reversal");
                int first = model?.Slots[0] ?? reversal.Values[0];
                var log = account.Attempts.Values.Single().Log;
                var board = (RectTransform)Field(lesson, "_board");
                Vector2 emptySpace = RectTransformUtility.WorldToScreenPoint(null,
                    board.TransformPoint(new Vector2(board.rect.xMin + 4, board.rect.yMax - 4)));
                Button Named(string name) => lesson.GetComponentsInChildren<Button>(true).Single(button => button.name == name);
                Vector2 Center(Button button)
                {
                    var rect = (RectTransform)button.transform;
                    return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                }
                void Drag(string source, string destination = null)
                {
                    var button = Named(source);
                    Assert.That(button.gameObject.activeInHierarchy, Is.True, id + " / " + source);
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        button = PointerEventData.InputButton.Left,
                        position = Center(button)
                    };
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.beginDragHandler);
                    Assert.That(Field(lesson, "_dragging"), Is.True);
                    pointer.position = destination == null ? emptySpace : Center(Named(destination));
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.endDragHandler);
                    Assert.That(Field(lesson, "_dragging"), Is.False);
                }

                if (id == LinkedInsertion.LessonId)
                {
                    var source = Named($"Nút mới {model.Supply[0]}");
                    var gap = Named("Chèn vào vị trí 0");
                    var frame = gap.transform.Find("Khe chèn").gameObject;
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        button = PointerEventData.InputButton.Left,
                        position = Center(source)
                    };
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                    Assert.That(frame.activeInHierarchy, Is.False);
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    Assert.That(frame.activeInHierarchy, Is.False);

                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.beginDragHandler);
                    Assert.That(frame.activeInHierarchy, Is.True);
                    pointer.position = emptySpace;
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.endDragHandler);
                    Assert.That(frame.activeInHierarchy, Is.False);
                }
                else if (id == LinkedInsertion.DeletionLessonId) Drag($"Nút {first}");
                else Drag("Di chuyển curr");
                Drag($"Nối next của {first}");
                if (model != null)
                    Drag($"Nối next của {first}", model.Destination(first) is int next ? $"Nút {next}" : "Nối tới NULL");
                Assert.That(Field(lesson, "_mistakes"), Is.Zero, id);
                Assert.That(log.Events.Where(item => item.Kind == "action"), Is.Empty, id);

                if (id == LinkedInsertion.LessonId)
                {
                    Assert.That(model.Slots, Has.No.Member(model.Supply[0]));
                    Drag($"Nút mới {model.Supply[0]}", "Chèn vào vị trí 0");
                    Assert.That(model.Slots[0], Is.EqualTo(model.Supply[0]));
                    Drag($"Nối next của {first}", $"Nút {first}");
                }
                else if (id == LinkedInsertion.DeletionLessonId)
                {
                    Assert.That(model.Slots, Has.Member(first));
                    int other = model.Slots.First(value => !model.RemovalTargets.Contains(value));
                    Drag($"Nút {other}", "Ô chứa nút đã xóa");
                    Assert.That(model.Slots, Has.Member(other));
                }
                else
                {
                    Assert.That(Field(lesson, "_reversal"), Is.SameAs(reversal));
                    continue;
                }

                Assert.That(Field(lesson, "_mistakes"), Is.EqualTo(1), id);
                var rejected = log.Events.Single(item => item.Kind == "action" && item.ClientOutcome == "rejected");
                Assert.That(rejected.Action, Is.EqualTo(id == LinkedInsertion.LessonId ? "connect" : "discard"));
            }
        }

        [UnityTest]
        public IEnumerator SortingAndTreeOnlyProcessDropsOnTargets()
        {
            foreach (string id in new[] { "bubble", "merge", "quick", "tree-dfs", "tree-bfs" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount();
                var progress = new ProgressService(new MemoryProgress());
                progress.SetSoundEnabled(false);
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(id, id, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var lesson = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == Controller(id));
                Call(lesson, "OnApplicationFocus", true);
                Canvas.ForceUpdateCanvases();

                RectTransform source, receiver;
                Vector2 drop, empty;
                bool tree = id.StartsWith("tree-");
                if (tree)
                {
                    var view = Field(lesson, "_view");
                    var state = (TreeLessonRound)Field(lesson, "_state");
                    int wrong = state.Nodes.Keys.First(slot => slot != state.Expected.Slot);
                    source = (RectTransform)lesson.GetComponentsInChildren<Button>()
                        .Single(button => button.name == "Node " + wrong).transform;
                    receiver = ((Image)Field(view, "_outputLine")).rectTransform;
                    float top = receiver.rect.yMax + (float)Field(view, "_railSize") * .42f;
                    drop = new Vector2(receiver.rect.center.x, top);
                    empty = new Vector2(receiver.rect.xMin - 30, top);
                }
                else
                {
                    var tiles = (Image[])Field(lesson, "_tiles");
                    source = tiles[0].rectTransform;
                    receiver = id switch
                    {
                        "bubble" => tiles[2].rectTransform,
                        "merge" => (RectTransform)lesson.GetComponentsInChildren<Button>()
                            .Single(button => button.name == "Slot 0" &&
                                button.transform.parent.name == "Group " + ((MergeSort)Field(lesson, "_model")).Root.Right.Id).transform,
                        _ => (RectTransform)((Button[])Field(lesson, "_receivers"))[(int)QuickLane.Equal].transform
                    };
                    drop = receiver.rect.center;
                    empty = new Vector2(drop.x, receiver.rect.yMax + 6);
                }

                void Drag(Vector2 destination)
                {
                    var start = RectTransformUtility.WorldToScreenPoint(null,
                        source.TransformPoint(new Vector2(source.rect.center.x, source.rect.yMax - 2)));
                    var pointer = new PointerEventData(EventSystem.current)
                    {
                        button = PointerEventData.InputButton.Left, pressPosition = start, position = start
                    };
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.beginDragHandler);
                    Assert.That(tree ? (bool)Field(lesson, "_dragging") : (int)Field(lesson, "_drag") == 0,
                        Is.True, id + " did not start a drag");
                    pointer.position = RectTransformUtility.WorldToScreenPoint(null, receiver.TransformPoint(destination));
                    ExecuteEvents.Execute(source.gameObject, pointer, ExecuteEvents.endDragHandler);
                }

                Drag(empty);
                if (id == "bubble")
                {
                    var bubble = ((BubbleAttempt)Field(lesson, "_attempt")).Log;
                    var model = (BubbleSort)Field(lesson, "_model");
                    Assert.That(bubble.Events.Where(item => item.Kind == "move"), Is.Empty, id);
                    Assert.That(model.Mistakes, Is.Zero);
                    Drag(drop);
                    Assert.That(bubble.Events.Count(item => item.Kind == "move"), Is.EqualTo(1));
                    Assert.That(model.Mistakes, Is.EqualTo(1));
                    continue;
                }
                var log = account.Attempts.Values.Single().Log;
                Assert.That(log.Events.Where(item => item.Kind == "action"), Is.Empty, id);
                if (id == "quick") yield return new WaitForSecondsRealtime(.25f);
                Drag(drop);
                Assert.That(log.Events.Single(item => item.Kind == "action").ClientOutcome,
                    Is.EqualTo(id == "quick" ? "accepted" : "rejected"), id);
            }
        }

        [UnityTest]
        public IEnumerator LinkedReversalCanDragAnAttachedArrowTipToAnotherNode()
        {
            _listener = new GameObject("Linked Reversal audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
            services.SelectLesson("linked-reversal", "Đảo ngược danh sách liên kết", LearningMode.Challenge);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;

            var lesson = Object.FindAnyObjectByType<LinkedInsertionLesson>();
            var buttons = lesson.GetComponentsInChildren<Button>();
            Button Named(string name) => buttons.Single(button => button.name == name);
            Named("Nối next của 8").onClick.Invoke();
            Named("NULL bên trái").onClick.Invoke();
            Named("Di chuyển curr").onClick.Invoke();
            Named("Nút 3").onClick.Invoke();
            var before = (LinkedReversal)Field(lesson, "_reversal");
            Assert.That(before.Current, Is.EqualTo(3));
            Assert.That(before.Link(8), Is.Null);
            Assert.That(before.Link(3), Is.EqualTo(6));

            Canvas.ForceUpdateCanvases();
            var socket = (RectTransform)Named("Điểm nối vào nút 6").transform;
            var output = (RectTransform)Named("Nối next của 3").transform;
            var towardSource = socket.InverseTransformPoint(output.TransformPoint(output.rect.center)) - (Vector3)socket.rect.center;
            var tip = socket.TransformPoint((Vector3)socket.rect.center + 12 * towardSource.normalized);
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, tip)
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.First().gameObject, Is.EqualTo(socket.gameObject));
            pointer.pointerPressRaycast = hits.First();
            Assert.That(ExecuteEvents.Execute(socket.gameObject, pointer, ExecuteEvents.beginDragHandler), Is.True);
            Assert.That(((LinkedReversal)Field(lesson, "_reversal")).Link(3), Is.EqualTo(6));

            var target = (RectTransform)Named("Điểm nối vào nút 8").transform;
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center));
            ExecuteEvents.Execute(socket.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(socket.gameObject, pointer, ExecuteEvents.endDragHandler);
            var after = (LinkedReversal)Field(lesson, "_reversal");
            Assert.That(after.Link(3), Is.EqualTo(8));
            Assert.That(after.Link(6), Is.Null);
        }

        [UnityTest]
        public IEnumerator MatrixDfsButtonPopsADeadEndAndReturnsToThePreviousTile()
        {
            _listener = new GameObject("Matrix DFS audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var account = new TestAccount { UseMatrixDemoBoard = true };
            var progress = new ProgressService(new MemoryProgress());
            progress.ApplyServerCompletions(new[] { "matrix-dfs" });
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            services.SelectLesson("matrix-dfs", "DFS trên lưới", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "MatrixLesson");
            Call(controller, "OnApplicationFocus", true);
            var round = (MatrixExercise)Field(controller, "_round");
            var buttons = controller.GetComponentsInChildren<Button>(true)
                .Where(button => button.name.StartsWith("Cell ") || button.name == "DFS backtrack")
                .ToDictionary(button => button.name);
            var backtrack = buttons["DFS backtrack"];
            Assert.That(backtrack.interactable, Is.False);
            foreach (int cell in new[] { 0, 1, 2, 3 })
            {
                buttons["Cell " + cell].onClick.Invoke();
                Call(controller, "Tick", 1f);
            }
            Assert.That(round.Frontier, Is.EqualTo(new[] { 0, 1, 2, 3 }));
            Assert.That(backtrack.isActiveAndEnabled && backtrack.interactable, Is.True);
            backtrack.onClick.Invoke();
            Assert.That(round.Frontier, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(round.IsDone(3), Is.True);
            Assert.That(buttons["Cell 3"].GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("D"));
            Assert.That(backtrack.interactable, Is.False);
            Assert.That(account.Attempts.Values.Single().Log.Events.Last(item => item.Kind == "action").Action,
                Is.EqualTo("backtrack"));
        }

        [UnityTest]
        public IEnumerator MatrixBfsChallengeOnlyShowsVisitedTiles()
        {
            _listener = new GameObject("Matrix BFS audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            progress.ApplyServerCompletions(new[] { "matrix-bfs" });
            var account = new TestAccount { UseMatrixDemoBoard = true };
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            services.SelectLesson("matrix-bfs", "BFS trên lưới", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;
            var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "MatrixLesson");
            Call(controller, "OnApplicationFocus", true);
            var round = (MatrixExercise)Field(controller, "_round");
            var elements = controller.GetComponentsInChildren<RectTransform>(true);
            var queue = elements.Where(item => item.name == "Waiting rail" || item.name.StartsWith("Waiting tile ")).ToArray();
            Assert.That(queue, Is.Not.Empty);
            Assert.That(queue.All(item => !item.gameObject.activeInHierarchy), Is.True);
            var tiles = controller.GetComponentsInChildren<Button>(true)
                .Where(button => button.name.StartsWith("Cell ")).ToDictionary(button => button.name);
            tiles["Cell 0"].onClick.Invoke();
            Call(controller, "Tick", .3f);
            Assert.That(round.VisitedCells(), Is.EqualTo(new[] { 0 }));
            Assert.That(round.Frontier.Count, Is.GreaterThan(1));
            Assert.That(queue.All(item => !item.gameObject.activeInHierarchy), Is.True);
            Assert.That(elements.Single(item => item.name == "Visited tile 0").gameObject.activeInHierarchy, Is.True);
            int undiscovered = Enumerable.Range(0, round.CellCount).First(cell => !round.IsDiscovered(cell));
            Assert.That(tiles["Cell " + round.ExpectedCell].image.sprite,
                Is.SameAs(tiles["Cell " + undiscovered].image.sprite));
        }

        [UnityTest]
        public IEnumerator MatrixAssignmentsKeepTheirSubmissionScopeWithMaskedCells()
        {
            _listener = new GameObject("Matrix assignment audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string id in new[] { "matrix-bfs", "matrix-dfs", "matrix-spiral" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount();
                var progress = new ProgressService(new MemoryProgress());
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                string assignment = Guid.NewGuid().ToString("D");
                services.SelectLesson(id, id, LearningMode.Challenge, assignment);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == "MatrixLesson");
                controller.enabled = false;
                Call(controller, "OnApplicationFocus", true);
                var model = (MatrixExercise)Field(controller, "_round");
                var cells = (Button[])Field(Field(controller, "_view"), "_cells");
                for (int stage = 0; stage < 3; stage++)
                {
                    Assert.That(model.Stage, Is.EqualTo(stage), id);
                    int hidden = Enumerable.Range(1, model.CellCount - 1).First(cell => !model.IsWall(cell));
                    Assert.That(cells[hidden].GetComponentInChildren<TMP_Text>(true).text, Is.EqualTo("?"), id);
                    for (int move = 0; !model.PhaseComplete; move++)
                    {
                        Assert.That(move, Is.LessThan(200), id);
                        AllLessonsServerTests.PlayMatrixMove(controller, model);
                    }
                    Assert.That(account.CompletedAssignment, Is.EqualTo(stage == 2 ? assignment : null), id);
                    if (stage < 2) Call(controller, "Continue");
                }
                var log = account.Attempts.Values.Single().Log;
                Assert.That(log.Source, Is.EqualTo("classroom"), id);
                Assert.That(log.AssignmentId, Is.EqualTo(assignment), id);
                Assert.That(log.Events.Last().Kind, Is.EqualTo("completed"), id);
            }
        }

        [UnityTest]
        public IEnumerator MatrixTraversalDemosKeepLabelsVisibleAndReuseTheBoardWhenSeeking()
        {
            _listener = new GameObject("Matrix demo audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in new[] { "matrix-bfs", "matrix-dfs", "matrix-spiral" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyServerCompletions(new[] { lesson });
                var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Demo);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "MatrixLesson");
                var start = (MatrixExercise)Field(controller, "_round");
                Assert.That(controller.GetComponentsInChildren<RectTransform>(true)
                    .Single(item => item.name == "Waiting rail").gameObject.activeInHierarchy, Is.EqualTo(start.IsWalk));
                Assert.That(start.Rows, Is.EqualTo(start.Columns));
                var graph = start.Graph;
                if (start.IsWalk) Assert.That(graph, Is.Not.Null);
                var view = Field(controller, "_view");
                var cells = (Button[])Field(view, "_cells");
                Assert.That(cells[1].GetComponentInChildren<TMP_Text>(true).text,
                    Is.EqualTo(start.IsWalk ? "B" : start.ValueAt(1).ToString()), lesson);
                Assert.That(((Image)Field(view, "_goalIcon")).gameObject.activeSelf, Is.EqualTo(start.IsWalk));
                var frames = (Array)Field(controller, "_demoFrames");
                Call(controller, "SeekDemo", frames.Length - 1);
                var end = (MatrixExercise)Field(controller, "_round");
                Assert.That(end.Finished, Is.True);
                if (graph != null) Assert.That(end.Graph, Is.SameAs(graph));
                if (end.UsesBranchStack) Assert.That(end.CompletedActions, Is.GreaterThan(end.VisitedCells().Count()));
                Call(controller, "SeekDemo", 0);
                var rewind = (MatrixExercise)Field(controller, "_round");
                if (graph != null) Assert.That(rewind.Graph, Is.SameAs(graph));
                Assert.That(rewind.ValueAt(1), Is.EqualTo(start.ValueAt(1)));
                Assert.That(rewind.CompletedActions, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator AssignedCollectionOperationUsesOnlyEasy()
        {
            _listener = new GameObject("Assigned telemetry audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var account = new TestAccount();
            var progress = new ProgressService(new MemoryProgress());
            progress.ApplyLessonRules(new[] { new LessonRule { Id = "stack-push", Published = true, Difficulty = "Easy" } });
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            string assignment = Guid.NewGuid().ToString("D");
            services.SelectLesson("stack-push", "Stack Push", LearningMode.Challenge, assignment);
            Object.FindAnyObjectByType<LearningSceneEntry>().Initialize(services);
            yield return null;
            var log = account.Attempts.Values.Single().Log;
            Assert.That(log.ServerChallengeId, Is.EqualTo(account.Issued.ToString("D")));
            Assert.That(log.Difficulty, Is.EqualTo("easy"));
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
                var account = new TestAccount { CollectionDeck = deck, CollectionTimeLimit = 45 };
                var lesson = CollectionExercise.LessonId(operation);
                string assignment = Guid.NewGuid().ToString("D");
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, TimeLimit = 120 } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("queue-enqueue", "Enqueue", LearningMode.Challenge);
                services.SelectLesson(lesson, lesson, LearningMode.Challenge, assignment);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "CollectionLesson");
                Assert.That(Field(controller, "_deck"), Is.EqualTo(deck));
                Assert.That(Field(controller, "_timeLimit"), Is.EqualTo(45));
                Assert.That(account.Attempts.Values.Single().Log.Difficulty, Is.EqualTo("easy"));

                Set(controller, "_focused", true);
                Set(controller, "_elapsed", 45f);
                yield return null;
                Assert.That(account.Attempts.Values.Single().Log.Events.Last().Kind, Is.EqualTo("timed_out"));
                Assert.That(account.CompletedAssignment, Is.Null);

                Call(controller, "StartChallenge");
                var exercise = (CollectionExercise)Field(controller, "_state");
                CompleteCollectionRound(controller, exercise);
                if (operation == CollectionOperation.Peek) Assert.That(exercise.CopyActions().Length, Is.EqualTo(2 * deck.Length));
                Assert.That(account.CompletedAssignment, Is.EqualTo(assignment));
                progress.CompleteLesson(lesson);
                var view = Field(controller, "_view");
                Call(view, "ShowResult", exercise, 14f, 3, false);
                Assert.That(((Button)Field(Field(view, "_result"), "_algorithm")).gameObject.activeInHierarchy, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator SingleStageMapChallengesOpenTheNextLessonAfterTheCurrentWinIsConfirmed()
        {
            _listener = new GameObject("Collection result audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            var routes = new[]
            {
                ("stack-push", "stack-pop"), ("stack-pop", "stack-peek"), ("stack-peek", "stack-mixed"),
                ("queue-enqueue", "queue-dequeue"), ("queue-dequeue", "queue-peek"), ("queue-peek", "queue-mixed")
            };
            foreach (var (lesson, destination) in routes)
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var progress = new ProgressService(new MemoryProgress());
                var account = new ConfirmingAccount();
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.FindNextCurriculumLesson = (profile, id) => id == lesson && profile.IsCompleted(id) && profile.LessonPublished(destination)
                    ? new LessonLaunch(destination, destination, LearningMode.Challenge) : null;
                if (lesson != "stack-push") progress.CompleteLesson(lesson);
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;

                var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "CollectionLesson");
                var exercise = (CollectionExercise)Field(controller, "_state");
                var view = Field(controller, "_view");
                CompleteCollectionRound(controller, exercise);
                Call(view, "ShowResult", exercise, 14f, 3, false);
                var result = Field(view, "_result");
                var next = (Button)Field(result, "_algorithm");
                var difficulty = (Button)Field(result, "_next");
                var replay = (Button)Field(result, "_retry");
                var later = (Button)Field(result, "_map");

                Assert.That(next.gameObject.activeInHierarchy, Is.False, lesson);
                next.onClick.Invoke();
                Assert.That(services.PendingLesson.LessonId, Is.EqualTo(lesson));
                progress.CompleteLesson(lesson);
                Assert.That(next.gameObject.activeInHierarchy, Is.False, lesson);
                account.SetState(AttemptSyncState.RetryRequired);
                Assert.That(next.gameObject.activeInHierarchy, Is.False, lesson);
                account.SetState(AttemptSyncState.Confirmed);
                Assert.That(next.gameObject.activeInHierarchy, Is.True, lesson);
                Assert.That(difficulty.gameObject.activeInHierarchy, Is.False, lesson);
                Assert.That(next.transform.position.y, Is.EqualTo(replay.transform.position.y).Within(.01f), lesson);
                Assert.That(later.transform.position.y, Is.LessThan(replay.transform.position.y), lesson);
                if (lesson == "stack-push")
                {
                    account.RefreshRules = profile => profile.ApplyLessonRules(new[] { new LessonRule { Id = destination, Published = false } });
                    next.onClick.Invoke();
                    yield return null;
                    Assert.That(services.PendingLesson.LessonId, Is.EqualTo(lesson));
                    Assert.That(next.gameObject.activeInHierarchy, Is.False);
                    account.RefreshRules = null;
                    progress.ApplyLessonRules(new[] { new LessonRule { Id = destination, Published = true } });
                    Assert.That(next.gameObject.activeInHierarchy, Is.True);
                }
                next.onClick.Invoke();
                yield return null;
                Assert.That(services.PendingLesson.LessonId, Is.EqualTo(destination));
            }
        }

        [UnityTest]
        public IEnumerator ARejectedSingleStageReplayOffersRetryEvenWhenTheLessonIsAlreadyComplete()
        {
            _listener = new GameObject("Rejected result audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            progress.CompleteLesson("stack-push");
            var account = new ConfirmingAccount();
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("stack-pop", "Pop", LearningMode.Challenge);
            services.SelectLesson("stack-push", "Push", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "CollectionLesson");
            var exercise = (CollectionExercise)Field(controller, "_state");
            var view = Field(controller, "_view");
            CompleteCollectionRound(controller, exercise);
            Call(view, "ShowResult", exercise, 14f, 3, false);
            account.SetState(AttemptSyncState.Rejected);

            var result = Field(view, "_result");
            Assert.That(((Button)Field(result, "_algorithm")).gameObject.activeInHierarchy, Is.False);
            Assert.That(((Button)Field(result, "_retry")).GetComponentInChildren<TMP_Text>().text, Is.EqualTo("Thử lại"));
        }

        [UnityTest]
        public IEnumerator AdaptiveBubbleWarmupDoesNotLeavePracticeFromACompletedHardResult()
        {
            _listener = new GameObject("Bubble practice audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            for (int level = 0; level < 3; level++) progress.CompleteBubbleLevel(level);
            var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
            services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("selection", "Selection Sort", LearningMode.Challenge);
            services.SelectAdaptiveBubbleWarmup("Bubble Sort");
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            Assert.That(services.PendingLesson.AdaptiveBubbleWarmup, Is.True);
            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "BubbleLesson");
            Assert.That(Field(controller, "_level"), Is.EqualTo(2));
            Call(controller, "ShowResult");
            var result = Field(controller, "_result");
            Assert.That(((Button)Field(result, "_algorithm")).gameObject.activeInHierarchy, Is.False);
            Assert.That(((Button)Field(result, "_next")).gameObject.activeInHierarchy, Is.False);
        }

        [UnityTest]
        public IEnumerator GuestMapHidesAccountFeaturesAndRoutesLockedLessonsToLogin()
        {
            const string map = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            yield return SceneManager.LoadSceneAsync(map, LoadSceneMode.Single);
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            var progress = new ProgressService(new MemoryProgress());
            progress.CompleteBubbleLevel(0, recordGuestPractice: true);
            progress.SetBubbleNextAction(BubbleNextAction.FromGuestResult(0, true, 10, 4, 0));
            var navigation = new NoNavigation();
            var services = new ApplicationServices(progress, navigation, new TestAccount { IsSignedIn = false }, new SilentAudio());
            flow.Initialize(services);
            yield return null;

            Assert.That(((Button)Field(flow, "_notificationAction")).gameObject.activeSelf, Is.False);
            Assert.That(((Button)Field(flow, "_sandboxAction")).gameObject.activeSelf, Is.False);
            Assert.That(Field(flow, "_notificationCount"), Is.EqualTo(0));
            Call(flow, "OpenNotifications");
            Call(flow, "OpenSandbox");
            Assert.That(Field(flow, "_nextActions"), Is.Null);
            Assert.That(Field(flow, "_sandbox"), Is.Null);

            var views = flow.GetComponentsInChildren<MapLessonView>(true);
            var bubble = views.Single(view => view.lessonId == "bubble");
            var selection = views.Single(view => view.lessonId == "selection");
            var popup = (MapLessonPopup)Field(flow, "lessonPopup");
            bubble.GetComponent<Button>().onClick.Invoke();
            Assert.That(popup.challenge.interactable, Is.True);
            selection.GetComponent<Button>().onClick.Invoke();
            Assert.That(selection.diamond.sprite, Is.SameAs(selection.lockedDiamond));
            Assert.That(popup.actions.gameObject.activeSelf, Is.False);
            Assert.That(popup.status.text, Does.Contain("Đăng nhập"));
            popup.infoClose.onClick.Invoke();
            Assert.That(services.OpenLoginOnEntry, Is.True);
            Assert.That(navigation.LastScene, Is.EqualTo(AppScene.Entry));
        }

        private sealed class RecoveringGuestProgress : IProgressStore
        {
            public bool Fail;
            public ProgressSnapshot Saved;
            public ProgressSnapshot Load() => new();
            public void Save(ProgressSnapshot snapshot)
            {
                if (Fail) throw new System.IO.IOException("Guest retry QA");
                Saved = snapshot;
            }
        }

        [UnityTest]
        public IEnumerator SwitchingToDemoRetriesGuestBubbleWinWithoutDuplicatingTheLog()
        {
            _listener = new GameObject("Guest retry audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var store = new RecoveringGuestProgress();
            var progress = new ProgressService(store);
            var account = new TestAccount { IsSignedIn = false };
            var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == "BubbleLesson");
            controller.enabled = false;
            AllLessonsServerTests.Solve(controller, "bubble");
            var round = (BubbleLessonRound)Field(controller, "_round");
            store.Fail = true;
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("IOException: Guest retry QA"));
            Call(controller, "Finish");
            Assert.That(round.NeedsSaveRetry, Is.True);
            store.Fail = false;
            Call(controller, "StartDemo", 0, null);
            Assert.That(Field(controller, "_demo"), Is.True);
            Assert.That(round.NeedsSaveRetry, Is.False);
            Assert.That(store.Saved.bubbleLevels, Is.EqualTo(1));
            var log = account.GuestBubbleAttempts.Values.Single().Log;
            Assert.That(log.Events.Count(item => item.Kind == "completed"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GuestCanFinishAllThreeBubbleLevelsAndThenSignIn()
        {
            _listener = new GameObject("Guest Bubble audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            var navigation = new NoNavigation();
            var account = new TestAccount { IsSignedIn = false };
            var services = new ApplicationServices(progress, navigation, account, new SilentAudio());
            services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("selection", "Selection Sort", LearningMode.Challenge);
            services.SelectLesson("bubble", "Bubble Sort", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == "BubbleLesson");
            // Giải mọi lượt tại thời điểm bắt đầu của chúng, bất kể độ dài khung hình.
            controller.enabled = false;
            for (int level = 0; level < 3; level++)
            {
                Assert.That(Field(controller, "_level"), Is.EqualTo(level));
                AllLessonsServerTests.Solve(controller, "bubble");
                Call(controller, "Finish");
                Call(controller, "ShowResult");
                Assert.That(progress.IsBubbleLevelCompleted(level), Is.True);
                var buttons = controller.GetComponentsInChildren<Button>();
                Assert.That(buttons.Any(button => button.name == "Thuật toán tiếp theo"), Is.False);
                buttons.Single(button => button.name == (level == 2 ? "Gợi ý" : "Tăng độ khó")).onClick.Invoke();
            }
            Assert.That(services.OpenLoginOnEntry, Is.True);
            Assert.That(navigation.LastScene, Is.EqualTo(AppScene.Entry));
            Assert.That(account.Bubble, Is.Null);
            Assert.That(account.GuestBubbleAttempts.Count, Is.EqualTo(3));
            var guestTrial = progress.GuestBubbleTrialForRegistration();
            Assert.That(guestTrial.CompletedLevels, Is.EqualTo(7));
            foreach (var attempt in account.GuestBubbleAttempts.Values)
            {
                var completed = attempt.Log.Events.Last();
                Assert.That(attempt.Log.GuestTrialId, Is.EqualTo(guestTrial.Id));
                Assert.That(completed.Kind, Is.EqualTo("completed"));
                Assert.That(completed.ClientTimeScore, Is.EqualTo(1000));
            }
        }

        [UnityTest]
        public IEnumerator GuestCannotOpenANonBubbleLessonDirectly()
        {
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(),
                new TestAccount { IsSignedIn = false }, new SilentAudio());
            services.SelectLesson("matrix-bfs", "BFS trên lưới", LearningMode.Demo);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            Assert.That(Field(entry, "_lessonContent"), Is.Null);
            Assert.That(services.CanAccessLesson(new LessonLaunch("bubble", "Bubble Sort", LearningMode.Challenge,
                adaptiveBubbleWarmup: true)), Is.False);
        }

        [UnityTest]
        public IEnumerator CombinedCollectionLessonsAppearOnTheMapAndUnlockAfterTheirOperations()
        {
            const string map = "Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity";
            yield return SceneManager.LoadSceneAsync(map, LoadSceneMode.Single);
            var flow = Object.FindAnyObjectByType<WorldMapFlow>();
            var progress = new ProgressService(new MemoryProgress());
            flow.Initialize(new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio()));
            var catalog = (CurriculumCatalog)Field(flow, "catalog");
            foreach (string id in new[] { "stack-mixed", "queue-mixed" })
            {
                var lessons = catalog.topics.SelectMany(topic => topic.lessons).ToArray();
                var definition = lessons.Single(lesson => lesson.id == id);
                var route = flow.GetComponentsInChildren<MapLessonView>(true).Single(lesson => lesson.lessonId == id);
                Assert.That(catalog.CanPlayLesson(progress, definition), Is.False);
                progress.ApplyServerCompletions(lessons.TakeWhile(lesson => lesson.id != id).Select(lesson => lesson.id));
                Assert.That(catalog.CanPlayLesson(progress, definition), Is.True);
                route.GetComponent<Button>().onClick.Invoke();
                Assert.That(Field(flow, "_selectedLesson"), Is.EqualTo(id));
            }
        }

        [UnityTest]
        public IEnumerator MixedCollectionsUseFramedRowsAndProgressThroughTheResult()
        {
            foreach (string lesson in new[] { "stack-mixed", "queue-mixed" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, Difficulty = "Easy" } });
                var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
                services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("tree-basics", "Tree Basics", LearningMode.Challenge);
                services.SelectLesson(lesson, lesson == "queue-mixed" ? "Queue · Tổng hợp" : "Stack · Tổng hợp", LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == "CollectionMixedLesson");
                controller.enabled = false;
                yield return null;
                Set(controller, "_focused", true);
                var host = (RectTransform)controller.transform;
                host.anchorMin = host.anchorMax = new Vector2(.5f, .5f);
                var levels = (Image[])Field(controller, "_levels");
                var next = (Button)Field(Field(controller, "_result"), "_next");
                var actions = (Button[])Field(controller, "_actions");
                var cards = (Image[])Field(controller, "_cards");
                var tray = (Image)Field(controller, "_trayRail");
                var clock = (TMP_Text)Field(controller, "_status");
                var result = Field(controller, "_result");
                var nextAlgorithm = (Button)Field(result, "_algorithm");
                var timeScore = (TMP_Text)Field(result, "_timeScore");
                var callout = (TMP_Text)Field(controller, "_callout");
                var expectedLabels = lesson == "queue-mixed"
                    ? new[] { "ENQUEUE", "DEQUEUE", "PEEK" }
                    : new[] { "PUSH", "POP", "PEEK" };
                bool english = GameLanguage.IsEnglish;
                try
                {
                    GameLanguage.Select(false);
                    string[] Labels() => actions.Select(action =>
                    {
                        var label = action.GetComponentInChildren<TMP_Text>();
                        return label.textPreprocessor.PreprocessText(label.text);
                    }).ToArray();
                    Assert.That(Labels(), Is.EqualTo(lesson == "queue-mixed"
                        ? new[] { "THÊM VÀO HÀNG", "LẤY KHỎI HÀNG", "XEM PHẦN TỬ" }
                        : new[] { "THÊM VÀO ĐỈNH", "LẤY KHỎI ĐỈNH", "XEM PHẦN TỬ" }));
                    GameLanguage.Select(true);
                    Assert.That(Labels(), Is.EqualTo(expectedLabels));
                }
                finally { GameLanguage.Select(english); }

                for (int level = 0; level < levels.Length; level++)
                {
                    yield return null;
                    Call(controller, "Tick", 0f);
                    var board = (CollectionMixedExercise)Field(controller, "_board");
                    Assert.That(board.Level, Is.EqualTo(level));
                    Assert.That(board.Cards, Has.Count.EqualTo(CollectionMixedExercise.InputSize(level)));
                    Assert.That(levels.Select(ProgressMarkIsGreen), Is.EqualTo(levels.Select((_, i) => i < level)));
                    Assert.That(levels[level].transform.Find("Current challenge stage"), Is.Not.Null);
                    Assert.That(levels.All(mark => !mark.raycastTarget && mark.GetComponent<Selectable>() == null &&
                        mark.GetComponentInChildren<TMP_Text>(true) == null), Is.True);
                    Assert.That(next.gameObject.activeInHierarchy, Is.False);
                    next.onClick.Invoke();
                    Assert.That(Field(controller, "_board"), Is.SameAs(board));
                    Assert.That(clock.text, Does.Contain("<b>1000 điểm</b>"));

                    foreach (var size in new[] { new Vector2(1280, 720), new Vector2(390, 780), new Vector2(390, 420) })
                    {
                        host.sizeDelta = size;
                        yield return null;
                        Call(controller, "Tick", 0f);
                        Assert.That(levels.All(mark => mark.rectTransform.rect.size == new Vector2(44, 12)), Is.True);
                        var tube = (Rect)Field(controller, board.Queue ? "_queueBounds" : "_stackBounds");
                        var active = cards.Where(card => card.gameObject.activeSelf).Select(card => BoundsOf(card.rectTransform)).ToArray();
                        Assert.That(active, Has.Length.EqualTo(board.Cards.Count));
                        Assert.That(active.All(card => tube.Contains(card.min) && tube.Contains(card.max)), Is.True);
                        Assert.That(actions.All(button => !BoundsOf((RectTransform)button.transform).Overlaps(tube)), Is.True);
                        if (board.Queue)
                        {
                            Assert.That(active.All(card => Mathf.Approximately(card.center.y, tube.center.y)), Is.True);
                            Assert.That(active.Select(card => card.x), Is.Ordered);
                            var front = (TMP_Text)Field(controller, "_queueFront");
                            var rear = (TMP_Text)Field(controller, "_queueRear");
                            Assert.That(BoundsOf(front.rectTransform).xMax, Is.LessThanOrEqualTo(BoundsOf(rear.rectTransform).xMin));
                            Assert.That(BoundsOf(tray.rectTransform).yMin, Is.GreaterThan(tube.yMax));
                        }
                        else
                        {
                            Assert.That(active.All(card => Mathf.Approximately(card.center.x, tube.center.x)), Is.True);
                            Assert.That(active.Select(card => card.y), Is.Ordered);
                            Assert.That(BoundsOf(tray.rectTransform).xMax, Is.LessThan(tube.xMin));
                        }
                    }

                    Call(controller, "Tick", 1f);
                    Assert.That(clock.text, Does.Contain("<b>996 điểm</b>"));
                    Call(controller, "Tick", 149f);
                    Assert.That(clock.text, Does.Contain("<b>500 điểm</b>"));
                    AllLessonsServerTests.SolveMixed(controller);
                    Assert.That(callout.gameObject.activeSelf, Is.True);
                    Assert.That(callout.text, Is.EqualTo(CollectionExercise.ActionName(board.Add) + "()"));
                    Assert.That(next.gameObject.activeInHierarchy, Is.False);
                    Vector2 calloutStart = callout.rectTransform.anchoredPosition;
                    Set(controller, "_calloutElapsed", .3f);
                    Call(controller, "Tick", 0f);
                    if (board.Queue)
                    {
                        Assert.That(callout.rectTransform.anchoredPosition.x, Is.GreaterThan(calloutStart.x));
                        Assert.That(callout.rectTransform.anchoredPosition.y, Is.EqualTo(calloutStart.y).Within(.01f));
                    }
                    else Assert.That(callout.rectTransform.anchoredPosition.y, Is.GreaterThan(calloutStart.y));
                    Assert.That(callout.alpha, Is.GreaterThan(0));
                    Set(controller, "_calloutElapsed", .72f);
                    Call(controller, "Tick", 0f);
                    Assert.That(callout.gameObject.activeSelf, Is.False);
                    Assert.That(timeScore.gameObject.activeInHierarchy, Is.False);
                    Call(controller, "AnimateChallengeFeedback", 1f);
                    Call(controller, "AnimateChallengeFeedback", 2f);
                    Assert.That(timeScore.text, Is.EqualTo("Điểm: 500"));
                    Assert.That(((TMP_Text)Field(result, "_mistakes")).text, Is.EqualTo($"Số lỗi: {board.Mistakes}"));
                    Call(controller, "Tick", 50f);
                    Assert.That(timeScore.text, Is.EqualTo("Điểm: 500"));
                    Assert.That(nextAlgorithm.gameObject.activeInHierarchy, Is.False);
                    progress.ApplyServerMixedLevels(new Dictionary<string, string[]>
                    {
                        [lesson] = Enumerable.Range(0, level + 1).Select(CollectionMixedExercise.Difficulty).ToArray()
                    });
                    Assert.That(levels.Select(ProgressMarkIsGreen), Is.EqualTo(levels.Select((_, i) => i <= level)));
                    Assert.That(nextAlgorithm.gameObject.activeInHierarchy, Is.EqualTo(level == 2));
                    Assert.That(next.gameObject.activeInHierarchy, Is.EqualTo(level < 2));
                    if (level < 2) next.onClick.Invoke();
                }
            }
        }

        private static bool ProgressMarkIsGreen(Image mark)
        {
            Color color = mark.transform.Find("Fill").GetComponent<Image>().color;
            return color.g > color.r && color.g > color.b;
        }

        [UnityTest]
        public IEnumerator ChallengeHeaderKeepsSavedWinsAndPointsAtTheCurrentStage(
            [Values("selection", "stack-pop")] string id)
        {
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var progress = new ProgressService(new MemoryProgress());
            bool single = id == "stack-pop";
            if (single) progress.ApplyServerCompletions(new[] { id });
            else progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { [id] = new[] { "easy", "hard" } });
            var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
            int active = single ? 0 : 1;
            services.SelectLesson(id, id, LearningMode.Challenge, bubbleLevel: active);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            var marks = entry.GetComponentsInChildren<Image>().Where(image => image.name.StartsWith("Challenge progress "))
                .OrderBy(image => image.name).ToArray();
            Assert.That(marks.Length, Is.EqualTo(single ? 1 : 3));
            Assert.That(marks.Select(ProgressMarkIsGreen), Is.EqualTo(single ? new[] { true } : new[] { true, false, true }));
            var pointer = entry.GetComponentsInChildren<Image>().Single(image => image.name == "Current challenge stage");
            Assert.That(pointer.transform.parent, Is.EqualTo(marks[active].transform));
            Assert.That(pointer.color, Is.EqualTo(Color.black));
            Assert.That(pointer.raycastTarget, Is.False);

            if (!single)
            {
                progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { [id] = new[] { "medium" } });
                Assert.That(marks.All(ProgressMarkIsGreen), Is.True);
                var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(c => c.GetType().Name == "SelectionLesson");
                var restart = (Button)Field(controller, "_restart");
                restart.onClick.Invoke();
                yield return null;
                Assert.That(marks.All(ProgressMarkIsGreen), Is.True);
                Assert.That(pointer.transform.parent, Is.EqualTo(marks[active].transform));
            }
        }

        [UnityTest]
        public IEnumerator ReplayingCompletedMatrixOnlyOffersNextAlgorithmAfterStageThree()
        {
            _listener = new GameObject("Matrix replay audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);

            var progress = new ProgressService(new MemoryProgress());
            progress.CompleteLesson("matrix");
            var services = new ApplicationServices(progress, new NoNavigation(), new TestAccount(), new SilentAudio());
            services.FindNextCurriculumLesson = (_, _) => new LessonLaunch("matrix-transpose", "Matrix Transpose", LearningMode.Challenge);
            services.SelectLesson("matrix", "Row-by-row Traversal", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(component => component.GetType().Name == "MatrixLesson");
            Call(controller, "OnApplicationFocus", true);
            var view = Field(controller, "_view");
            var cells = (Button[])Field(view, "_cells");
            string CellLabel(int index) => cells[index].GetComponentInChildren<TMP_Text>(true).text;
            var result = Field(view, "_result");
            var difficulty = (Button)Field(result, "_next");
            var nextAlgorithm = (Button)Field(result, "_algorithm");

            for (int stage = 0; stage < 3; stage++)
            {
                var round = (MatrixExercise)Field(controller, "_round");
                Assert.That(round.Stage, Is.EqualTo(stage));
                if (stage == 2)
                {
                    Assert.That(Enumerable.Range(0, round.CellCount).Select(CellLabel), Is.All.EqualTo("?"));
                    cells[1].onClick.Invoke();
                    Assert.That(round.CompletedActions, Is.Zero);
                    Assert.That(CellLabel(1), Is.EqualTo("?"));
                    cells[0].onClick.Invoke();
                    Assert.That(round.CompletedActions, Is.EqualTo(1));
                    Assert.That(CellLabel(0), Is.EqualTo(round.ValueAt(0).ToString()));
                    Assert.That(CellLabel(1), Is.EqualTo("?"));
                }
                else Assert.That(Enumerable.Range(0, round.CellCount).Select(CellLabel), Has.None.EqualTo("?"));
                while (!round.PhaseComplete) round.StepCorrect();
                Call(controller, "ShowCompletionResult");
                Assert.That(nextAlgorithm.gameObject.activeInHierarchy, Is.EqualTo(stage == 2));
                Assert.That(difficulty.gameObject.activeInHierarchy, Is.EqualTo(stage < 2));
                if (stage < 2)
                {
                    Assert.That(difficulty.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(stage == 0 ? "Chơi mức Thường" : "Chơi mức Khó"));
                    difficulty.onClick.Invoke();
                }
            }
        }

        [UnityTest]
        public IEnumerator MixedCollectionCardsKeepOneSizeAndClearTheirNeighborsDuringTransfers()
        {
            _listener = new GameObject("Collection layout audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            var viewports = new[] { new Vector2(1708, 963), new Vector2(1280, 720), new Vector2(390, 780),
                new Vector2(390, 420), new Vector2(844, 390) };
            foreach (string lesson in new[] { "stack-mixed", "queue-mixed" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(), new TestAccount(), new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;

                var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "CollectionMixedLesson");
                Set(controller, "_focused", true);
                var host = (RectTransform)controller.transform;
                host.anchorMin = host.anchorMax = new Vector2(.5f, .5f);
                var tubeCards = (Image[])Field(controller, "_cards");
                var trayCards = (Image[])Field(controller, "_trayCards");
                var movingCard = (Image)Field(controller, "_movingCard");
                var actions = (Button[])Field(controller, "_actions");
                var rail = (Image)Field(controller, "_trayRail");
                var trayLabel = (TMP_Text)Field(controller, "_supply");
                string context = lesson;
                float size = 0;

                Rect[] StationaryCards() => tubeCards.Concat(trayCards)
                    .Where(card => card.gameObject.activeSelf && card.enabled).Select(card => BoundsOf(card.rectTransform)).ToArray();

                void CheckGeometry(bool moving)
                {
                    var stationary = StationaryCards();
                    var occupied = moving ? stationary.Append(BoundsOf(movingCard.rectTransform)).ToArray() : stationary;
                    var obstacles = actions.Select(button => BoundsOf((RectTransform)button.transform)).Append(BoundsOf(rail.rectTransform))
                        .Append(BoundsOf(trayLabel.rectTransform));
                    var stage = ((RectTransform)movingCard.transform.parent).rect;
                    foreach (var card in occupied)
                    {
                        Assert.That(card.width, Is.EqualTo(size).Within(.02f), context);
                        float aspect = lesson == "stack-mixed" ? CollectionLessonView.StackCardAspect : 1f;
                        Assert.That(card.height, Is.EqualTo(size * aspect).Within(.02f), context);
                        Assert.That(card.xMin >= -.02f && card.yMin >= -.02f && card.xMax <= stage.width + .02f &&
                            card.yMax <= stage.height + .02f, Is.True, $"{context} offstage: {card}");
                        Assert.That(obstacles.Any(card.Overlaps), Is.False, $"{context} control collision: {card}");
                    }
                    for (int i = 0; i < occupied.Length; i++)
                        for (int j = i + 1; j < occupied.Length; j++)
                            Assert.That(occupied[i].Overlaps(occupied[j]), Is.False,
                                $"{context} overlapping cards: {occupied[i]} and {occupied[j]}");
                }

                void CheckTransfer()
                {
                    Assert.That(movingCard.gameObject.activeSelf, Is.True, context);
                    bool queueShifts = lesson == "queue-mixed" && tubeCards[0].isActiveAndEnabled;
                    float firstX = 0, halfwayX = 0;
                    for (int step = 0; step < 22; step++)
                    {
                        Set(controller, "_travel", step * .02f);
                        Call(controller, "LayoutMovingCard");
                        CheckGeometry(true);
                        if (step == 0) firstX = BoundsOf(tubeCards[0].rectTransform).center.x;
                        if (step == 11) halfwayX = BoundsOf(tubeCards[0].rectTransform).center.x;
                    }
                    Call(controller, "AnimateChallengeFeedback", 1f);
                    Assert.That(movingCard.gameObject.activeSelf, Is.False, context);
                    CheckGeometry(false);
                    if (queueShifts)
                    {
                        float endX = BoundsOf(tubeCards[0].rectTransform).center.x;
                        Assert.That(firstX, Is.GreaterThan(endX + 1), context);
                        Assert.That(halfwayX, Is.EqualTo((firstX + endX) / 2).Within(.03f), context);
                    }
                }

                foreach (var viewport in viewports)
                for (int level = 0; level < 3; level++)
                {
                    host.sizeDelta = viewport;
                    Canvas.ForceUpdateCanvases();
                    Call(controller, "StartRound", level);
                    var board = (CollectionMixedExercise)Field(controller, "_board");
                    context = $"{lesson}, level {level}, {viewport}";
                    size = StationaryCards()[0].width;
                    CheckGeometry(false);
                    var tube = (Rect)Field(controller, board.Queue ? "_queueBounds" : "_stackBounds");
                    Assert.That(StationaryCards().All(card => tube.Contains(card.min) && tube.Contains(card.max)), Is.True, context);
                    foreach (string label in board.Queue ? new[] { "_queueFront", "_queueRear" } : new[] { "_stackTop", "_stackBottom" })
                    {
                        var labelBounds = BoundsOf(((TMP_Text)Field(controller, label)).rectTransform);
                        Assert.That(StationaryCards().Any(labelBounds.Overlaps), Is.False, context);
                    }
                    Call(controller, "Act", board.Peek);
                    CheckGeometry(false);
                    while (board.Cards.Count > 0)
                    {
                        Call(controller, "Act", board.Remove);
                        CheckTransfer();
                    }
                    while (board.Tray.Count > 0)
                    {
                        // Include transfers that close a gap in the middle and wrap cards between rows.
                        int slot = level == 0 ? board.Tray.Count - 1 : level == 1 ? board.Tray.Count / 2 : 0;
                        trayCards[slot].GetComponent<Button>().onClick.Invoke();
                        Call(controller, "AnimateChallengeFeedback", .12f);
                        CheckGeometry(false);
                        Call(controller, "Act", board.Add);
                        CheckTransfer();
                    }
                }
                context = lesson + " resized during removal";
                Call(controller, "StartRound", 2);
                var resizedBoard = (CollectionMixedExercise)Field(controller, "_board");
                Call(controller, "Act", resizedBoard.Remove);
                Set(controller, "_travel", .22f);
                host.sizeDelta = new Vector2(390, 780);
                Call(controller, "Layout");
                size = StationaryCards()[0].width;
                CheckGeometry(true);
                CheckTransfer();
            }
        }

        [UnityTest]
        public IEnumerator SingleOperationCollectionCardsUseTheSameSizeAtRestAndInMotion()
        {
            _listener = new GameObject("Collection operations audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in Lessons.Where(id => CollectionExercise.OperationFor(id).HasValue))
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount();
                var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "CollectionLesson");
                var view = Field(controller, "_view");
                var cards = (Image[])Field(view, "_tiles");
                var ghost = (Image)Field(view, "_ghost");
                var action = (Button)Field(view, "_mainAction");
                var rail = (Image)Field(view, "_rail");
                var host = (RectTransform)controller.transform;
                host.anchorMin = host.anchorMax = new Vector2(.5f, .5f);
                foreach (var viewport in new[] { new Vector2(1708, 963), new Vector2(1280, 720), new Vector2(390, 780),
                    new Vector2(390, 420), new Vector2(844, 390) })
                {
                    host.sizeDelta = viewport;
                    Call(controller, "StartChallenge");
                    var state = (CollectionExercise)Field(controller, "_state");
                    var deck = (int[])Field(controller, "_deck");
                    Vector2 size = cards[0].rectTransform.rect.size;
                    Assert.That(size.y / size.x, Is.EqualTo(lesson.StartsWith("stack-", StringComparison.Ordinal)
                        ? CollectionLessonView.StackCardAspect : 1f).Within(.001f), lesson);
                    var stage = ((RectTransform)ghost.transform.parent).rect;
                    string context = $"{lesson} {viewport}";
                    Set(controller, "_focused", true);
                    for (int step = 0; step < state.TotalSteps && !state.Finished; step++)
                    {
                        var operation = state.NextDemoOperation;
                        Call(view, "RenderBoard", state, deck, true, operation);
                        if (lesson.StartsWith("stack-", StringComparison.Ordinal))
                        {
                            foreach (string field in new[] { "_top", "_bottom" })
                            {
                                var label = (TMP_Text)Field(view, field);
                                label.ForceMeshUpdate();
                                var bounds = BoundsOf(label.rectTransform);
                                Assert.That(label.textInfo.lineCount, Is.EqualTo(1), $"{context} {field}");
                                Assert.That(label.fontSize, Is.GreaterThanOrEqualTo(16), $"{context} {field}");
                                Assert.That(label.GetPreferredValues(label.text).x, Is.LessThanOrEqualTo(bounds.width),
                                    $"{context} {field}");
                                Assert.That(bounds.xMin >= 0 && bounds.yMin >= 0 && bounds.xMax <= stage.width &&
                                    bounds.yMax <= stage.height, Is.True, $"{context} {field}: {bounds}");
                            }
                        }
                        var still = cards.Where(card => card.gameObject.activeSelf).Select(card => BoundsOf(card.rectTransform)).ToArray();
                        Rect button = BoundsOf((RectTransform)action.transform), tray = BoundsOf(rail.rectTransform);
                        Assert.That(still.All(card => Vector2.Distance(card.size, size) < .02f && !card.Overlaps(button) && !card.Overlaps(tray)),
                            Is.True, context);
                        for (int i = 0; i < still.Length; i++)
                            for (int j = i + 1; j < still.Length; j++)
                                Assert.That(still[i].Overlaps(still[j]), Is.False, context);
                        for (int sample = 0; sample <= 20; sample++)
                        {
                            Call(view, "Motion", operation, state, deck, false, sample / 20f);
                            if (CollectionExercise.IsPeek(operation)) continue;
                            Assert.That(ghost.gameObject.activeSelf, Is.True, context);
                            var moving = BoundsOf(ghost.rectTransform);
                            Assert.That(Vector2.Distance(moving.size, size), Is.LessThan(.02f), context);
                            Assert.That(moving.xMin >= -.02f && moving.yMin >= -.02f && moving.xMax <= stage.width + .02f &&
                                moving.yMax <= stage.height + .02f, Is.True, $"{context} offstage: {moving}");
                            Assert.That(still.Any(moving.Overlaps) || moving.Overlaps(button) || moving.Overlaps(tray), Is.False,
                                $"{context} card on path: {moving}");
                        }
                        Call(controller, "Act", operation);
                        Assert.That(state.Steps, Is.EqualTo(step + 1), context);
                        Call(controller, "Land", operation);
                    }
                    Assert.That(state.Finished, Is.True, context);
                }
            }
        }

        private static Rect BoundsOf(RectTransform rect) =>
            new Rect(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.rect.width, rect.rect.height);

        [UnityTest]
        public IEnumerator MixedCollectionDemosCanStepBackAndPlayWithoutUploading()
        {
            foreach (string lesson in new[] { "stack-mixed", "queue-mixed" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount();
                var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Demo);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>()
                    .Single(component => component.GetType().Name == "CollectionMixedLesson");
                Set(controller, "_focused", true);
                var controls = controller.GetComponentsInChildren<Button>();
                var previous = controls.Single(button => button.name == "Previous step");
                var play = controls.Single(button => button.name == "Play demo");
                var next = controls.Single(button => button.name == "Next step");
                var numbers = (TMP_Text[])Field(controller, "_numbers");
                var board = (CollectionMixedExercise)Field(controller, "_board");
                var narration = (TMP_Text)Field(controller, "_goal");
                int firstMove = CollectionLessonView.DemoIntroCount + 1;
                Assert.That(numbers.Take(board.Capacity).Select(number => number.text), Is.All.EqualTo("?"));
                Assert.That(narration.text, Does.Contain(board.Queue ? "Front" : "Top"));
                for (int step = 0; step < firstMove - 1; step++) next.onClick.Invoke();
                Assert.That(numbers[0].text, Is.EqualTo("?"));
                next.onClick.Invoke();
                Assert.That(Field(controller, "_demoStep"), Is.EqualTo(firstMove));
                Assert.That(numbers[0].text, Is.EqualTo(board.Values[board.EndIndex].ToString()));
                Assert.That(numbers.Skip(1).Take(board.Capacity - 1).Select(number => number.text), Is.All.EqualTo("?"));
                previous.onClick.Invoke();
                Assert.That(Field(controller, "_demoStep"), Is.EqualTo(firstMove - 1));
                Assert.That(((CollectionMixedExercise)Field(controller, "_board")).Tray, Is.Empty);
                Assert.That(numbers[0].text, Is.EqualTo("?"));
                play.onClick.Invoke();
                Set(controller, "_demoDelay", 0f);
                Call(controller, "Update");
                Assert.That(Field(controller, "_demoStep"), Is.EqualTo(firstMove));
                play.onClick.Invoke();
                Assert.That(Field(controller, "_demoPlaying"), Is.False);
                for (int step = 0; step < CollectionMixedDemo.Moves(board.Queue).Count; step++) next.onClick.Invoke();
                Assert.That(((CollectionMixedExercise)Field(controller, "_board")).Finished, Is.True);
                Assert.That(account.Attempts, Is.Empty);
                Assert.That(((Button)Field(Field(controller, "_result"), "_next")).gameObject.activeInHierarchy, Is.False);
                Assert.That(GameLanguage.Text(play.GetComponentInChildren<TMP_Text>().text),
                    Is.EqualTo(GameLanguage.Text("Tự mình thử")));
                previous.onClick.Invoke();
                Assert.That(previous.interactable, Is.True);
                next.onClick.Invoke();
                next.onClick.Invoke();
                Assert.That(Field(controller, "_demoStep"), Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator MixedCollectionsAutomaticallyFinishAfterAllCardsAreInOrder()
        {
            foreach (string lesson in new[] { "stack-mixed", "queue-mixed" })
            foreach (string order in new[] { SortDirection.Ascending, SortDirection.Descending })
            foreach (int level in new[] { 0, 2 })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                int count = CollectionMixedExercise.InputSize(level);
                var account = new TestAccount
                {
                    MixedInput = new[] { 12, 1, 17, 10, 9, 7, 5, 14 }.Take(count).ToArray(),
                    MixedOrder = order
                };
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyLessonRules(new[] { new LessonRule
                    { Id = lesson, Published = true, Difficulty = level == 2 ? "Hard" : "Easy" } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>()
                    .Single(component => component.GetType().Name == "CollectionMixedLesson");
                Set(controller, "_focused", true);
                var board = (CollectionMixedExercise)Field(controller, "_board");
                Assert.That(board.Level, Is.EqualTo(level));
                Assert.That(board.Values, Is.EqualTo(account.MixedInput));
                var tray = (Image[])Field(controller, "_trayCards");
                var cards = (Image[])Field(controller, "_cards");
                var numbers = (TMP_Text[])Field(controller, "_numbers");
                var trayNumbers = (TMP_Text[])Field(controller, "_trayNumbers");
                var result = Field(controller, "_result");
                var overlay = (RectTransform)Field(result, "_overlay");
                var movingCard = (Image)Field(controller, "_movingCard");
                var movingNumber = (TMP_Text)Field(controller, "_movingNumber");
                string direction = order == SortDirection.Ascending ? "từ nhỏ đến lớn" : "từ lớn đến nhỏ";
                var goal = (TMP_Text)Field(controller, "_goal");
                Assert.That(goal.text, Does.Contain($"Xếp đủ {count} thẻ " + direction));
                Assert.That(goal.text, Does.Contain(board.Queue ? "từ đầu đến cuối hàng" : "từ đỉnh xuống đáy"));
                Assert.That(cards.All(card => card.GetComponent<Button>() == null), Is.True);
                Assert.That(goal.text, Does.Contain("PEEK"));
                Assert.That(numbers.Take(count).Select(number => number.text), Is.All.EqualTo("?"));
                Assert.That(board.Tray, Is.Empty);
                int end = board.EndIndex;
                Call(controller, "Act", board.Remove);
                Assert.That(board.Tray, Is.EqualTo(new[] { end }));
                Assert.That(movingCard.gameObject.activeSelf, Is.True);
                Assert.That(movingNumber.text, Is.EqualTo("?"));
                Assert.That(trayNumbers[0].text, Is.EqualTo("?"));
                Assert.That(tray[0].enabled, Is.False);
                Call(controller, "AnimateChallengeFeedback", 1f);
                Assert.That(movingCard.gameObject.activeSelf, Is.False);
                Assert.That(tray[0].enabled, Is.True);

                int[] remaining = board.Cards.ToArray();
                int revealed = board.EndIndex;
                ((Button[])Field(controller, "_actions"))[2].onClick.Invoke();
                Assert.That(board.Cards, Is.EqualTo(remaining));
                Assert.That(numbers[0].text, Is.EqualTo(board.Values[revealed].ToString()));
                Assert.That(numbers.Skip(1).Take(count - 2).Select(number => number.text), Is.All.EqualTo("?"));
                Assert.That(trayNumbers[0].text, Is.EqualTo("?"));
                float rest = BoundsOf(tray[0].rectTransform).y;
                var pointer = new PointerEventData(EventSystem.current);
                ExecuteEvents.Execute(tray[0].gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                Call(controller, "LayoutHighlights");
                var hoverCorners = (Image)Field(controller, "_hoverCorners");
                Assert.That(hoverCorners.gameObject.activeSelf, Is.True);
                Assert.That(hoverCorners.transform.parent, Is.EqualTo(tray[0].transform));
                ExecuteEvents.Execute(tray[0].gameObject, pointer, ExecuteEvents.pointerExitHandler);
                tray[0].GetComponent<Button>().onClick.Invoke();
                Call(controller, "AnimateChallengeFeedback", .12f);
                Call(controller, "LayoutHighlights");
                Assert.That(BoundsOf(tray[0].rectTransform).y, Is.LessThan(rest));
                Assert.That(((Image)Field(controller, "_selectionCorners")).transform.parent, Is.EqualTo(tray[0].transform));
                Assert.That(hoverCorners.gameObject.activeSelf, Is.False);
                Assert.That(board.Cards, Is.EqualTo(remaining));
                Call(controller, "Act", board.Add);
                Assert.That(board.Cards, Is.EqualTo(remaining.Append(end)));
                Assert.That(movingNumber.text, Is.EqualTo("?"));
                Assert.That(numbers[board.Queue ? 0 : 1].text, Is.EqualTo(board.Values[revealed].ToString()));
                Assert.That(board.Finished, Is.False, "The re-added card must enter the correct end.");

                while (board.Cards.Count > 0)
                {
                    Call(controller, "Act", board.Peek);
                    Call(controller, "Act", board.Remove);
                }
                Assert.That(tray.Count(card => card.gameObject.activeSelf && card.raycastTarget), Is.EqualTo(count));
                Assert.That(trayNumbers.Take(count).Select(number => int.Parse(number.text)),
                    Is.EqualTo(board.Tray.Select(id => board.Values[id])));
                if (level == 2)
                {
                    var host = (RectTransform)controller.transform;
                    host.anchorMin = host.anchorMax = new Vector2(.5f, .5f);
                    host.sizeDelta = new Vector2(390, 420);
                    yield return null;
                    var positions = tray.Take(count).Select(card => BoundsOf(card.rectTransform)).ToArray();
                    Assert.That(positions.Select(rect => rect.y).Distinct().Count(), Is.EqualTo(board.Queue ? 1 : 2));
                    var actions = (Button[])Field(controller, "_actions");
                    Assert.That(positions.All(rect => actions.All(button => !rect.Overlaps(BoundsOf((RectTransform)button.transform)))),
                        Is.True);
                }
                bool increasing = board.Queue == (order == SortDirection.Ascending);
                int[] sorted = Enumerable.Range(0, board.Values.Count)
                    .OrderBy(id => increasing ? board.Values[id] : -board.Values[id]).ToArray();
                foreach (int id in sorted)
                {
                    Assert.That(board.Finished, Is.False, "A sorted subset cannot finish the round.");
                    int slot = Array.IndexOf(board.Tray.ToArray(), id);
                    tray[slot].GetComponent<Button>().onClick.Invoke();
                    Call(controller, "Act", board.Add);
                }
                Assert.That(board.Finished, Is.True);
                Assert.That(board.Mistakes, Is.Zero);
                Assert.That(board.Tray, Is.Empty);
                Assert.That((bool)Field(controller, "_won"), Is.True);
                Assert.That(overlay.gameObject.activeSelf, Is.False);
                Call(controller, "AnimateChallengeFeedback", 1f);
                Call(controller, "AnimateChallengeFeedback", .05f);
                var green = Resources.Load<Sprite>("Bubble/tile-correct");
                Assert.That(cards[0].sprite, Is.EqualTo(green));
                Assert.That(cards[1].sprite, Is.Not.EqualTo(green));
                Assert.That(overlay.gameObject.activeSelf, Is.False);
                Call(controller, "AnimateChallengeFeedback", .13f);
                Assert.That(cards[1].sprite, Is.EqualTo(green));
                Assert.That(cards[2].sprite, Is.Not.EqualTo(green));
                Call(controller, "AnimateChallengeFeedback", 2f);
                Assert.That(cards.Take(count).All(card => card.sprite == green), Is.True);
                Assert.That(overlay.gameObject.activeSelf, Is.True);

                Call(controller, "StartRound", level);
                yield return null;
                Assert.That(numbers.Take(count).Select(number => number.text), Is.All.EqualTo("?"));
            }
        }

        [UnityTest]
        public IEnumerator MixedCollectionsLogTheIssuedBoardWrongAnswerAndAllThreeOperations()
        {
            _listener = new GameObject("Collection telemetry audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in new[] { "stack-mixed", "queue-mixed" })
            {
                foreach (string difficulty in new[] { "Easy", "Medium", "Hard" })
                {
                    yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                    var account = new TestAccount();
                    var progress = new ProgressService(new MemoryProgress());
                    progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, Difficulty = difficulty } });
                    var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                    services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                    var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                    entry.Initialize(services);
                    var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                        .Single(component => component.GetType().Name == "CollectionMixedLesson");
                    controller.enabled = false;
                    yield return null;
                    Set(controller, "_focused", true);
                    var board = (CollectionMixedExercise)Field(controller, "_board");
                    Call(controller, "Act", board.Add);
                    Assert.That(board.Steps, Is.Zero);
                    var callout = (TMP_Text)Field(controller, "_callout");
                    Assert.That(callout.text, Is.EqualTo("Chưa đúng."));
                    Assert.That(((Image)Field(controller, "_rejectionTile")).gameObject.activeSelf, Is.False);
                    Set(controller, "_calloutElapsed", .72f);
                    Call(controller, "Tick", 0f);
                    Assert.That(callout.gameObject.activeSelf, Is.False);
                    Call(controller, "Tick", 150f);
                    AllLessonsServerTests.SolveMixed(controller);
                    var log = account.Attempts.Values.Single().Log;
                    Assert.That(log.Difficulty, Is.EqualTo(difficulty.ToLowerInvariant()));
                    Assert.That(log.ServerChallengeId, Is.EqualTo(account.Issued.ToString("D")));
                    var decisions = log.Events.Where(item => item.Kind == "action").ToArray();
                    Assert.That(decisions[0].ClientOutcome, Is.EqualTo("rejected"));
                    Assert.That(decisions.Skip(1).Select(item => item.Action).Distinct().Count(), Is.EqualTo(3));
                    Assert.That(log.InputSnapshot["sortOrder"].ToObject<string>(), Is.EqualTo(board.Order));
                    Assert.That(decisions.Last().Action, Is.EqualTo(CollectionExercise.ActionName(board.Add)));
                    Assert.That(log.Events.Last().Kind, Is.EqualTo("completed"));
                    Assert.That(log.Events.Last().ClientTimeScore, Is.EqualTo(450));
                    Assert.That(log.Events.Take(log.Events.Count - 1).All(item => !item.ClientTimeScore.HasValue), Is.True);
                }
            }
        }

        [UnityTest]
        public IEnumerator SignedInSortAndSearchUseTheIssuedInputAtEasyAndMedium()
        {
            _listener = new GameObject("Issued input audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in new[] { "selection", "insertion", "merge", "quick", "linear", "binary" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount();
                var progress = new ProgressService(new MemoryProgress());
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == Controller(lesson));
                for (int level = 0; level < 2; level++)
                {
                    if (level > 0) Call(controller, "StartChallenge", level);
                    yield return null;
                    var log = account.Attempts.Values.Last().Log;
                    Assert.That(Field(controller, "_level"), Is.EqualTo(level), lesson);
                    Assert.That(log.Difficulty, Is.EqualTo(BubbleNextAction.DifficultyKey(level)), lesson);
                    Assert.That(log.ServerChallengeId, Is.EqualTo(account.Issued.ToString("D")), lesson);
                    if (lesson is "linear" or "binary")
                    {
                        var state = (SearchRound)Field(controller, "_round");
                        Assert.That(state.Values, Is.EqualTo(account.LastIssued.Input), lesson);
                        Assert.That(state.Target, Is.EqualTo(account.LastIssued.Target), lesson);
                        Assert.That(log.InputSnapshot["values"].ToObject<int[]>(), Is.EqualTo(account.LastIssued.Input));
                    }
                    else
                    {
                        Assert.That(log.InputSnapshot["input"].ToObject<int[]>(), Is.EqualTo(account.LastIssued.Input));
                        Assert.That(log.InputSnapshot["sortOrder"].ToObject<string>(), Is.EqualTo(account.LastIssued.SortOrder));
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator TreeTraversalsUseEveryIssuedRound() => TreeTraversalEvents(0);

        [UnityTest]
        public IEnumerator TreeTraversalsReportManualDecisionsWhenNegotiated() =>
            TreeTraversalEvents(LessonChallenge.ManualTreeActionVersion);

        private IEnumerator TreeTraversalEvents(int actionVersion)
        {
            _listener = new GameObject("Issued tree audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in new[] { "tree-dfs", "tree-bfs" })
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                var account = new TestAccount { TreeActionVersion = actionVersion };
                var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == "TreeLesson");
                var rounds = account.LastIssued.Rounds;
                bool bfs = lesson == "tree-bfs";
                Set(controller, "_focused", true);
                for (int round = 0; round < rounds.Length; round++)
                {
                    var state = (TreeLessonRound)Field(controller, "_state");
                    Assert.That(state.Nodes, Is.EqualTo(rounds[round].Nodes), lesson);
                    var view = Field(controller, "_view");
                    var notice = (TMP_Text)Field(view, "_notice");
                    const string front = "Trên cây, chọn nút ứng với thẻ đầu hàng đợi.";
                    Assert.That(notice.text, Does.StartWith(bfs && state.ManualTraversal ? front : state.Instruction));
                    int firstChild = rounds[round].Order == "right-first" ? 2 : 1;
                    int secondChild = 3 - firstChild;
                    if (bfs)
                    {
                        Assert.That(((TMP_Text)Field(view, "_pendingName")).text, Is.EqualTo("Queue"));
                        Assert.That(state.Pending, Is.EqualTo(new[] { 0 }));
                    }
                    while (!state.Finished)
                    {
                        AssertTreeTraversalRail(view, state.Pending.Count, bfs);
                        var move = state.Expected;
                        int before = state.Lit.Count;
                        if (!bfs && state.ManualTraversal)
                        {
                            var pendingTiles = ((IEnumerable)Field(view, "_pending")).Cast<object>().Take(state.Pending.Count);
                            Assert.That(pendingTiles.Select(tile => ((TMP_Text)tile.GetType().GetField("Number").GetValue(tile)).text),
                                Is.EqualTo(state.Pending.Select(slot => state.Nodes[slot < 0 ? ~slot : slot].ToString())));
                            if (move.Kind == TreeMoveKind.Visit && state.Pending.Last() < 0)
                                Assert.That(notice.text, Does.Contain($"Chọn thẻ {state.Nodes[move.Slot]} ở đỉnh ngăn xếp để ghi vào kết quả."));
                        }
                        if (bfs && state.ManualTraversal)
                        {
                            if (move.Kind == TreeMoveKind.Visit) Assert.That(notice.text, Is.EqualTo(front));
                            else
                            {
                                string side = move.Slot == BinaryTreeSlots.Left(state.Cursor) ? "trái" : "phải";
                                Assert.That(notice.text, Is.EqualTo(state.ChildrenToAdd.Count == 1
                                    ? $"Thêm nút con bên {side} vào hàng đợi."
                                    : $"Thêm các nút con vào hàng đợi, bắt đầu từ bên {side}."));
                            }
                        }
                        if (move.Kind == TreeMoveKind.AddChild)
                        {
                            string instruction = notice.text;
                            var pending = state.Pending.ToArray();
                            int wrong = state.ChildrenToAdd.Count == 2 ? state.ChildrenToAdd[1] : state.Cursor;
                            Call(controller, "Node", wrong);
                            Call(controller, "Land");
                            Assert.That(state.Pending, Is.EqualTo(pending));
                            Assert.That(state.Expected.Matches(move), Is.True);
                            int actionStart = instruction.LastIndexOf('\n') + 1;
                            Assert.That(notice.text, Is.EqualTo(instruction.Insert(actionStart, "Chưa đúng. ")));
                        }
                        var markerRect = ((TMP_Text)Field(view, "_pendingEnd")).rectTransform;
                        float oldMarkerX = markerRect.anchoredPosition.x;
                        int oldPendingCount = state.Pending.Count;
                        Call(controller, "Node", move.Slot);
                        var attempted = (TreeMove)Field(controller, "_move");
                        Graphic visitedNode = null;
                        var mint = new Color32(60, 207, 133, 255);
                        float progress = .7f;
                        if (attempted.Kind == TreeMoveKind.Visit && oldPendingCount > 1)
                        {
                            var transfer = Field(controller, "_transfer");
                            var after = (int[])Field(transfer, "After");
                            var beforeTransfer = (int[])Field(transfer, "Before");
                            if (after.Length != 0 && beforeTransfer.Contains(after[bfs ? 0 : after.Length - 1]))
                            {
                                float halfway = ((float)Field(transfer, "TakeAt") + .11f) / (float)Field(transfer, "Duration");
                                Set(controller, "_motion", halfway);
                                Call(controller, "RenderMotion");
                                if (bfs) Assert.That(markerRect.anchoredPosition.x, Is.GreaterThan(oldMarkerX + .01f));
                                else Assert.That(markerRect.anchoredPosition.x, Is.LessThan(oldMarkerX - .01f));
                            }
                        }
                        if (!bfs && attempted.Kind == TreeMoveKind.Expand && oldPendingCount > 1 && state.Pending.Count < oldPendingCount)
                        {
                            Set(controller, "_motion", .5f);
                            Call(controller, "RenderMotion");
                            Assert.That(markerRect.anchoredPosition.x, Is.LessThan(oldMarkerX - .01f));
                        }
                        if (!bfs && attempted.Kind == TreeMoveKind.AddChild && oldPendingCount > 0)
                        {
                            Set(controller, "_motion", .81f);
                            Call(controller, "RenderMotion");
                            Assert.That(markerRect.anchoredPosition.x, Is.GreaterThan(oldMarkerX + .01f));
                        }
                        if (!bfs && attempted.Kind == TreeMoveKind.Visit)
                        {
                            visitedNode = controller.GetComponentsInChildren<Graphic>().Single(node => node.name == $"Node {move.Slot}");
                            Assert.That(Field(visitedNode, "_fill"), Is.Not.EqualTo(mint));
                            var transfer = Field(controller, "_transfer");
                            progress = ((float)Field(transfer, "DropAt") + .001f) / (float)Field(transfer, "Duration");
                        }
                        Set(controller, "_motion", progress);
                        Call(controller, "RenderMotion");
                        if (visitedNode)
                        {
                            Assert.That(Field(visitedNode, "_fill"), Is.EqualTo(mint));
                            var resultTile = ((IEnumerable)Field(view, "_output")).Cast<object>().ElementAt(before);
                            Assert.That(((Image)resultTile.GetType().GetField("Face").GetValue(resultTile)).sprite.name, Is.EqualTo("tile-correct"));
                        }
                        Call(controller, "Land");
                        if (visitedNode) Assert.That(Field(visitedNode, "_fill"), Is.EqualTo(mint));
                        Assert.That(state.Lit.Count, Is.EqualTo(before + (attempted.Kind == TreeMoveKind.Visit ? 1 : 0)), lesson);
                        if (bfs && !state.ManualTraversal && before == 0)
                        {
                            Assert.That(state.Pending, Is.EqualTo(new[] { firstChild, secondChild }));
                            Call(controller, "Node", secondChild);
                            Call(controller, "Land");
                            Assert.That(state.Lit, Is.EqualTo(new[] { 0 }));
                            Assert.That(state.Pending, Is.EqualTo(new[] { firstChild, secondChild }));
                        }
                    }
                    var proof = ((GameplayAction[][])Field(controller, "_roundProof"))[round];
                    Assert.That(proof.Select(action => action.Action), Is.All.EqualTo("visit"));
                    Assert.That(proof.Select(action => action.Index), Is.EqualTo(state.Lit));
                    if (round < rounds.Length - 1) Call(controller, "Advance");
                }
                var log = account.Attempts.Values.Single().Log;
                Assert.That(log.Events.Last().Kind, Is.EqualTo("completed"));
                Assert.That(log.InputSnapshot["sizes"].ToObject<int[]>(), Is.EqualTo(rounds.Select(plan => plan.Nodes.Count)));
                Assert.That(log.InputSnapshot["rounds"].Select(plan => plan["order"].ToObject<string>()),
                    Is.EqualTo(rounds.Select(plan => plan.Order)));
                Assert.That(log.Events.Count(e => e.Kind == "stage"), Is.EqualTo(2));
                string operation = bfs ? "enqueue" : "push";
                string actionType = actionVersion == 0 ? "inspect" : operation;
                var additions = log.Events.Where(e => e.Action == actionType &&
                    e.Details?["operation"]?.ToObject<string>() == operation).ToArray();
                Assert.That(additions.Where(e => e.ClientOutcome == "accepted").Select(e => e.Target),
                    Is.EqualTo(rounds.Skip(1).SelectMany((plan, round) => Enumerable.Repeat(round + 1, plan.Nodes.Count - 1))));
                Assert.That(additions.Any(e => e.ClientOutcome == "rejected"), Is.True);
                if (actionVersion != 0)
                {
                    Assert.That(log.Events.Any(e => e.Action == "inspect"), Is.False);
                    if (!bfs) Assert.That(log.Events.Any(e => e.Action == "expand" && e.Target == 1), Is.True);
                }
                if (bfs)
                {
                    Assert.That(log.InputSnapshot["flexibleWithinLevel"].ToObject<bool>(), Is.False);
                    var rejected = log.Events.Where(e => e.Action == "visit" && e.ClientOutcome == "rejected").ToArray();
                    Assert.That(rejected.Select(e => e.Index), Is.EqualTo(new[] { 1 }));
                    Assert.That(rejected.Select(e => e.Target), Is.EqualTo(new[] { 0 }));
                }
            }
        }

        private static void AssertTreeTraversalRail(object view, int count, bool bfs)
        {
            var marker = (TMP_Text)Field(view, "_pendingEnd");
            Assert.That(marker.gameObject.activeSelf, Is.EqualTo(count > 0));
            if (count == 0) return;
            var line = ((Image)Field(view, "_pendingLine")).rectTransform;
            var tiles = ((IEnumerable)Field(view, "_pending")).Cast<object>().Take(count)
                .Select(tile => ((Image)tile.GetType().GetField("Face").GetValue(tile)).rectTransform).ToArray();
            var card = tiles[bfs ? 0 : count - 1];
            Assert.That(marker.text, Is.EqualTo(bfs ? "Front" : "Top"));
            Assert.That(marker.rectTransform.anchoredPosition.x, Is.EqualTo(card.anchoredPosition.x).Within(.01f));
            Assert.That(marker.rectTransform.anchoredPosition.y - marker.rectTransform.rect.height / 2,
                Is.GreaterThan(card.anchoredPosition.y + card.rect.height / 2));
            Assert.That(line.anchoredPosition.y, Is.LessThan(card.anchoredPosition.y - card.rect.height / 2));
            Assert.That(line.anchoredPosition.x + line.rect.width,
                Is.GreaterThanOrEqualTo(tiles[count - 1].anchoredPosition.x + tiles[count - 1].rect.width / 2 - .01f));
        }

        [UnityTest]
        public IEnumerator InorderHardStackClickDropsTheFirstLeafInResultAndColorsTheTree()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Raycast verification requires rendering the Canvas.");
            _listener = new GameObject("Inorder traversal audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            var account = new TestAccount { TreeActionVersion = LessonChallenge.ManualTreeActionVersion };
            var services = new ApplicationServices(new ProgressService(new MemoryProgress()), new NoNavigation(), account, new SilentAudio());
            services.SelectLesson("tree-dfs", "Tree DFS", LearningMode.Challenge);
            var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
            entry.Initialize(services);
            yield return null;

            account.LastIssued.Rounds[2] = new TreeChallengeRound
            {
                Order = "inorder",
                Nodes = new Dictionary<int, int>
                {
                    [0] = 61, [1] = 22, [2] = 88, [3] = 3, [4] = 42, [5] = 64, [6] = 95,
                    [7] = 2, [8] = 20, [9] = 40, [10] = 47, [12] = 72
                }
            };
            var controller = entry.GetComponentsInChildren<MonoBehaviour>().Single(item => item.GetType().Name == "TreeLesson");
            Set(controller, "_focused", true);
            Call(controller, "StartRound", 2, true);
            var state = (TreeLessonRound)Field(controller, "_state");
            var view = Field(controller, "_view");
            var hits = new List<RaycastResult>();
            var canvas = controller.GetComponentInParent<Canvas>().rootCanvas;
            _testCamera = new GameObject("Inorder raycast camera", typeof(Camera)).GetComponent<Camera>();
            _testCamera.enabled = false;
            _testCamera.transform.position = new Vector3(0, 0, -10);
            _testTarget = new RenderTexture(1920, 1080, 24);
            _testCamera.targetTexture = _testTarget;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _testCamera;
            canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases();
            Call(controller, "Layout");
            var render = new RenderPipeline.StandardRequest { destination = _testTarget };

            Button NodeButton(int slot) => controller.GetComponentsInChildren<Button>().Single(button => button.name == $"Node {slot}");
            Button StackTop() => controller.GetComponentsInChildren<Button>().Single(button => button.name == "Waiting tile" && button.interactable);
            int Number(Button button) => int.Parse(button.transform.Find("Value").GetComponent<TMP_Text>().text);
            string Prompt() => ((TMP_Text)Field(view, "_notice")).text;
            IEnumerator ClickAndSettle(Button button)
            {
                Canvas.ForceUpdateCanvases();
                // Giao diện chạy theo lô chưa có thứ tự hiển thị theo chiều sâu cho đến khi Canvas đã được vẽ.
                RenderPipeline.SubmitRenderRequest(_testCamera, render);
                var rect = (RectTransform)button.transform;
                var input = new PointerEventData(EventSystem.current)
                {
                    button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(_testCamera, rect.TransformPoint(rect.rect.center))
                };
                hits.Clear();
                EventSystem.current.RaycastAll(input, hits);
                Assert.That(hits, Is.Not.Empty, button.name);
                Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), Is.SameAs(button.gameObject), button.name);
                Assert.That(ExecuteEvents.Execute(button.gameObject, input, ExecuteEvents.pointerClickHandler), Is.True);
                Assert.That(Field(controller, "_move"), Is.Not.Null, button.name);
                float deadline = Time.realtimeSinceStartup + 4;
                while (Field(controller, "_move") != null && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Field(controller, "_move"), Is.Null, button.name);
            }

            yield return ClickAndSettle(StackTop());
            yield return ClickAndSettle(NodeButton(2));
            yield return ClickAndSettle(NodeButton(1));
            yield return ClickAndSettle(StackTop());
            Assert.That(Prompt(), Does.StartWith("Inorder (trái, gốc, phải)\nChọn nút con bên phải của 22"));
            yield return ClickAndSettle(NodeButton(4));
            Assert.That(state.Cursor, Is.EqualTo(1));
            Assert.That(state.Pending.Select(slot => state.Nodes[slot < 0 ? ~slot : slot]), Is.EqualTo(new[] { 88, 61, 42, 22 }));
            Assert.That(state.Output, Is.Empty);
            Assert.That(Prompt(), Does.Contain("Chọn nút con bên trái của 22 để thêm vào ngăn xếp."));
            yield return ClickAndSettle(NodeButton(3));
            Assert.That(Prompt(), Does.Contain("Chọn thẻ 3 ở đỉnh ngăn xếp để mở nhánh."));
            yield return ClickAndSettle(StackTop());
            Assert.That(state.Pending.Select(slot => state.Nodes[slot < 0 ? ~slot : slot]), Is.EqualTo(new[] { 88, 61, 42, 22 }));
            Assert.That(state.Output, Is.Empty);
            Assert.That(controller.GetComponentsInChildren<Button>().Any(button => button.name == "Waiting tile" && button.interactable), Is.False);

            Assert.That(Prompt(), Does.Contain("Chọn nút con bên phải của 3"));
            yield return ClickAndSettle(NodeButton(8));
            Assert.That(Prompt(), Does.Contain("Chọn nút con bên trái của 3"));
            yield return ClickAndSettle(NodeButton(7));
            Assert.That(Number(StackTop()), Is.EqualTo(2));
            Assert.That(Prompt(), Does.Contain("Chọn thẻ 2 ở đỉnh ngăn xếp để ghi vào kết quả."));
            yield return ClickAndSettle(StackTop());
            Assert.That(state.Output, Is.EqualTo(new[] { 2 }));
            Assert.That(Field(NodeButton(7).targetGraphic, "_fill"), Is.EqualTo(new Color32(60, 207, 133, 255)));
            var resultTile = ((IEnumerable)Field(view, "_output")).Cast<object>().First();
            var face = (Image)resultTile.GetType().GetField("Face").GetValue(resultTile);
            Assert.That(face.gameObject.activeInHierarchy, Is.True);
            Assert.That(face.sprite, Is.SameAs(Resources.Load<Sprite>("Bubble/tile-correct")));
            Assert.That(face.transform.Find("Value").GetComponent<TMP_Text>().text, Is.EqualTo("2"));

            Assert.That(Number(StackTop()), Is.EqualTo(3));
            yield return ClickAndSettle(StackTop());
            Assert.That(state.Output, Is.EqualTo(new[] { 2, 3 }));
            var leafActions = account.Attempts.Values.Last().Log.Events.Where(item => item.Index == 7).Select(item => item.Action);
            Assert.That(leafActions, Is.EqualTo(new[] { "push", "expand", "visit" }));
        }

        [UnityTest]
        public IEnumerator EveryMapLessonStartsTheNextClockAtItsFullLimit()
        {
            _listener = new GameObject("Clock transition audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            foreach (string lesson in Lessons.Concat(new[] { "stack-mixed", "queue-mixed" }))
            {
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                bool tree = TreeLessonRound.TryGetLesson(lesson, out _);
                bool matrix = MatrixExercise.TryGetAlgorithm(lesson, out _);
                var account = new TestAccount
                {
                    IssuedTimeLimits = new[] { 60, 45, 30 },
                    IssuedStageTimeLimits = tree || matrix ? new[] { 60, 45, 60 } : null
                };
                var progress = new ProgressService(new MemoryProgress());
                progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, Difficulty = "Easy", TimeLimit = 60 } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true)
                    .Single(component => component.GetType().Name == (CollectionMixedExercise.Supports(lesson) ? "CollectionMixedLesson" : Controller(lesson)));
                Set(controller, "_elapsed", 40f);

                if (tree || matrix)
                {
                    for (int stage = 1; stage <= 2; stage++)
                    {
                        if (tree)
                        {
                            Set(controller, "_mistakes", 2);
                            var model = (TreeLessonRound)Field(controller, "_state");
                            while (!model.Finished) Assert.That(model.TryApply(model.Expected), Is.True, lesson);
                            Call(controller, "Advance");
                            Assert.That(Field(controller, "_mistakes"), Is.Zero, lesson);
                        }
                        else
                        {
                            var model = (MatrixExercise)Field(controller, "_round");
                            typeof(MatrixExercise).GetProperty(nameof(MatrixExercise.Mistakes)).SetValue(model, stage * 2);
                            while (!model.PhaseComplete) model.StepCorrect();
                            Call(controller, "AdvanceStage");
                            Assert.That(Field(controller, "_previousMistakes"), Is.EqualTo(stage * 2), lesson);
                        }
                        AssertFullClock(controller, account.IssuedStageTimeLimits[stage], lesson);
                        var boundary = account.Attempts.Values.Single().Log.Events.Last(item => item.Kind == "stage");
                        Assert.That(boundary.Details["activePlayMs"].ToObject<int>(), Is.EqualTo(40000 * stage), lesson);
                        Set(controller, "_elapsed", 40f);
                    }
                    continue;
                }

                bool single = CollectionExercise.OperationFor(lesson).HasValue;
                if (lesson == "bubble")
                {
                    progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { [lesson] = new[] { "easy", "medium" } });
                    Assert.That(progress.CanSelectDifficulty(lesson, 2), Is.True);
                }
                if (single) Call(controller, "StartChallenge");
                else if (lesson.StartsWith("linked-")) Call(controller, "Begin", 3, false);
                else Call(controller, CollectionMixedExercise.Supports(lesson) ? "StartRound" : "StartChallenge", 2);
                AssertFullClock(controller, single ? 60 : 30, lesson);
            }
        }

        private static void AssertFullClock(MonoBehaviour controller, int limit, string lesson)
        {
            Assert.That(Field(controller, "_elapsed"), Is.EqualTo(0f), lesson);
            var clock = controller.GetComponentsInChildren<TMP_Text>().Single(label => label.text.Contains("Còn lại"));
            Assert.That(clock.text, Does.Contain($"<b>{limit / 60:00}:{limit % 60:00}</b>"), lesson);
            Assert.That(clock.text, Does.Contain("<b>1000 điểm</b>"), lesson);
        }

        [UnityTest]
        public IEnumerator EverySignedInControllerCapturesActualInputAndSceneLeave()
        {
            _listener = new GameObject("Telemetry test audio listener", typeof(AudioListener));
            Object.DontDestroyOnLoad(_listener);
            yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
            foreach (string lesson in Lessons)
            {
                var account = new TestAccount();
                var progress = new ProgressService(new MemoryProgress());
                // Người chơi quay lại có thể bắt đầu ngay ở mức Hard và nhận thử thách do máy chủ cấp.
                progress.ApplyServerCompletions(new[] { lesson });
                progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, Difficulty = "Hard" } });
                var services = new ApplicationServices(progress, new NoNavigation(), account, new SilentAudio());
                services.SelectLesson(lesson, lesson, LearningMode.Challenge);
                var entry = Object.FindAnyObjectByType<LearningSceneEntry>();
                entry.Initialize(services);
                yield return null;
                var controller = entry.GetComponentsInChildren<MonoBehaviour>(true).Single(component => component.GetType().Name == Controller(lesson));
                ExerciseInput(controller, lesson);
                if (lesson is "stack-peek" or "queue-peek")
                {
                    var collection = (CollectionExercise)Field(controller, "_state");
                    Assert.That(collection.Finished, Is.False, lesson);
                    Assert.That(collection.Reads, Is.EqualTo(1), lesson);
                    Assert.That(collection.Count, Is.EqualTo(collection.Size), lesson);
                }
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
                    bool easy = matrix || lesson.StartsWith("linked-") || CollectionExercise.OperationFor(lesson).HasValue;
                    Assert.That(attempt.Log.Difficulty, Is.EqualTo(easy ? "easy" : "hard"), lesson);
                    if (matrix) Assert.That(attempt.ClientAttemptId, Is.EqualTo(attempt.Log.ServerChallengeId), lesson);
                }
                yield return SceneManager.LoadSceneAsync(Scene, LoadSceneMode.Single);
                string terminal = account.Bubble?.Log.Events.Last().Kind
                    ?? account.Attempts.Values.Single().Log.Events.Last().Kind;
                Assert.That(terminal, Is.EqualTo("abandoned"), lesson);
            }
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
                case "bfs": case "dijkstra": Call(controller, "Vertex", 'C'); break;
                case "dfs": Call(controller, "Vertex", 'A'); break;
                default:
                    if (lesson.StartsWith("tree-") || lesson.StartsWith("bst-")) Call(controller, "Attempt", new TreeMove(TreeMoveKind.Visit, 1), null);
                    else if (lesson == "matrix-transpose") Call(controller, "PlaceCard", 0, 1, Vector2.zero);
                    else if (lesson.StartsWith("matrix")) Call(controller, "VisitCell", 1);
                    else Call(controller, "Act", ((CollectionExercise)Field(controller, "_state")).Lesson);
                    break;
            }
        }

        private static object Field(object value, string name) => LessonMember.Get(value, name);
        private static void Set(object value, string name, object field) => LessonMember.Set(value, name, field);
        private static void CompleteCollectionRound(MonoBehaviour controller, CollectionExercise exercise)
        {
            Set(controller, "_focused", true);
            for (int i = 0; i < exercise.TotalSteps && !exercise.Finished; i++)
            {
                var next = exercise.NextDemoOperation;
                Call(controller, "Act", next);
                Call(controller, "Land", next);
            }
            Assert.That(exercise.Finished, Is.True);
        }

        private static void Call(object value, string name, params object[] arguments) => value.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(value, arguments);
        private sealed class MemoryProgress : IProgressStore { public ProgressSnapshot Load() => new(); public void Save(ProgressSnapshot snapshot) { } }
        private sealed class NoNavigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public AppScene? LastScene { get; private set; }
            public Task NavigateAsync(AppScene scene)
            {
                LastScene = scene;
                return Task.CompletedTask;
            }
        }
        private sealed class SilentAudio : IAudioService { public bool Enabled { get; set; } public float Volume { get; set; } public void PlayTap() { } public void Play(AudioCue cue) { } }

        private sealed class ConfirmingAccount : TestAccount, IAttemptResults
        {
            private AttemptSyncState _state = AttemptSyncState.LocalPending;
            internal Action<ProgressService> RefreshRules { get; set; }
            public IReadOnlyList<EarnedAchievement> Achievements => Array.Empty<EarnedAchievement>();
            public ServerAttemptResult RecentResult => null;
            public ServerAttemptResult ResultFor(Guid attemptId) => null;
            public AttemptSyncState SyncStateFor(Guid attemptId) => attemptId == Issued ? _state : AttemptSyncState.Unknown;
            public override Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation)
            {
                RefreshRules?.Invoke(progress);
                return Task.CompletedTask;
            }
            internal void SetState(AttemptSyncState state)
            {
                _state = state;
                NotifySyncChanged();
            }
        }

        internal class TestAccount : IAccountGame, IGuestBubbleTransfers
        {
            public int[] LinkedSearchInput { get; set; }
            public int LinkedSearchTarget { get; set; }
            public int[] MixedInput { get; set; }
            public string MixedOrder { get; set; }
            public IssuedGraphEdge[] GraphEdges { get; set; }
            public Guid Issued { get; } = Guid.NewGuid();
            public Guid? RegisteredGuestTrialId => null;
            public Dictionary<string, BubbleAttempt> GuestBubbleAttempts { get; } = new();
            public void SaveGuestBubbleAttempt(BubbleAttempt attempt) => GuestBubbleAttempts[attempt.ClientAttemptId] = attempt;
            public Task<AuthSession> RegisterWithGuestTrialAsync(string name, string email, string password,
                GuestBubbleTrial trial, CancellationToken cancellation) => throw new NotSupportedException();
            public bool UseMatrixDemoBoard { get; set; }
            public int[] CollectionDeck { get; set; } = new[] { 1, 2, 3, 4 };
            public int[] SortInput { get; set; } = new[] { 4, 1, 3, 2, 5 };
            public LessonChallenge LastIssued { get; private set; }
            public int CollectionTimeLimit { get; set; } = 300;
            public int[] IssuedTimeLimits { get; set; }
            public int[] IssuedStageTimeLimits { get; set; }
            public int TreeActionVersion { get; set; }
            public string CompletedAssignment { get; private set; }
            public int QueuedCompletions { get; private set; }
            public Dictionary<string, GameplayAttempt> Attempts { get; } = new();
            public BubbleAttempt Bubble { get; private set; }
            public bool IsSignedIn { get; set; } = true;
            public string AccountId { get; set; } = "synthetic-controller-test";
            public bool CanJoinClassrooms => true;
            public bool LeaderboardEnabled => true;
            public GameSettings Settings { get; } = new();
            public string SyncStatus => null;
            public PlayerProfile Profile => null;
            public event Action SyncChanged;
            protected void NotifySyncChanged() => SyncChanged?.Invoke();
            public event Action ProfileChanged { add { } remove { } }
            public event Action<string> SessionInvalidated { add { } remove { } }
            public bool FeatureEnabled(string id) => true;
            public Task RefreshSettingsAsync(CancellationToken cancellation) => Task.CompletedTask;
            public Task<AuthSession> LoginAsync(string email, string password, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<AuthSession> RegisterAsync(string name, string email, string password, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ProgressService> OpenAsync(AuthSession session, CancellationToken cancellation) => throw new NotSupportedException();
            public Task CloseAsync() => Task.CompletedTask;
            public Task<BubbleChallenge> IssueBubbleChallengeAsync(CancellationToken cancellation, string assignmentId = null) => Task.FromResult(new BubbleChallenge { ClientAttemptId = Issued.ToString(), Input = new[] { 4, 1, 3, 2, 5 }, Difficulty = "hard", TimeLimitSeconds = IssuedTimeLimits?[2] ?? 300 });
            public Task<SearchChallenge> IssueSearchChallengeAsync(SearchKind kind, string assignmentId, CancellationToken cancellation) => Task.FromResult(new SearchChallenge { ClientAttemptId = Issued.ToString(), Input = new[] { 1, 2, 3, 4, 5, 6, 7 }, Target = 6 });
            public Task<CollectionChallenge> IssueCollectionChallengeAsync(CollectionOperation operation, string assignmentId, CancellationToken cancellation) => Task.FromResult(new CollectionChallenge
            {
                ClientAttemptId = Issued.ToString(), Input = CollectionDeck, Difficulty = "easy", TimeLimitSeconds = CollectionTimeLimit
            });
            public Task<SortChallenge> IssueSortChallengeAsync(string lesson, string assignmentId, CancellationToken cancellation) => Task.FromResult(new SortChallenge { ClientAttemptId = Issued.ToString(), Input = SortInput, Difficulty = "hard", TimeLimitSeconds = 300 });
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
                    challenge.Difficulty = assignmentId == null ? BubbleNextAction.DifficultyKey(level) : sort.Difficulty;
                    challenge.TimeLimitSeconds = sort.TimeLimitSeconds;
                    challenge.SortOrder = SortDirection.Ascending;
                }
                else if (lesson is "linear" or "binary")
                {
                    int issuedLevel = assignmentId == null ? level : 2;
                    var random = new System.Random(42 + issuedLevel);
                    var search = SearchRound.Create(lesson == "linear" ? SearchKind.Linear : SearchKind.Binary, issuedLevel, random.Next);
                    challenge.Input = search.Values.ToArray();
                    challenge.Target = search.Target;
                    challenge.Difficulty = BubbleNextAction.DifficultyKey(issuedLevel);
                }
                else if (lesson == LinkedTraversal.SearchLessonId)
                {
                    var round = new LinkedTraversal(level, true);
                    challenge.Input = LinkedSearchInput ?? round.Values.ToArray();
                    challenge.Target = LinkedSearchInput == null ? round.Target.Value : LinkedSearchTarget;
                }
                else if (lesson == LinkedTraversal.LessonId)
                    challenge.Input = new LinkedTraversal(level).Values.ToArray();
                else if (lesson == "linked-list")
                    challenge.Input = new LinkedConstruction(level).Values.ToArray();
                else if (lesson == LinkedReversal.LessonId)
                    challenge.Input = new LinkedReversal(level).Values.ToArray();
                else if (lesson is LinkedInsertion.LessonId or LinkedInsertion.DeletionLessonId)
                {
                    var round = new LinkedInsertion(level, lesson == LinkedInsertion.DeletionLessonId);
                    challenge.Input = round.Slots.ToArray();
                    challenge.Supply = round.Supply.ToArray();
                }
                else if (GraphLessonData.TryGetLesson(lesson, out var graph))
                {
                    var board = GraphLessonData.Challenge(graph, level);
                    var roads = graph == GraphLessonKind.Basics ? new GraphRoadMission(level) : null;
                    challenge.Graph = new IssuedGraphBoard
                    {
                        Budget = roads?.Budget ?? 0,
                        DijkstraTraceBack = graph == GraphLessonKind.Dijkstra ? false : null,
                        Edges = GraphEdges ?? (roads == null ? board.Edges : board.Vertices.SelectMany(from =>
                            board.Vertices.Where(to => to.Id > from.Id).Select(to => new GraphEdge(from.Id, to.Id,
                                roads.RoadCost(from.Id, to.Id)))).Where(edge => edge.Weight > 0)).Select(edge =>
                            new IssuedGraphEdge { From = edge.From - 'A', To = edge.To - 'A', Weight = edge.Weight }).ToArray()
                    };
                }
                else if (CollectionMixedExercise.Supports(lesson))
                {
                    challenge.Input = MixedInput ?? Enumerable.Range(1, CollectionMixedExercise.InputSize(level)).ToArray();
                    challenge.Difficulty = CollectionMixedExercise.Difficulty(level);
                    challenge.TimeLimitSeconds = CollectionTimeLimit;
                    challenge.SortOrder = MixedOrder ??
                        (lesson == "queue-mixed" ? SortDirection.Descending : SortDirection.Ascending);
                }
                else if (CollectionExercise.OperationFor(lesson).HasValue)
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
                        var board = stage == 0 && UseMatrixDemoBoard ? new MatrixExercise(42, algorithm, demo: true) : matrix;
                        challenge.Boards[stage] = JsonConvert.DeserializeObject<MatrixChallengeBoard>(
                            JsonConvert.SerializeObject(board.InputSnapshot()));
                        while (!matrix.PhaseComplete) matrix.StepCorrect();
                        matrix.Advance();
                    }
                }
                else if (lesson is "tree-dfs" or "tree-bfs")
                {
                    challenge.TreeActionVersion = TreeActionVersion;
                    challenge.Rounds = Enumerable.Range(0, 3).Select(round => new TreeChallengeRound
                    {
                        Nodes = TreeLessonRound.Create(lesson == "tree-bfs" ? TreeLessonKind.Bfs : TreeLessonKind.Dfs,
                            round, false, new System.Random(42 + round)).Nodes.ToDictionary(node => node.Key, node => node.Value),
                        Order = lesson == "tree-bfs" ? (round == 2 ? "left-first" : "right-first") :
                            (round == 2 ? "preorder" : "postorder")
                    }).ToArray();
                }
                else if (lesson == "tree-basics" || lesson.StartsWith("bst-"))
                {
                    var work = await IssueTreeWorkChallengeAsync(lesson, assignmentId, cancellation);
                    challenge.Rounds = work.Rounds.Select(round => new TreeChallengeRound
                    {
                        Nodes = round.Nodes, Tasks = round.Tasks, LayoutSlots = round.LayoutSlots
                    }).ToArray();
                }
                if (IssuedTimeLimits != null) challenge.TimeLimitSeconds = IssuedTimeLimits[lesson.StartsWith("linked-") ? level - 1 : level];
                if (assignmentId == null) challenge.StageTimeLimits = IssuedStageTimeLimits;
                return LastIssued = challenge;
            }
            public Task<ClassroomAssignment> LoadClassroomQuizAsync(string classroomId, string quizId,
                CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomQuizResult[]> LoadClassroomQuizAttemptsAsync(string quizId,
                CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomQuizResult> SubmitClassroomQuizAsync(string quizId, ClassroomQuizSubmission submission,
                CancellationToken cancellation) => throw new NotSupportedException();
            public void Queue(BubbleAttempt attempt) => Bubble = attempt;
            public void QueueGameplayAttempt(GameplayAttempt attempt) => Attempts[attempt.ClientAttemptId] = attempt;
            public void QueueCompletion(Guid attemptId, string lessonId, string assignmentId = null, int stage = 1, GameplayAction[] actions = null)
            {
                CompletedAssignment = assignmentId;
                QueuedCompletions++;
            }
            public bool IsAssignmentAttemptAccepted(Guid attemptId) => CompletedAssignment != null;
            public Task SyncAsync(bool refresh = false) => Task.CompletedTask;
            public virtual Task RefreshLessonRulesAsync(ProgressService progress, CancellationToken cancellation) => Task.CompletedTask;
            public Task CheckAssignmentLessonAccessAsync(LessonLaunch launch, CancellationToken cancellation, bool starting = true) => Task.CompletedTask;
            public Task UpdateProfileAsync(string name, string avatarImage, CancellationToken cancellation) => Task.CompletedTask;
            public Task<LeaderboardResult> LoadLeaderboardAsync(LeaderboardPeriod period, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<LearnerClassroom[]> LoadClassroomsAsync(CancellationToken cancellation) => throw new NotSupportedException();
            public Task<LearnerClassroom> JoinClassroomAsync(string code, CancellationToken cancellation) => throw new NotSupportedException();
            public Task LeaveClassroomAsync(ClassroomLeaveConfirmation confirmation, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<ClassroomAssignment[]> LoadClassroomAssignmentsAsync(string classroomId, CancellationToken cancellation) => throw new NotSupportedException();
            public Task<PracticeExercise[]> LoadPracticeExercisesAsync(string assignmentId, CancellationToken cancellation, string lessonId = "bubble") => throw new NotSupportedException();
            public Task<PracticeRecommendation> RecommendPracticeAsync(Guid clientRequestId, string assignmentId, CancellationToken cancellation, string lessonId = "bubble")
                => throw new NotSupportedException();
        }
    }
}

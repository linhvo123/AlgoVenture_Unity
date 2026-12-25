using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AlgoVenture.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;

namespace AlgoVenture.Tests
{
    // Bộ dữ liệu kiểm thử liên môi trường dùng đúng quy tắc C# và bộ tuần tự hóa dữ liệu truyền đi. Trình chạy kiểm thử tích hợp backend
    // tải các nhật ký tổng hợp này lên cơ sở dữ liệu cô lập của nó, không dùng tài khoản production.
    public sealed class GameplayWireFixturesTests
    {
        private static readonly JsonSerializerSettings Json = new()
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore
        };
        private string _directory;
        private bool _full;
        private int _startRound;
        private readonly HashSet<string> _exported = new();

        [Test]
        public void ExportEveryLessonFromRulesAndActualWireSerializer()
        {
            _startRound = 0;
            ExportAll(false);
            ExportAll(true);
        }

        [Test]
        public void ExportTreesRestartingAtEitherLaterRound()
        {
            _full = true;
            _exported.Clear();
            _directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".runtime", "telemetry-fixtures", "retry"));
            Directory.CreateDirectory(_directory);
            foreach (int round in new[] { 1, 2 })
            {
                _startRound = round;
                foreach (TreeLessonKind kind in Enum.GetValues(typeof(TreeLessonKind))) ExportTree(kind);
            }
            Assert.That(_exported.Count, Is.EqualTo(12));
        }

        private void ExportAll(bool full)
        {
            _full = full;
            _exported.Clear();
            _directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".runtime", "telemetry-fixtures"));
            if (full) _directory = Path.Combine(_directory, "full");
            Directory.CreateDirectory(_directory);
            int[] input = { 4, 1, 3, 2, 5 };
            var selection = new SelectionSort(input);
            Emit("selection", new { input }, log => {
                log.Action("select", 2, 0, Outcome(selection.Place(2, 0) == SelectionPlacement.Correct));
                log.Action("select", 1, 0, Outcome(selection.Place(1, 0) == SelectionPlacement.Correct));
                if (_full) FinishSelection(selection, log);
            });
            var insertion = new InsertionSort(input);
            Emit("insertion", new { input }, log => {
                log.Action("lift", 0, null, Outcome(insertion.Move(0) == InsertionMoveResult.Applied));
                int next = insertion.NextItem.Id;
                log.Action("lift", next, null, Outcome(insertion.Move(next) == InsertionMoveResult.Applied));
                if (_full) FinishInsertion(insertion, log);
            });
            var merge = new MergeSort(input);
            Emit("merge", new { input }, log => {
                int wrong = merge.Root.Right.Id, correct = merge.Root.Left.Id;
                log.Action("split", 0, wrong, Outcome(merge.Place(0, wrong, 0) == MergeMove.Placed));
                log.Action("split", 0, correct, Outcome(merge.Place(0, correct, 0) == MergeMove.Placed));
                if (_full) FinishMerge(merge, log);
            });
            var quick = new QuickSort(input);
            Emit("quick", new { input }, log => {
                log.Action("small", 0, null, Outcome(quick.Move(0, QuickLane.Small)));
                log.Action("pivot", 2, null, Outcome(quick.Move(2, QuickLane.Equal)));
                if (_full) FinishQuick(quick, log);
            });
            foreach (SearchKind kind in Enum.GetValues(typeof(SearchKind)))
            {
                var random = new System.Random(42);
                var search = SearchRound.Create(kind, 0, random.Next);
                Emit(search.LessonId, new { values = search.Values, target = search.Target }, log => {
                    string action = kind == SearchKind.Linear ? "scan" : "choose-middle";
                    int wrong = kind == SearchKind.Linear ? 2 : 0;
                    if (kind == SearchKind.Binary) log.Action("reveal", wrong, null, Outcome(search.Tap(wrong) == SearchAction.Reveal));
                    log.Action(action, wrong, null, Outcome(search.Tap(wrong) is SearchAction.Reveal or SearchAction.Compare or SearchAction.Found));
                    int correct = kind == SearchKind.Linear ? 0 : (search.Low + search.High) / 2;
                    if (kind == SearchKind.Binary) log.Action("reveal", correct, null, Outcome(search.Tap(correct) == SearchAction.Reveal));
                    log.Action(action, correct, null, Outcome(search.Tap(correct) is SearchAction.Reveal or SearchAction.Compare or SearchAction.Found));
                    if (_full) FinishSearch(search, log);
                });
            }
            foreach (CollectionOperation operation in Enum.GetValues(typeof(CollectionOperation)))
            {
                var model = new CollectionExercise(operation, input.Length);
                int rulesVersion = CollectionExercise.IsPeek(operation) ? CollectionExercise.DrainPeekRulesVersion : 1;
                Emit(CollectionExercise.LessonId(operation), new { input, collectionRulesVersion = rulesVersion }, log => {
                    if (CollectionExercise.IsPeek(operation))
                    {
                        var removal = CollectionExercise.IsQueue(operation) ? CollectionOperation.Dequeue : CollectionOperation.Pop;
                        int before = model.Steps, index = model.CardIndex(removal);
                        model.Apply(removal);
                        log.Action(removal.ToString().ToLowerInvariant(), index, null, Outcome(model.Steps > before));
                    }
                    int correctIndex = model.CardIndex(operation), previous = model.Steps;
                    model.Apply(operation);
                    log.Action(CollectionExercise.IsPeek(operation) ? "peek" : operation.ToString().ToLowerInvariant(), correctIndex, null, Outcome(model.Steps > previous));
                    if (_full) while (!model.Finished)
                    {
                        var next = model.NextDemoOperation;
                        int index = model.CardIndex(next), before = model.Steps;
                        model.Apply(next);
                        Assert.That(model.Steps, Is.GreaterThan(before));
                        log.Action(CollectionExercise.IsPeek(next) ? "peek" : next.ToString().ToLowerInvariant(), index, null, "accepted");
                    }
                });
            }
            var construction = new LinkedConstruction(1);
            Emit("linked-list", new { stage = 1, values = construction.Values }, log => {
                log.Action("discover", 0, null, Outcome(construction.Discover(LinkedConcept.Node)));
                log.Action("discover", 0, null, Outcome(construction.Discover(LinkedConcept.Node)));
                if (_full) for (int i = 1; i <= 5; i++) log.Action("discover", i, null, Outcome(construction.Discover((LinkedConcept)i)));
            });
            foreach (bool search in new[] { false, true })
            {
                var model = new LinkedTraversal(1, search);
                Emit(search ? "linked-search" : "linked-traversal", new { stage = 1, values = model.Values, target = model.Target }, log => {
                    log.Action("visit", 2, null, Outcome(model.Visit(2) == TraversalVisit.Revealed));
                    log.Action("visit", 0, null, Outcome(model.Visit(0) == TraversalVisit.Revealed));
                    if (_full)
                    {
                        while (model.Visited <= model.Endpoint)
                        {
                            int index = model.Visited;
                            Assert.That(model.Visit(index), Is.EqualTo(TraversalVisit.Revealed));
                            log.Action("visit", index, null, "accepted");
                        }
                        if (search) log.Action("claim", model.Endpoint, null, Outcome(model.Visit(model.Endpoint) == TraversalVisit.Confirmed));
                        Assert.That(model.Finished, Is.True);
                    }
                });
            }
            foreach (bool deletion in new[] { false, true })
            {
                var model = new LinkedInsertion(1, deletion);
                var snapshot = new { stage = 1, values = model.Slots, head = model.Head, supply = model.Supply,
                    removalTargets = model.RemovalTargets, links = model.Slots.ToDictionary(value => value, model.Destination) };
                Emit(deletion ? "linked-deletion" : "linked-insertion", snapshot, log => {
                    if (deletion)
                    {
                        log.Action("discard", 8, null, Outcome(model.Discard(8).Changed));
                        log.Action("connect", 0, 1, Outcome(model.Connect(0, 1).Changed));
                        if (_full) log.Action("discard", 8, null, Outcome(model.Discard(8).Changed));
                    }
                    else
                    {
                        log.Action("place", 2, 99, Outcome(model.Place(2, 99)));
                        log.Action("place", 2, 0, Outcome(model.Place(2, 0)));
                        if (_full)
                        {
                            log.Action("connect", 2, 8, Outcome(model.Connect(2, 8).Changed));
                            log.Action("connect", 0, 2, Outcome(model.Connect(0, 2).Changed));
                        }
                    }
                });
            }
            var reversal = new LinkedReversal(1);
            Emit("linked-reversal", new { stage = 1, values = reversal.Values, head = reversal.Head,
                links = reversal.Values.ToDictionary(value => value, reversal.Link) }, log => {
                var wrong = reversal.Try(new LinkedReversal.Move(8, 8));
                log.Action("link", 8, 8, Outcome(wrong.Error == null));
                var correct = reversal.Try(new LinkedReversal.Move(8, null));
                log.Action("link", 8, 0, Outcome(correct.Error == null));
                reversal = correct.State;
                if (_full) foreach (int value in reversal.Values.Skip(1))
                {
                    var pointer = reversal.Try(new LinkedReversal.Move(LinkedReversal.Pointer.Curr, value));
                    Assert.That(pointer.Error, Is.Null); reversal = pointer.State;
                    log.Action("pointer", 1, value, "accepted");
                    int? target = reversal.At(LinkedReversal.Pointer.Prev);
                    var linked = reversal.Try(new LinkedReversal.Move(value, target));
                    Assert.That(linked.Error, Is.Null); reversal = linked.State;
                    log.Action("link", value, target ?? 0, "accepted");
                }
            });
            foreach (MatrixAlgorithm algorithm in Enum.GetValues(typeof(MatrixAlgorithm)))
            {
                var model = new MatrixExercise(42, algorithm);
                Emit(model.Id, model.InputSnapshot(), log => {
                    if (model.Phase == MatrixPhase.Place)
                    {
                        int cell = model.ExpectedCell, card = model.ExpectedCard;
                        log.Action("place", card, (cell + 1) % model.CellCount, Outcome(model.Place(card, (cell + 1) % model.CellCount)));
                        log.Action("place", card, cell, Outcome(model.Place(card, cell)));
                    }
                    else
                    {
                        int cell = model.ExpectedCell;
                        log.Action("select", (cell + 1) % model.CellCount, null, Outcome(model.Select((cell + 1) % model.CellCount)));
                        log.Action("select", cell, null, Outcome(model.Select(cell)));
                    }
                    if (_full) FinishMatrix(model, log);
                });
            }
            foreach (GraphLessonKind kind in Enum.GetValues(typeof(GraphLessonKind))) ExportGraph(kind);
            foreach (TreeLessonKind kind in Enum.GetValues(typeof(TreeLessonKind))) ExportTree(kind);
            var bubble = BubbleAttempt.Start(null, 0, input);
            bubble.OwnerUserId = "synthetic-fixture-learner";
            var bubbleModel = BubbleSort.Challenge(input);
            bubble.Move(bubbleModel, 2, 0, "mouse", 100);
            bubble.Move(bubbleModel, 0, 1, "mouse", 200);
            if (_full) while (!bubbleModel.Finished)
            {
                int index = Enumerable.Range(0, bubbleModel.Items.Count - 1).First(i => bubbleModel.Items[i].Value > bubbleModel.Items[i + 1].Value);
                bubble.Move(bubbleModel, bubbleModel.Items[index].Id, index + 1, "mouse", bubble.Log.Events.Count * 100 + 300);
            }
            bubble.RecordLifecycle(_full ? "completed" : "abandoned", bubble.Log.Events.Count * 100 + 400, _full ? null : "leave");
            Save("bubble", bubble);
            Assert.That(_exported.Count, Is.EqualTo(34));
        }

        private void ExportGraph(GraphLessonKind kind)
        {
            var roads = kind == GraphLessonKind.Basics ? new GraphRoadMission(0) : null;
            var board = roads?.Board ?? GraphLessonData.Challenge(kind, 0);
            var edges = roads == null ? board.Edges.Select(edge => new { from = edge.From - 'A', to = edge.To - 'A', weight = edge.Weight }).ToArray()
                : board.Vertices.SelectMany(v => board.Vertices.Where(w => v.Id < w.Id).Select(w => new { from = v.Id - 'A', to = w.Id - 'A', weight = roads.RoadCost(v.Id, w.Id) })).ToArray();
            Emit(GraphLessonData.LessonId(kind), new { edges, budget = roads?.Budget ?? 0 }, log => {
                if (roads != null)
                {
                    log.Action("build", 0, null, Outcome(roads.Connect('A', 'B')));
                    if (_full) foreach (var edge in new[] { "BC", "CD", "DE" })
                    {
                        int a = edge[0] - 'A', b = edge[1] - 'A';
                        Assert.That(roads.Connect(edge[0], edge[1]), Is.True);
                        log.Action("build", b * (b - 1) / 2 + a, null, "accepted");
                    }
                }
                else if (kind == GraphLessonKind.Dijkstra)
                {
                    var model = new DijkstraExercise(board);
                    log.Action("settle", 2, null, Outcome(model.TrySettle('C')));
                    log.Action("settle", 0, null, Outcome(model.TrySettle('A')));
                    if (_full) while (!model.Finished)
                    {
                        while (model.Pending.HasValue) model.ApplyRelaxation();
                        char next = model.Distance.Where(pair => !model.Settled.Contains(pair.Key)).OrderBy(pair => pair.Value).First().Key;
                        Assert.That(model.TrySettle(next), Is.True);
                        log.Action("settle", next - 'A', null, "accepted");
                    }
                }
                else
                {
                    var model = new GraphTraversalExercise(board, kind == GraphLessonKind.Dfs);
                    log.Action("visit", 2, null, Outcome(model.BeginVisit('C')));
                    log.Action("visit", 0, null, Outcome(model.BeginVisit('A')));
                    if (_full) while (!model.Finished)
                    {
                        while (model.HasDiscovery) model.DiscoverNext();
                        char next = model.Next;
                        Assert.That(model.BeginVisit(next), Is.True);
                        log.Action("visit", next - 'A', null, "accepted");
                    }
                }
            });
        }

        private void ExportTree(TreeLessonKind kind)
        {
            string id = kind switch { TreeLessonKind.Basics => "tree-basics", TreeLessonKind.Dfs => "tree-dfs", TreeLessonKind.Bfs => "tree-bfs",
                TreeLessonKind.Search => "bst-search", TreeLessonKind.Insert => "bst-insert", _ => "bst-delete" };
            bool traversal = kind is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
            var models = Enumerable.Range(0, 3).Select(round => TreeLessonRound.Create(kind, round, false, new System.Random(42 + round))).ToArray();
            var model = models[_startRound];
            object snapshot;
            if (traversal) snapshot = new { breadthFirst = kind == TreeLessonKind.Bfs, flexibleWithinLevel = false,
                sizes = models.Select(state => state.Nodes.Count).ToArray(), roundIndex = _startRound, nodes = model.Nodes,
                rounds = models.Select(state => new { nodes = state.Nodes, order = (string)Private(state, "_order") }).ToArray() };
            else snapshot = new { rounds = models.Select(state => new TreeWorkRound {
                Nodes = kind == TreeLessonKind.Basics ? (Dictionary<int, int>)Private(state, "_reference") : new Dictionary<int, int>(state.Nodes),
                Tasks = kind == TreeLessonKind.Basics ? Array.Empty<int>() : (int[])Private(state, "_targets"),
                LayoutSlots = kind == TreeLessonKind.Basics ? state.LayoutSlots.ToArray() : (int[])Private(state, "_layout") }).ToArray(), roundIndex = _startRound };
            Emit(id, snapshot, log => {
                if (!traversal) log.Action("round", _startRound, null, "accepted");
                var correct = model.Expected;
                var wrong = new TreeMove(correct.Kind, 99, correct.Item);
                string action = TreeAction(kind, correct.Kind);
                int? target = traversal ? _startRound : correct.Kind is TreeMoveKind.Place or TreeMoveKind.Label ? correct.Item : (int?)null;
                log.Action(action, wrong.Slot, target, Outcome(model.TryApply(wrong)));
                log.Action(action, correct.Slot, target, Outcome(model.TryApply(correct)));
                if (_full) FinishTrees(models, kind, log, _startRound);
            }, difficulty: 2);
        }

        private static string TreeAction(TreeLessonKind lesson, TreeMoveKind move) => move switch
        {
            TreeMoveKind.Visit => "visit",
            TreeMoveKind.Place => lesson == TreeLessonKind.Basics ? "node" : "insert",
            TreeMoveKind.Label => "label",
            TreeMoveKind.Remove => "remove",
            TreeMoveKind.Expand or TreeMoveKind.AddChild => "inspect",
            _ => "replace"
        };

        private static void FinishSelection(SelectionSort model, GameplayAttemptRecorder log)
        {
            while (!model.Finished)
            {
                int target = model.SettledCount;
                int id = model.Items.Skip(target).OrderBy(item => item.Value).First().Id;
                Assert.That(model.Place(id, target), Is.EqualTo(SelectionPlacement.Correct));
                log.Action("select", id, target, "accepted");
            }
        }

        private static void FinishInsertion(InsertionSort model, GameplayAttemptRecorder log)
        {
            while (!model.Finished)
            {
                string action = !model.Key.HasValue ? "lift" : model.NeedsShift ? "shift" : "insert";
                int id = model.NextItem.Id, target = model.NextTarget;
                Assert.That(model.Move(id, target), Is.EqualTo(InsertionMoveResult.Applied));
                log.Action(action, id, target, "accepted");
            }
        }

        private static void FinishMerge(MergeSort model, GameplayAttemptRecorder log)
        {
            while (model.Phase == MergePhase.Split)
            {
                var group = model.Groups.First(model.CanSplit);
                int before = model.Actions.Count;
                Assert.That(model.Split(group), Is.True);
                foreach (var action in model.Actions.Skip(before))
                    log.Action(action.Action, action.Index, action.Target, "accepted", new { gesture = "split-group", group = group.Id });
            }
            while (!model.Finished)
            {
                var group = model.Groups.First(group => model.Ready(group) && model.Expected(group).HasValue);
                int id = model.Expected(group).Value.Id, slot = group.Items.Count;
                Assert.That(model.Place(id, group.Id, slot), Is.EqualTo(MergeMove.Placed));
                log.Action("merge", id, group.Id, "accepted", new { slot });
            }
        }

        private static void FinishQuick(QuickSort model, GameplayAttemptRecorder log)
        {
            while (!model.Finished)
            {
                if (model.Pivot < 0)
                {
                    int pivot = model.Order[model.Start + model.Count / 2];
                    Assert.That(model.Move(pivot, QuickLane.Equal), Is.True);
                    log.Action("pivot", pivot, null, "accepted");
                }
                foreach (int id in model.Order.Skip(model.Start).Take(model.Count).Where(id => model.Location(id) == QuickLane.Source).ToArray())
                {
                    var lane = model.Compare(id);
                    Assert.That(model.Move(id, lane), Is.True);
                    log.Action(lane.ToString().ToLowerInvariant(), id, null, "accepted");
                }
                Assert.That(model.CommitPartition(), Is.True);
            }
        }

        private static void FinishSearch(SearchRound model, GameplayAttemptRecorder log)
        {
            if (model.Kind == SearchKind.Linear)
            {
                while (model.Cursor < model.TargetIndex)
                {
                    int index = model.Cursor + 1;
                    Assert.That(model.Tap(index), Is.EqualTo(SearchAction.Reveal));
                    log.Action("scan", index, null, "accepted");
                }
                Assert.That(model.Tap(model.TargetIndex), Is.EqualTo(SearchAction.Found));
                log.Action("claim", model.TargetIndex, null, "accepted");
                return;
            }
            while (!model.Finished)
            {
                if (model.HasBoundaryMove)
                {
                    bool left = model.Values[model.Middle] < model.Target;
                    int target = model.Middle + (left ? 1 : -1);
                    Assert.That(model.Move(left ? SearchBound.Left : SearchBound.Right, target), Is.EqualTo(SearchAction.Move));
                    log.Action(left ? "move-left" : "move-right", target, null, "accepted");
                }
                int index = (model.Low + model.High) / 2;
                Assert.That(model.Tap(index), Is.EqualTo(SearchAction.Reveal));
                log.Action("reveal", index, null, "accepted");
                Assert.That(model.Tap(index), Is.EqualTo(SearchAction.Compare).Or.EqualTo(SearchAction.Found));
                log.Action("choose-middle", index, null, "accepted");
            }
        }

        private static void FinishMatrix(MatrixExercise model, GameplayAttemptRecorder log)
        {
            while (!model.Finished)
            {
                if (model.PhaseComplete)
                {
                    Assert.That(model.Advance(), Is.True);
                    log.Stage(model.InputSnapshot());
                    continue;
                }
                if (model.RequiresBacktrack)
                {
                    int from = model.DepthCurrent;
                    Assert.That(model.Backtrack(), Is.True);
                    log.Action("backtrack", from, null, "accepted");
                    continue;
                }
                int cell = model.ExpectedCell;
                if (model.Phase == MatrixPhase.Place)
                {
                    int card = model.ExpectedCard;
                    Assert.That(model.Place(card, cell), Is.True);
                    log.Action("place", card, cell, "accepted");
                }
                else
                {
                    Assert.That(model.Select(cell), Is.True);
                    log.Action("select", cell, null, "accepted");
                }
            }
        }

        private static void FinishTrees(TreeLessonRound[] models, TreeLessonKind kind, GameplayAttemptRecorder log, int startRound)
        {
            bool traversal = kind is TreeLessonKind.Dfs or TreeLessonKind.Bfs;
            for (int round = startRound; round < models.Length; round++)
            {
                var model = models[round];
                if (round > startRound)
                {
                    var snapshot = (Newtonsoft.Json.Linq.JObject)log.Attempt.Log.InputSnapshot.DeepClone();
                    snapshot["roundIndex"] = round;
                    if (traversal) snapshot["nodes"] = Newtonsoft.Json.Linq.JToken.FromObject(model.Nodes);
                    log.Stage(snapshot);
                    if (!traversal) log.Action("round", round, null, "accepted");
                }
                while (!model.Finished)
                {
                    var move = model.Expected;
                    string action = TreeAction(kind, move.Kind);
                    int index = move.Kind == TreeMoveKind.Replace ? move.Item : move.Slot;
                    int? target = traversal ? round : move.Kind == TreeMoveKind.Replace ? move.Slot : move.Kind is TreeMoveKind.Place or TreeMoveKind.Label ? move.Item : (int?)null;
                    Assert.That(model.TryApply(move), Is.True);
                    log.Action(action, index, target, "accepted", new { roundIndex = round });
                }
            }
        }

        private static object Private(object value, string name) => value.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value);
        private static string Outcome(bool accepted) => accepted ? "accepted" : "rejected";
        private void Emit(string lesson, object snapshot, Action<GameplayAttemptRecorder> inputs, int difficulty = 0)
        {
            int elapsed = 0;
            var recorder = new GameplayAttemptRecorder("synthetic-fixture-learner", lesson, difficulty, 1, null, null,
                snapshot, _ => { }, () => elapsed += 100);
            inputs(recorder);
            recorder.End(_full ? "completed" : "abandoned", _full ? null : "fixture_exit");
            Assert.That(recorder.Attempt.Log.Events.Any(entry => entry.ClientOutcome == "accepted"), Is.True, lesson);
            Save(lesson, recorder.Attempt);
        }
        private void Save(string lesson, object attempt)
        {
            string filename = lesson + (_startRound > 0 ? "-round" + _startRound : "");
            File.WriteAllText(Path.Combine(_directory, filename + ".json"), JsonConvert.SerializeObject(attempt, Json));
            _exported.Add(filename);
        }
    }
}

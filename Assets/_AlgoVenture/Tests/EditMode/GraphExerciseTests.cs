using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class GraphExerciseTests
    {
        [TestCase("AB BC CD DE", 9)]
        [TestCase("AB BD CD DE", 10)]
        public void BasicsAcceptsDifferentConnectedNetworks(string edges, int cost)
        {
            var mission = new GraphRoadMission();
            foreach (string edge in edges.Split(' ')) Assert.That(mission.Connect(edge[0], edge[1]), Is.True);
            Assert.That(mission.Finished, Is.True);
            Assert.That(mission.Reachable().Count, Is.EqualTo(5));
            Assert.That(mission.Cost, Is.EqualTo(cost));
        }

        [Test]
        public void BasicsAllowsOverBudgetDraftsAndFinishesAfterRemovingAnExtraRoad()
        {
            var mission = new GraphRoadMission();
            foreach (string edge in "AE AB BC CD DE".Split(' ')) mission.Connect(edge[0], edge[1]);
            Assert.That(mission.Cost, Is.EqualTo(18));
            Assert.That(mission.Finished, Is.False);
            Assert.That(mission.Connect('E', 'A'), Is.False);
            Assert.That(mission.Connect('A', 'A'), Is.False);
            Assert.That(mission.Remove("AE"), Is.True);
            Assert.That(mission.Finished, Is.True);
            Assert.That(mission.Cost, Is.EqualTo(9));
        }

        [TestCase(1, 12, "AB BC CE BD DF", 11)]
        [TestCase(2, 14, "AC AB CE DE EG FG", 14)]
        public void NewRoadMissionsAcceptNetworksWithinTheirOwnBudgets(int level, int budget, string edges, int cost)
        {
            var mission = new GraphRoadMission(level);
            Assert.That(mission.Budget, Is.EqualTo(budget));
            Assert.That(mission.Board.Vertices.Count, Is.EqualTo(5 + level));
            Assert.That(GraphLessonData.Challenge(GraphLessonKind.Basics, level).Vertices, Is.EqualTo(mission.Board.Vertices));
            foreach (var a in mission.Board.Vertices)
                foreach (var b in mission.Board.Vertices.Where(vertex => vertex.Id != a.Id))
                    Assert.That(mission.RoadCost(a.Id, b.Id), Is.Positive.And.EqualTo(mission.RoadCost(b.Id, a.Id)));
            foreach (string edge in edges.Split(' ')) Assert.That(mission.Connect(edge[0], edge[1]), Is.True);
            Assert.That(mission.Reachable().Count, Is.EqualTo(5 + level));
            Assert.That(mission.Cost, Is.EqualTo(cost));
            Assert.That(mission.Finished, Is.True);
        }

        [TestCase(GraphLessonKind.Bfs, 0, "ABCD")]
        [TestCase(GraphLessonKind.Bfs, 1, "ABCEG")]
        [TestCase(GraphLessonKind.Bfs, 2, "ABCDEFG")]
        [TestCase(GraphLessonKind.Dfs, 0, "ABDE")]
        [TestCase(GraphLessonKind.Dfs, 1, "ABDCF")]
        [TestCase(GraphLessonKind.Dfs, 2, "ABDECFG")]
        public void TraversalUsesTheDraftOrderWithoutRepeatingVertices(GraphLessonKind kind, int level, string order)
        {
            var run = new GraphTraversalExercise(GraphLessonData.Challenge(kind, level), kind == GraphLessonKind.Dfs);
            foreach (char vertex in order)
            {
                var queue = run.Waiting.ToArray();
                char wrong = run.Board.Vertices.First(candidate => candidate.Id != vertex).Id;
                Assert.That(run.BeginVisit(wrong), Is.False);
                Assert.That(run.Waiting, Is.EqualTo(queue));
                Assert.That(run.BeginVisit(vertex), Is.True);
                while (run.HasDiscovery) run.DiscoverNext();
                Assert.That(run.Waiting.Distinct().Count(), Is.EqualTo(run.Waiting.Count));
            }
            Assert.That(run.Visited, Is.EqualTo(order.ToCharArray()));
            Assert.That(run.Finished, Is.True);
            if (kind == GraphLessonKind.Bfs && level == 2)
                Assert.That(run.PathFromStart('G'), Is.EqualTo("ABEG".ToCharArray()));
        }

        [Test]
        public void ManualBfsLetsThePlayerChooseNeighborsBeforeTakingTheNextFront()
        {
            var board = GraphLessonData.Challenge(GraphLessonKind.Bfs, 0);
            var run = new GraphTraversalExercise(board, depthFirst: false, manualDiscovery: true);
            Assert.That(run.TryDiscover('B'), Is.False);
            Assert.That(run.BeginVisit('A'), Is.True);
            Assert.That(run.Waiting, Is.Empty);
            Assert.That(run.TryDiscover('D'), Is.False);
            Assert.That(run.TryDiscover('C'), Is.True);
            Assert.That(run.TryDiscover('C'), Is.False);
            Assert.That(run.BeginVisit('C'), Is.False);
            Assert.That(run.TryDiscover('B'), Is.True);
            Assert.That(run.Waiting, Is.EqualTo(new[] { 'C', 'B' }));
            Assert.That(run.BeginVisit('B'), Is.False);
            Assert.That(run.BeginVisit('C'), Is.True);
            Assert.That(run.BeginVisit('B'), Is.True);
            Assert.That(run.TryDiscover('D'), Is.True);
            Assert.That(run.BeginVisit('D'), Is.True);
            Assert.That(run.Finished, Is.True);
            Assert.That(run.CopyActions().Select(step => (step.Action, step.Index)), Is.EqualTo(new[]
            {
                ("visit", 0), ("enqueue", 2), ("enqueue", 1), ("visit", 2),
                ("visit", 1), ("enqueue", 3), ("visit", 3)
            }));
        }

        [Test]
        public void ManualDfsKeepsTheActivePathAndAllowsBacktrackingOnlyAtADeadEnd()
        {
            var board = GraphLessonData.Challenge(GraphLessonKind.Bfs, 0);
            var run = new GraphTraversalExercise(board, depthFirst: true, manualDiscovery: true);
            Assert.That(run.Waiting, Is.Empty);
            Assert.That(run.BeginVisit('C'), Is.False);
            Assert.That(run.BeginVisit('A'), Is.True);
            Assert.That(run.BeginVisit('D'), Is.False);
            Assert.That(run.BeginVisit('B'), Is.True);
            Assert.That(run.Waiting, Is.EqualTo(new[] { 'A', 'B' }));
            Assert.That(run.TryBacktrack(), Is.False);
            Assert.That(run.BeginVisit('D'), Is.True);
            Assert.That(run.BeginVisit('C'), Is.False);
            Assert.That(run.TryBacktrack(), Is.True);
            Assert.That(run.Current, Is.EqualTo('B'));
            Assert.That(run.TryBacktrack(), Is.True);
            Assert.That(run.Waiting, Is.EqualTo(new[] { 'A' }));
            Assert.That(run.Visited, Is.EqualTo(new[] { 'A', 'B', 'D' }));
            Assert.That(run.BeginVisit('B'), Is.False);
            Assert.That(run.BeginVisit('C'), Is.True);
            Assert.That(run.Finished, Is.True);
            Assert.That(run.TryBacktrack(), Is.False);
            Assert.That(run.CopyActions().Select(step => (step.Action, step.Index)), Is.EqualTo(new[]
            {
                ("visit", 0), ("visit", 1), ("visit", 3), ("backtrack", 3), ("backtrack", 1), ("visit", 2)
            }));

            var rightFirst = new GraphTraversalExercise(board, depthFirst: true, manualDiscovery: true);
            Assert.That(rightFirst.BeginVisit('A'), Is.True);
            Assert.That(rightFirst.BeginVisit('C'), Is.True);
            Assert.That(rightFirst.TryBacktrack(), Is.True);
            Assert.That(rightFirst.BeginVisit('B'), Is.True);
            Assert.That(rightFirst.BeginVisit('D'), Is.True);
            Assert.That(rightFirst.Finished, Is.True);
        }

        [Test]
        public void DfsReprioritizesAWaitingNeighborAndCanBacktrack()
        {
            var hard = new GraphTraversalExercise(GraphLessonData.Challenge(GraphLessonKind.Dfs, 2), true);
            foreach (char vertex in "ABDE") hard.BeginVisit(vertex);
            Assert.That(hard.ParentOf('C'), Is.EqualTo('E'));
            Assert.That(hard.Waiting.Count(vertex => vertex == 'C'), Is.EqualTo(1));
            var medium = new GraphTraversalExercise(GraphLessonData.Challenge(GraphLessonKind.Dfs, 1), true);
            foreach (char vertex in "ABD") medium.BeginVisit(vertex);
            Assert.That(medium.RouteTo('C'), Is.EqualTo("DBAC".ToCharArray()));
        }

        [TestCase(0, 6, "ACEG")]
        [TestCase(1, 8, "ABEG")]
        [TestCase(2, 7, "ACFG")]
        public void DijkstraFindsTheShortestPathForEveryLevel(int level, int distance, string path)
        {
            var board = GraphLessonData.Challenge(GraphLessonKind.Dijkstra, level);
            var run = new DijkstraExercise(board);
            while (!run.Finished)
            {
                char id = board.Vertices.First(vertex => !run.Settled.Contains(vertex.Id) &&
                    run.Distance.TryGetValue(vertex.Id, out int value) && value == run.Minimum).Id;
                Assert.That(run.TrySettle(id), Is.True);
                while (run.Pending.HasValue) Assert.That(run.ApplyRelaxation(), Is.True);
            }
            Assert.That(run.Distance['G'], Is.EqualTo(distance));
            Assert.That(run.FinalPath(), Is.EqualTo(path.ToCharArray()));
        }

        [Test]
        public void DijkstraCommitsOnlyAfterEachBeatAndDoesNotStopAtATentativeGoal()
        {
            var run = new DijkstraExercise(GraphLessonData.Challenge(GraphLessonKind.Dijkstra, 0));
            Assert.That(run.TrySettle('A'), Is.True);
            Assert.That(run.Distance.ContainsKey('B'), Is.False);
            Assert.That(run.TrySettle('C'), Is.False);
            FinishEdges(run);
            Assert.That(run.TrySettle('B'), Is.False);
            Assert.That(run.TrySettle('C'), Is.True);
            Assert.That(run.Pending.Value.Candidate, Is.EqualTo(3));
            Assert.That(run.Distance['B'], Is.EqualTo(6));
            FinishEdges(run);
            Assert.That(run.Distance['B'], Is.EqualTo(3));
            Assert.That(run.TrySettle('B'), Is.True);
            FinishEdges(run);
            Assert.That(run.Distance['E'], Is.EqualTo(4));
            Assert.That(run.Distance['G'], Is.EqualTo(12));
            Assert.That(run.TrySettle('G'), Is.False);
            Assert.That(run.Finished, Is.False);
        }

        [Test]
        public void DijkstraAcceptsTiesAndPreservesTheFirstEqualPath()
        {
            var graph = new GraphBoard(new[] { new GraphVertex('A', 0, 0), new GraphVertex('B', 0, 0),
                new GraphVertex('C', 0, 0), new GraphVertex('G', 0, 0) }, new[] { new GraphEdge('A', 'B', 1),
                new GraphEdge('A', 'C', 1), new GraphEdge('B', 'G', 2), new GraphEdge('C', 'G', 2) }, GraphStyle.Weighted);
            var run = new DijkstraExercise(graph);
            run.TrySettle('A'); FinishEdges(run);
            Assert.That(run.TrySettle('C'), Is.True);
            FinishEdges(run);
            Assert.That(run.TrySettle('B'), Is.True);
            FinishEdges(run);
            Assert.That(run.TrySettle('G'), Is.True);
            Assert.That(run.FinalPath(), Is.EqualTo("ACG".ToCharArray()));
        }

        [TestCase(GraphLessonKind.Basics, 12, 6)]
        [TestCase(GraphLessonKind.Bfs, 14, 29)]
        [TestCase(GraphLessonKind.Dijkstra, 31, 12)]
        public void DemoTracksOperationsSeparatelyFromSnapshots(GraphLessonKind kind, int count, int operations)
        {
            var frames = GraphDemo.Create(kind);
            Assert.That(frames.Count, Is.GreaterThan(count));
            Assert.That(frames[0].Operations, Is.Zero);
            Assert.That(frames.Last().Operations, Is.EqualTo(operations));
            Assert.That(frames.Select(frame => frame.Operations), Is.Ordered);
            var questions = frames.Select((frame, index) => (frame, index))
                .Where(item => item.frame.Teaching == GraphTeachingCue.Question).ToArray();
            Assert.That(questions.Length, Is.GreaterThanOrEqualTo(2));
            foreach (var (question, index) in questions)
            {
                var previous = frames[index - 1];
                Assert.That(question.Seconds, Is.GreaterThanOrEqualTo(5));
                Assert.That(question.Operations, Is.EqualTo(previous.Operations));
                Assert.That(question.Waiting, Is.EqualTo(previous.Waiting));
                Assert.That(question.Visited, Is.EqualTo(previous.Visited));
                Assert.That(question.Path, Is.Empty);
                Assert.That(question.Relaxation, Is.Null);
                Assert.That(frames.Skip(index + 1).TakeWhile(frame => frame.Teaching != GraphTeachingCue.Question)
                    .Any(frame => frame.Teaching == GraphTeachingCue.Answer), Is.True);
            }
            if (kind == GraphLessonKind.Dijkstra)
            {
                var comparison = frames.First(frame => frame.Beat == GraphBeat.Compare && frame.Relaxation?.Candidate == 3);
                Assert.That(comparison.Distance['B'], Is.EqualTo(6));
                var landing = frames.First(frame => frame.Beat == GraphBeat.Land && frame.Relaxation?.Candidate == 3);
                var travel = frames.First(frame => frame.Beat == GraphBeat.Travel && frame.Relaxation?.Candidate == 3);
                Assert.That(comparison.Operations, Is.EqualTo(travel.Operations + 1));
                Assert.That(landing.Operations, Is.EqualTo(comparison.Operations));
                Assert.That(landing.Distance['B'], Is.EqualTo(6), "The original distance is visible until the card lands.");
                Assert.That(frames[frames.ToList().IndexOf(landing) + 1].Distance['B'], Is.EqualTo(3));
                Assert.That(frames[frames.Count - 2].Wave, Is.True);
                Assert.That(frames.Last().Path, Is.EqualTo("ACEG".ToCharArray()));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DfsStackUsesTopAndNeverQueuesAVertexTwice(bool manual)
        {
            var board = GraphLessonData.Challenge(GraphLessonKind.Dfs, 2);
            var run = new GraphTraversalExercise(board, depthFirst: true, manualDiscovery: manual, useDfsStack: true);
            Assert.That(run.Waiting, Is.EqualTo("A".ToCharArray()));
            Assert.That(run.BeginVisit('B'), Is.False);
            Assert.That(run.BeginVisit('A'), Is.True);
            if (manual)
            {
                Assert.That(run.DiscoveryCandidates, Is.EquivalentTo(new[] { 'B', 'C' }));
                Assert.That(run.BeginVisit('B'), Is.False);
                Assert.That(run.TryDiscover('G'), Is.False);
                Assert.That(run.TryDiscover('C'), Is.True);
                Assert.That(run.TryDiscover('C'), Is.False);
                Assert.That(run.TryDiscover('B'), Is.True);
            }
            Assert.That(run.Waiting, Is.EqualTo("CB".ToCharArray()));
            Assert.That(run.BeginVisit('C'), Is.False);
            while (!run.Finished)
            {
                Assert.That(run.Waiting, Is.Unique);
                Assert.That(run.Waiting.Intersect(run.Visited), Is.Empty);
                Assert.That(run.BeginVisit(run.Next), Is.True);
                while (run.HasDiscovery) run.DiscoverNext();
            }
            Assert.That(run.Visited, Is.EqualTo("ABDEGFC".ToCharArray()));
            Assert.That(run.Waiting, Is.Empty);
        }

        [Test]
        public void HardDfsKeepsTheExistingGCardInPlaceWhenReachedFromB()
        {
            var layout = GraphLessonData.Challenge(GraphLessonKind.Dfs, 2);
            var edges = "AB AC AF AG BD BG DE DG EG".Split(' ').Select(edge => new GraphEdge(edge[0], edge[1])).ToArray();
            var board = new GraphBoard(layout.Vertices, edges, layout.Style);
            var run = new GraphTraversalExercise(board, depthFirst: true, manualDiscovery: true, useDfsStack: true);
            Assert.That(run.BeginVisit('A'), Is.True);
            foreach (char next in "GCBF") Assert.That(run.TryDiscover(next), Is.True);
            Assert.That(run.BeginVisit('F'), Is.True);
            Assert.That(run.BeginVisit('B'), Is.True);
            Assert.That(run.TryDiscover('D'), Is.True);
            Assert.That(run.TryDiscover('G'), Is.False, "G was already pushed from A.");
            Assert.That(run.Waiting, Is.EqualTo("GCD".ToCharArray()));
            Assert.That(run.BeginVisit('D'), Is.True);
            Assert.That(run.TryDiscover('E'), Is.True);
            Assert.That(run.BeginVisit('E'), Is.True);
            Assert.That(run.BeginVisit('C'), Is.True);
            Assert.That(run.BeginVisit('G'), Is.True);
            Assert.That(run.Visited, Is.EqualTo("AFBDECG".ToCharArray()));
            Assert.That(run.Waiting, Is.Empty);
        }

        [TestCase('C')]
        [TestCase('D')]
        public void PathDfsMustExploreUnvisitedNeighborsBeforeBacktracking(char branch)
        {
            var layout = GraphLessonData.Challenge(GraphLessonKind.Dfs, 2);
            var edges = "AB AC AD AE AG DE DF EF CF".Split(' ')
                .Select(edge => new GraphEdge(edge[0], edge[1])).ToArray();
            var run = new GraphTraversalExercise(new GraphBoard(layout.Vertices, edges, layout.Style),
                depthFirst: true, manualDiscovery: true);

            foreach (char vertex in "AEF") Assert.That(run.BeginVisit(vertex), Is.True);
            Assert.That(run.Waiting, Is.EqualTo("AEF".ToCharArray()));
            Assert.That(run.UnvisitedNeighbors, Is.EquivalentTo(new[] { 'C', 'D' }));
            Assert.That(run.BeginVisit('G'), Is.False);
            Assert.That(run.TryBacktrack(), Is.False);

            Assert.That(run.BeginVisit(branch), Is.True);
            Assert.That(run.TryBacktrack(), Is.True);
            Assert.That(run.Current, Is.EqualTo('F'));
            Assert.That(run.Visited, Does.Contain(branch));
            Assert.That(run.BeginVisit(branch == 'C' ? 'D' : 'C'), Is.True);
        }

        [Test]
        public void DfsDemoStackTracksTheActivePath()
        {
            var frames = GraphDemo.Create(GraphLessonKind.Dfs);
            Assert.That(frames.Select(frame => frame.Operations), Is.Ordered);
            Assert.That(frames[0].Waiting, Is.Empty);
            var run = new GraphTraversalExercise(frames[0].Board, depthFirst: true, manualDiscovery: true);
            foreach (var (before, after) in frames.Zip(frames.Skip(1), (before, after) => (before, after)))
            {
                Assert.That(after.DfsStack, Is.True);
                Assert.That(after.Waiting, Is.Unique);
                Assert.That(after.Waiting.Except(after.Visited), Is.Empty);
                if (after.Visited.Length > before.Visited.Length)
                {
                    char visited = after.Visited.Last();
                    Assert.That(visited, Is.EqualTo(run.SuggestedDfsVisit));
                    Assert.That(run.BeginVisit(visited), Is.True);
                }
                else if (after.Waiting.Length < before.Waiting.Length)
                    Assert.That(run.TryBacktrack(), Is.True);
                Assert.That(after.Waiting, Is.EqualTo(run.Waiting));
                Assert.That(after.Visited, Is.EqualTo(run.Visited));
            }
            Assert.That(frames.Any(frame => frame.Route.Length == 2), Is.True);
            Assert.That(frames.Last().Visited, Is.EquivalentTo(frames.Last().Board.Vertices.Select(vertex => vertex.Id)));
        }

        private static void FinishEdges(DijkstraExercise run)
        {
            while (run.Pending.HasValue) run.ApplyRelaxation();
        }
    }
}

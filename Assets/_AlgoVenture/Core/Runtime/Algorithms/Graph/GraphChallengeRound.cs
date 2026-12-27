using System;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class GraphChallengeRound
    {
        private readonly GraphLessonKind _lesson;
        private readonly int _level;
        private readonly bool _dijkstraNumberLine;
        private char? _placedDestination;
        public event Action<LessonMoveEvent> Moved;
        public GraphRoadMission Roads { get; }
        public GraphTraversalExercise Traversal { get; }
        public DijkstraExercise Dijkstra { get; }
        public LessonRoundSession Session { get; }
        public int Mistakes { get; private set; }
        public bool Finished => Roads?.Finished ?? Traversal?.Finished ?? Dijkstra.Finished;

        public GraphChallengeRound(GraphLessonKind lesson, int level, IssuedGraphBoard plan, float timeLimit)
        {
            _lesson = lesson;
            _level = level;
            if (lesson == GraphLessonKind.Dijkstra)
                _dijkstraNumberLine = plan == null || plan.DijkstraTraceBack.HasValue;
            var issued = plan == null ? null : GraphLessonData.FromChallenge(lesson, level, plan);
            if (lesson == GraphLessonKind.Basics)
                Roads = issued == null ? new GraphRoadMission(level) : new GraphRoadMission(issued, plan.Budget);
            else
            {
                var board = issued ?? GraphLessonData.Challenge(lesson, level);
                if (lesson == GraphLessonKind.Dijkstra) Dijkstra = new DijkstraExercise(board);
                else
                {
                    bool depthFirst = lesson == GraphLessonKind.Dfs;
                    Traversal = new GraphTraversalExercise(board, depthFirst, depthFirst || (plan?.ManualDiscovery ?? level > 0));
                }
            }
            Session = new LessonRoundSession(timeLimit, () => Finished, () => Mistakes);
        }

        public object InputSnapshot()
        {
            var board = Roads?.Board ?? Dijkstra?.Board ?? Traversal.Board;
            var edges = Roads != null
                ? board.Vertices.SelectMany(v => board.Vertices.Where(w => v.Id < w.Id)
                    .Select(w => new { from = v.Id - 'A', to = w.Id - 'A', weight = Roads.RoadCost(v.Id, w.Id) }))
                    .Where(edge => edge.weight > 0).ToArray()
                : board.Edges.Select(edge => new { from = edge.From - 'A', to = edge.To - 'A', weight = edge.Weight }).ToArray();
            if (_dijkstraNumberLine)
                return new { edges, budget = 0, dijkstraTraceBack = false };
            return _lesson == GraphLessonKind.Dfs
                ? new { edges, budget = 0, manualDiscovery = _level > 0, dfsStackVersion = IssuedGraphBoard.CurrentDfsStackVersion }
                : new { edges, budget = Roads?.Budget ?? 0, manualDiscovery = Traversal?.ManualDiscovery == true };
        }

        public bool Connect(char from, char to)
        {
            if (Session.Ended) return false;
            bool accepted = Roads.Connect(from, to);
            Record("build", GraphRoadMission.EdgeIndex(from, to), accepted);
            return accepted;
        }

        public bool Remove(string edge)
        {
            if (Session.Ended || edge?.Length != 2) return false;
            bool removed = Roads.Remove(edge);
            Moved?.Invoke(new LessonMoveEvent("build", GraphRoadMission.EdgeIndex(edge[0], edge[1]), null,
                removed ? "undone" : "rejected", new { gesture = "remove" }));
            return removed;
        }

        private void Record(string name, int index, bool accepted, int? target = null) =>
            Moved?.Invoke(new LessonMoveEvent(name, index, target, accepted ? "accepted" : "rejected"));

        public bool Visit(char id, out bool discovering)
        {
            discovering = Traversal.ManualDiscovery && Traversal.HasDiscovery;
            if (Session.Ended) return false;
            bool accepted = discovering ? Traversal.TryDiscover(id) : Traversal.BeginVisit(id);
            if (!accepted) Mistakes++;
            else if (!Traversal.ManualDiscovery)
                while (Traversal.HasDiscovery) Traversal.DiscoverNext();
            Record(discovering ? "enqueue" : "visit", id - 'A', accepted);
            return accepted;
        }

        public bool Backtrack()
        {
            if (Session.Ended) return false;
            char from = Traversal.Current;
            bool accepted = Traversal.TryBacktrack();
            if (!accepted) Mistakes++;
            Record("backtrack", from - 'A', accepted);
            return accepted;
        }

        public bool Settle(char id)
        {
            if (Session.Ended || Dijkstra.PendingEdges.Count > 0) return false;
            bool accepted = Dijkstra.TrySettle(id);
            if (!accepted) Mistakes++;
            Record("settle", id - 'A', accepted);
            return accepted;
        }

        public bool PlaceDijkstraDistance(char to, int candidate)
        {
            if (Session.Ended || Dijkstra.PendingTo(to) is not GraphRelaxation edge) return false;
            bool accepted = candidate == edge.Candidate;
            _placedDestination = accepted ? to : null;
            return RecordDijkstraDecision("drop-distance", to, accepted, candidate);
        }

        public bool ReviewDijkstraEdge(char to, bool update)
        {
            if (Session.Ended || _placedDestination != to || Dijkstra.PendingTo(to) is not GraphRelaxation edge)
                return false;
            bool accepted = Dijkstra.ApplyRelaxation(to, edge.Candidate, update);
            if (accepted) _placedDestination = null;
            return RecordDijkstraDecision(update ? "update-distance" : "keep-distance", to, accepted);
        }

        private bool RecordDijkstraDecision(string action, char id, bool accepted, int? target = null)
        {
            if (_dijkstraNumberLine)
            {
                if (!accepted) Mistakes++;
                Record(action, id - 'A', accepted, target);
            }
            return accepted;
        }
    }
}

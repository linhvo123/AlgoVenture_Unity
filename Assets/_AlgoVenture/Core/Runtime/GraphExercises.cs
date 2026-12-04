using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class GraphRoadMission
    {
        private static readonly (int Budget, Dictionary<string, GraphEdge> Roads)[] Levels =
        {
            (10, RoadOptions("AB2 AC6 AD6 AE9 BC2 BD3 BE7 CD1 CE6 DE4")),
            (12, RoadOptions("AB2 AC6 AD7 AE8 AF9 BC2 BD3 BE6 BF8 CD5 CE2 CF7 DE4 DF2 EF3")),
            (14, RoadOptions("AB3 AC2 AD7 AE9 AF8 AG12 BC5 BD3 BE4 BF9 BG8 CD7 CE2 CF3 CG9 DE2 DF5 DG6 EF4 EG3 FG2"))
        };
        private readonly List<GraphEdge> _roads = new();
        private readonly Dictionary<string, GraphEdge> _options;
        public int Budget { get; }
        public GraphBoard Board { get; }
        public int Cost => _roads.Sum(edge => edge.Weight);
        internal static int EdgeIndex(char first, char second)
        {
            int from = Math.Min(first, second) - 'A', to = Math.Max(first, second) - 'A';
            return to * (to - 1) / 2 + from;
        }
        public GameplayAction[] CopyActions() => _roads.Select(edge => new GameplayAction
            { Action = "build", Index = EdgeIndex(edge.From, edge.To) }).ToArray();
        public bool Finished { get; private set; }

        public GraphRoadMission(int level = 0)
        {
            if (level < 0 || level >= Levels.Length) throw new ArgumentOutOfRangeException(nameof(level));
            var setup = Levels[level];
            Budget = setup.Budget;
            _options = setup.Roads;
            Board = GraphLessonData.RoadBoard(level, _roads.AsReadOnly());
        }

        public GraphRoadMission(GraphBoard options, int budget)
        {
            Budget = budget;
            _options = options.Edges.ToDictionary(edge => edge.Id);
            Board = new GraphBoard(options.Vertices, _roads.AsReadOnly(), options.Style);
        }

        private static Dictionary<string, GraphEdge> RoadOptions(string edges) =>
            GraphLessonData.Edges(edges).ToDictionary(edge => edge.Id);

        public int RoadCost(char a, char b) => TryGetRoad(a, b, out var edge) ? edge.Weight : 0;
        private bool TryGetRoad(char a, char b, out GraphEdge edge) =>
            _options.TryGetValue(a < b ? string.Concat(a, b) : string.Concat(b, a), out edge);

        public bool Connect(char from, char to)
        {
            if (Finished || !TryGetRoad(from, to, out var edge) || _roads.Any(road => road.Id == edge.Id)) return false;
            _roads.Add(edge);
            Finished = Cost <= Budget && Reachable().Count == Board.Vertices.Count;
            return true;
        }

        public bool Remove(string edge)
        {
            if (Finished || _roads.RemoveAll(road => road.Id == edge) == 0) return false;
            Finished = Cost <= Budget && Reachable().Count == Board.Vertices.Count;
            return true;
        }

        public IReadOnlyCollection<char> Reachable()
        {
            var seen = new HashSet<char> { 'A' };
            var queue = new Queue<char>();
            queue.Enqueue('A');
            while (queue.Count > 0)
            {
                char at = queue.Dequeue();
                foreach (var road in Board.From(at))
                {
                    char next = road.Other(at);
                    if (seen.Add(next)) queue.Enqueue(next);
                }
            }
            return seen;
        }
    }

    public sealed class GraphTraversalExercise
    {
        public GraphBoard Board { get; }
        public bool DepthFirst { get; }
        public bool ManualDiscovery { get; }
        public bool UsesDfsStack { get; }
        public bool ManualDepthFirst => DepthFirst && ManualDiscovery && !UsesDfsStack;
        public IEnumerable<char> UnvisitedNeighbors => Current == '\0' ? Enumerable.Empty<char>() :
            Board.From(Current).Select(edge => edge.Other(Current)).Where(id => !_visited.Contains(id));
        public char? SuggestedDfsVisit
        {
            get
            {
                if (!ManualDepthFirst || Finished) return null;
                if (Current == '\0') return 'A';
                return UnvisitedNeighbors.Select(id => (char?)id).Min();
            }
        }
        public bool HasUnvisitedNeighbor => UnvisitedNeighbors.Any();
        public bool CanBacktrack => ManualDepthFirst && !Finished && _waiting.Count > 1 && !HasUnvisitedNeighbor;
        private readonly List<char> _waiting = new() { 'A' }, _visited = new();
        private readonly Dictionary<char, char> _parent = new();
        private readonly List<char> _discovering = new();
        private readonly Stack<(char Vertex, char Parent)> _stack = new();
        private readonly HashSet<char> _dfsDiscovered = new();
        private readonly GameplayTrace _trace = new();
        public IReadOnlyList<char> Waiting => UsesDfsStack ? _stack.Reverse().Select(entry => entry.Vertex).ToArray() : _waiting;
        public IReadOnlyList<char> Visited => _visited;
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public int Operations { get; private set; }
        public char Current { get; private set; }
        public char Next => UsesDfsStack ? (_stack.TryPeek(out var entry) ? entry.Vertex : '\0') :
            _waiting.Count == 0 ? '\0' : DepthFirst ? _waiting[_waiting.Count - 1] : _waiting[0];
        public bool Finished => _visited.Count == Board.Vertices.Count;
        public bool HasDiscovery => _discovering.Count > 0;
        public IReadOnlyList<char> DiscoveryCandidates => _discovering;
        public char ParentOf(char id) => _parent.GetValueOrDefault(id);
        public string[] DiscoveryEdges() => Board.Edges.Where(edge =>
            ParentOf(edge.To) == edge.From || ParentOf(edge.From) == edge.To).Select(edge => edge.Id).ToArray();

        public char[] PathFromStart(char vertex)
        {
            var path = new Stack<char>();
            for (char at = vertex; at != '\0'; at = ParentOf(at)) path.Push(at);
            return path.Count > 0 && path.Peek() == 'A' ? path.ToArray() : Array.Empty<char>();
        }

        public char[] RouteTo(char target)
        {
            if (Current == '\0' || Current == target) return Array.Empty<char>();
            if (!DepthFirst) return new[] { ParentOf(target), target };
            if (ManualDepthFirst) return new[] { Current, target };
            var tail = new List<char>();
            for (char at = target; at != '\0'; at = ParentOf(at)) tail.Add(at);
            var route = new List<char>();
            for (char at = Current; at != '\0'; at = ParentOf(at))
            {
                route.Add(at);
                int common = tail.IndexOf(at);
                if (common < 0) continue;
                for (int i = common - 1; i >= 0; i--) route.Add(tail[i]);
                return route.ToArray();
            }
            return Array.Empty<char>();
        }

        public GraphTraversalExercise(GraphBoard board, bool depthFirst, bool manualDiscovery = false, bool useDfsStack = false)
        {
            Board = board;
            DepthFirst = depthFirst;
            ManualDiscovery = manualDiscovery;
            UsesDfsStack = depthFirst && useDfsStack;
            if (UsesDfsStack)
            {
                _stack.Push(('A', '\0'));
                _dfsDiscovered.Add('A');
            }
            if (ManualDepthFirst) _waiting.Clear();
        }

        public bool BeginVisit(char id)
        {
            if (ManualDepthFirst) return VisitDepthFirst(id);
            if (Finished || HasDiscovery || id == '\0' || id != Next) return false;
            if (UsesDfsStack)
            {
                var entry = _stack.Pop();
                if (entry.Parent != '\0') _parent[id] = entry.Parent;
            }
            else _waiting.RemoveAt(DepthFirst ? _waiting.Count - 1 : 0);
            _visited.Add(id);
            _trace.Add("visit", id - 'A');
            Current = id;
            Operations++;
            var neighbors = new List<char>();
            foreach (var edge in Board.From(id))
            {
                Operations++;
                char next = edge.Other(id);
                bool seen = UsesDfsStack ? _dfsDiscovered.Contains(next) : _visited.Contains(next);
                if (!seen) neighbors.Add(next);
            }
            if (UsesDfsStack)
            {
                _discovering.AddRange(neighbors.OrderByDescending(next => next));
                if (!ManualDiscovery)
                    while (HasDiscovery) DiscoverNext();
            }
            else if (DepthFirst)
            {
                neighbors.Reverse();
                _waiting.RemoveAll(neighbors.Contains);
                foreach (char next in neighbors) AddWaiting(next);
            }
            else
                foreach (char next in neighbors.Where(next => !_waiting.Contains(next)))
                    _discovering.Add(next);
            return true;
        }

        private bool VisitDepthFirst(char id)
        {
            if (Finished || _visited.Contains(id)) return false;
            if (Current == '\0' ? id != 'A' : !Board.From(Current).Any(edge => edge.Other(Current) == id))
                return false;

            if (Current != '\0') _parent[id] = Current;
            _waiting.Add(id);
            _visited.Add(id);
            Current = id;
            Operations++;
            _trace.Add("visit", id - 'A');
            return true;
        }

        public bool TryBacktrack()
        {
            if (!CanBacktrack) return false;
            _trace.Add("backtrack", Current - 'A');
            _waiting.RemoveAt(_waiting.Count - 1);
            Current = _waiting[_waiting.Count - 1];
            Operations++;
            return true;
        }

        public char DiscoverNext()
        {
            if (!HasDiscovery) return '\0';
            char next = _discovering[0];
            TryDiscover(next);
            return next;
        }

        public bool TryDiscover(char id)
        {
            if (!_discovering.Remove(id)) return false;
            if (UsesDfsStack)
            {
                _stack.Push((id, Current));
                _dfsDiscovered.Add(id);
                Operations++;
                if (ManualDiscovery) _trace.Add("push", id - 'A');
            }
            else
            {
                AddWaiting(id);
                if (ManualDiscovery) _trace.Add("enqueue", id - 'A');
            }
            return true;
        }

        private void AddWaiting(char next)
        {
            _waiting.Add(next);
            _parent[next] = Current;
            Operations++;
        }
    }

    public readonly struct GraphRelaxation
    {
        public readonly char From, To;
        public readonly int Base, Weight;
        public readonly int? Old;
        public int Candidate => Base + Weight;
        public bool Improves => !Old.HasValue || Candidate < Old.Value;
        public GraphRelaxation(char from, char to, int distance, int weight, int? old)
        {
            From = from; To = to; Base = distance; Weight = weight; Old = old;
        }
    }

    public sealed class DijkstraExercise
    {
        public GraphBoard Board { get; }
        private readonly Dictionary<char, int> _distance = new() { ['A'] = 0 };
        private readonly Dictionary<char, char> _parent = new();
        private readonly List<char> _settled = new();
        private readonly List<GraphEdge> _remaining = new();
        public IReadOnlyDictionary<char, int> Distance => _distance;
        public IReadOnlyList<char> Settled => _settled;
        public IReadOnlyList<GraphEdge> PendingEdges => _remaining;
        public char ParentOf(char id) => _parent.GetValueOrDefault(id);
        public GameplayAction[] CopyActions() => _settled.Select(id => new GameplayAction
            { Action = "settle", Index = id - 'A' }).ToArray();
        public char Current { get; private set; }
        public bool Finished => Current == 'G';
        public int? Minimum => _distance.Where(pair => !_settled.Contains(pair.Key)).Select(pair => (int?)pair.Value).Min();

        public DijkstraExercise(GraphBoard board) => Board = board;

        public bool TrySettle(char id)
        {
            if (Finished || _remaining.Count != 0 || _settled.Contains(id) || !_distance.TryGetValue(id, out int value) ||
                value != Minimum) return false;
            Current = id;
            _settled.Add(id);
            if (!Finished)
                foreach (var edge in Board.From(id))
                    if (!_settled.Contains(edge.Other(id))) _remaining.Add(edge);
            return true;
        }

        public GraphRelaxation? Pending => _remaining.Count == 0 ? null : Describe(_remaining[0]);

        public GraphRelaxation? PendingTo(char to)
        {
            int index = _remaining.FindIndex(edge => edge.Other(Current) == to);
            return index < 0 ? null : Describe(_remaining[index]);
        }

        private GraphRelaxation Describe(GraphEdge edge)
        {
            char to = edge.Other(Current);
            return new GraphRelaxation(Current, to, _distance[Current], edge.Weight,
                _distance.TryGetValue(to, out int old) ? old : null);
        }

        public bool ApplyRelaxation() => Pending is GraphRelaxation change &&
            ApplyRelaxation(change.To, change.Candidate, change.Improves);

        public bool ApplyRelaxation(char to, int candidate, bool update)
        {
            int index = _remaining.FindIndex(edge => edge.Other(Current) == to);
            if (index < 0) return false;
            var change = Describe(_remaining[index]);
            if (candidate != change.Candidate || update != change.Improves) return false;

            _remaining.RemoveAt(index);
            if (update)
            {
                _distance[to] = candidate;
                _parent[to] = Current;
            }
            return true;
        }

        public char[] FinalPath()
        {
            if (!Finished) return Array.Empty<char>();
            var path = new Stack<char>();
            char id = 'G';
            while (id != 'A')
            {
                path.Push(id);
                id = _parent[id];
            }
            path.Push('A');
            return path.ToArray();
        }
    }
}

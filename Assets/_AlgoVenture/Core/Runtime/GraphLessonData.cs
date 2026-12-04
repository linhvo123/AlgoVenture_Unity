using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum GraphLessonKind { Basics, Bfs, Dfs, Dijkstra }
    public enum GraphStyle { Undirected, Directed, Weighted }

    public sealed class IssuedGraphBoard
    {
        public IssuedGraphEdge[] Edges { get; set; }
        public int Budget { get; set; }
        public bool ManualDiscovery { get; set; }
        public const int CurrentDfsStackVersion = 3;
        public int? DfsStackVersion { get; set; }
        public bool? DijkstraTraceBack { get; set; }
    }

    public sealed class IssuedGraphEdge
    {
        public int From { get; set; }
        public int To { get; set; }
        public int Weight { get; set; }
    }

    public readonly struct GraphVertex
    {
        public readonly char Id;
        public readonly int X, Y;
        public GraphVertex(char id, int x, int y) { Id = id; X = x; Y = y; }
    }

    public readonly struct GraphEdge
    {
        public readonly char From, To;
        public readonly int Weight;
        public string Id => string.Concat(From, To);
        public GraphEdge(char from, char to, int weight = 1) { From = from; To = to; Weight = weight; }
        public char Other(char id) => id == From ? To : id == To ? From : '\0';
    }

    public sealed class GraphBoard
    {
        public IReadOnlyList<GraphVertex> Vertices { get; }
        public IReadOnlyList<GraphEdge> Edges { get; }
        public GraphStyle Style { get; }

        public GraphBoard(IReadOnlyList<GraphVertex> vertices, IReadOnlyList<GraphEdge> edges, GraphStyle style)
        {
            Vertices = vertices;
            Edges = edges;
            Style = style;
        }

        public IEnumerable<GraphEdge> From(char id) =>
            Edges.Where(edge => edge.From == id || (Style != GraphStyle.Directed && edge.To == id));
    }

    public static class GraphLessonData
    {
        private static readonly GraphVertex[] Basics =
        {
            new('A', 38, 120), new('B', 138, 32), new('C', 138, 208), new('D', 240, 120), new('E', 322, 120)
        };
        private static readonly GraphVertex[] RoadsMedium =
        {
            new('A', 38, 120), new('B', 125, 36), new('C', 125, 204),
            new('D', 235, 36), new('E', 235, 204), new('F', 322, 120)
        };
        private static readonly GraphVertex[] Traversal =
        {
            new('A', 38, 120), new('B', 130, 36), new('C', 130, 204), new('D', 230, 36),
            new('E', 230, 120), new('F', 230, 204), new('G', 322, 120)
        };
        private static readonly GraphVertex[] Shortest =
        {
            new('A', 40, 125), new('B', 145, 45), new('C', 145, 205), new('E', 265, 205), new('G', 315, 60)
        };

        public static bool TryGetLesson(string id, out GraphLessonKind kind)
        {
            kind = id switch
            {
                "graph-basics" => GraphLessonKind.Basics,
                "bfs" => GraphLessonKind.Bfs,
                "dfs" => GraphLessonKind.Dfs,
                "dijkstra" => GraphLessonKind.Dijkstra,
                _ => (GraphLessonKind)(-1)
            };
            return (int)kind >= 0;
        }

        public static string LessonId(GraphLessonKind lesson) => lesson switch
        {
            GraphLessonKind.Basics => "graph-basics",
            GraphLessonKind.Bfs => "bfs",
            GraphLessonKind.Dfs => "dfs",
            GraphLessonKind.Dijkstra => "dijkstra",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson))
        };

        public static GraphBoard BasicsBoard(IReadOnlyList<GraphEdge> edges, GraphStyle style = GraphStyle.Weighted) =>
            new(Basics, edges, style);

        internal static GraphBoard RoadBoard(int level, IReadOnlyList<GraphEdge> edges) =>
            new(level == 0 ? Basics : level == 1 ? RoadsMedium : Traversal, edges, GraphStyle.Weighted);

        public static GraphBoard FromChallenge(GraphLessonKind lesson, int level, IssuedGraphBoard issued)
        {
            var edges = issued.Edges.Select(edge => new GraphEdge(
                (char)('A' + edge.From), (char)('A' + edge.To), edge.Weight)).ToArray();
            if (lesson == GraphLessonKind.Basics) return RoadBoard(level, edges);
            bool weighted = lesson == GraphLessonKind.Dijkstra;
            return Filter(weighted && level == 0 ? Shortest : Traversal, edges,
                weighted ? GraphStyle.Weighted : GraphStyle.Undirected);
        }

        public static GraphBoard Challenge(GraphLessonKind lesson, int level)
        {
            if (level < 0 || level > 2) throw new ArgumentOutOfRangeException(nameof(level));
            if (lesson == GraphLessonKind.Basics) return RoadBoard(level, Array.Empty<GraphEdge>());
            if (lesson == GraphLessonKind.Dijkstra)
            {
                var edges = level switch
                {
                    0 => Edges("AB6 AC2 BC1 CE2 BE6 BG9 EG2"),
                    1 => Edges("AB4 AC2 BE1 CE5 EG3"),
                    _ => Edges("AG9 AB4 AC2 BD3 BE1 CE5 CF4 DE2 EG5 FG1")
                };
                return Filter(level == 0 ? Shortest : Traversal, edges, GraphStyle.Weighted);
            }
            string layout = (lesson, level) switch
            {
                (GraphLessonKind.Bfs, 0) => "AB AC BD",
                (GraphLessonKind.Bfs, 1) => "AB AC BE CE EG",
                (GraphLessonKind.Dfs, 0) => "AB BD DE",
                (GraphLessonKind.Dfs, 1) => "AB AC BD CF",
                _ => "AB AC BD BE CE CF DE EG FG"
            };
            return Filter(Traversal, Edges(layout), GraphStyle.Undirected);
        }

        internal static GraphEdge[] Edges(string layout) => layout.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(edge => new GraphEdge(edge[0], edge[1], edge.Length > 2 ? int.Parse(edge.Substring(2)) : 1)).ToArray();

        private static GraphBoard Filter(GraphVertex[] vertices, GraphEdge[] edges, GraphStyle style) =>
            new(vertices.Where(vertex => edges.Any(edge => edge.Other(vertex.Id) != '\0')).ToArray(), edges, style);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum TreeLessonKind { Basics, Dfs, Bfs, Search, Insert, Delete }
    public enum TreeMoveKind { Visit, Place, Label, Remove, Replace, Expand, AddChild }

    public readonly struct TreeMove
    {
        public TreeMoveKind Kind { get; }
        public int Slot { get; }
        public int Item { get; }

        public TreeMove(TreeMoveKind kind, int slot, int item = -1)
        {
            Kind = kind;
            Slot = slot;
            Item = item;
        }

        public bool Matches(TreeMove other) => Kind == other.Kind && Slot == other.Slot && Item == other.Item;
    }

    public abstract class TreeLessonRound
    {
        private readonly List<TreeMove> _acceptedMoves = new();
        protected readonly Dictionary<int, int> Board;
        protected readonly List<int> Path = new();
        protected readonly List<int> Result = new();
        public IReadOnlyDictionary<int, int> Nodes => Board;
        public IReadOnlyList<int> Lit => Path;
        public IReadOnlyList<int> Output => Result;
        public virtual IReadOnlyList<int> Pending => Array.Empty<int>();
        public virtual IReadOnlyList<int> VisitFrontier => Pending;
        public virtual IReadOnlyList<int> PendingAfterVisit(TreeMove move) => Pending;
        public virtual IReadOnlyList<int> ChildrenToAdd => Array.Empty<int>();
        public virtual bool ManualTraversal => false;
        public virtual IReadOnlyList<int> Supply => Array.Empty<int>();
        public virtual IEnumerable<int> LayoutSlots => Nodes.Keys.Concat(OpenSlots);
        public virtual IEnumerable<int> OpenSlots => Array.Empty<int>();
        public virtual string PendingName => "";
        public virtual string LabelAt(int slot) => "";
        public virtual string ItemText(int item) => item.ToString();
        public int Cursor { get; protected set; } = -1;
        public bool Finished { get; protected set; }
        public abstract string Title { get; }
        public abstract string Instruction { get; }
        public virtual string Objective => Title;
        public virtual int? ComparisonValue => null;
        public virtual bool IsValueRevealed(int slot) => true;
        public abstract TreeMove Expected { get; }

        protected TreeLessonRound(Dictionary<int, int> nodes) => Board = nodes;

        public virtual bool Accepts(TreeMove move) => !Finished && Expected.Matches(move);

        public bool TryApply(TreeMove move)
        {
            if (!Accepts(move)) return false;
            Apply(move);
            _acceptedMoves.Add(move);
            return true;
        }

        internal void ReplayInto(TreeLessonRound snapshot)
        {
            foreach (TreeMove move in _acceptedMoves) snapshot.TryApply(move);
        }

        public bool IsLeaf(int slot) => !Nodes.ContainsKey(BinaryTreeSlots.Left(slot)) &&
            !Nodes.ContainsKey(BinaryTreeSlots.Right(slot));

        public virtual GameplayAction[] CopyActions(int round)
        {
            bool traversal = this is TreeTraversalRound;
            var trace = new GameplayTrace();
            if (!traversal) trace.Add("round", round);
            foreach (var move in _acceptedMoves)
            {
                switch (move.Kind)
                {
                    case TreeMoveKind.Visit: trace.Add("visit", move.Slot, traversal ? round : null); break;
                    case TreeMoveKind.Place: trace.Add("insert", move.Slot, move.Item); break;
                    case TreeMoveKind.Remove: trace.Add("remove", move.Slot); break;
                    case TreeMoveKind.Replace: trace.Add("replace", move.Item, move.Slot); break;
                }
            }
            return trace.CopyActions();
        }

        public static TreeLessonRound FromChallenge(TreeLessonKind lesson, int round, TreeChallengeRound plan) => lesson switch
        {
            TreeLessonKind.Basics => new TreeBasicsRound(round, plan),
            TreeLessonKind.Dfs or TreeLessonKind.Bfs => new TreeTraversalRound(lesson == TreeLessonKind.Bfs, round, plan),
            TreeLessonKind.Search or TreeLessonKind.Insert or TreeLessonKind.Delete => new BstLessonRound(lesson, plan),
            _ => throw new ArgumentOutOfRangeException(nameof(lesson))
        };

        protected abstract void Apply(TreeMove move);

        public static bool ValidTraversalChallenge(bool breadthFirst, IReadOnlyList<TreeChallengeRound> rounds, int classroomStage = 0) =>
            TreeTraversalRound.ValidChallenge(breadthFirst, rounds, classroomStage);

        public static bool TryGetLesson(string id, out TreeLessonKind kind)
        {
            kind = id switch
            {
                "tree-basics" => TreeLessonKind.Basics,
                "tree-dfs" => TreeLessonKind.Dfs,
                "tree-bfs" => TreeLessonKind.Bfs,
                "bst-search" => TreeLessonKind.Search,
                "bst-insert" => TreeLessonKind.Insert,
                "bst-delete" => TreeLessonKind.Delete,
                _ => (TreeLessonKind)(-1)
            };
            return (int)kind >= 0;
        }

        public static int RoundCount(TreeLessonKind lesson, bool demo) =>
            demo ? 1 : 3;

        public static TreeLessonRound CreateIssued(TreeLessonKind lesson, int round, TreeWorkRound plan)
        {
            if (round < 0 || round >= RoundCount(lesson, false)) throw new ArgumentOutOfRangeException(nameof(round));
            var nodes = new Dictionary<int, int>(plan.Nodes);
            return lesson == TreeLessonKind.Basics
                ? new TreeBasicsRound(round, false, nodes)
                : new BstLessonRound(lesson, false, (nodes, plan.Tasks, plan.LayoutSlots));
        }

        public static TreeLessonRound Create(TreeLessonKind lesson, int round, bool demo, Random random)
        {
            if (round < 0 || round >= RoundCount(lesson, demo)) throw new ArgumentOutOfRangeException(nameof(round));
            return lesson switch
            {
                TreeLessonKind.Basics => new TreeBasicsRound(round, demo, random),
                TreeLessonKind.Dfs or TreeLessonKind.Bfs => new TreeTraversalRound(lesson == TreeLessonKind.Bfs, round, demo, random),
                _ => new BstLessonRound(lesson, round, demo, random)
            };
        }
    }

    public static class BinaryTreeSlots
    {
        public static int Left(int slot) => slot * 2 + 1;
        public static int Right(int slot) => slot * 2 + 2;
        public static int Parent(int slot) => slot == 0 ? -1 : (slot - 1) / 2;

        public static int Depth(int slot)
        {
            int depth = 0;
            while (slot > 0) { slot = Parent(slot); depth++; }
            return depth;
        }

        public static int[] Route(int from, int to)
        {
            if (from < 0 || to < 0) return Array.Empty<int>();
            var route = new List<int>();
            var tail = new Stack<int>();
            while (from != to)
            {
                if (Depth(from) >= Depth(to)) { route.Add(from); from = Parent(from); }
                else { tail.Push(to); to = Parent(to); }
            }
            route.Add(from);
            route.AddRange(tail);
            return route.ToArray();
        }

        public static int[] Search(IReadOnlyDictionary<int, int> nodes, int value)
        {
            var result = new List<int>();
            int slot = 0;
            while (true)
            {
                result.Add(slot);
                if (!nodes.TryGetValue(slot, out int pivot) || value == pivot) return result.ToArray();
                slot = value < pivot ? Left(slot) : Right(slot);
            }
        }

        internal static Dictionary<int, int> Reference(params int[] values) =>
            values.Select((value, slot) => (value, slot)).ToDictionary(pair => pair.slot, pair => pair.value);

        internal static Dictionary<int, int> Randomized(IEnumerable<int> slots, Random random)
        {
            var shape = new HashSet<int>(slots);
            var pool = Enumerable.Range(1, 99).ToArray();
            for (int i = 0; i < shape.Count; i++)
            {
                int swap = random.Next(i, pool.Length);
                (pool[i], pool[swap]) = (pool[swap], pool[i]);
            }
            Array.Sort(pool, 0, shape.Count);
            var nodes = new Dictionary<int, int>();
            int index = 0;
            void Assign(int slot)
            {
                if (!shape.Contains(slot)) return;
                Assign(Left(slot));
                nodes.Add(slot, pool[index++]);
                Assign(Right(slot));
            }
            Assign(0);
            return nodes;
        }

        internal static void Promote(Dictionary<int, int> nodes, int from, int to)
        {
            var branch = new Dictionary<int, int>();
            void Lift(int source, int target)
            {
                if (!nodes.TryGetValue(source, out int value)) return;
                nodes.Remove(source);
                branch.Add(target, value);
                Lift(Left(source), Left(target));
                Lift(Right(source), Right(target));
            }
            Lift(from, to);
            foreach (var node in branch) nodes[node.Key] = node.Value;
        }
    }
}

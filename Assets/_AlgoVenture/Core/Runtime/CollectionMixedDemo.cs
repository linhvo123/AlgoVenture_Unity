using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public static class CollectionMixedDemo
    {
        private static readonly int[] DemoValues = { 8, 14, 15, 10 };
        private static readonly (CollectionOperation Operation, int? Card)[] StackDemoMoves =
            BuildDemoMoves(CollectionOperation.Peek, CollectionOperation.Pop, CollectionOperation.Push);
        private static readonly (CollectionOperation Operation, int? Card)[] QueueDemoMoves =
            BuildDemoMoves(CollectionOperation.PeekFront, CollectionOperation.Dequeue, CollectionOperation.Enqueue);

        private static (CollectionOperation Operation, int? Card)[] BuildDemoMoves(CollectionOperation peek,
            CollectionOperation remove, CollectionOperation add) => new (CollectionOperation, int?)[]
        {
            (peek, null), (remove, null), (peek, null), (remove, null),
            (peek, null), (remove, null), (peek, null), (remove, null),
            (add, 2), (add, 1), (add, 3), (add, 0)
        };

        public static IReadOnlyList<(CollectionOperation Operation, int? Card)> Moves(bool queue) =>
            queue ? QueueDemoMoves : StackDemoMoves;

        public static CollectionMixedExercise At(bool queue, int step)
        {
            var board = new CollectionMixedExercise(queue, 0, DemoValues, queue ? SortDirection.Descending : SortDirection.Ascending);
            var moves = Moves(queue);
            for (int i = 0; i < step && i < moves.Count; i++) board.Apply(moves[i].Operation, moves[i].Card);
            return board;
        }
    }
}

using System;

namespace AlgoVenture.Core
{
    // Thứ tự này cũng quy định vị trí các bit độ khó cục bộ của từng chủ đề.
    public enum CollectionOperation { Push = 0, Pop = 1, Peek = 2, Enqueue = 3, Dequeue = 4, PeekFront = 5 }

    public sealed class CollectionExercise
    {
        public const int DrainPeekRulesVersion = 2;
        private GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public CollectionOperation Lesson { get; }
        public int Size { get; }
        public int Added { get; private set; }
        public int Removed { get; private set; }
        public int Reads { get; private set; }
        public int Mistakes { get; private set; }
        public bool EndWasRead { get; private set; }
        public int Count => IsAddition(Lesson) ? Added : Size - Removed;
        public int FirstIndex => Count == 0 ? -1 : IsQueue(Lesson) ? Removed : 0;
        public int LastIndex => Count == 0 ? -1 : FirstIndex + Count - 1;
        public int ReadIndex => IsQueue(Lesson) ? FirstIndex : LastIndex;
        public int Steps => Added + Removed + Reads;
        public int TotalSteps => IsPeek(Lesson) ? Size * 2 : Size;
        public bool Finished => Steps == TotalSteps;
        public int Score => Math.Max(0, Steps * 100 - Mistakes * 25);
        public CollectionOperation NextDemoOperation => IsPeek(Lesson) && EndWasRead ? Removal : Lesson;
        public bool RejectsRemoval => IsPeek(Lesson) && !EndWasRead;
        private CollectionOperation Removal => IsQueue(Lesson) ? CollectionOperation.Dequeue : CollectionOperation.Pop;

        public CollectionExercise(CollectionOperation lesson, int size)
        {
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            Lesson = lesson;
            Size = size;
        }

        public CollectionExercise Snapshot()
        {
            var snapshot = (CollectionExercise)MemberwiseClone();
            snapshot._trace = new GameplayTrace();
            snapshot._trace.Restore(_trace);
            return snapshot;
        }

        public static string LessonId(CollectionOperation operation) => operation switch
        {
            CollectionOperation.Push => "stack-push",
            CollectionOperation.Pop => "stack-pop",
            CollectionOperation.Peek => "stack-peek",
            CollectionOperation.Enqueue => "queue-enqueue",
            CollectionOperation.Dequeue => "queue-dequeue",
            CollectionOperation.PeekFront => "queue-peek",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        public static bool IsQueue(CollectionOperation operation) =>
            operation is CollectionOperation.Enqueue or CollectionOperation.Dequeue or CollectionOperation.PeekFront;

        public static CollectionOperation? OperationFor(string lessonId) => lessonId switch
        {
            "stack-push" => CollectionOperation.Push,
            "stack-pop" => CollectionOperation.Pop,
            "stack-peek" => CollectionOperation.Peek,
            "queue-enqueue" => CollectionOperation.Enqueue,
            "queue-dequeue" => CollectionOperation.Dequeue,
            "queue-peek" => CollectionOperation.PeekFront,
            _ => null
        };

        public static string ActionName(CollectionOperation operation) =>
            IsPeek(operation) ? "peek" : operation.ToString().ToLowerInvariant();

        public static bool IsAddition(CollectionOperation operation) =>
            operation is CollectionOperation.Push or CollectionOperation.Enqueue;

        public static bool IsRemoval(CollectionOperation operation) =>
            operation is CollectionOperation.Pop or CollectionOperation.Dequeue;

        public static bool IsPeek(CollectionOperation operation) =>
            operation is CollectionOperation.Peek or CollectionOperation.PeekFront;

        public int CardIndex(CollectionOperation operation) => IsAddition(operation) ? Added : ReadIndex;

        public bool ContainsCard(int index) => Count > 0 && index >= FirstIndex && index <= LastIndex;

        public bool CanAttempt(CollectionOperation operation) =>
            !Finished && (operation == Lesson && !EndWasRead || IsPeek(Lesson) && operation == Removal);

        public static int[] CreateDeck(int count, Random random)
        {
            var values = new int[19];
            for (int i = 0; i < values.Length; i++) values[i] = i + 1;
            for (int i = 0; i < count; i++)
            {
                int next = random.Next(i, values.Length);
                (values[i], values[next]) = (values[next], values[i]);
            }
            Array.Resize(ref values, count);
            return values;
        }

        public static CollectionExercise DemoAt(CollectionOperation lesson, int size, int step, out CollectionOperation? last)
        {
            var state = new CollectionExercise(lesson, size);
            last = null;
            for (int i = 0; i < step && !state.Finished; i++)
            {
                last = state.NextDemoOperation;
                state.Apply(last.Value);
            }
            return state;
        }

        public void Apply(CollectionOperation operation) => TryApply(operation);

        public bool TryApply(CollectionOperation operation, out LessonMoveEvent move, int? selectedCard = null)
        {
            if (operation == CollectionOperation.Dequeue && Lesson == operation &&
                selectedCard is int selected && ContainsCard(selected) && selected != ReadIndex)
            {
                Mistakes++;
                move = new LessonMoveEvent(ActionName(operation), selected, null, "rejected");
                return false;
            }
            int index = CardIndex(operation);
            bool accepted = TryApply(operation);
            move = new LessonMoveEvent(ActionName(operation), index, null, accepted ? "accepted" : "rejected");
            return accepted;
        }

        public bool TryApply(CollectionOperation operation)
        {
            if (!CanAttempt(operation)) return false;
            int before = Steps, index = CardIndex(operation);
            switch (operation)
            {
                case CollectionOperation.Push:
                case CollectionOperation.Enqueue:
                    Added++;
                    break;
                case CollectionOperation.Pop:
                case CollectionOperation.Dequeue:
                    if (RejectsRemoval) { Mistakes++; break; }
                    Removed++;
                    EndWasRead = false;
                    break;
                case CollectionOperation.Peek:
                case CollectionOperation.PeekFront:
                    if (!EndWasRead) Reads++;
                    EndWasRead = true;
                    break;
            }
            if (Steps == before) return false;
            _trace.Add(ActionName(operation), index);
            return true;
        }
    }
}

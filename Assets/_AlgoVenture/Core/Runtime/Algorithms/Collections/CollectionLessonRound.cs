using System;

namespace AlgoVenture.Core
{
    public sealed class CollectionLessonRound
    {
        public CollectionExercise Single { get; }
        public CollectionMixedExercise Mixed { get; private set; }
        public int[] Deck { get; }
        public LessonRoundSession Session { get; }

        private CollectionLessonRound(CollectionExercise single, int[] deck, int limit)
        {
            Single = single;
            Deck = deck;
            Session = new LessonRoundSession(limit, () => Single.Finished, () => Single.Mistakes);
        }

        private CollectionLessonRound(CollectionMixedExercise mixed, int limit)
        {
            Mixed = mixed;
            Session = new LessonRoundSession(limit, () => Mixed.Finished, () => Mixed.Mistakes);
        }

        public static CollectionLessonRound ForOperation(CollectionOperation operation, PreviewLessonConfiguration preview,
            LessonChallenge challenge, Func<int> defaultLimit)
        {
            int[] deck = preview?.Input != null ? (int[])preview.Input.Clone()
                : challenge?.Input ?? CollectionExercise.CreateDeck(4, new Random());
            int limit = preview?.TimeLimitSeconds ?? LessonChallenge.TimeLimitOr(challenge, defaultLimit);
            return new CollectionLessonRound(new CollectionExercise(operation, deck.Length), deck, limit);
        }

        public static CollectionLessonRound ForMixed(bool queue, bool demo, int requestedLevel, PreviewLessonConfiguration preview,
            LessonChallenge challenge, Func<int, int> defaultLimit)
        {
            int level = demo ? 0 : preview?.Level ?? (challenge?.Difficulty switch
            {
                "easy" => 0, "medium" => 1, "hard" => 2, _ => requestedLevel
            });
            int limit = preview?.TimeLimitSeconds ?? LessonChallenge.TimeLimitOr(challenge, () => defaultLimit(level));
            var mixed = demo ? CollectionMixedDemo.At(queue, 0) : challenge != null
                ? new CollectionMixedExercise(queue, level, preview?.Input ?? challenge.Input, challenge.SortOrder)
                : CollectionMixedExercise.CreateLocal(queue, level, preview?.Input, preview?.SortOrder, new Random());
            return new CollectionLessonRound(mixed, limit);
        }

        public bool Play(CollectionOperation operation, int? selected, out LessonMoveEvent move)
        {
            move = default;
            if (Session.Ended) return false;
            if (Single != null) return Single.TryApply(operation, out move, selected);
            bool accepted = Mixed.Apply(operation, selected, out move);
            Session.CheckDeadline();
            return accepted;
        }

        public void SeekMixedDemo(int step) => Mixed = CollectionMixedDemo.At(Mixed.Queue, step);

        public object InputSnapshot() => Single != null
            ? (object)new { input = Deck, collectionRulesVersion = CollectionExercise.IsPeek(Single.Lesson) ? CollectionExercise.DrainPeekRulesVersion : 1 }
            : new { input = Mixed.Values, difficulty = CollectionMixedExercise.Difficulty(Mixed.Level), sortOrder = Mixed.Order };
    }
}

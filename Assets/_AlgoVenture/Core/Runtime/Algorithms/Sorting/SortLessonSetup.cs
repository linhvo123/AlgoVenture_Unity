using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class SortLessonSetup
    {
        private readonly Random _random = new Random();
        public string AssignmentId { get; set; }
        public int TimeLimit { get; private set; } = 300;
        public Func<int, int> TimeLimitForLevel { get; set; } = _ => 300;
        public string DefaultSortOrder { get; set; } = "random";
        public string SortOrder { get; private set; } = SortDirection.Ascending;
        public bool ServerIssued { get; private set; }
        public int ElapsedSinceIssueMs { get; private set; }
        public PreviewLessonConfiguration Preview { get; set; }

        public void Start(string lesson, int level, Action<Action<LessonChallenge>> request, Action<int, int[], Guid> begin,
            Func<int, int, int> random = null)
        {
            random ??= _random.Next;
            ElapsedSinceIssueMs = 0;
            TimeLimit = TimeLimitForLevel(level);
            if (Preview != null)
            {
                SortOrder = SortDirection.Resolve(Preview.SortOrder ?? DefaultSortOrder, random(0, 2) == 0);
                ServerIssued = false;
                TimeLimit = Preview.TimeLimitSeconds ?? TimeLimitForLevel(Preview.Level);
                begin(Preview.Level, Preview.Input == null ? CreateInput(lesson, Preview.Level, random) : (int[])Preview.Input.Clone(), Guid.NewGuid());
                return;
            }
            request(challenge =>
            {
                ServerIssued = challenge != null;
                ElapsedSinceIssueMs = challenge?.ElapsedSinceIssueMs ?? 0;
                SortOrder = challenge != null ? challenge.SortOrder ?? SortDirection.Ascending
                    : SortDirection.Resolve(DefaultSortOrder, random(0, 2) == 0);
                if (challenge != null) TimeLimit = challenge.TimeLimitSeconds;
                // Keep the legacy log index for a manual deck without inferring a level from its size.
                int issuedLevel = challenge is { Difficulty: null } ? 0 : LessonChallenge.LevelOr(challenge, level);
                begin(issuedLevel, challenge?.Input ?? CreateInput(lesson, issuedLevel, random), challenge?.AttemptId ?? Guid.NewGuid());
            });
        }

        public static IReadOnlyList<int> DemoInput(string lesson) => lesson == "merge"
            ? new[] { 7, 4, 2, 1, 3, 6, 5 } : new[] { 8, 3, 6, 2, 5 };

        public static int[] CreateInput(string lesson, int level, Func<int, int, int> random)
        {
            var values = new int[19];
            for (int i = 0; i < values.Length; i++) values[i] = i + 1;
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random(0, i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
            int count = lesson switch
            {
                "merge" => level == 0 ? 7 : level == 1 ? 8 : 10,
                "insertion" => level == 0 ? 5 : level == 1 ? 6 : 8,
                "bubble" or "selection" or "quick" => level == 0 ? 5 : level == 1 ? 7 : 8,
                _ => throw new ArgumentException("Unknown sorting lesson.", nameof(lesson))
            };
            Array.Resize(ref values, count);
            if (lesson is "quick" or "merge") return values;

            // Bubble, Selection and Insertion skip ordered runs. Local boards must work in either direction.
            bool ascending = true, descending = true;
            for (int i = 1; i < count; i++)
            {
                ascending &= values[i - 1] < values[i];
                descending &= values[i - 1] > values[i];
            }
            if (ascending || descending)
                (values[0], values[1]) = (values[1], values[0]);
            return values;
        }
    }
}

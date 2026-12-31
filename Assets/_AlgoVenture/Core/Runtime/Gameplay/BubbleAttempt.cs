using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class BubbleAttempt
    {
        public string OwnerUserId { get; set; }
        public string ClientAttemptId { get; set; }
        public bool ServerIssuedDifficulty { get; set; }
        [Newtonsoft.Json.JsonProperty(Order = 100)]
        public BubbleAttemptLog Log { get; set; }

        public static BubbleAttempt Start(string id, int level, int[] input) => new BubbleAttempt
        {
            ClientAttemptId = id ?? Guid.NewGuid().ToString(),
            Log = new BubbleAttemptLog
            {
                Difficulty = level == 0 ? "easy" : level == 1 ? "medium" : "hard",
                Input = input,
                StartedAt = DateTime.UtcNow.ToString("O")
            }
        };

        public BubbleMoveResult Move(BubbleSort model, int itemId, int target, string inputMethod, int elapsedMs)
        {
            var before = new BubbleMoveSnapshot
            {
                Items = model.CopyItems(),
                Pair = model.Pair,
                End = model.SettledFrom - 1,
                Pass = model.Pass
            };
            BubbleMoveResult result = model.Move(itemId, target);
            if (result == BubbleMoveResult.Ignored) return result;
            var entry = Add("move", elapsedMs);
            entry.ItemId = itemId;
            entry.TargetIndex = target;
            entry.InputMethod = inputMethod;
            entry.Before = before;
            return result;
        }

        public void RecordLifecycle(string kind, int elapsedMs, string reason = null, int? clientTimeScore = null,
            long? rawElapsedSinceIssueMs = null)
        {
            var entry = Add(kind, elapsedMs);
            entry.Reason = reason;
            if (kind != "completed") return;
            entry.ClientTimeScore = clientTimeScore;
            if (Log.AssignmentId != null && rawElapsedSinceIssueMs is long raw)
                entry.RawElapsedSinceIssueMs = Math.Max(raw, Log.Events.FindLast(e => e.Kind == "move")?.ElapsedMs ?? 0);
        }

        private BubbleAttemptEvent Add(string kind, int elapsedMs)
        {
            var entry = new BubbleAttemptEvent
            {
                EventId = Guid.NewGuid().ToString(),
                Sequence = Log.Events.Count + 1,
                Kind = kind,
                OccurredAt = DateTime.UtcNow.ToString("O"),
                // Polls can credit a maintenance interval. Previously uploaded events stay immutable.
                ElapsedMs = Log.Events.Count == 0 ? elapsedMs : Math.Max(elapsedMs, Log.Events[^1].ElapsedMs)
            };
            Log.Events.Add(entry);
            return entry;
        }
    }

    public sealed class BubbleAttemptLog
    {
        public int? TimingRulesVersion { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public Guid? GuestTrialId { get; set; }
        public string SortOrder { get; set; }
        public int SchemaVersion { get; set; } = 1;
        public string EngineVersion { get; set; } = "bubble-v1";
        public string LessonId { get; set; } = "bubble";
        public string Mode { get; set; } = "play";
        public string Source { get; set; } = "map";
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string Activity { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string ExerciseId { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string RecommendationId { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public string AssignmentId { get; set; }
        public string Difficulty { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? TimeLimitSeconds { get; set; }
        public int[] Input { get; set; }
        public string StartedAt { get; set; }
        [Newtonsoft.Json.JsonProperty(Order = 100)]
        public List<BubbleAttemptEvent> Events { get; set; } = new List<BubbleAttemptEvent>();
    }

    public sealed class BubbleAttemptEvent
    {
        public string EventId { get; set; }
        public int Sequence { get; set; }
        public string Kind { get; set; }
        public string OccurredAt { get; set; }
        public int ElapsedMs { get; set; }
        public int? ItemId { get; set; }
        public int? TargetIndex { get; set; }
        public string InputMethod { get; set; }
        public string Reason { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? ClientTimeScore { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public long? RawElapsedSinceIssueMs { get; set; }
        public BubbleMoveSnapshot Before { get; set; }
    }

    public sealed class BubbleMoveSnapshot
    {
        public BubbleItem[] Items { get; set; }
        public int Pair { get; set; }
        public int End { get; set; }
        public int Pass { get; set; }
    }
}

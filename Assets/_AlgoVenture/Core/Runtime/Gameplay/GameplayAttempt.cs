using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AlgoVenture.Core
{
    // Chủ sở hữu chỉ dùng để phân tách hàng đợi cục bộ. Giá trị này không được gửi đi như thông tin xác thực đáng tin cậy.
    public sealed class GameplayAttempt
    {
        public string OwnerUserId { get; set; }
        public string ClientAttemptId { get; set; }
        // Durable copy for recovery if the app stops before the completion file is saved.
        public GameplayCompletionProof Completion { get; set; }
        [Newtonsoft.Json.JsonProperty(Order = 100)]
        public GameplayAttemptLog Log { get; set; }
    }

    public sealed class GameplayCompletionProof
    {
        public GameplayAction[] Actions { get; set; }
        public int MapStage { get; set; }
    }

    public sealed class GameplayAttemptLog
    {
        public int SchemaVersion { get; set; } = 1;
        public string EngineVersion { get; set; } = "gameplay-v1";
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? TimingRulesVersion { get; set; }
        public string LessonId { get; set; }
        public string Mode { get; set; } = "play";
        public string Source { get; set; } = "map";
        public string AssignmentId { get; set; }
        public string ServerChallengeId { get; set; }
        public string Difficulty { get; set; }
        public int Stage { get; set; } = 1;
        public string StartedAt { get; set; }
        public JToken InputSnapshot { get; set; }
        // Populated on the upload copy only, so an assigned win reaches the server in one request.
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public GameplayCompletionProof Completion { get; set; }
        [Newtonsoft.Json.JsonProperty(Order = 100)]
        public List<GameplayAttemptEvent> Events { get; set; } = new();
    }

    public sealed class GameplayAttemptEvent
    {
        public string EventId { get; set; }
        public int Sequence { get; set; }
        public string Kind { get; set; }
        public string OccurredAt { get; set; }
        public int ElapsedMs { get; set; }
        public string Action { get; set; }
        public int? Index { get; set; }
        public int? Target { get; set; }
        // Mô tả phản hồi của phía máy khách. Giá trị này không xác nhận kết quả từ máy chủ hay kết luận của AI.
        public string ClientOutcome { get; set; }
        public string Reason { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public int? ClientTimeScore { get; set; }
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public long? RawElapsedSinceIssueMs { get; set; }
        public JToken Details { get; set; }
        public JToken InputSnapshot { get; set; }
    }

    /// <summary>Lịch sử chỉ thêm sự kiện. Sau khi ghi, không sửa các sự kiện cũ.</summary>
    public sealed class GameplayAttemptRecorder
    {
        private readonly Action<GameplayAttempt> _persist;
        private readonly Func<DateTime> _utcNow;
        private readonly Func<int> _elapsed;
        private readonly int _elapsedSinceIssueMs;
        private bool _paused, _ended, _dirty;
        public GameplayAttempt Attempt { get; }
        public bool Ended => _ended;
        public bool Paused => _paused;
        public bool NeedsFlush => _dirty;

        public GameplayAttemptRecorder(string owner, string lesson, int difficulty, int stage, string assignment,
            Guid? challenge, object input, Action<GameplayAttempt> persist, Func<int> elapsed,
            Func<DateTime> utcNow = null, bool persistImmediately = true, Guid? attemptId = null, int elapsedSinceIssueMs = 0,
            GameplayAttempt resume = null)
        {
            if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(lesson))
                throw new ArgumentException("An authenticated owner and lesson are required.");
            _persist = persist ?? throw new ArgumentNullException(nameof(persist));
            _elapsed = elapsed ?? throw new ArgumentNullException(nameof(elapsed));
            _elapsedSinceIssueMs = elapsedSinceIssueMs;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            Attempt = new GameplayAttempt
            {
                OwnerUserId = owner, ClientAttemptId = (attemptId ?? Guid.NewGuid()).ToString("D"),
                Log = new GameplayAttemptLog
                {
                    TimingRulesVersion = 1,
                    LessonId = lesson, AssignmentId = assignment, Source = assignment == null ? "map" : "classroom",
                    ServerChallengeId = challenge.HasValue && challenge.Value != Guid.Empty ? challenge.Value.ToString("D") : null,
                    Difficulty = difficulty <= 0 ? "easy" : difficulty == 1 ? "medium" : "hard",
                    Stage = Math.Max(1, stage), StartedAt = _utcNow().AddMilliseconds(-elapsedSinceIssueMs).ToString("O"),
                    InputSnapshot = Snapshot(input ?? new { })
                }
            };
            if (resume == null) Append("started", persist: persistImmediately);
            else
            {
                ClassroomReplay.Validate(Attempt, resume);
                Attempt = resume;
                _paused = resume.Log.Events[^1].Kind == "pause";
            }
        }

        public void Action(string action, int? index, int? target, string outcome, object details = null)
        {
            if (_ended) return;
            if (outcome is not ("accepted" or "rejected" or "undone")) throw new ArgumentException("Invalid client outcome.");
            Append("action", action, index, target, outcome, details: details);
        }

        public void Stage(object snapshot, int? activePlayMs = null)
        {
            if (!_ended) Append("stage", inputSnapshot: snapshot,
                details: activePlayMs.HasValue ? new { activePlayMs = activePlayMs.Value } : null);
        }

        public void CompleteStage(int activePlayMs, int? clientTimeScore)
        {
            if (!_ended) Append("stage_completed", details: new { activePlayMs }, clientTimeScore: clientTimeScore);
        }

        public void Pause(bool paused, string reason = null)
        {
            if (_ended || paused == _paused) return;
            _paused = paused;
            Append(paused ? "pause" : "resume", reason: reason);
        }

        public void End(string kind, string reason = null, int? activePlayMs = null, int? clientTimeScore = null,
            long? rawElapsedSinceIssueMs = null)
        {
            if (_ended) return;
            if (kind is not ("completed" or "abandoned" or "timed_out")) throw new ArgumentException("Invalid terminal event.");
            _ended = true;
            // A delayed clock sample can lag the last action. Saving the result or showing
            // feedback may happen much later, so the terminal timestamp is not a lower bound.
            long? finish = kind == "completed" && Attempt.Log.AssignmentId != null && rawElapsedSinceIssueMs is long raw
                ? Math.Max(raw, Attempt.Log.Events.FindLast(e => e.Kind == "action")?.ElapsedMs ?? 0)
                : null;
            Append(kind, reason: reason, details: activePlayMs.HasValue ? new { activePlayMs = activePlayMs.Value } : null,
                clientTimeScore: kind == "completed" ? clientTimeScore : null,
                rawElapsedSinceIssueMs: finish);
        }

        private void Append(string kind, string action = null, int? index = null, int? target = null,
            string outcome = null, string reason = null, object details = null, object inputSnapshot = null,
            bool persist = true, int? clientTimeScore = null, long? rawElapsedSinceIssueMs = null)
        {
            int previous = Attempt.Log.Events.Count == 0 ? 0 : Attempt.Log.Events[^1].ElapsedMs;
            Attempt.Log.Events.Add(new GameplayAttemptEvent
            {
                EventId = Guid.NewGuid().ToString("D"), Sequence = Attempt.Log.Events.Count + 1,
                // A restored deck starts at the original issue time. Later actions include the wait for delivery.
                Kind = kind, OccurredAt = kind == "started" ? Attempt.Log.StartedAt : _utcNow().ToString("O"),
                ElapsedMs = Math.Max(previous, kind == "started" ? _elapsed() : _elapsed() + _elapsedSinceIssueMs),
                Action = action, Index = index, Target = target, ClientOutcome = outcome, Reason = reason,
                ClientTimeScore = clientTimeScore,
                RawElapsedSinceIssueMs = rawElapsedSinceIssueMs,
                Details = details == null ? null : Snapshot(details),
                InputSnapshot = inputSnapshot == null ? null : Snapshot(inputSnapshot)
            });
            _dirty = true;
            if (persist) Flush();
        }

        public void Flush()
        {
            if (!_dirty) return;
            _persist(Attempt);
            _dirty = false;
        }

        private static JToken Snapshot(object value) => value is JToken token ? token.DeepClone() : JToken.FromObject(value, Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings
            { ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver() }));
    }
}

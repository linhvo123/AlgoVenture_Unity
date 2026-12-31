using System;
using System.Linq;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Infrastructure.Authentication;
using AlgoVenture.Infrastructure.Http;
using Newtonsoft.Json;
using static AlgoVenture.Infrastructure.Http.GameJson;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptFilePaths;
using static AlgoVenture.Infrastructure.ProgressSync.AttemptJournal;

namespace AlgoVenture.Infrastructure.ProgressSync
{
    internal sealed class AttemptUploader
    {
        private readonly IGameApi _api;
        private readonly AccountSession _sessions;
        private readonly WinRecovery _wins;
        private readonly Action<Guid, LogAcknowledgement> _applyMap;
        private readonly Func<AuthSession, Guid, PendingCompletion, Task> _complete;
        private readonly Func<AuthSession, string, Task> _loadNextAction;

        internal AttemptUploader(IGameApi api, AccountSession sessions, WinRecovery wins,
            Action<Guid, LogAcknowledgement> applyMap, Func<AuthSession, Guid, PendingCompletion, Task> complete,
            Func<AuthSession, string, Task> loadNextAction)
        {
            _api = api;
            _sessions = sessions;
            _wins = wins;
            _applyMap = applyMap;
            _complete = complete;
            _loadNextAction = loadNextAction;
        }

        internal Task UploadAsync(AttemptScope scope, string file, string payload)
        {
            // Older clients left advice requests in the queue. Retire them without sending them.
            if (file.EndsWith(LegacyAdviceSuffix, StringComparison.Ordinal)) return Task.CompletedTask;
            if (file.EndsWith(".gameplay.pending.json", StringComparison.Ordinal))
                return UploadGameplayAsync(scope, file, payload);
            if (file.EndsWith(".completion.pending.json", StringComparison.Ordinal))
                return UploadCompletionAsync(scope.Session, file, payload);
            return UploadBubbleAsync(scope, file, payload);
        }

        private async Task UploadGameplayAsync(AttemptScope scope, string file, string payload)
        {
            var session = scope.Session;
            var gameplay = ReadGameplayAttempt(payload);
            if (gameplay?.OwnerUserId != session.UserId || gameplay.Log?.Events == null ||
                !Guid.TryParse(gameplay.ClientAttemptId, out var gameplayId) || gameplayId == Guid.Empty)
                throw new JsonSerializationException("Invalid gameplay log owner or identity.");
            _wins.RestoreCompletion(scope, file, gameplay);
            // Only the deserialized upload copy gets the validated proof. Keep the journal unchanged.
            gameplay.Log.Completion = gameplay.Log.AssignmentId != null ? gameplay.Completion : null;
            var acknowledgement = await _api.SendAsync<LogAcknowledgement>("PUT",
                "/me/learning-attempts/" + gameplayId.ToString("D") + "?format=gameplay-v1", session, gameplay.Log);
            var last = gameplay.Log.Events.LastOrDefault();
            // Phản hồi xác nhận chứa điểm của cả lượt làm. Điểm từng chặng nằm trong sự kiện tương ứng.
            RequireLogAcknowledgement(acknowledgement, gameplay.Log.Events.Count,
                last?.Kind == "completed" ? last.ClientTimeScore : null);
            if (ReferenceEquals(_sessions.Current, session) && gameplay.Log.AssignmentId != null &&
                ClassroomReplay.Supports(gameplay.Log.LessonId) && !ClassroomReplay.Terminal(last?.Kind))
                RetainCheckpoint(file, payload, gameplayId);
            if (ReferenceEquals(_sessions.Current, session) && gameplay.Log.Source == "map" && gameplay.Log.AssignmentId == null)
            {
                _applyMap(gameplayId, acknowledgement);
            }
        }

        private Task UploadCompletionAsync(AuthSession session, string file, string payload)
        {
            var completion = JsonConvert.DeserializeObject<PendingCompletion>(payload, Json);
            if (completion == null || !Guid.TryParse(completion.ClientAttemptId, out var id) ||
                id == Guid.Empty || PendingAttemptId(file) != id ||
                (completion.OwnerUserId != null && completion.OwnerUserId != session.UserId) ||
                string.IsNullOrWhiteSpace(completion.LessonId) ||
                !WinRecovery.ValidCompletionStage(completion.LessonId, completion.Stage, completion.AssignmentId, completion.MapCourse == true))
                throw new JsonSerializationException("Missing completion data.");
            return _complete(session, id, completion);
        }

        private async Task UploadBubbleAsync(AttemptScope scope, string file, string payload)
        {
            var session = scope.Session;
            var attempt = ReadBubbleAttempt(payload);
            bool guestFile = file.EndsWith(GuestBubbleSuffix, StringComparison.Ordinal);
            if (attempt?.Log?.Events == null || attempt.Log.Events.Count == 0 ||
                attempt.OwnerUserId != null && attempt.OwnerUserId != session.UserId ||
                guestFile != attempt.Log.GuestTrialId.HasValue ||
                guestFile && (attempt.OwnerUserId != null || attempt.Log.GuestTrialId != scope.GuestTrialId) ||
                !Guid.TryParse(attempt.ClientAttemptId, out var attemptId))
                throw new JsonSerializationException("Missing attempt data.");
            string bubbleId = attemptId.ToString();
            var ack = await _api.SendAsync<LogAcknowledgement>("PUT", "/me/learning-attempts/" + bubbleId, session, attempt.Log);
            if (!ReferenceEquals(_sessions.Current, session)) return;
            RequireLogAcknowledgement(ack, attempt.Log.Events.Count, attempt.Log.Events[^1].ClientTimeScore);
            if (attempt.Log.GuestTrialId != null) return;
            string outcome = attempt.Log.Events.Last().Kind;
            if (attempt.Log.AssignmentId != null && !ClassroomReplay.Terminal(outcome))
                RetainCheckpoint(file, payload, attemptId);
            bool minigame = string.IsNullOrEmpty(attempt.Log.Activity);
            if (minigame && attempt.Log.AssignmentId == null)
                _applyMap(attemptId, ack);
            if (minigame && outcome == "completed" &&
                (attempt.Log.Difficulty == "hard" || attempt.Log.AssignmentId != null || attempt.ServerIssuedDifficulty))
            {
                await _complete(session, attemptId, new PendingCompletion
                {
                    ClientAttemptId = bubbleId, LessonId = "bubble", Stage = 1, AssignmentId = attempt.Log.AssignmentId
                });
            }
            if (minigame && attempt.Log.AssignmentId == null && outcome is "completed" or "timed_out")
                await _loadNextAction(session, bubbleId);
        }

        private static void RequireLogAcknowledgement(LogAcknowledgement ack, int sequence, int? clientTimeScore)
        {
            if (ack == null || ack.AcknowledgedSequence < sequence)
                throw new GameServiceException("Máy chủ chưa nhận đủ nhật ký lượt chơi.");
            if (clientTimeScore.HasValue && ack.ClientTimeScore != clientTimeScore)
                throw new GameServiceException("Máy chủ chưa xác nhận điểm thời gian của lượt chơi.");
        }
    }
}

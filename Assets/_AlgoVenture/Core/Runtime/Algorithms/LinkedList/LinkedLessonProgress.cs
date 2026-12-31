using System;

namespace AlgoVenture.Core
{
    public enum LinkedStageSave { Local, Queued, NeedsSignIn, Failed }

    public sealed class LinkedLessonProgress
    {
        private readonly ProgressService _progress;
        private readonly IAccountGame _account;
        private readonly string _lesson;
        private readonly string _assignment;
        private readonly int _assignmentStage;
        private readonly int? _requestedMapStage;
        private readonly bool _preview;
        private LessonRoundSession _finishedRound;
        private LinkedStageSave _save;

        public LinkedLessonProgress(ProgressService progress, IAccountGame account, string lesson, string assignment, int assignmentStage,
            int? requestedMapStage = null)
        {
            _progress = progress;
            _account = account;
            _lesson = lesson;
            _assignment = assignment;
            _assignmentStage = assignmentStage;
            _requestedMapStage = requestedMapStage;
        }

        public LinkedLessonProgress(ProgressService progress, IAccountGame account, string lesson, string assignment, LessonLaunch launch)
            : this(progress, account, lesson, assignment, launch.AssignmentStage, launch.DifficultyLevel + 1)
        {
            _preview = launch.Preview != null;
        }

        public int LaunchStage => _assignment == null && !_preview ? _requestedMapStage ?? _progress.NextLinkedStage(_lesson) : _assignmentStage;

        public bool CanAdvance(int stage) => _assignment == null && !_preview && HasNext(stage);

        public static bool HasNext(int stage) => stage < 3;

        public bool Accepted(int stage, bool queued, Guid attempt) => _assignment == null
            ? _progress.IsLinkedStageCompleted(_lesson, stage)
            : queued && _account.IsAssignmentAttemptAccepted(attempt);

        public LinkedStageSave? ResultFor(LessonRoundSession round) =>
            _finishedRound != null && ReferenceEquals(_finishedRound, round) ? _save : null;

        public void CompleteIfWon(LessonRoundSession round, int stage, Guid attempt, Func<GameplayAction[]> proof,
            GameplayAttemptSession telemetry)
        {
            if (!round.Won || ReferenceEquals(_finishedRound, round)) return;
            _finishedRound = round;
            _save = LinkedStageSave.Failed;
            var actions = proof();
            telemetry.Complete(round.Elapsed, round.TimeScore, actions: actions);
            _save = Save(stage, attempt, actions);
            if (_save == LinkedStageSave.Queued) _ = _account.SyncAsync();
        }

        public LinkedStageSave Save(int stage, Guid attempt, GameplayAction[] actions)
        {
            if (_account?.IsSignedIn == true)
            {
                _account.QueueCompletion(attempt, _lesson, _assignment, stage, actions);
                return LinkedStageSave.Queued;
            }
            if (!string.IsNullOrEmpty(_assignment) && _lesson != "linked-list")
                return LinkedStageSave.NeedsSignIn;
            _progress.CompleteGuestLinkedStage(_lesson, stage);
            return LinkedStageSave.Local;
        }
    }
}

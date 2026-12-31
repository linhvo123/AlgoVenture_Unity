using System;

namespace AlgoVenture.Core
{
    public sealed class BubbleLessonSetup
    {
        private readonly PreviewLessonConfiguration _preview;
        private readonly PracticeExercise _practice;
        private readonly string _assignmentId;
        private readonly int _requestedLevel;

        public string AssignmentId => _assignmentId;
        public PracticeExercise Practice => _practice;
        public bool UsesNextActions => OffersNextAction(_assignmentId, _practice, _preview);
        public static bool OffersNextAction(string assignmentId, PracticeExercise practice, PreviewLessonConfiguration preview) =>
            assignmentId == null && practice == null && preview == null;
        public static bool CanUseAdaptiveReplay(IAccountGame account) =>
            AdaptivePractice.IsEnabled(account);

        public int Level { get; private set; }
        public int TimeLimit { get; private set; }
        public float Elapsed { get; private set; }
        public int[] Input { get; private set; }
        public string SortOrder { get; private set; }

        public BubbleLessonSetup(int level, PreviewLessonConfiguration preview, PracticeExercise practice, string assignmentId,
            Func<int, int> timeLimitForLevel)
        {
            _practice = practice;
            _preview = preview;
            _assignmentId = assignmentId;
            Level = practice != null ? (practice.Difficulty == "hard" ? 2 : practice.Difficulty == "medium" ? 1 : 0)
                : preview?.Level ?? level;
            _requestedLevel = Level;
            TimeLimit = preview?.TimeLimitSeconds ?? timeLimitForLevel(Level);
        }

        public bool CanRetry(long statusCode) => _assignmentId == null || statusCode is 0 or 408 or 429 or >= 500;

        public bool NeedsChallenge(bool signedIn, bool difficultyChallenges) =>
            signedIn && _practice == null && _preview == null &&
            ChallengeProgression.ExpectsOfficialResult(Level, _assignmentId, difficultyChallenges);

        public void Resolve(BubbleChallenge challenge, Func<string> defaultOrder, Func<int, int, int> random = null)
        {
            random ??= new Random().Next;
            if (challenge != null)
            {
                // Manual decks have no difficulty. Legacy logs still reserve slot zero for them.
                if (_assignmentId != null) Level = challenge.Difficulty == null ? 0 : DifficultyLevel(challenge.Difficulty);
                TimeLimit = challenge.TimeLimitSeconds ?? 300;
                Elapsed = challenge.ElapsedSinceIssueMs / 1000f;
            }
            if (_practice != null) Level = DifficultyLevel(_practice.Difficulty);
            Input = _preview?.Input != null ? (int[])_preview.Input.Clone()
                : _practice?.Input ?? challenge?.Input ?? SortLessonSetup.CreateInput("bubble", _requestedLevel, random);
            SortOrder = _practice != null ? SortDirection.Ascending
                : challenge != null ? challenge.SortOrder ?? SortDirection.Ascending
                : SortDirection.Resolve(_preview?.SortOrder ?? defaultOrder(), random(0, 2) == 0);
        }

        public enum Completion { LocalProgress, OfficialResult, Practice }

        internal Completion CompletionFor(IAccountGame account, BubbleAttempt attempt, out Guid officialAttempt)
        {
            bool official = account?.IsSignedIn == true && attempt != null &&
                ChallengeProgression.ExpectsOfficialResult(Level, _assignmentId, attempt.ServerIssuedDifficulty);
            officialAttempt = official && Guid.TryParse(attempt.ClientAttemptId, out var id) ? id : Guid.Empty;
            if (_practice != null) return Completion.Practice;
            return official ? Completion.OfficialResult : Completion.LocalProgress;
        }

        private static int DifficultyLevel(string difficulty) => difficulty == "easy" ? 0 : difficulty == "medium" ? 1 : 2;
    }
}

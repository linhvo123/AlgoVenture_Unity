using System;

namespace AlgoVenture.Core
{
    [Serializable]
    public sealed class BubbleNextAction
    {
        public string attemptId;
        public string playedDifficulty;
        public bool completed;
        public int elapsedSeconds;
        public int correctMoves;
        public int incorrectMoves;
        public string kind;
        public string targetDifficulty;
        public string source;
        public BubbleReplay replay;

        public bool IsActionable => !string.IsNullOrEmpty(attemptId) && (kind is "demo" or "play" || replay?.IsPlayable == true);
        public int TargetLevel => targetDifficulty == "hard" ? 2 : targetDifficulty == "medium" ? 1 : 0;
        public bool IsDemo => kind == "demo";
        public string PlayLabel => IsDemo && TargetLevel == 0 ? "Chơi lại mức Dễ" : $"Chơi mức {DifficultyName(targetDifficulty)}";
        public string ActionLabel => IsDemo ? "Xem demo" : PlayLabel;
        public string Advice => IsDemo
            ? $"Xem lại cách chọn cặp cần đổi chỗ rồi thử mức {DifficultyName(targetDifficulty)}."
            : $"Bạn có thể thử Bubble Sort mức {DifficultyName(targetDifficulty)} tiếp theo.";

        public string Summary
        {
            get
            {
                int moves = correctMoves + incorrectMoves;
                int accuracy = moves > 0 ? (int)Math.Round(100d * correctMoves / moves) : 0;
                string level = "Bubble Sort – " + DifficultyName(playedDifficulty);
                string time = elapsedSeconds >= 60 ? $"{elapsedSeconds / 60} phút {elapsedSeconds % 60} giây" : $"{elapsedSeconds} giây";
                return completed ? $"Bạn đã vượt qua {level} trong {time}. Thao tác đúng {accuracy}%."
                    : $"Bạn chưa hoàn thành {level} trong lượt này.";
            }
        }

        public static string DifficultyName(string difficulty) => difficulty == "hard" ? "Khó" : difficulty == "medium" ? "Thường" : "Dễ";
        public static string DifficultyKey(int level) => level == 2 ? "hard" : level == 1 ? "medium" : "easy";

        public static BubbleNextAction FromGuestResult(int level, bool won, int elapsed, int correct, int incorrect) => new()
        {
            attemptId = Guid.NewGuid().ToString(),
            playedDifficulty = DifficultyKey(level),
            completed = won,
            elapsedSeconds = elapsed,
            correctMoves = correct,
            incorrectMoves = incorrect,
            kind = won ? (level == 2 ? "finished" : "play") : "demo",
            targetDifficulty = DifficultyKey(won ? Math.Min(level + 1, 2) : Math.Max(level - 1, 0)),
            source = "rules"
        };
    }

    [Serializable]
    public sealed class BubbleReplay
    {
        public string exerciseId, difficulty, recommendationId, modelVersion, modelArchitecture, policyVersion, predictionTarget, practiceFocus;
        public int version;
        public int[] input;
        public double predictedCorrectness;

        public bool IsPlayable => !string.IsNullOrWhiteSpace(exerciseId) && version > 0 &&
            difficulty is "easy" or "medium" or "hard" && input?.Length == (difficulty == "easy" ? 5 : difficulty == "medium" ? 7 : 8) &&
            Guid.TryParse(recommendationId, out var id) && id != Guid.Empty &&
            modelArchitecture == "simplekt" && policyVersion == AdaptivePractice.Policy &&
            predictionTarget == AdaptivePractice.Target && AdaptivePractice.Probability(predictedCorrectness);

        public string FocusExplanation(bool english) => practiceFocus switch
        {
            "left" => english ? "You often miss swaps on the left half of the pass."
                : "Gần đây bạn hay sai khi cặp cần đổi nằm ở nửa trái của lượt quét.",
            "right" => english ? "You often miss swaps on the right half of the pass."
                : "Gần đây bạn hay sai khi cặp cần đổi nằm ở nửa phải của lượt quét.",
            _ => null
        };

        public LessonLaunch ToLaunch(string title) => new LessonLaunch("bubble", title, LearningMode.Challenge,
            practiceExercise: new PracticeExercise
            {
                Id = exerciseId, Version = version, LessonId = "bubble", CandidateKind = "playable_exercise",
                Difficulty = difficulty, Title = title, Input = (int[])input.Clone()
            }, recommendationId: recommendationId);
    }
}

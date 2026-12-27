using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public sealed class SandboxChallengeQuestion
    {
        public readonly string Id, Prompt, Answer;
        public readonly SandboxInput Input;
        public readonly IReadOnlyList<string> Choices;

        internal SandboxChallengeQuestion(string id, string prompt, string answer, IEnumerable<string> alternatives,
            SandboxInput input = null)
        {
            Id = id;
            Prompt = prompt;
            Answer = answer;
            Input = input;
            Choices = Array.AsReadOnly(new[] { answer }.Concat(alternatives).Distinct().Take(4).ToArray());
        }

        internal SandboxChallengeQuestion WithChoices(string[] choices) =>
            new SandboxChallengeQuestion(this, choices);

        private SandboxChallengeQuestion(SandboxChallengeQuestion question, string[] choices)
        {
            Id = question.Id;
            Prompt = question.Prompt;
            Answer = question.Answer;
            Input = question.Input;
            Choices = Array.AsReadOnly(choices);
        }
    }

    public sealed class SandboxChallengeAnswer
    {
        private readonly SandboxChallengeQuestion _question;
        internal SandboxChallengeAnswer(SandboxChallengeQuestion question) => _question = question;
        public string Answer { get; private set; }
        public bool Submitted { get; private set; }
        public bool Correct => Submitted && Answer == _question.Answer;
        public bool Ready => !Submitted && Answer != null;

        public void Select(string choice)
        {
            if (!Submitted && _question.Choices.Contains(choice)) Answer = choice;
        }

        public bool Submit()
        {
            if (!Ready) return false;
            Submitted = true;
            return true;
        }
    }

    public sealed class SandboxChallengeRun
    {
        private readonly SandboxChallengeDeck _deck;
        public IReadOnlyList<SandboxChallengeQuestion> Questions { get; }
        public IReadOnlyList<SandboxChallengeAnswer> Attempts { get; }
        public int Index { get; private set; }
        public bool Finished => Index == Questions.Count;
        public int Correct => Attempts.Count(attempt => attempt.Correct);
        public long EligibleAchievements => Finished ? AchievementCatalog.EligibleSandbox(Questions.Count,
            Attempts.Count(attempt => attempt.Submitted), Correct) : 0;

        public SandboxChallengeRun(SandboxChallengeDeck deck)
        {
            _deck = deck;
            Questions = deck.NextRound();
            Attempts = Array.AsReadOnly(Questions.Select(question => new SandboxChallengeAnswer(question)).ToArray());
        }

        public void GoTo(int index) => Index = Math.Clamp(index, 0, Questions.Count);
        public SandboxChallengeRun NextRound() => new SandboxChallengeRun(_deck);
        public int ReviewIndex()
        {
            for (int i = 0; i < Attempts.Count; i++)
                if (!Attempts[i].Correct) return i;
            return 0;
        }
    }

    public sealed class SandboxChallengeDeck
    {
        private const int QuestionsPerTopic = 5;
        private readonly IReadOnlyList<SandboxChallengeQuestion> _prediction, _complexity;
        private readonly Queue<int> _predictionOrder = new(), _complexityOrder = new();
        private readonly Random _random;
        private int[] _previousPrediction = Array.Empty<int>(), _previousComplexity = Array.Empty<int>();

        public SandboxChallengeDeck(string algorithm, Random random = null)
        {
            var info = SandboxModel.Info(algorithm);
            _prediction = SandboxChallenge.PredictionBank(info);
            _complexity = SandboxChallenge.ComplexityBank(info);
            _random = random ?? new Random();
        }

        public IReadOnlyList<SandboxChallengeQuestion> NextRound()
        {
            _previousPrediction = Draw(_predictionOrder, _prediction.Count, _previousPrediction);
            _previousComplexity = Draw(_complexityOrder, _complexity.Count, _previousComplexity);
            var questions = new SandboxChallengeQuestion[2 * QuestionsPerTopic];
            for (int i = 0; i < QuestionsPerTopic; i++)
            {
                questions[2 * i] = ShuffleChoices(_prediction[_previousPrediction[i]]);
                questions[2 * i + 1] = ShuffleChoices(_complexity[_previousComplexity[i]]);
            }
            return Array.AsReadOnly(questions);
        }

        private int[] Draw(Queue<int> order, int bankSize, int[] previous)
        {
            var selected = new List<int>(QuestionsPerTopic);
            while (selected.Count < QuestionsPerTopic)
            {
                if (order.Count == 0)
                {
                    var indices = Enumerable.Range(0, bankSize).ToArray();
                    Shuffle(indices);
                    // Hoàn tất chu kỳ cũ trước. Khi bổ sung câu hỏi, hoãn các câu thuộc hai lượt liền kề.
                    foreach (int index in indices.OrderBy(index => selected.Contains(index) ? 2 : previous.Contains(index) ? 1 : 0))
                        order.Enqueue(index);
                }
                selected.Add(order.Dequeue());
            }
            return selected.ToArray();
        }

        private SandboxChallengeQuestion ShuffleChoices(SandboxChallengeQuestion question)
        {
            var choices = question.Choices.ToArray();
            Shuffle(choices);
            return question.WithChoices(choices);
        }

        private void Shuffle<T>(T[] items)
        {
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }
    }

    public static partial class SandboxChallenge
    {
        public static IReadOnlyList<SandboxChallengeQuestion> PredictionBank(SandboxAlgorithm algorithm)
        {
            var bank = new List<SandboxChallengeQuestion>();
            int scenario = 0;
            foreach (var input in Inputs(algorithm.InputKey))
            {
                var frames = SandboxModel.Create(algorithm.Id, input);
                var questionInput = algorithm.Id == "binary"
                    ? new SandboxInput(Format(frames[0].Values), input.Options) : input;
                string prefix = $"{scenario++}/";

                void Add(string id, string prompt, string answer, IEnumerable<string> alternatives)
                {
                    var question = new SandboxChallengeQuestion(prefix + id, prompt, answer, alternatives, questionInput);
                    if (question.Choices.Count == 4) bank.Add(question);
                }

                var output = frames[^1].Output;
                Add("output", OutputPrompt(algorithm), string.Join(", ", output), OutputAlternatives(algorithm, frames));

                var steps = frames.Skip(1).Take(frames.Count - 2).ToArray();
                // Dòng thời gian hiện tại tính khung hình ban đầu là bước 1.
                for (int i = 0; algorithm.InputKey != "array-search" && i < steps.Length; i++)
                {
                    if (algorithm.InputKey == "array" && steps[i].Operations == frames[i].Operations) continue;
                    Add($"step/{i + 2}", $"Ở bước mô phỏng {i + 2}, thuật toán đang làm gì? Trạng thái ban đầu là bước 1.",
                        steps[i].Title, Nearby(steps, i).Select(frame => frame.Title));
                }

                if (algorithm.Group != "array") continue;

                var comparisons = steps.Where((frame, i) => frame.Comparisons > frames[i].Comparisons).ToArray();
                string Comparison(SandboxFrame frame) => algorithm.InputKey == "array-search"
                    ? frame.Active[0].ToString() : Format(frame.Active.OrderBy(index => index).Select(index => frame.Values[index]));
                for (int i = 1; i < comparisons.Length; i++)
                {
                    var frame = comparisons[i];
                    string prompt = algorithm.InputKey == "array-search"
                        ? $"Ở lần so sánh thứ {frame.Comparisons}, thuật toán kiểm tra chỉ số nào? Chỉ số bắt đầu từ 0."
                        : $"Ở lần so sánh thứ {frame.Comparisons}, thuật toán so sánh cặp giá trị nào? Đọc từ trái sang phải theo vị trí trong mảng.";
                    var alternatives = Nearby(comparisons, i).Select(Comparison);
                    if (algorithm.InputKey == "array-search")
                        alternatives = alternatives.Concat(Enumerable.Range(0, frames[0].Values.Length).Select(index => index.ToString()));
                    Add($"comparison/{frame.Comparisons}", prompt, Comparison(frame), alternatives);
                }

                if (algorithm.InputKey == "array-search") continue;
                for (int i = 0; i < steps.Length; i++)
                {
                    if (steps[i].Values.SequenceEqual(frames[i].Values)) continue;
                    Add($"state/{i + 2}", $"Mảng có trạng thái nào sau bước mô phỏng {i + 2}? Trạng thái ban đầu là bước 1.",
                        Format(steps[i].Values), Nearby(steps, i).Select(frame => Format(frame.Values))
                            .Concat(new[] { Format(frames[0].Values) }));
                }
            }
            return bank.AsReadOnly();
        }

        private static IEnumerable<SandboxFrame> Nearby(SandboxFrame[] frames, int index) =>
            Enumerable.Range(0, frames.Length).OrderBy(i => Math.Abs(i - index)).Select(i => frames[i]);

        private static string Format(IEnumerable<int> values) => string.Join(", ", values);

        private static string OutputPrompt(SandboxAlgorithm algorithm) => algorithm.Id switch
        {
            "binary" => "Chỉ số đầu tiên của giá trị cần tìm trong mảng đã xếp tăng là bao nhiêu? Dùng chỉ số từ 0 và −1 khi không tìm thấy.",
            "linear" or "linked-search" => "Chỉ số đầu tiên của giá trị cần tìm là bao nhiêu? Dùng chỉ số từ 0 và −1 khi không tìm thấy.",
            "matrix-bfs" or "matrix-dfs" => "Thứ tự duyệt từ A đến đích hoặc đến khi hết ô chờ là gì? Xét ô kề theo thứ tự trên, phải, dưới, trái.",
            "stack" or "queue" or "stack-pop" or "queue-dequeue" => "Các giá trị được lấy ra thành công theo thứ tự nào?",
            "dijkstra" => "Độ dài đường đi ngắn nhất đến đích là bao nhiêu? Dùng ∞ nếu không đến được.",
            "bst-insert" or "bst-delete" => "Kết quả duyệt inorder (trái, gốc, phải) sau thao tác là gì?",
            "linked-traversal" or "linked-reversal" or "linked-insertion" or "linked-deletion" =>
                "Dãy giá trị từ HEAD đến NULL sau thao tác là gì?",
            _ => SandboxModel.Question(algorithm.Id)
        };

        private static IEnumerable<string> OutputAlternatives(SandboxAlgorithm algorithm, IReadOnlyList<SandboxFrame> frames)
        {
            var output = frames[^1].Output;
            var initial = frames[0];
            if (algorithm.Id is "linear" or "binary" or "linked-search")
            {
                int index = int.Parse(output[0]);
                return Enumerable.Range(-1, initial.Values.Length + 1).OrderBy(i => Math.Abs(i - index)).Select(i => i.ToString());
            }
            if (algorithm.Id == "dijkstra")
            {
                int.TryParse(output[0], out int distance);
                return new[] { "∞", (distance + 1).ToString(), Math.Max(0, distance - 1).ToString(), (distance + 3).ToString() };
            }
            if (output.Length == 1)
            {
                var tokens = initial.Matrix != null && algorithm.InputKey == "matrix-grid"
                    ? Enumerable.Range(0, initial.Values.Length).Select(i => ((char)('A' + i)).ToString())
                    : initial.Values.Select(v => v.ToString()).Concat(initial.Nodes.Select(node => node.Label));
                return tokens.Concat(new[] { "rỗng" });
            }

            var alternatives = new List<string>();
            for (int i = output.Length - 2; i >= 0; i--)
            {
                var swapped = (string[])output.Clone();
                (swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
                alternatives.Add(string.Join(", ", swapped));
                if (alternatives.Distinct().Count() >= 3) break;
            }
            alternatives.Add(string.Join(", ", output.Reverse()));
            alternatives.Add(string.Join(", ", output.Skip(1).Append(output[0])));
            alternatives.Add(string.Join(", ", output.Take(output.Length - 1)));
            alternatives.Add(string.Join(", ", output.Skip(1)));
            alternatives.Add("rỗng");
            return alternatives;
        }

        private static IEnumerable<SandboxInput> Inputs(string key)
        {
            yield return SandboxModel.DefaultInputs()[key];
            foreach (var input in key switch
            {
                "array" => new[] { Case("6, -2, 9, 3, 0, 4"), Case("7, 2, 7, -1, 5, 3, 2"), Case("2, 8, 1, 9, 4, -3, 6") },
                "array-search" => new[] { Case("-4, -1, 2, 2, 2, 7, 11", ("target", "2")),
                    Case("1, 3, 6, 9, 12, 14, 18, 21", ("target", "13")), Case("0, 3, 6, 8, 15, 22, 28, 31", ("target", "28")) },
                "matrix" => new[] { Case("5, -1, 8, 4; 9, 3, 2, 6; 0, 7, 1, -2"),
                    Case("1, 6, 2; 4, -3, 8; 5, 2, 0; -1, 9, 7"), Case("3, 1, 6; 4, 3, -2; 7, 0, 5") },
                "matrix-grid" => new[] { Case("....; .##.; ....; .#.."), Case("...#; .#..; .#.#; ...."), Case("....; #.#.; ..#.; ....") },
                "linked" => new[] { Case("11, -3, 7, 2, 14"), Case("5, 2, 9, 2, -1, 8"), Case("6, 10, -2, 4, 7") },
                "linked-target" => new[] { Case("11, -3, 7, 2, 14", ("target", "14")), Case("5, 2, 9, 2, -1, 8", ("target", "2")),
                    Case("6, 10, -2, 4, 7", ("target", "3")) },
                "linked-insert" => new[] { Case("11, -3, 7, 2, 14", ("value", "8"), ("index", "4")),
                    Case("5, 2, 9, 2, -1, 8", ("value", "-4"), ("index", "2")), Case("6, 10, -2, 4, 7", ("value", "3"), ("index", "5")) },
                "stack" or "queue" => new[] { Case("12, -5, 8, 14, 3"), Case("5, 2, 9, 2, -1, 8"), Case("6, 10, -2, 4, 7, 1"),
                    Case("-4, 11, 2, 7, 5"), Case("17, 2, -3, 14, 7, -6"), Case("5, 13, 5, 9, 2, 0"),
                    Case("0, 8, -7, 10, 4"), Case("8, 14, 0, 2, 8, -3"), Case("-6, 7, 2, 1, 11, 4") },
                "stack-commands" => new[] { Case("PUSH 8, PUSH 3, PEEK, POP, PUSH -2, PUSH 5, POP, POP, PEEK, POP, POP"),
                    Case("POP, PUSH 4, PUSH 7, POP, PUSH 2, PEEK, PUSH 9, POP, POP, POP"),
                    Case("PUSH -4, PUSH 8, PUSH 3, POP, PEEK, POP, PUSH 11, PUSH 5, POP, POP") },
                "queue-commands" => new[] { Case("ENQUEUE 8, ENQUEUE 3, FRONT, DEQUEUE, ENQUEUE -2, ENQUEUE 5, DEQUEUE, DEQUEUE, FRONT, DEQUEUE, DEQUEUE"),
                    Case("DEQUEUE, ENQUEUE 4, ENQUEUE 7, DEQUEUE, ENQUEUE 2, FRONT, ENQUEUE 9, DEQUEUE, DEQUEUE, DEQUEUE"),
                    Case("ENQUEUE -4, ENQUEUE 8, ENQUEUE 3, DEQUEUE, FRONT, DEQUEUE, ENQUEUE 11, ENQUEUE 5, DEQUEUE, DEQUEUE") },
                "tree" => new[] { Case("44, 25, 62, 12, 31, 51, 79, 7"), Case("18, 37, 9, 42, 22, 33, 15"),
                    Case("10, 14, 7, 8, 6, 1, 3, 11") },
                "bst-target" => new[] { Case("44, 25, 62, 12, 31, 51, 79, 29", ("target", "25")),
                    Case("18, 9, 37, 22, 42, 33, 15", ("target", "18")), Case("10, 14, 7, 8, 6, 1, 3, 11", ("target", "5")) },
                "bst-insert" => new[] { Case("44, 25, 62, 12, 31, 51, 29", ("value", "30")),
                    Case("18, 9, 37, 22, 42, 33, 15", ("value", "34")), Case("10, 14, 7, 8, 6, 1, 3", ("value", "5")) },
                "graph" or "graph-path" => new[] {
                    Graph("A-B:6, A-C:2, B-D:2, C-B:1, C-E:4, D-F:3, E-F:2", "A", "F"),
                    Graph("A>B:3, A>C:8, B>D:3, B>E:2, C>F:2, D>C:1, E>F:4, F>G:2", "B", "G"),
                    Graph("A-B:3, A-D:1, B-C:2, B-E:5, C-F:1, D-E:1, E-F:2, F-G:5", "D", "G") },
                _ => throw new ArgumentException($"Unsupported Sandbox input type: {key}.")
            })
                yield return input;

            SandboxInput Graph(string edges, string start, string end) => key == "graph-path"
                ? Case(edges, ("start", start), ("end", end)) : Case(edges, ("start", start));
        }

        private static SandboxInput Case(string data, params (string Key, string Value)[] options) =>
            new SandboxInput(data, options.ToDictionary(option => option.Key, option => option.Value));
    }
}

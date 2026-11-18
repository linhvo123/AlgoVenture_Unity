using System;
using System.Linq;

namespace AlgoVenture.Core
{
    public static class SandboxChallenge
    {
        public static bool SameInput(SandboxInput first, SandboxInput second) =>
            first.Data == second.Data && first.Options.Count == second.Options.Count &&
            first.Options.All(pair => second.Options.TryGetValue(pair.Key, out var value) && pair.Value == value);

        public static string[] ComplexityChoices(SandboxAlgorithm algorithm)
        {
            var alternatives = algorithm.Group switch
            {
                "matrix" => new[] { "O(m + n)", "O(log(m × n))", "O(1)" },
                "graph" => new[] { "O(V + E)", "O(V²)", "O(V)", "O(E log V)" },
                _ => new[] { "O(1)", "O(n)", "O(n²)", "O(log n)", "O(n log n)" }
            };
            return new[] { algorithm.Complexity }.Concat(alternatives).Distinct().Take(4)
                .OrderBy(choice => choice, StringComparer.Ordinal).ToArray();
        }

        public static string ComplexityPrompt(SandboxAlgorithm algorithm) =>
            algorithm.Complexity == "O(1)" && (algorithm.Group is "stack" or "queue")
                ? "Độ phức tạp thời gian xấu nhất của một thao tác {0} trên cấu trúc chuẩn là gì?"
                : "Độ phức tạp thời gian trong trường hợp xấu nhất của {0} là gì?";
    }
}

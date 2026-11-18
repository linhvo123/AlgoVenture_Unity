using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SandboxChallengeTests
    {
        [Test]
        public void EveryAlgorithmCanGradeDefaultOutputAndHasFourComplexityChoices()
        {
            var inputs = SandboxModel.DefaultInputs();
            foreach (var algorithm in SandboxModel.Algorithms)
            {
                var expected = SandboxModel.Create(algorithm.Id, inputs[algorithm.InputKey]).Last().Output;
                Assert.That(SandboxModel.Grade(string.Join(", ", expected), expected), Is.True, algorithm.Id);
                var choices = SandboxChallenge.ComplexityChoices(algorithm);
                Assert.That(choices.Length, Is.EqualTo(4), algorithm.Id);
                Assert.That(choices, Does.Contain(algorithm.Complexity), algorithm.Id);
            }
        }

        [TestCase("empty", "rỗng")]
        [TestCase("RỖNG", "rỗng")]
        [TestCase("[]", "rỗng")]
        [TestCase("∞", "∞")]
        [TestCase("infinity", "∞")]
        [TestCase("−1", "-1")]
        public void GradesLanguageAndSymbolVariants(string answer, string expected) =>
            Assert.That(SandboxModel.Grade(answer, new[] { expected }), Is.True);

        [Test]
        public void GradesOrderedListsInCommonFormats()
        {
            Assert.That(SandboxModel.Grade("A -> B → C", new[] { "A", "B", "C" }), Is.True);
            Assert.That(SandboxModel.Grade("[2, 1]", new[] { "2", "1" }), Is.True);
            Assert.That(SandboxModel.Grade("1, 2", new[] { "2", "1" }), Is.False);
            Assert.That(SandboxModel.Grade("", new[] { "rỗng" }), Is.False);
        }

        [Test]
        public void ChangingOnlyTheTargetProducesADifferentChallenge()
        {
            var first = new SandboxInput("2,3");
            var second = new SandboxInput("2,3", new System.Collections.Generic.Dictionary<string, string> { ["target"] = "3" });
            Assert.That(SandboxChallenge.SameInput(first, second), Is.False);
            Assert.That(SandboxChallenge.SameInput(second, new SandboxInput("2,3", second.Options)), Is.True);
        }
    }
}

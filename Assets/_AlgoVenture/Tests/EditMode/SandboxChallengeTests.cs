using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SandboxChallengeTests
    {
        [Test]
        public void SkippingReviewingAndSubmittingUseTheSameRoundState()
        {
            var run = new SandboxChallengeRun(new SandboxChallengeDeck("bubble", new Random(2)));
            Assert.That(run.Attempts[0].Submit(), Is.False);
            for (int i = 1; i < run.Questions.Count; i++)
            {
                run.GoTo(i);
                run.Attempts[i].Select(run.Questions[i].Answer);
                Assert.That(run.Attempts[i].Submit(), Is.True);
            }
            run.GoTo(run.Questions.Count);
            Assert.That(run.Finished, Is.True);
            Assert.That(run.EligibleAchievements, Is.Zero);
            run.GoTo(run.ReviewIndex());
            var answer = run.Attempts[run.Index];
            answer.Select(run.Questions[0].Answer);
            Assert.That(answer.Submit(), Is.True);
            answer.Select(run.Questions[0].Choices.First(choice => choice != answer.Answer));
            Assert.That(answer.Submit(), Is.False);
            Assert.That(run.Correct, Is.EqualTo(run.Questions.Count));
            run.GoTo(run.Questions.Count);
            Assert.That(run.EligibleAchievements, Is.Not.Zero);
            Assert.That(run.NextRound().Correct, Is.Zero);
        }

        [Test]
        public void EveryAlgorithmHasMultipleScenariosAndFourDistinctChoicesPerQuestion()
        {
            foreach (var algorithm in SandboxModel.Algorithms)
            {
                var prediction = SandboxChallenge.PredictionBank(algorithm);
                var complexity = SandboxChallenge.ComplexityBank(algorithm);
                var outputs = prediction.Where(question => question.Id.EndsWith("/output")).ToArray();
                Assert.That(outputs.Length, Is.GreaterThanOrEqualTo(4), algorithm.Id);
                Assert.That(outputs.Select(question => question.Input.Data).Distinct().Count(), Is.EqualTo(outputs.Length), algorithm.Id);
                Assert.That(complexity.Select(question => question.Prompt).Distinct().Count(), Is.EqualTo(complexity.Count), algorithm.Id);
                foreach (var question in prediction.Concat(complexity))
                {
                    string context = $"{algorithm.Id} {question.Id}";
                    Assert.That(question.Choices.Distinct().Count(), Is.EqualTo(4), context);
                    Assert.That(question.Choices, Does.Contain(question.Answer), context);
                    Assert.That(question.Choices.All(choice => !string.IsNullOrWhiteSpace(choice)), Is.True, context);
                }

                foreach (var question in outputs)
                {
                    var frames = SandboxModel.Create(algorithm.Id, question.Input);
                    Assert.That(question.Answer, Is.EqualTo(string.Join(", ", frames[^1].Output)), algorithm.Id);
                }
            }
        }

        [TestCase("bubble")]
        [TestCase("selection")]
        [TestCase("insertion")]
        [TestCase("merge")]
        [TestCase("quick")]
        public void SortingQuestionsAskAboutActualComparisonPairsAndIntermediateStates(string algorithm)
        {
            var bank = SandboxChallenge.PredictionBank(SandboxModel.Info(algorithm));
            var pairs = bank.Where(question => question.Id.Contains("/comparison/")).ToArray();
            var states = bank.Where(question => question.Id.Contains("/state/")).ToArray();
            Assert.That(pairs, Is.Not.Empty);
            Assert.That(states, Is.Not.Empty);
            foreach (var question in pairs)
            {
                var frames = SandboxModel.Create(algorithm, question.Input);
                var frame = frames.First(item => item.Comparisons == QuestionNumber(question));
                var expected = frame.Active.OrderBy(index => index).Select(index => frame.Values[index]);
                Assert.That(question.Answer, Is.EqualTo(string.Join(", ", expected)), question.Id);
            }
            foreach (var question in states)
            {
                var frames = SandboxModel.Create(algorithm, question.Input);
                Assert.That(question.Answer, Is.EqualTo(string.Join(", ", frames[QuestionNumber(question) - 1].Values)), question.Id);
            }
        }

        [Test]
        public void ActionQuestionsUseTheSameOneBasedNumberingAsTheTimeline()
        {
            foreach (var algorithm in SandboxModel.Algorithms)
            foreach (var question in SandboxChallenge.PredictionBank(algorithm).Where(question => question.Id.Contains("/step/")))
            {
                var frames = SandboxModel.Create(algorithm.Id, question.Input);
                Assert.That(question.Answer, Is.EqualTo(frames[QuestionNumber(question) - 1].Title), algorithm.Id);
            }
        }

        [Test]
        public void NewRoundsContainTenUniqueQuestionsAndExhaustEachTopicBeforeRepeating()
        {
            foreach (var algorithm in SandboxModel.Algorithms)
            {
                var deck = new SandboxChallengeDeck(algorithm.Id, new Random(15));
                int predictionSize = SandboxChallenge.PredictionBank(algorithm).Count;
                int complexitySize = SandboxChallenge.ComplexityBank(algorithm).Count;
                Assert.That(predictionSize, Is.GreaterThanOrEqualTo(10), algorithm.Id);
                Assert.That(complexitySize, Is.GreaterThanOrEqualTo(10), algorithm.Id);
                var predictions = new HashSet<string>();
                var complexities = new HashSet<string>();
                var answerPositions = new HashSet<int>();
                var previous = new HashSet<string>();
                int rounds = 2 + 2 * Math.Max(predictionSize, complexitySize) / 5;

                for (int i = 0; i < rounds; i++)
                {
                    var round = deck.NextRound();
                    Assert.That(round.Count(question => question.Input != null), Is.EqualTo(5), algorithm.Id);
                    Assert.That(round.Count(question => question.Input == null), Is.EqualTo(5), algorithm.Id);
                    var current = new HashSet<string>();
                    foreach (var question in round)
                    {
                        var isPrediction = question.Input != null;
                        var seen = isPrediction ? predictions : complexities;
                        int bankSize = isPrediction ? predictionSize : complexitySize;
                        if (seen.Count == bankSize) seen.Clear();
                        Assert.That(seen.Add(question.Id), Is.True, $"{algorithm.Id}: early repeat of {question.Id}");
                        Assert.That(current.Add(question.Id), Is.True, $"{algorithm.Id}: duplicate {question.Id} in round");
                        Assert.That(previous.Contains(question.Id), Is.False, $"{algorithm.Id}: duplicate {question.Id} from previous round");
                        answerPositions.Add(Array.IndexOf(question.Choices.ToArray(), question.Answer));
                    }
                    previous = current;
                }
                Assert.That(answerPositions.Count, Is.GreaterThan(1), algorithm.Id);
            }
        }

        private static int QuestionNumber(SandboxChallengeQuestion question) => int.Parse(question.Id.Split('/')[^1]);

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
    }
}

using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SortLessonTurnTests
    {
        [TestCase("bubble", 5, 7, 8)]
        [TestCase("selection", 5, 7, 8)]
        [TestCase("insertion", 5, 6, 8)]
        [TestCase("merge", 7, 8, 10)]
        [TestCase("quick", 5, 7, 8)]
        public void LocalInputsKeepLessonSizesAndGuaranteeASwapWhenRequired(string lesson, int easy, int medium, int hard)
        {
            int[] sizes = { easy, medium, hard };
            for (int level = 0; level < sizes.Length; level++)
            {
                var values = SortLessonSetup.CreateInput(lesson, level, (_, exclusive) => exclusive - 1);
                Assert.That(values.Distinct().Count(), Is.EqualTo(sizes[level]));
                Assert.That(values.Length, Is.EqualTo(sizes[level]));
                Assert.That(values[0], Is.EqualTo(lesson is "quick" or "merge" ? 1 : 2));
            }
        }

        [Test]
        public void GuestBubbleRequiresAMoveWhenRandomOrderMatchesTheShuffledValues()
        {
            var setup = new BubbleLessonSetup(0, null, null, null, _ => 300);
            setup.Resolve(null, () => "random", new Random(182).Next);

            var board = BubbleSort.Challenge(setup.Input, setup.SortOrder);
            Assert.That(setup.SortOrder, Is.EqualTo(SortDirection.Descending));
            Assert.That(board.Finished, Is.False);
            Assert.That(board.Move(board.Items[board.Pair].Id, board.Pair + 1), Is.EqualTo(BubbleMoveResult.Correct));
        }

        [TestCase("bubble")]
        [TestCase("selection")]
        [TestCase("insertion")]
        [TestCase("merge")]
        [TestCase("quick")]
        public void DescendingLocalChallengesRequirePlayerInputAtEveryLevel(string lesson)
        {
            // Reverse the pool of 19 values by swapping its outer pairs, then leave the rest in place.
            int ReverseShuffle(int min, int exclusive) => Math.Min(19 - exclusive, exclusive - 1);
            for (int level = 0; level < 3; level++)
            {
                if (lesson == "bubble")
                {
                    var bubble = new BubbleLessonSetup(level, null, null, null, _ => 300);
                    bubble.Resolve(null, () => SortDirection.Descending, ReverseShuffle);
                    Assert.That(BubbleSort.Challenge(bubble.Input, bubble.SortOrder).Finished, Is.False, $"Level {level}");
                    continue;
                }

                var setup = new SortLessonSetup { DefaultSortOrder = SortDirection.Descending };
                setup.Start(lesson, level, receive => receive(null), (_, values, _) =>
                {
                    bool finished = lesson switch
                    {
                        "selection" => new SelectionSort(values, setup.SortOrder).Finished,
                        "insertion" => new InsertionSort(values, setup.SortOrder).Finished,
                        "merge" => new MergeSort(values, setup.SortOrder).Finished,
                        "quick" => new QuickSort(values, setup.SortOrder).Finished,
                        _ => throw new ArgumentOutOfRangeException(nameof(lesson))
                    };
                    Assert.That(finished, Is.False, $"Level {level}");
                }, ReverseShuffle);
            }
        }

        [Test]
        public void IssuedConfigurationAndPreviewChooseTheirOwnDifficultyAndLimit()
        {
            var setup = new SortLessonSetup { TimeLimitForLevel = level => 50 + level };
            Guid id = Guid.NewGuid();
            setup.Start("quick", 0,
                receive => receive(new LessonChallenge { ClientAttemptId = id.ToString(), Input = new[] { 2, 1 },
                    Difficulty = "hard", TimeLimitSeconds = 42, SortOrder = SortDirection.Descending }),
                (level, values, attempt) =>
                {
                    Assert.That((level, attempt), Is.EqualTo((2, id)));
                    Assert.That(values, Is.EqualTo(new[] { 2, 1 }));
                }, (_, _) => throw new InvalidOperationException());
            Assert.That((setup.ServerIssued, setup.TimeLimit, setup.SortOrder), Is.EqualTo((true, 42, SortDirection.Descending)));
            setup.Preview = new PreviewLessonConfiguration { Difficulty = "medium", Input = new[] { 4, 3 } };
            setup.Start("quick", 0, _ => Assert.Fail("Preview requested a server challenge"), (level, input, _) =>
            {
                Assert.That(level, Is.EqualTo(1));
                input[0] = 9;
            }, (_, _) => 1);
            Assert.That(setup.Preview.Input[0], Is.EqualTo(4));
            Assert.That((setup.ServerIssued, setup.TimeLimit), Is.EqualTo((false, 51)));
        }

        [Test]
        public void SelectionUndoAndPartitionEventsUseTheSameRulesWithoutAScene()
        {
            var selection = new SelectionSort(new[] { 1, 4, 3, 2 });
            selection.Place(1, 2, out var rejected);
            selection.Place(1, 3, out var selected);
            Assert.That((rejected.Outcome, selection.Mistakes), Is.EqualTo(("rejected", 1)));
            Assert.That((selected.Action, selected.Index, selected.Target), Is.EqualTo(("select", 3, (int?)1)));

            var insertion = new InsertionSort(new[] { 5, 17, 15, 18 });
            insertion.Move(2, InsertionSort.Temp);
            insertion.Move(0, 2);
            insertion.Move(1, 2);
            insertion.Move(1, 1, out var undo);
            Assert.That((undo.Action, undo.Outcome, insertion.Mistakes), Is.EqualTo(("shift", "undone", 1)));

            var quick = new QuickSort(new[] { 2, 1 });
            var session = new LessonRoundSession(10, () => quick.Finished, () => quick.Mistakes);
            quick.Move(0, QuickLane.Small, out var invalid, out var message);
            Assert.That((invalid.Outcome, quick.Mistakes), Is.EqualTo(("rejected", 1)));
            Assert.That(message, Is.Not.Empty);
            quick.Move(0, QuickLane.Equal, out var pivot, out _);
            Assert.That(pivot.Action, Is.EqualTo("pivot"));
            session.Advance(8);
            quick.Place(1, QuickLane.Small, out var last, out _, out var beforeReturn);
            Assert.That(last.Outcome, Is.EqualTo("accepted"));
            Assert.That(beforeReturn.WillFinish, Is.True);
            Assert.That(quick.Finished, Is.True);
            Assert.That(quick.CopyActions(), Is.Not.Empty);
            Assert.That(session.Won, Is.True);
            Assert.That(session.Advance(5), Is.False);
            Assert.That(session.Elapsed, Is.EqualTo(8));
        }

        [Test]
        public void ManualDeckUsesTheSameTechnicalSlotForPreviewAndDeliveryWithoutInferringDifficulty()
        {
            int[] input = { 6, 3, -5, 6, 4, 1, 2, 9 };
            var preview = new PreviewLessonConfiguration { Input = input };
            Assert.That(preview.Level, Is.Zero);
            Assert.That(preview.Difficulty, Is.Null);
            var setup = new BubbleLessonSetup(2, null, null, "assignment", _ => 90);
            setup.Resolve(new BubbleChallenge { Input = input, TimeLimitSeconds = 300 }, () => "ascending");
            Assert.That(setup.Level, Is.Zero);
            Assert.That(setup.Input, Is.EqualTo(input));
            var quick = new SortLessonSetup { AssignmentId = "assignment" };
            quick.Start("quick", 2, receive => receive(new LessonChallenge
            {
                ClientAttemptId = Guid.NewGuid().ToString(), Input = input, TimeLimitSeconds = 300
            }), (level, values, _) =>
            {
                Assert.That(level, Is.Zero);
                Assert.That(values, Is.EqualTo(input));
            });
        }

        [Test]
        public void BubbleUsesTheIssuedTimerAndDifficultyForClassroomAttempts()
        {
            var setup = new BubbleLessonSetup(0, null, null, "assignment", _ => 80);
            Assert.That(setup.NeedsChallenge(true, false), Is.True);
            Assert.That(setup.CanRetry(404), Is.False);
            Assert.That(setup.CanRetry(429), Is.True);
            setup.Resolve(new BubbleChallenge { Difficulty = "hard", Input = new[] { 9, 8, 7 },
                TimeLimitSeconds = 60, ElapsedSinceIssueMs = 7500, SortOrder = SortDirection.Descending },
                () => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException());
            Assert.That((setup.Level, setup.TimeLimit, setup.Elapsed, setup.SortOrder), Is.EqualTo((2, 60, 7.5f, SortDirection.Descending)));
            Assert.That(setup.Input, Is.EqualTo(new[] { 9, 8, 7 }));
        }

        [Test]
        public void BubbleDemoIncludesTheArrayIntroductionAndComplexityStep()
        {
            var demo = new BubbleLessonDemo();
            Assert.That(demo.Caption(0), Does.Contain("Mảng"));
            Assert.That(demo.IsIntroduction(2), Is.True);
            Assert.That(demo.IsIntroduction(3), Is.False);
            Assert.That(demo.Frame(3).Kind, Is.EqualTo(BubbleStepKind.Introduction));
            Assert.That(demo.Caption(demo.Count - 1), Is.EqualTo(DemoComplexity.Text("bubble")));
        }
    }
}

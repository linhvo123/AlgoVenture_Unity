using System;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SearchTests
    {
        [Test]
        public void LinearRequiresOrderedRevealAndAnExplicitClaim()
        {
            var round = new SearchRound(SearchKind.Linear, new[] { 4, 2, 7, 7, 8 }, 7);
            Assert.That(round.Tap(2), Is.EqualTo(SearchAction.Wrong));
            Assert.That(round.Comparisons, Is.Zero);
            Assert.That(round.Tap(0), Is.EqualTo(SearchAction.Reveal));
            round.Cover();
            Assert.That(round.Tap(0), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.Comparisons, Is.EqualTo(1));
            Assert.That(round.Tap(1), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.IsOpen(0), Is.False);
            Assert.That(round.Tap(2), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.Found, Is.EqualTo(-1));
            Assert.That(round.Tap(2), Is.EqualTo(SearchAction.Found));
            Assert.That(round.Found, Is.EqualTo(2));
            Assert.That(round.Tap(3), Is.EqualTo(SearchAction.Ignored));
        }

        [Test]
        public void LinearWrongClaimAndPassingTheTargetEndTheRound()
        {
            var round = new SearchRound(SearchKind.Linear, new[] { 5, 2, 8 }, 2);
            round.Tap(0);
            var wrong = round.Snapshot();
            Assert.That(wrong.Tap(0), Is.EqualTo(SearchAction.Missed));
            Assert.That(wrong.Missed, Is.Zero);
            round.Tap(1);
            round.Cover();
            Assert.That(round.Tap(2), Is.EqualTo(SearchAction.Missed));
            Assert.That(round.Missed, Is.EqualTo(1));
            Assert.That(round.Comparisons, Is.EqualTo(2));
        }

        [Test]
        public void LinearTapReportsItsActionAndFreezesTheClockOnAMissedClaim()
        {
            var round = new SearchRound(SearchKind.Linear, new[] { 4, 7, 3 }, 7);
            var play = new LessonRoundSession(60, () => round.Won, () => round.Mistakes, () => round.Missed >= 0);
            play.Advance(3);
            Assert.That(round.Tap(0, out var action), Is.EqualTo(SearchAction.Reveal));
            Assert.That(action, Is.EqualTo("scan"));
            Assert.That(round.AdvanceReveal(1.5f), Is.False);
            Assert.That(round.IsOpen(0), Is.True);
            Assert.That(round.AdvanceReveal(.5f), Is.True);
            Assert.That(round.IsOpen(0), Is.False);
            Assert.That(round.Tap(0, out action), Is.EqualTo(SearchAction.Reveal));
            Assert.That(action, Is.EqualTo("reveal"));
            Assert.That(round.Tap(0, out action), Is.EqualTo(SearchAction.Missed));
            Assert.That(action, Is.EqualTo("claim"));
            Assert.That(play.Failed, Is.True);
            Assert.That(play.Won, Is.False);
            Assert.That(play.Stars, Is.Zero);
            play.Advance(10);
            Assert.That(play.Elapsed, Is.EqualTo(3));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void BinaryAcceptsEitherMiddleAndRequiresTheExactBoundaryMove(int middle)
        {
            var round = new SearchRound(SearchKind.Binary, new[] { 1, 3, 5, 7, 9, 11 }, 9);
            Assert.That(round.Tap(0), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.Tap(0), Is.EqualTo(SearchAction.Wrong));
            Assert.That(round.Tap(middle), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.Tap(middle), Is.EqualTo(SearchAction.Compare));
            Assert.That(round.Low, Is.Zero);
            Assert.That(round.Tap(middle + 1), Is.EqualTo(SearchAction.Ignored));
            Assert.That(round.Move(SearchBound.Right, middle + 1), Is.EqualTo(SearchAction.Wrong));
            Assert.That(round.Move(SearchBound.Left, middle), Is.EqualTo(SearchAction.Wrong));
            Assert.That(round.Low, Is.Zero);
            Assert.That(round.Move(SearchBound.Left, middle + 1), Is.EqualTo(SearchAction.Move));
            Assert.That(round.Low, Is.EqualTo(middle + 1));
            Assert.That(round.IsOpen(middle), Is.True);
            Assert.That(round.Tap(middle), Is.EqualTo(SearchAction.Ignored));
            Assert.That(round.Tap(4), Is.EqualTo(SearchAction.Reveal));
            Assert.That(round.Tap(4), Is.EqualTo(SearchAction.Found));
            Assert.That(round.Comparisons, Is.EqualTo(2));
            Assert.That(round.Mistakes, Is.EqualTo(3));
        }

        [TestCase(0, 5, 7)]
        [TestCase(1, 8, 9)]
        [TestCase(2, 10, 11)]
        public void GeneratedDecksUseValidCountsAndTargets(int level, int linearCount, int binaryCount)
        {
            var random = new Random(42 + level);
            for (int i = 0; i < 100; i++)
            {
                var linear = SearchRound.Create(SearchKind.Linear, level, random.Next);
                Assert.That(linear.Values.Count, Is.EqualTo(linearCount));
                Assert.That(linear.TargetIndex, Is.InRange(0, linearCount - 1));
                Assert.That(linear.Values.Count(value => value == linear.Target), Is.EqualTo(1));

                var binary = SearchRound.Create(SearchKind.Binary, level, random.Next);
                Assert.That(binary.Values.Count, Is.EqualTo(binaryCount));
                Assert.That(binary.Values, Is.Ordered.Ascending);
                Assert.That(binary.Values.Distinct().Count(), Is.EqualTo(binaryCount));
                Assert.That(FastestBinarySolution(binary), Is.GreaterThanOrEqualTo(3));
            }
        }

        [TestCase(0, 5)]
        [TestCase(1, 8)]
        [TestCase(2, 10)]
        public void LinearTargetCanAppearAtEveryPosition(int level, int count)
        {
            for (int position = 0; position < count; position++)
            {
                var round = SearchRound.Create(SearchKind.Linear, level,
                    (min, max) => min == 0 && max == count ? position : min);
                Assert.That(round.TargetIndex, Is.EqualTo(position));
                Assert.That(round.Values.Count(value => value == round.Target), Is.EqualTo(1));
            }
        }

        private static int FastestBinarySolution(SearchRound round)
        {
            if (round.Finished) return round.Comparisons;
            int min = int.MaxValue;
            for (int mid = round.Low; mid <= round.High; mid++)
            {
                if (!round.IsMiddle(mid)) continue;
                var branch = round.Snapshot();
                branch.Tap(mid);
                if (branch.Tap(mid) == SearchAction.Compare)
                {
                    bool left = branch.Values[mid] < branch.Target;
                    branch.Move(left ? SearchBound.Left : SearchBound.Right, left ? mid + 1 : mid - 1);
                }
                min = Math.Min(min, FastestBinarySolution(branch));
            }
            return min;
        }

        [Test]
        public void DemoUsesFixedDecksAndShowsBothBinaryBoundaryDirections()
        {
            var linear = SearchDemoFrame.Create(SearchKind.Linear);
            Assert.That(linear.Count, Is.EqualTo(7));
            Assert.That(linear[0].Round.Revealed, Is.EqualTo(-1));
            Assert.That(linear.Last().Round.Found, Is.EqualTo(3));
            Assert.That(linear.Last().Operations, Is.EqualTo(7));
            var binary = SearchDemoFrame.Create(SearchKind.Binary);
            Assert.That(binary.Count, Is.EqualTo(17));
            Assert.That(binary.Where(f => f.Step == SearchDemoStep.Move).Select(f => f.MovedBound),
                Is.EqualTo(new[] { SearchBound.Left, SearchBound.Right }));
            Assert.That(binary.Last().Round.Comparisons, Is.EqualTo(3));
            Assert.That(binary.Last().Operations, Is.EqualTo(8));
            Assert.That(binary.Last().Round.Found, Is.EqualTo(4));
        }

        [Test]
        public void SearchProgressKeepsLocalLevelsAcrossServerRefreshAndLocksBinary()
        {
            var store = new MemoryStore();
            var progress = new ProgressService(store);
            Assert.That(progress.CanPlayLesson("binary", new[] { "linear" }), Is.False);
            progress.CompleteSearchLevel(SearchKind.Linear, 0, false);
            progress.CompleteSearchLevel(SearchKind.Binary, 1, false);
            Assert.Throws<InvalidOperationException>(() => progress.CompleteSearchLevel(SearchKind.Linear, 2, false));
            progress = new ProgressService(store);
            Assert.That(progress.NextSearchLevel(SearchKind.Linear), Is.EqualTo(1));
            progress.ApplyServerCompletions(new[] { "linear" });
            Assert.That(progress.IsSearchLevelCompleted(SearchKind.Linear, 2), Is.True);
            Assert.That(progress.IsSearchLevelCompleted(SearchKind.Binary, 1), Is.True);
            Assert.That(progress.CanPlayLesson("binary", new[] { "linear" }), Is.True);
            progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = "binary", Published = false } });
            Assert.That(progress.CanPlayLesson("binary", new[] { "linear" }), Is.False);
            progress.ApplyLessonRules(new[] { new SearchLessonRule { Id = "binary", Published = true, Prerequisites = new[] { "bubble" } } });
            Assert.That(progress.CanPlayLesson("binary", new[] { "linear" }), Is.False);
            progress.ApplyServerCompletions(new[] { "linear", "bubble" });
            Assert.That(progress.CanPlayLesson("binary", new[] { "linear" }), Is.True);
            progress.CompleteSearchLevel(SearchKind.Binary, 2, true);
            Assert.That(progress.IsCompleted("binary"), Is.True);
        }

        private sealed class MemoryStore : IProgressStore
        {
            private ProgressSnapshot _snapshot = new ProgressSnapshot();
            public ProgressSnapshot Load() => _snapshot.Copy();
            public void Save(ProgressSnapshot snapshot) => _snapshot = snapshot.Copy();
        }
    }
}

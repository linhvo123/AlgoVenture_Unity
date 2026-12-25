using System;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class SandboxModelTests
    {
        // Kết quả và số liệu mong đợi đối với các dòng thời gian dùng đầu vào mặc định.
        [TestCase("bubble", "2,3,5,6,8", 10, 48, 1)]
        [TestCase("selection", "2,3,5,6,8", 10, 32, 1)]
        [TestCase("insertion", "2,3,5,6,8", 9, 27, 1)]
        [TestCase("merge", "2,3,5,6,8", 8, 64, 6)]
        [TestCase("quick", "2,3,5,6,8", 6, 29, 4)]
        [TestCase("linear", "2", 3, 3, 0)]
        [TestCase("binary", "2", 3, 3, 0)]
        [TestCase("matrix", "8,3,6,2,5,9", 0, 6, 0)]
        [TestCase("matrix-transpose", "8,2,3,5,6,9", 0, 12, 6)]
        [TestCase("matrix-spiral", "8,3,6,9,5,2", 0, 6, 0)]
        [TestCase("linked-traversal", "8,3,6", 0, 5, 1)]
        [TestCase("linked-search", "1", 2, 3, 1)]
        [TestCase("linked-insertion", "8,5,3,6", 0, 4, 2)]
        [TestCase("linked-deletion", "8,6", 2, 5, 2)]
        [TestCase("linked-reversal", "6,3,8", 0, 7, 3)]
        [TestCase("stack-push", "10,20,30,40,50", 0, 5, 0)]
        [TestCase("stack-pop", "50,40,30,20,10", 0, 5, 0)]
        [TestCase("stack-peek", "50", 0, 1, 0)]
        [TestCase("stack", "50,40,30,20,10", 0, 10, 0)]
        [TestCase("queue-enqueue", "10,20,30,40,50", 0, 5, 0)]
        [TestCase("queue-dequeue", "10,20,30,40,50", 0, 5, 0)]
        [TestCase("queue-peek", "10", 0, 1, 0)]
        [TestCase("queue", "10,20,30,40,50", 0, 10, 0)]
        [TestCase("tree-dfs", "40,20,10,30,60,50,70", 0, 21, 3)]
        [TestCase("tree-bfs", "40,20,60,10,30,50,70", 0, 34, 5)]
        [TestCase("bst-search", "40,20", 2, 3, 2)]
        [TestCase("bst-insert", "10,20,25,30,40,50,60,70", 3, 8, 2)]
        [TestCase("bst-delete", "10,30,40,50,60,70", 2, 7, 3)]
        [TestCase("bfs", "A,B,C,D,E,F,G", 0, 64, 11)]
        [TestCase("dfs", "A,B,D,E,C,F,G", 0, 64, 14)]
        [TestCase("dijkstra", "7", 30, 115, 21)]
        public void DefaultTraceReportsExpectedOutputAndMetrics(string algorithm, string answer, int comparisons, int accesses, int peak)
        {
            var frames = SandboxModel.Create(algorithm, SandboxModel.DefaultInputs()[SandboxModel.Info(algorithm).InputKey]);
            var last = frames.Last();
            Assert.That(last.Done, Is.True);
            Assert.That(string.Join(",", last.Output), Is.EqualTo(answer));
            Assert.That((last.Comparisons, last.DataAccesses, last.PeakAuxiliarySlots), Is.EqualTo((comparisons, accesses, peak)));
            for (int i = 1; i < frames.Count; i++) {
                Assert.That(frames[i].Comparisons, Is.GreaterThanOrEqualTo(frames[i - 1].Comparisons));
                Assert.That(frames[i].DataAccesses, Is.GreaterThanOrEqualTo(frames[i - 1].DataAccesses));
                Assert.That(frames[i].PeakAuxiliarySlots, Is.GreaterThanOrEqualTo(frames[i - 1].PeakAuxiliarySlots));
            }
        }

        [TestCase("bubble", 34, 14, 0, 7)]
        [TestCase("selection", 26, 6, 0, 3)]
        [TestCase("insertion", 13, 14, 0, 7)]
        [TestCase("merge", 40, 12, 12, 24)]
        [TestCase("quick", 19, 10, 0, 5)]
        public void SortSnapshotsExplainEachAccessAndRetainTheirOwnMemory(string algorithm, int reads, int writes, int bufferWrites, int moves)
        {
            var frames = SandboxModel.Create(algorithm, "8,3,6,2,5");
            int totalReads = 0, totalWrites = 0, totalBufferWrites = 0, totalMoves = 0, peak = 0;
            foreach (var frame in frames)
            {
                var sort = frame.Sort;
                foreach (var access in sort.Accesses)
                {
                    Assert.That(access.Index, Is.InRange(0, (access.IsBuffer ? sort.Buffer.Count : frame.Values.Length) - 1));
                    if (!access.IsWrite) totalReads++;
                    else if (access.IsBuffer) totalBufferWrites++;
                    else totalWrites++;
                }
                int stepWrites = sort.Accesses.Count(access => access.IsWrite);
                totalMoves += algorithm == "merge" ? stepWrites : Math.Min(1, stepWrites);
                peak = Math.Max(peak, sort.WorkingSlots);
                Assert.That((sort.Reads, sort.ArrayWrites, sort.BufferWrites), Is.EqualTo((totalReads, totalWrites, totalBufferWrites)));
                Assert.That(frame.Operations, Is.EqualTo(totalMoves));
                Assert.That(frame.PeakAuxiliarySlots, Is.EqualTo(peak));
            }
            Assert.That((totalReads, totalWrites, totalBufferWrites), Is.EqualTo((reads, writes, bufferWrites)));
            Assert.That(totalMoves, Is.EqualTo(moves));
            Assert.That(frames[^1].Sort.Accesses, Is.Empty);
            Assert.That(frames[^1].Sort.WorkingSlots, Is.Zero);
            if (algorithm == "merge")
            {
                var firstWrite = frames.First(frame => frame.Sort.Accesses.Any(action => action.Kind == SandboxSortAccessKind.WriteBuffer));
                Assert.That(firstWrite.Sort.Buffer, Is.EqualTo(new int?[] { 3, null }));
                Assert.That(frames[^1].Sort.Buffer, Is.Empty);
            }
        }

        [TestCase("8,3,6,2,5")]
        [TestCase("5,1,5,2,1,5,3,4")]
        public void MergeSnapshotsFollowTheSplitAndMergeWithoutLosingCards(string input)
        {
            var frames = SandboxModel.Create("merge", input);
            var initial = frames[0].Values;
            Assert.That(frames[0].Sort.Merge.Groups.Select(group => group.Count), Is.EqualTo(new[] { initial.Length }));
            var splits = frames.TakeWhile(frame => !frame.Sort.Merge.IsMerging).ToArray();
            Assert.That(splits.Last().Sort.Merge.Groups.Select(group => group.Count),
                Is.EqualTo(Enumerable.Repeat(1, initial.Length)));
            Assert.That(splits.All(frame => frame.Comparisons == 0 && frame.Operations == 0), Is.True);

            foreach (var frame in frames)
            {
                var merge = frame.Sort.Merge;
                if (merge.IsMerging)
                {
                    var visibleIds = frame.Ids.Skip(merge.Start + merge.LeftTaken)
                        .Take(merge.Middle - merge.Start - merge.LeftTaken)
                        .Concat(frame.Ids.Skip(merge.Middle + merge.RightTaken).Take(merge.End - merge.Middle - merge.RightTaken))
                        .Concat(merge.OutputIds);
                    Assert.That(visibleIds, Is.EquivalentTo(frame.Ids.Skip(merge.Start).Take(merge.End - merge.Start)));
                    Assert.That(merge.OutputIds.Select(id => initial[id]),
                        Is.EqualTo(frame.Sort.Buffer.Take(merge.OutputIds.Count).Select(value => value.Value)));
                }
                else
                {
                    Assert.That(merge.Groups.SelectMany(group => Enumerable.Range(group.Start, group.Count)),
                        Is.EqualTo(Enumerable.Range(0, initial.Length)));
                }
            }

            var last = frames[^1];
            Assert.That(last.Sort.Merge.Groups.Select(group => group.Count), Is.EqualTo(new[] { initial.Length }));
            Assert.That(last.Ids, Is.EqualTo(Enumerable.Range(0, initial.Length).OrderBy(id => initial[id])));
            Assert.That(splits.Last().Sort.Merge.Groups.Count, Is.EqualTo(initial.Length));
        }

        [Test]
        public void CollectionSummaryCountsPeekAndUnderflowAndRetainsTheLastReadValue()
        {
            var frames = SandboxModel.Create("stack", "POP, PUSH 4, PEEK, POP, POP");
            Assert.That(frames.Select(frame => frame.CommandsProcessed), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 5 }));
            Assert.That(frames[3].LastCollectionValue, Is.EqualTo("4"));
            Assert.That(frames[^1].LastCollectionValue, Is.EqualTo("4"));
            Assert.That(frames[^1].Values, Is.Empty);
        }

        [TestCase("bubble", "-1, 9, -1, 0", "-1,-1,0,9")]
        [TestCase("linked-deletion", "-1, 2, -1; target=-1", "2,-1")]
        [TestCase("linked-search", "-1, 2, -1; target=7", "-1")]
        [TestCase("stack", "POP, PEEK, PUSH -2, POP, POP", "-2")]
        [TestCase("queue", "FRONT, ENQUEUE -2, FRONT", "rỗng")]
        [TestCase("bst-delete", "5, 2, 8, 6, 7; target=5", "2,6,7,8")]
        [TestCase("bfs", "A>B:0, C>A:2; start=A", "A,B")]
        [TestCase("linear", "6,2,8,2; target=2", "1")]
        [TestCase("binary", "6,2,8,2; target=2", "0")]
        [TestCase("linked-traversal", "8,3,6; index=4", "8,3,6")]
        [TestCase("dijkstra", "A>B:0, B>C:0, A>C:9; start=A; end=C", "0")]
        [TestCase("dijkstra", "A-B:2; nodes=A,B,C; start=A; end=C", "∞")]
        [TestCase("matrix-transpose", "1,-2,3\n4,5,6", "1,4,-2,5,3,6")]
        [TestCase("matrix-spiral", "4;3;2;1", "4,3,2,1")]
        [TestCase("matrix-bfs", "..; ..", "A,B,C,D")]
        [TestCase("matrix-dfs", "..; ..", "A,B,D")]
        [TestCase("matrix-dfs", ".#; #.", "A")]
        public void CustomTraceGradesAccordingToAppliedInput(string algorithm, string input, string answer)
        {
            var frames = SandboxModel.Create(algorithm, input);
            Assert.That(SandboxModel.Grade(answer.ToLowerInvariant(), frames.Last().Output), Is.True);
            Assert.That(SandboxModel.Grade(answer + ", 99", frames.Last().Output), Is.False);
            Assert.That(frames.First().Done, Is.False);
        }

        [TestCase("bubble", "1,,2")]
        [TestCase("bubble", "1, 100")]
        [TestCase("linear", "1, 2, 3")]
        [TestCase("binary", "1, 2, 3; target=100")]
        [TestCase("linked-insertion", "1,2,3,4,5,6,7,8; index=8")]
        [TestCase("stack-push", "PUSH 1, PEEK")]
        [TestCase("stack", "PUSH 1, PUSH 2, PUSH 3, PUSH 4, PUSH 5, PUSH 6, PUSH 7, PUSH 8, PUSH 9")]
        [TestCase("bst-insert", "4,2,8; value=2")]
        [TestCase("bfs", "A-B:2, B>C:3")]
        [TestCase("bfs", "A-B:2, B-A:3")]
        [TestCase("dijkstra", "A-B:2; end=C")]
        [TestCase("matrix", "1,2;3")]
        [TestCase("matrix-spiral", "1,2,3,4,5")]
        [TestCase("matrix-transpose", "1;;2")]
        [TestCase("matrix-bfs", "#.; ..")]
        [TestCase("matrix-dfs", "..; ..; ..; ..; ..")]
        public void InvalidInputCannotBuildATimeline(string algorithm, string input) =>
            Assert.Throws<ArgumentException>(() => SandboxModel.Create(algorithm, input));

        [Test]
        public void OnlyDistinctAlgorithmsSolvingTheSameProblemCanBeCompared()
        {
            string[][] groups = {
                new[] { "bubble", "selection", "insertion", "merge", "quick" },
                new[] { "linear", "binary" },
                new[] { "matrix", "matrix-spiral" },
                new[] { "matrix-bfs", "matrix-dfs" },
                new[] { "tree-bfs", "tree-dfs" },
                new[] { "bfs", "dfs" }
            };
            var input = SandboxModel.DefaultInputs();
            foreach (var first in SandboxModel.Algorithms)
            {
                foreach (var second in SandboxModel.Algorithms)
                {
                    bool expected = first.Id != second.Id && groups.Any(group => group.Contains(first.Id) && group.Contains(second.Id));
                    Assert.That(SandboxModel.CanCompare(first, second), Is.EqualTo(expected), $"{first.Id} / {second.Id}");
                    if (expected)
                    {
                        Assert.That(second.InputKey, Is.EqualTo(first.InputKey));
                        Assert.DoesNotThrow(() => SandboxModel.CreateComparison(first.Id, second.Id, input[first.InputKey]));
                    }
                }
            }
            Assert.That(SandboxModel.Algorithms.Count, Is.EqualTo(33));
            Assert.That(SandboxModel.Algorithms.Any(a => a.Id is "linked-list" or "tree-basics" or "graph-basics"), Is.False);
            Assert.Throws<ArgumentException>(() => SandboxModel.CreateComparison("matrix", "matrix-transpose", input["matrix"]));
        }

        [TestCase("2", "0")]
        [TestCase("7", "-1")]
        public void SearchComparisonUsesSharedDataAndReportsTheFirstMatchOrAbsence(string target, string expectedIndex)
        {
            var input = new SandboxInput("2,2,2,6,8", new Dictionary<string, string> { ["target"] = target });
            var (left, right) = SandboxModel.CreateComparison("linear", "binary", input);
            Assert.That(left.First().Values, Is.EqualTo(right.First().Values));
            Assert.That(left.Last().Output, Is.EqualTo(new[] { expectedIndex }));
            Assert.That(right.Last().Output, Is.EqualTo(left.Last().Output));
            Assert.That(right.Last().Title, Is.EqualTo(left.Last().Title));
        }

        [Test]
        public void SearchComparisonRejectsUnsortedData()
        {
            var input = new SandboxInput("8,2,6", new Dictionary<string, string> { ["target"] = "2" });
            Assert.Throws<ArgumentException>(() => SandboxModel.CreateComparison("linear", "binary", input));
        }

        [Test]
        public void MatrixFramesRetainTheOriginalShapeAndEachPartialTranspose()
        {
            var frames = SandboxModel.Create("matrix-transpose", "1,2,3;4,5,6");
            Assert.That(frames[0].Matrix.Columns, Is.EqualTo(3));
            Assert.That(frames[0].Matrix.Transposed, Is.EqualTo(new int?[6]));
            Assert.That(frames[1].Matrix.Transposed, Is.EqualTo(new int?[] { 1, null, null, null, null, null }));
            Assert.That(frames.Last().Matrix.Transposed, Is.EqualTo(new int?[] { 1, 4, 2, 5, 3, 6 }));
        }

        [Test]
        public void MatrixGridComparisonReplaysPathsAndCanEndWithoutAGoal()
        {
            var input = SandboxModel.DefaultInputs()["matrix-grid"];
            var bfs = SandboxModel.Create("matrix-bfs", input).Last();
            var dfs = SandboxModel.Create("matrix-dfs", input).Last();
            Assert.That(bfs.Matrix.Path.Count, Is.EqualTo(7));
            Assert.That(dfs.Matrix.Path.Count, Is.EqualTo(9));
            Assert.That(dfs.Matrix.Walls, Is.EqualTo(bfs.Matrix.Walls));
            foreach (var id in new[] { "matrix-bfs", "matrix-dfs" })
            {
                var blocked = SandboxModel.Create(id, ".#; #.").Last();
                Assert.That(blocked.Done, Is.True);
                Assert.That(blocked.Matrix.Path, Is.Empty);
                Assert.That(blocked.Matrix.GridLinks.Connections, Is.Empty);
                Assert.That(blocked.Output, Is.EqualTo(new[] { "A" }));
            }
        }

        [Test]
        public void GridLinksDistinguishBreadthDiscoveryFromDepthBacktracking()
        {
            var input = SandboxModel.DefaultInputs()["matrix-grid"];
            var pair = SandboxModel.CreateComparison("matrix-bfs", "matrix-dfs", input);
            var start = pair.Left[0].Matrix.GridLinks;
            Assert.That(start.Parents, Is.All.EqualTo(-1));
            Assert.That(start.Connections, Has.Member((0, 1)).And.Member((0, 4)));
            Assert.That(start.Connections, Has.No.Member((1, 4)));
            Assert.That(pair.Left[1].Matrix.GridLinks.Parents[1], Is.EqualTo(0));
            Assert.That(pair.Left[1].Matrix.GridLinks.Parents[4], Is.EqualTo(0));
            Assert.That(pair.Right[2].Matrix.GridLinks.Branch, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(pair.Right[3].Matrix.GridLinks.Backtrack, Is.EqualTo(new[] { 1, 0 }));
            Assert.That(pair.Right[3].Matrix.GridLinks.Branch, Is.EqualTo(new[] { 0, 4 }));
            Assert.That(pair.Right[3].Title, Is.EqualTo("Quay lui từ B về A, rồi sang E."));

            foreach (var frame in pair.Left.Concat(pair.Right))
            {
                var matrix = frame.Matrix;
                var links = matrix.GridLinks;
                foreach (var (from, to) in links.Connections)
                {
                    Assert.That(matrix.Walls[from] || matrix.Walls[to], Is.False);
                    Assert.That(Math.Abs(from / matrix.Columns - to / matrix.Columns) +
                        Math.Abs(from % matrix.Columns - to % matrix.Columns), Is.EqualTo(1));
                }
                for (int cell = 0; cell < links.Parents.Count; cell++)
                    if (links.Parents[cell] >= 0) AssertAdjacent(links.Parents[cell], cell);
                foreach (var chain in new[] { links.Branch, links.Backtrack, matrix.Path })
                    for (int i = 1; i < chain.Count; i++) AssertAdjacent(chain[i - 1], chain[i]);

                void AssertAdjacent(int from, int to) =>
                    Assert.That(links.Connections, Has.Member((Math.Min(from, to), Math.Max(from, to))));
            }

            Assert.That(start.Parents, Is.All.EqualTo(-1));
            Assert.That(pair.Right[2].Matrix.GridLinks.Branch, Is.EqualTo(new[] { 0, 1 }));
        }

        [TestCase("stack-push", "PUSH", 5)]
        [TestCase("stack-pop", "POP", 5)]
        [TestCase("stack-peek", "PEEK", 1)]
        [TestCase("queue-enqueue", "ENQUEUE", 5)]
        [TestCase("queue-dequeue", "DEQUEUE", 5)]
        [TestCase("queue-peek", "FRONT", 1)]
        public void NamedCollectionTraceRunsOnlyItsOperation(string algorithm, string operation, int steps)
        {
            var frames = SandboxModel.Create(algorithm, "8, 8, -2, 4, 5");
            Assert.That(frames.Skip(1).Take(steps).Select(frame => frame.CollectionAction), Is.All.EqualTo(operation));
            Assert.That(frames.Count, Is.EqualTo(steps + 2));
        }

        [Test]
        public void MixedCollectionTraceKeepsSupplyAndReceiptSlotsAcrossSteps()
        {
            var frames = SandboxModel.Create("stack", "PUSH 8, PUSH 8, POP, PEEK, PUSH -2");
            Assert.That(frames[0].SupplyCards, Is.EqualTo(new[] { "8", "8", "-2" }));
            Assert.That(frames.Select(frame => frame.SupplyStart), Is.EqualTo(new[] { 0, 1, 2, 2, 2, 3, 3 }));
            Assert.That(frames[2].RemovedCards, Is.Empty);
            Assert.That(frames[4].PeekValue, Is.EqualTo("8"));
            Assert.That(frames[4].RemovedCards, Is.EqualTo(new[] { "8" }));
            Assert.That(frames.Last().RemovedCards, Is.EqualTo(new[] { "8" }));
        }
    }
}

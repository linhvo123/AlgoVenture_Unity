using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum SandboxSortAccessKind { ReadArray, WriteArray, ReadBuffer, WriteBuffer }
    public enum SandboxSortHeldKind { None, InsertionKey, Pivot }

    public readonly struct SandboxSortAccess
    {
        public readonly SandboxSortAccessKind Kind;
        public readonly int Index;

        internal SandboxSortAccess(SandboxSortAccessKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }

        public bool IsWrite => Kind is SandboxSortAccessKind.WriteArray or SandboxSortAccessKind.WriteBuffer;
        public bool IsBuffer => Kind is SandboxSortAccessKind.ReadBuffer or SandboxSortAccessKind.WriteBuffer;
    }

    public readonly struct SandboxMergeRange
    {
        public readonly int Start, Count;
        internal SandboxMergeRange(int start, int count) { Start = start; Count = count; }
    }

    public sealed class SandboxMergeFrame
    {
        public readonly IReadOnlyList<SandboxMergeRange> Groups;
        public readonly IReadOnlyList<int> OutputIds;
        public readonly int Start, Middle, End, LeftTaken, RightTaken;
        public bool IsMerging => End > Start;

        internal SandboxMergeFrame(IEnumerable<MergeGroup> groups)
        {
            Groups = Array.AsReadOnly(groups.Select(g => new SandboxMergeRange(g.Start, g.Count)).ToArray());
            OutputIds = Array.Empty<int>();
        }

        internal SandboxMergeFrame(MergeGroup group, int leftTaken, int rightTaken, IEnumerable<int> outputIds)
        {
            Groups = Array.Empty<SandboxMergeRange>();
            Start = group.Start;
            Middle = group.Right.Start;
            End = group.Start + group.Count;
            LeftTaken = leftTaken;
            RightTaken = rightTaken;
            OutputIds = Array.AsReadOnly(outputIds.ToArray());
        }
    }

    public sealed class SandboxSortFrame
    {
        public readonly IReadOnlyList<SandboxSortAccess> Accesses;
        public readonly IReadOnlyList<int?> Buffer;
        public readonly int Reads, ArrayWrites, BufferWrites, RecursionDepth;
        public readonly SandboxSortHeldKind HeldKind;
        public readonly int HeldValue;
        public readonly int? SwapValue;
        public readonly SandboxMergeFrame Merge;

        internal SandboxSortFrame(IEnumerable<SandboxSortAccess> accesses, int reads, int arrayWrites, int bufferWrites,
            int?[] buffer = null, int recursionDepth = 0, SandboxSortHeldKind heldKind = SandboxSortHeldKind.None,
            int heldValue = 0, int? swapValue = null, SandboxMergeFrame merge = null)
        {
            Accesses = Array.AsReadOnly(accesses.ToArray());
            Buffer = buffer == null ? Array.Empty<int?>() : Array.AsReadOnly((int?[])buffer.Clone());
            Reads = reads;
            ArrayWrites = arrayWrites;
            BufferWrites = bufferWrites;
            RecursionDepth = recursionDepth;
            HeldKind = heldKind;
            HeldValue = heldValue;
            SwapValue = swapValue;
            Merge = merge;
        }

        // Một đơn vị hiển thị là một ô bộ đệm, giá trị đang giữ hoặc lời gọi đệ quy đang hoạt động.
        // Mô hình giảng dạy này không tính chỉ số vòng lặp hoặc ID chỉ dùng để hiển thị.
        public int WorkingSlots => Buffer.Count + RecursionDepth + (HeldKind == SandboxSortHeldKind.None ? 0 : 1)
            + (SwapValue.HasValue ? 1 : 0);
        public int Writes => ArrayWrites + BufferWrites;

        internal SandboxSortFrame Finish() => new(Array.Empty<SandboxSortAccess>(), Reads, ArrayWrites, BufferWrites, merge: Merge);
    }

    public static partial class SandboxModel
    {
        private static void SortTrace(string id, int[] input, Trace t)
        {
            var a = (int[])input.Clone();
            var ids = Enumerable.Range(0, a.Length).ToArray();
            var accesses = new List<SandboxSortAccess>();
            int reads = 0, arrayWrites = 0, bufferWrites = 0, depth = 0, heldValue = 0;
            int?[] buffer = null;
            int? swapValue = null;
            SandboxMergeFrame merge = null;
            var held = SandboxSortHeldKind.None;
            t.Context = "Sắp xếp từ bé đến lớn.";

            void Record(SandboxSortAccessKind kind, int index) => accesses.Add(new SandboxSortAccess(kind, index));
            int Read(int index)
            {
                Record(SandboxSortAccessKind.ReadArray, index);
                return a[index];
            }
            void Write(int index, int value, int identity)
            {
                a[index] = value;
                ids[index] = identity;
                Record(SandboxSortAccessKind.WriteArray, index);
            }
            void Push(string title, params int[] active)
            {
                foreach (var access in accesses)
                    switch (access.Kind)
                    {
                        case SandboxSortAccessKind.WriteArray: arrayWrites++; break;
                        case SandboxSortAccessKind.WriteBuffer: bufferWrites++; break;
                        default: reads++; break;
                    }

                var sort = new SandboxSortFrame(accesses, reads, arrayWrites, bufferWrites, buffer, depth, held, heldValue, swapValue, merge);
                t.Accesses = sort.Reads + sort.Writes;
                t.Peak = Math.Max(t.Peak, sort.WorkingSlots);
                t.Add(title, a, ids, active);
                t.Frames[^1].Sort = sort;
                accesses.Clear();
            }
            void Swap(int i, int j)
            {
                if (i == j) return;
                int value = Read(i), identity = ids[i];
                int other = Read(j);
                Write(i, other, ids[j]);
                Write(j, value, identity);
                swapValue = value;
                t.Operations++;
                string title = id == "selection" ? $"{other} nhỏ nhất trong lượt này, nên được đưa về đầu phần chưa xếp."
                    : value == other ? $"Hai thẻ cùng mang số {value} đổi chỗ ở vị trí {i} và {j}."
                    : $"Đổi chỗ {value} và {other}.";
                Push(title, i, j);
                swapValue = null;
            }

            if (id == "selection") Push("Mỗi lượt sẽ tìm số nhỏ nhất trong phần chưa xếp.");
            if (id == "insertion") Push("Coi số đầu tiên là phần đã xếp, rồi chèn lần lượt các số còn lại.");
            if (id == "quick") Push("Chọn một số làm chốt để chia dãy thành hai phần.");
            switch (id)
            {
                case "bubble":
                    foreach (var step in BubbleSort.Demonstrate(input))
                    {
                        if (step.Kind == BubbleStepKind.Finished) break;
                        t.Comparisons = step.Comparisons;
                        t.Operations = step.Swaps;
                        a = step.Items.Select(item => item.Value).ToArray();
                        ids = step.Items.Select(item => item.Id).ToArray();
                        if (step.Kind is BubbleStepKind.Compare or BubbleStepKind.Swap)
                        {
                            Record(SandboxSortAccessKind.ReadArray, step.Pair);
                            Record(SandboxSortAccessKind.ReadArray, step.Pair + 1);
                        }
                        if (step.Kind == BubbleStepKind.Swap)
                        {
                            Record(SandboxSortAccessKind.WriteArray, step.Pair);
                            Record(SandboxSortAccessKind.WriteArray, step.Pair + 1);
                            swapValue = step.Left;
                        }
                        string title = step.Kind switch
                        {
                            BubbleStepKind.Compare => $"So {step.Left} với {step.Right} để xem cặp này đã đúng thứ tự chưa.",
                            BubbleStepKind.Explain => step.Left > step.Right ? "Số bên trái lớn hơn, nên cặp này cần đổi chỗ."
                                : "Số bên trái không lớn hơn số bên phải. Cặp này đã đúng thứ tự.",
                            BubbleStepKind.Swap => $"Đổi chỗ {step.Left} và {step.Right} để số lớn hơn sang phải.",
                            BubbleStepKind.Keep => $"Giữ {step.Left} và {step.Right} ở vị trí hiện tại.",
                            BubbleStepKind.PassFinished => "Hết một lượt. Số lớn nhất trong phần đang xét đã về đúng chỗ.",
                            _ => "Bắt đầu bằng cách nhìn hai số đứng cạnh nhau."
                        };
                        Push(title, step.Pair < 0 ? Array.Empty<int>() : new[] { step.Pair, step.Pair + 1 });
                        swapValue = null;
                    }
                    break;
                case "selection":
                    for (int start = 0; start < a.Length - 1; start++)
                    {
                        int min = start;
                        for (int i = start + 1; i < a.Length; i++)
                        {
                            int candidate = Read(i), minimum = Read(min);
                            bool foundSmaller = candidate < minimum;
                            int smallest = foundSmaller ? candidate : minimum;
                            t.Comparisons++;
                            Push($"So {candidate} với {minimum}. Số nhỏ nhất lúc này là {smallest}.", min, i);
                            if (foundSmaller) min = i;
                        }
                        Swap(start, min);
                    }
                    break;
                case "insertion":
                    for (int i = 1; i < a.Length; i++)
                    {
                        int value = Read(i), identity = ids[i], j = i - 1;
                        heldValue = value;
                        held = SandboxSortHeldKind.InsertionKey;
                        while (j >= 0)
                        {
                            int previous = Read(j);
                            t.Comparisons++;
                            Push(previous > value ? $"{value} nhỏ hơn {previous}, nên cần tiến sang trái."
                                : $"{value} có thể đứng sau {previous}. Đã tìm được chỗ chèn.", j, j + 1);
                            if (previous <= value) break;

                            // Dịch khóa đang hiện một vị trí sang trái được tính là một bước và ghi vào cả hai vị trí.
                            Write(j + 1, previous, ids[j]);
                            Write(j, value, identity);
                            t.Operations++;
                            Push($"Dịch {previous} sang phải một ô để {value} tiến sang trái.", j, j + 1);
                            j--;
                        }
                        held = SandboxSortHeldKind.None;
                        Push($"{value} đã vào đúng chỗ trong phần đã xếp.", j + 1);
                    }
                    break;
                case "merge":
                    var root = new MergeSort(input).Root;
                    var groups = new List<MergeGroup> { root };
                    merge = new SandboxMergeFrame(groups);
                    Push("Đầu tiên, chia dãy thành các nhóm nhỏ hơn.");
                    while (groups.Any(group => !group.Leaf))
                    {
                        groups = groups.SelectMany(group => group.Leaf ? new[] { group } : new[] { group.Left, group.Right }).ToList();
                        merge = new SandboxMergeFrame(groups);
                        Push(groups.All(group => group.Leaf)
                            ? "Mỗi nhóm chỉ còn một số. Giờ ghép các nhóm lại."
                            : "Tiếp tục tách đôi những nhóm còn nhiều hơn một số.");
                    }

                    void Merge(MergeGroup group)
                    {
                        if (group.Leaf) return;
                        Merge(group.Left);
                        Merge(group.Right);
                        int lo = group.Start, mid = group.Right.Start, hi = lo + group.Count;
                        depth = group.Depth + 1;
                        int l = lo, r = mid, k = 0;
                        buffer = new int?[hi - lo];
                        var bufferIds = new int[hi - lo];
                        void PushPair(string title, params int[] active)
                        {
                            merge = new SandboxMergeFrame(group, l - lo, r - mid, bufferIds.Take(k));
                            Push(title, active);
                        }
                        PushPair("Bắt đầu ghép hai nhóm từ các số đứng đầu.");
                        while (l < mid || r < hi)
                        {
                            bool both = l < mid && r < hi, tie = false;
                            bool takeLeft = r >= hi;
                            if (both)
                            {
                                int left = Read(l), right = Read(r);
                                takeLeft = left <= right;
                                tie = left == right;
                                t.Comparisons++;
                                PushPair($"So hai số đầu nhóm là {left} và {right}.", l, r);
                            }
                            int index = takeLeft ? l++ : r++;
                            int value = Read(index);
                            buffer[k] = value;
                            bufferIds[k] = ids[index];
                            Record(SandboxSortAccessKind.WriteBuffer, k++);
                            t.Operations++;
                            PushPair(tie ? $"Hai số bằng nhau, nên lấy {value} từ nhóm trái trước."
                                : both ? $"Lấy {value}, số nhỏ hơn trong hai số vừa so."
                                : $"Một nhóm đã hết, lấy tiếp {value} ở nhóm còn lại.", index);
                        }
                        for (k = 0; k < buffer.Length; k++)
                        {
                            Record(SandboxSortAccessKind.ReadBuffer, k);
                            Write(lo + k, buffer[k].Value, bufferIds[k]);
                        }
                        t.Operations += buffer.Length;
                        int position = groups.IndexOf(group.Left);
                        groups.RemoveRange(position, 2);
                        groups.Insert(position, group);
                        merge = new SandboxMergeFrame(groups);
                        Push($"Đưa nhóm vừa ghép về dãy, từ vị trí {lo} đến {hi - 1}.");
                        buffer = null;
                    }
                    Merge(root);
                    break;
                case "quick":
                    void Quick(int lo, int hi, int callDepth)
                    {
                        if (lo >= hi) return;
                        depth = callDepth;
                        int pivot = Read(hi), p = lo;
                        held = SandboxSortHeldKind.Pivot;
                        heldValue = pivot;
                        Push($"Lấy {pivot} ở cuối đoạn làm chốt.", hi);
                        for (int j = lo; j < hi; j++)
                        {
                            int candidate = Read(j);
                            t.Comparisons++;
                            Push(candidate <= pivot ? $"{candidate} không lớn hơn chốt {pivot}, nên thuộc phần bên trái."
                                : $"{candidate} lớn hơn chốt {pivot}, nên thuộc phần bên phải.", j, hi);
                            if (candidate <= pivot) { Swap(j, p); p++; }
                        }
                        Swap(p, hi);
                        Quick(lo, p - 1, callDepth + 1);
                        Quick(p + 1, hi, callDepth + 1);
                    }
                    Quick(0, a.Length - 1, 1);
                    break;
            }
            t.Output = a.Select(v => v.ToString()).ToArray();
        }


        private static void SearchTrace(string id, int[] values, int target, Trace trace)
        {
            bool binary = id == "binary";
            if (binary && !IsAscending(values)) Array.Sort(values);
            trace.Context = binary ? $"Tìm {target} trong mảng đã xếp tăng." : $"Tìm {target}. Tìm lần xuất hiện đầu tiên.";
            trace.Add(binary ? $"Tìm vị trí đầu tiên của {target}, bắt đầu từ giữa mảng."
                : $"Đi từ trái sang phải để tìm lần xuất hiện đầu tiên của {target}.", values);
            int found = -1, low = 0, high = values.Length - 1;
            while (low <= high)
            {
                int index = binary ? (low + high) / 2 : low;
                int value = values[index];
                trace.Comparisons++;
                trace.Account(1);
                string title;
                if (value == target)
                    title = binary && index > low
                        ? $"Gặp {target} ở ô {index}. Xem bên trái còn ô nào khớp không."
                        : $"Ô {index} chứa {target}. Đây là vị trí đầu tiên tìm được.";
                else if (!binary) title = $"Ô {index} chứa {value}, khác {target}.";
                else if (value < target) title = $"Ô {index} chứa {value}, nhỏ hơn {target}. Thu hẹp về bên phải.";
                else title = $"Ô {index} chứa {value}, lớn hơn {target}. Thu hẹp về bên trái.";
                trace.Add(title, values, active: new[] { index });
                if (value == target)
                {
                    found = index;
                    if (!binary || index == low) break;
                }
                if (!binary || value < target) low = index + 1;
                else high = index - 1;
            }
            trace.SearchIndex = found;
            trace.Output = new[] { found.ToString() };
            trace.Add(found < 0 ? $"Không có {target} trong mảng." : $"{target} xuất hiện lần đầu ở chỉ số {found}.", values,
                active: found < 0 ? null : new[] { found });
        }
    }
}

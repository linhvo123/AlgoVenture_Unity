using System;
using System.Linq;

namespace AlgoVenture.Core
{
    public static partial class SandboxModel
    {
        private static void SortTrace(string id, int[] input, Trace t)
        {
            var a = (int[])input.Clone(); var ids = Enumerable.Range(0, a.Length).ToArray();
            t.Context = "Sắp xếp từ bé đến lớn.";
            void Push(string text, params int[] active) => t.Add(text, a, ids, active);
            void Swap(int i, int j, int slots = 1) {
                if (i == j) return;
                int v = a[i]; a[i] = a[j]; a[j] = v;
                v = ids[i]; ids[i] = ids[j]; ids[j] = v;
                t.Operations += 2; t.Account(2, 2, slots); Push($"Đổi chỗ vị trí {i} và {j}.", i, j);
            }
            if (id != "bubble") Push("Dữ liệu đầu vào");
            switch (id) {
                case "bubble":
                    foreach (var step in BubbleSort.Demonstrate(input)) {
                        if (step.Kind == BubbleStepKind.Finished) break; // Trace.Finish supplies the final frame.
                        t.Comparisons = step.Comparisons; t.Operations = 2 * step.Swaps;
                        t.Accesses = 2 * step.Comparisons + 4 * step.Swaps; t.Peak = step.Swaps > 0 ? 1 : 0;
                        a = step.Items.Select(item => item.Value).ToArray(); ids = step.Items.Select(item => item.Id).ToArray();
                        string title;
                        switch (step.Kind) {
                            case BubbleStepKind.Compare: title = $"So sánh {step.Left} và {step.Right}."; break;
                            case BubbleStepKind.Explain: title = step.Left > step.Right ? "Cặp đang ngược thứ tự tăng dần." : "Cặp đã đúng thứ tự tăng dần."; break;
                            case BubbleStepKind.Swap: title = "Đổi chỗ hai số."; break;
                            case BubbleStepKind.Keep: title = "Giữ nguyên thứ tự."; break;
                            case BubbleStepKind.PassFinished: title = "Số lớn nhất còn lại đã về đúng chỗ."; break;
                            default: title = "Bắt đầu từ hai phần tử cạnh nhau."; break;
                        }
                        Push(title, step.Pair < 0 ? Array.Empty<int>() : new[] { step.Pair, step.Pair + 1 });
                    }
                    break;
                case "selection":
                    for (int start = 0; start < a.Length - 1; start++) {
                        int min = start;
                        for (int i = start + 1; i < a.Length; i++) {
                            t.Comparisons++; t.Account(2); Push($"So sánh {a[i]} với nhỏ nhất tạm {a[min]}.", min, i);
                            if (a[i] < a[min]) min = i;
                        }
                        Swap(start, min);
                    }
                    break;
                case "insertion":
                    for (int i = 1; i < a.Length; i++) {
                        int value = a[i], keyId = ids[i], j = i - 1;
                        t.Comparisons++; t.Account(2); Push($"So sánh {a[j]} với {value}.", j, i);
                        if (a[j] <= value) { Push($"{value} đã đúng thứ tự.", i); continue; }
                        t.Account(1, 0, 1); t.Auxiliary = $"Số đang giữ: {value}"; Push($"Chọn {value} để chèn.", i);
                        while (j >= 0) {
                            a[j + 1] = a[j]; ids[j + 1] = ids[j]; a[j] = value; ids[j] = keyId;
                            t.Operations++; t.Account(1, 1); Push($"Dịch {a[j + 1]} sang phải.", j, j + 1); j--;
                            if (j < 0) break;
                            t.Comparisons++; t.Account(1); Push($"So sánh {a[j]} với {value}.", j, j + 1);
                            if (a[j] <= value) break;
                        }
                        a[j + 1] = value; ids[j + 1] = keyId; t.Operations++; t.Account(0, 1);
                        t.Auxiliary = ""; Push($"Chèn {value} vào vị trí {j + 1}.", j + 1);
                    }
                    break;
                case "merge":
                    void Merge(int lo, int hi) {
                        if (hi - lo < 2) return;
                        int mid = (lo + hi) / 2; Merge(lo, mid); Merge(mid, hi);
                        int l = lo, r = mid, k = 0;
                        var buffer = new int[hi - lo]; var bufferIds = new int[hi - lo];
                        while (l < mid || r < hi) {
                            if (l < mid && r < hi) { t.Comparisons++; t.Account(2); Push($"So sánh {a[l]} và {a[r]} để ghép.", l, r); }
                            int index = r >= hi || l < mid && a[l] <= a[r] ? l++ : r++;
                            buffer[k] = a[index]; bufferIds[k++] = ids[index]; t.Operations++; t.Account(1, 1, k);
                            t.Auxiliary = "Bộ đệm: " + string.Join(", ", buffer.Take(k)); Push($"Đưa {a[index]} vào bộ đệm.", index);
                        }
                        for (k = 0; k < buffer.Length; k++) { a[lo + k] = buffer[k]; ids[lo + k] = bufferIds[k]; }
                        t.Operations += buffer.Length; t.Account(buffer.Length, buffer.Length);
                        t.Auxiliary = ""; Push($"Chép đoạn đã ghép [{lo}…{hi - 1}] về mảng.");
                    }
                    Merge(0, a.Length); break;
                case "quick":
                    void Quick(int lo, int hi, int depth) {
                        if (lo >= hi) return;
                        int pivot = a[hi], p = lo; t.Account(1, 0, depth + 1);
                        t.Auxiliary = $"Chốt: {pivot}"; Push($"Chọn chốt cuối đoạn: {pivot}.", hi);
                        for (int j = lo; j < hi; j++) {
                            t.Comparisons++; t.Account(1); Push($"So sánh {a[j]} với chốt {pivot}.", j, hi);
                            if (a[j] <= pivot) { Swap(j, p, depth + 2); p++; }
                        }
                        Swap(p, hi, depth + 2); Quick(lo, p - 1, depth + 1); Quick(p + 1, hi, depth + 1);
                    }
                    Quick(0, a.Length - 1, 0); t.Auxiliary = ""; break;
            }
            t.Output = a.Select(v => v.ToString()).ToArray();
        }

        private static void SearchTrace(string id, int[] values, int target, Trace trace)
        {
            bool binary = id == "binary";
            if (binary && !IsAscending(values)) Array.Sort(values);
            trace.Context = binary ? $"Tìm {target} trong mảng đã xếp tăng." : $"Tìm {target}. Tìm lần xuất hiện đầu tiên.";
            trace.Add(trace.Context, values);
            int found = -1, low = 0, high = values.Length - 1;
            while (low <= high)
            {
                int index = binary ? (low + high) / 2 : low;
                int value = values[index];
                trace.Comparisons++;
                trace.Account(1);
                trace.Add($"So sánh {value} với {target} tại chỉ số {index}.", values, active: new[] { index });
                if (value == target)
                {
                    found = index;
                    if (!binary || index == low) break;
                }
                if (!binary || value < target) low = index + 1;
                else high = index - 1;
            }
            trace.Output = new[] { found.ToString() };
            trace.Add(found < 0 ? "Không tìm thấy." : $"Tìm thấy tại chỉ số {found}.", values,
                active: found < 0 ? null : new[] { found });
        }
    }
}

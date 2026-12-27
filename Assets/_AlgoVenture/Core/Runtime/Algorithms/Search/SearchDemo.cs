using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum SearchDemoStep { Ready, Sorted, Covered, Midpoint, Reveal, Confirm, Compare, Move, Found, Checked }

    public sealed class SearchDemoFrame
    {
        public SearchRound Round { get; }
        public SearchDemoStep Step { get; }
        public string Narration { get; }
        public int Operations { get; }
        public float Duration { get; }
        public int Guide { get; }
        public SearchBound? MovedBound { get; }

        private SearchDemoFrame(SearchRound round, SearchDemoStep step, string narration, int operations,
            float duration, int guide, SearchBound? movedBound)
        {
            Round = round.Snapshot();
            Step = step;
            Narration = narration;
            Operations = operations;
            Duration = duration;
            Guide = guide;
            MovedBound = movedBound;
        }

        public static IReadOnlyList<SearchDemoFrame> Create(SearchKind kind)
        {
            bool linear = kind == SearchKind.Linear;
            var round = linear ? new SearchRound(kind, new[] { 8, 6, 2, 3, 5 }, 3)
                : new SearchRound(kind, new[] { 2, 4, 6, 8, 10, 12, 14 }, 10);
            var frames = new List<SearchDemoFrame>();
            int operations = 0;
            void Add(SearchDemoStep step, string narration, float duration = 1.8f,
                int guide = -1, SearchBound? movedBound = null) =>
                frames.Add(new SearchDemoFrame(round, step, narration, operations, duration, guide, movedBound));

            if (linear)
            {
                Add(SearchDemoStep.Ready, "Xét từng thẻ từ trái sang phải.", 2, 0);
                for (int index = 0; index <= round.TargetIndex; index++)
                {
                    round.Tap(index);
                    operations = round.Comparisons + Math.Max(0, round.Cursor);
                    bool found = index == round.TargetIndex;
                    Add(SearchDemoStep.Reveal, found ? $"Đã gặp {round.Target}. Chọn thẻ này."
                        : $"{round.Values[index]} khác {round.Target}. Xét thẻ bên phải.", 2, found ? index : index + 1);
                }
                round.Tap(round.TargetIndex);
                Add(SearchDemoStep.Found, "Nếu số bị trùng, chọn lần gặp đầu tiên.", 2);
                Add(SearchDemoStep.Checked, "Xét lần lượt từng thẻ nên tốn O(n).");
                return frames;
            }

            Add(SearchDemoStep.Ready, "Tìm trong dãy tăng dần. Xét thẻ giữa.");
            Add(SearchDemoStep.Sorted, "Dãy tăng dần giúp ta loại một nửa.");
            Add(SearchDemoStep.Covered, "Left và Right là hai đầu vùng tìm.");
            while (!round.Finished)
            {
                int mid = (round.Low + round.High) / 2;
                int value = round.Values[mid];
                operations++;
                Add(SearchDemoStep.Midpoint, "Tìm thẻ nằm giữa Left và Right. Đó là vị trí Middle.", 2.8f, mid);
                round.Tap(mid);
                Add(SearchDemoStep.Reveal, $"Middle có giá trị {value}.", 1.6f, mid);
                operations++;
                if (round.Tap(mid) == SearchAction.Found)
                {
                    Add(SearchDemoStep.Found, "Giá trị tại Middle bằng số cần tìm nên có thể dừng.", 1.6f, mid);
                    Add(SearchDemoStep.Checked, "Chia đôi mỗi lượt nên tốn O(log n).", guide: mid);
                    break;
                }
                Add(SearchDemoStep.Confirm, $"So sánh {value} với số cần tìm.", 1.6f, mid);
                bool left = value < round.Target;
                var bound = left ? SearchBound.Left : SearchBound.Right;
                Add(SearchDemoStep.Compare, left ? $"{value} < {round.Target}. Bỏ thẻ giữa và nửa trái."
                    : $"{value} > {round.Target}. Bỏ thẻ giữa và nửa phải.", 2.3f, mid);
                int destination = left ? mid + 1 : mid - 1;
                round.Move(bound, destination);
                operations++;
                Add(SearchDemoStep.Move, left ? "Đặt Left sau Middle. Giữ nửa phải."
                    : "Đặt Right trước Middle. Giữ nửa trái.", 1.5f, destination, bound);
            }
            return frames;
        }
    }
}

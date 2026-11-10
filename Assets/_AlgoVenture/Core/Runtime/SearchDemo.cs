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
                Add(SearchDemoStep.Ready, "Linear Search bắt đầu từ phần tử đầu tiên.", 2, 0);
                for (int index = 0; index <= round.TargetIndex; index++)
                {
                    round.Tap(index);
                    operations = round.Comparisons + Math.Max(0, round.Cursor);
                    bool found = index == round.TargetIndex;
                    Add(SearchDemoStep.Reveal, found ? "Linear Search dừng lại khi tìm được phần tử cần tìm."
                        : "Xét từ trái sang phải và không bỏ qua phần tử nào.", 2, found ? index : index + 1);
                }
                round.Tap(round.TargetIndex);
                Add(SearchDemoStep.Found, "Nếu có nhiều giá trị trùng nhau trong dãy số, lấy vị trí đầu tiên.", 2);
                Add(SearchDemoStep.Checked, "Linear Search phải xét từng phần tử nên độ phức tạp là O(n).");
                return frames;
            }

            Add(SearchDemoStep.Ready, "Binary Search cần dãy được sắp xếp tăng dần.");
            Add(SearchDemoStep.Sorted, "Binary Search cần dãy được sắp xếp tăng dần.");
            Add(SearchDemoStep.Covered, "Left và Right giới hạn hai đầu của dãy số chứa số cần tìm.");
            while (!round.Finished)
            {
                int mid = (round.Low + round.High) / 2;
                int value = round.Values[mid];
                operations++;
                Add(SearchDemoStep.Midpoint, "Chọn vị trí trung tâm để bỏ đi một nửa bên trái hoặc bên phải.", 2.8f, mid);
                round.Tap(mid);
                Add(SearchDemoStep.Reveal, "Chọn vị trí trung tâm để bỏ đi một nửa bên trái hoặc bên phải.", 1.6f, mid);
                operations++;
                if (round.Tap(mid) == SearchAction.Found)
                {
                    Add(SearchDemoStep.Found, "Giá trị tại Middle bằng số cần tìm nên có thể dừng.", 1.6f, mid);
                    Add(SearchDemoStep.Checked, "Mỗi lượt loại khoảng một nửa dãy nên độ phức tạp là O(log n).", guide: mid);
                    break;
                }
                Add(SearchDemoStep.Confirm, "Chọn vị trí trung tâm để loại một nửa bên trái hoặc bên phải.", 1.6f, mid);
                bool left = value < round.Target;
                var bound = left ? SearchBound.Left : SearchBound.Right;
                Add(SearchDemoStep.Compare, left ? "Middle nhỏ hơn số cần tìm nên nửa trái không thể chứa kết quả."
                    : "Middle lớn hơn số cần tìm nên nửa phải không thể chứa kết quả.", 2.3f, mid);
                int destination = left ? mid + 1 : mid - 1;
                round.Move(bound, destination);
                operations++;
                Add(SearchDemoStep.Move, "Phần đã loại không cần xét lại, ta tiếp tục với khoảng còn lại.", 1.5f, destination, bound);
            }
            return frames;
        }
    }
}

using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public enum TraversalVisit { Ignored, Revealed, StartAtHead, Backward, Skipped, WrongAnswer, PastTarget, Confirmed }
    public enum TraversalPhase { Intro, Move, Reveal, Next, Null, Press, Compare, Found, SkipPreview }

    public sealed class LinkedTraversal
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public const string LessonId = "linked-traversal";
        public const string SearchLessonId = "linked-search";
        public const int SearchTarget = 6;
        private static readonly int[] Sequence = { 8, 3, 6, 1, 2, 5, 9 };
        private static readonly int[][] SearchSequences =
        {
            new[] { 8, 3, 6, 1, 2 },
            new[] { 8, 3, 5, 6, 1, 2 },
            new[] { 8, 3, 5, 9, 6, 1, 2 }
        };

        public int Stage { get; }
        public IReadOnlyList<int> Values { get; }
        public int Visited { get; private set; }
        public int Mistakes { get; private set; }
        public bool IsSearch { get; }
        public int Endpoint { get; }
        public bool AwaitingConfirmation => IsSearch && Visited == Endpoint + 1 && !Finished;
        public bool Finished => IsSearch ? _confirmed : Visited == Values.Count;
        private bool _confirmed;

        public LinkedTraversal(int stage, bool search = false)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            Stage = stage;
            IsSearch = search;
            var values = search ? SearchSequences[stage - 1] : Sequence[..(stage + 4)];
            Values = Array.AsReadOnly(values);
            Endpoint = search ? Array.IndexOf(values, SearchTarget) : values.Length - 1;
        }

        public TraversalVisit Visit(int index)
        {
            if (Finished || index < 0 || index >= Values.Count)
                return TraversalVisit.Ignored;
            if (IsSearch && index < Visited)
            {
                if (index == Endpoint)
                {
                    _confirmed = true;
                    _trace.Add("claim", index);
                    return TraversalVisit.Confirmed;
                }
                Mistakes++;
                return TraversalVisit.WrongAnswer;
            }
            if (index == Visited - 1) return TraversalVisit.Ignored;
            if (index == Visited && index <= Endpoint)
            {
                Visited++;
                _trace.Add("visit", index);
                return TraversalVisit.Revealed;
            }
            Mistakes++;
            if (Visited == 0) return TraversalVisit.StartAtHead;
            if (index < Visited) return TraversalVisit.Backward;
            return index == Visited ? TraversalVisit.PastTarget : TraversalVisit.Skipped;
        }

        public IReadOnlyList<(TraversalPhase Phase, int Cursor, int Revealed, int Operations, string Note)> Demo()
        {
            var frames = new List<(TraversalPhase, int, int, int, string)>
            {
                (TraversalPhase.Intro, -1, 0, 0, IsSearch
                    ? $"Tìm số {SearchTarget}. Bắt đầu từ HEAD và so sánh từng giá trị với số cần tìm."
                    : "HEAD dẫn tới nút đầu tiên. Đặt current ở đó, rồi đọc từng nút và đi theo next.")
            };
            int operations = 1;
            for (int i = 0; i <= Endpoint; i++)
            {
                int value = Values[i];
                frames.Add((TraversalPhase.Move, i, i, operations, i == 0
                    ? "Đặt current ở HEAD, nút đầu tiên của danh sách."
                    : $"Đi theo mũi tên tới chỉ số {i}. Chỉ số được đếm từ 0."));
                if (IsSearch)
                {
                    frames.Add((TraversalPhase.Press, i, i + 1, operations, $"So sánh giá trị {value} của nút này với số cần tìm {SearchTarget}."));
                    frames.Add((TraversalPhase.Compare, i, i + 1, ++operations, i == Endpoint
                        ? $"Đúng số {SearchTarget}. Chọn nút ở chỉ số {i} làm kết quả."
                        : $"{value} khác {SearchTarget}. Đi theo mũi tên để tìm tiếp."));
                    if (i == Endpoint)
                    {
                        frames.Add((TraversalPhase.Found, i, i + 1, operations,
                            $"Đã tìm thấy {SearchTarget} ở chỉ số {i}. Không cần mở các nút còn lại."));
                        return frames;
                    }
                }
                else frames.Add((TraversalPhase.Reveal, i, i + 1, ++operations,
                    $"Ghi nhận số {value} ở chỉ số {i}. Đã duyệt {i + 1}/{Values.Count} nút."));
                if (!IsSearch && i == 0)
                    frames.Add((TraversalPhase.SkipPreview, i, i + 1, operations,
                        $"Nếu nhảy từ nút {value} thẳng tới nút {Values[2]}, ta sẽ bỏ qua nút {Values[1]}. Hãy đi theo mũi tên next."));
                frames.Add((TraversalPhase.Next, i, i + 1, ++operations, i == Values.Count - 1
                    ? $"Nút cuối {value} trỏ tới NULL. Dừng duyệt tại đây."
                    : $"Theo mũi tên next của {value} để sang nút kế tiếp."));
            }
            frames.Add((TraversalPhase.Null, Endpoint, Values.Count, operations,
                $"Đã xem đủ {Values.Count} nút. Nút cuối trỏ tới NULL, nên dừng tại đây."));
            return frames;
        }
    }
}

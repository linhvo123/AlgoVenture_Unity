using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public enum TraversalVisit { Ignored, Revealed, StartAtHead, Backward, Skipped, WrongAnswer, PastTarget, Confirmed }
    public enum TraversalPhase { Intro, Move, Reveal, Next, Null, Press, Compare, Found, SkipPreview }

    public sealed class LinkedTraversal : ILessonBoard
    {
        private readonly GameplayTrace _trace = new();
        public GameplayAction[] CopyActions() => _trace.CopyActions();
        public const string LessonId = "linked-traversal";
        public const string SearchLessonId = "linked-search";
        private const int PresetSearchTarget = 6;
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
        public int? Target { get; }
        public bool IsSearch => Target.HasValue;
        public int Endpoint { get; }
        public bool AwaitingConfirmation => IsSearch && Visited == Endpoint + 1 && !Finished;
        public bool Finished => IsSearch ? _confirmed : Visited == Values.Count;
        private bool _confirmed;

        public object InputSnapshot() => new { stage = Stage, values = Values, target = Target };

        public static LinkedTraversal FromChallenge(int stage, bool search, LessonChallenge challenge) =>
            challenge == null ? new LinkedTraversal(stage, search) :
                new LinkedTraversal(stage, challenge.Input, search ? challenge.Target : null);

        public static bool Accepted(TraversalVisit visit) => visit is TraversalVisit.Revealed or TraversalVisit.Confirmed;

        public LinkedTraversal(int stage, bool search = false)
            : this(stage, PresetValues(stage, search), search ? PresetSearchTarget : null) { }

        public LinkedTraversal(int stage, IReadOnlyList<int> values, int? target)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            if (target.HasValue && !IsValidSearchInput(stage, values, target.Value))
                throw new ArgumentException("Invalid linked list search input.", nameof(values));
            Stage = stage;
            Target = target;
            var snapshot = values.ToArray();
            Values = Array.AsReadOnly(snapshot);
            Endpoint = target.HasValue ? Array.IndexOf(snapshot, target.Value) : snapshot.Length - 1;
        }

        private static int[] PresetValues(int stage, bool search)
        {
            if (stage is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            return search ? SearchSequences[stage - 1] : Sequence[..(stage + 4)];
        }

        public static bool IsValidSearchInput(int stage, IReadOnlyList<int> values, int target)
            => stage is >= 1 and <= 3 && values != null && values.Count == stage + 4 &&
                values.All(value => value is >= 1 and <= 99) && values.Distinct().Count() == values.Count &&
                values.Contains(target);

        public TraversalVisit Visit(int index) => Visit(index, out _);

        public TraversalVisit Visit(int index, out string action)
        {
            action = IsSearch && index < Visited ? "claim" : "visit";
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
                    ? $"Tìm số {Target}. Bắt đầu từ HEAD và so sánh từng giá trị với số cần tìm."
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
                    frames.Add((TraversalPhase.Press, i, i + 1, operations, $"So sánh giá trị {value} của nút này với số cần tìm {Target}."));
                    frames.Add((TraversalPhase.Compare, i, i + 1, ++operations, i == Endpoint
                        ? $"Đúng số {Target}. Chọn nút ở chỉ số {i} làm kết quả."
                        : $"{value} khác {Target}. Đi theo mũi tên để tìm tiếp."));
                    if (i == Endpoint)
                    {
                        frames.Add((TraversalPhase.Found, i, i + 1, operations,
                            $"Đã tìm thấy {Target} ở chỉ số {i}. Không cần mở các nút còn lại."));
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

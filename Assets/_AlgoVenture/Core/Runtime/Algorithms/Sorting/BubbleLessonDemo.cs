using System;
using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public sealed class BubbleLessonDemo
    {
        private static readonly IReadOnlyList<string> ArrayIntroduction = Array.AsReadOnly(new[]
        {
            "Mảng là một dãy các ô. Trong mảng này, mỗi ô chứa một số.",
            "Vị trí của mỗi ô gọi là chỉ số (index). Ô đầu tiên có chỉ số 0 và chứa số 8.",
            "Chỉ số tăng dần từ trái sang phải: 0, 1, 2, 3, 4. Ô có chỉ số 1 chứa số 3."
        });

        private readonly IReadOnlyList<BubbleStep> _frames =
            DemoComplexity.Append(BubbleSort.Demonstrate(SortLessonSetup.DemoInput("bubble")));

        public int Count => ArrayIntroduction.Count + _frames.Count;
        public bool IsIntroduction(int index) => index < ArrayIntroduction.Count;
        public BubbleStep Frame(int index) => _frames[Math.Max(0, index - ArrayIntroduction.Count)];
        public string Caption(int index) => index == Count - 1 ? DemoComplexity.Text("bubble")
            : IsIntroduction(index) ? ArrayIntroduction[index] : Narration(Frame(index));

        private static string Narration(BubbleStep frame)
        {
            switch (frame.Kind)
            {
                case BubbleStepKind.Introduction: return "Xếp dãy tăng dần từ trái sang phải. Đổi chỗ hai thẻ kề nhau nếu số bên trái lớn hơn.";
                case BubbleStepKind.Compare: return $"So sánh {frame.Left} với {frame.Right}. Số nhỏ hơn phải đứng bên trái.";
                case BubbleStepKind.Explain:
                    if (frame.Left > frame.Right) return $"Vì {frame.Left} lớn hơn {frame.Right}, ta đổi chỗ để {frame.Right} đứng bên trái.";
                    return frame.Left == frame.Right ? "Hai số bằng nhau. Giữ nguyên vị trí nhé." : "Cặp này đúng thứ tự rồi. Giữ nguyên nhé.";
                case BubbleStepKind.Swap: return $"{frame.Right} đứng trước {frame.Left}. Cặp này đã đúng thứ tự.";
                case BubbleStepKind.Keep: return "Cặp này đã đúng thứ tự. Giữ nguyên hai thẻ.";
                case BubbleStepKind.PassFinished: return "Hết một lượt! Chốt số lớn nhất vừa đi về cuối.";
                default: return frame.Early ? "Cả lượt không cần đổi chỗ. Dãy đã tăng dần." :
                    "Dãy đã tăng dần. Mỗi lượt chốt số lớn nhất còn lại ở cuối phần chưa xếp.";
            }
        }
    }
}

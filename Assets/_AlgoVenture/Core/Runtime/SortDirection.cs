using System;

namespace AlgoVenture.Core
{
    public static class SortDirection
    {
        public const string Ascending = "ascending", Descending = "descending";
        public static bool IsDescending(string order) => order == Descending;
        public static string Resolve(string policy, bool coin) => policy is Ascending or Descending
            ? policy : coin ? Ascending : Descending;
        public static int Compare(int left, int right, string order) => IsDescending(order)
            ? right.CompareTo(left) : left.CompareTo(right);
        public static string Instruction(string order, bool wrapped = false) =>
            (IsDescending(order) ? "Xếp số từ lớn đến nhỏ." : "Xếp số từ nhỏ đến lớn.") +
            (wrapped ? " Đọc từng hàng từ trái sang phải." : " Đọc từ trái sang phải.");
    }
}

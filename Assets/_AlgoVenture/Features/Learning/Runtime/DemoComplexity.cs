using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Features.Learning
{
    internal static class DemoComplexity
    {
        // The extra step reuses the result snapshot without adding an algorithm operation.
        internal static T[] Append<T>(IReadOnlyList<T> frames) => frames.Append(frames[frames.Count - 1]).ToArray();

        internal static string Text(string lesson) => lesson switch
        {
            "bubble" => "Độ phức tạp: Tệ nhất O(n²) vì mỗi lượt so nhiều cặp kề nhau. Dãy đã xếp chỉ cần một lượt, O(n).",
            "selection" => "Độ phức tạp: O(n²) vì mỗi lượt phải quét hết phần chưa xếp để tìm số nhỏ nhất, kể cả khi dãy đã xếp.",
            "insertion" => "Độ phức tạp: Tệ nhất O(n²) vì mỗi số có thể phải dịch qua nhiều số. Dãy đã xếp chỉ cần so từng cặp kề, O(n).",
            "merge" => "Độ phức tạp: O(n log n). Có khoảng log n tầng chia đôi và mỗi tầng ghép tổng cộng n phần tử.",
            "quick" => "Độ phức tạp: Trung bình O(n log n). Nếu chốt liên tục tạo nhóm lệch, có thể mất O(n²).",
            "linear" => "Độ phức tạp: Tệ nhất O(n). Nếu số cần tìm ở cuối hoặc không có, ta phải xét cả n ô.",
            "binary" => "Độ phức tạp: Tệ nhất O(log n). Trong dãy đã xếp, mỗi lần so sánh loại khoảng một nửa số ô còn lại.",
            "matrix" => "Độ phức tạp: O(hàng × cột). Duyệt từng hàng sẽ ghé mỗi ô đúng một lần.",
            "matrix-transpose" => "Độ phức tạp: O(hàng × cột). Ta chuyển mỗi ô A[i][j] sang vị trí [j][i] đúng một lần.",
            "matrix-spiral" => "Độ phức tạp: O(hàng × cột). Đi từng vòng xoắn vẫn ghé mỗi ô đúng một lần.",
            "matrix-bfs" => "Độ phức tạp: Tệ nhất O(hàng × cột). BFS có thể ghé mọi ô và chỉ kiểm tra tối đa bốn ô kề mỗi lần.",
            "matrix-dfs" => "Độ phức tạp: Tệ nhất O(hàng × cột). DFS có thể ghé mọi ô và chỉ kiểm tra tối đa bốn ô kề mỗi lần.",
            "linked-list" => "Độ phức tạp: Tìm vị trí từ HEAD tốn O(n). Khi đã biết nút đứng trước, chèn hoặc xóa bằng vài lần đổi liên kết, O(1).",
            "linked-traversal" => "Độ phức tạp: O(n). Từ HEAD, ta đi theo next và ghé từng nút một lần cho tới NULL.",
            "linked-search" => "Độ phức tạp: Tệ nhất O(n). Ta đi từ HEAD và có thể phải kiểm tra từng nút trước khi tìm thấy số cần tìm.",
            "linked-insertion" => "Độ phức tạp: Chèn tốn O(1) khi đã biết nút đứng trước. Nếu phải tìm nút đó từ HEAD thì tốn thêm O(n).",
            "linked-deletion" => "Độ phức tạp: Xóa tốn O(1) khi đã biết nút đứng trước. Duyệt từ HEAD để tìm nút đứng trước có thể tốn O(n).",
            "linked-reversal" => "Độ phức tạp: O(n). Ta ghé từng nút và đảo liên kết next của nó một lần, dùng số con trỏ phụ cố định.",
            "stack-push" => "Độ phức tạp: O(1) cho một lần PUSH. Đặt thẻ ngay tại Top và cập nhật Top.",
            "stack-pop" => "Độ phức tạp: O(1) cho một lần POP. Lấy thẻ trên cùng và cập nhật Top.",
            "stack-peek" => "Độ phức tạp: O(1) cho một lần PEEK. Đọc thẻ ngay tại Top và giữ nguyên ngăn xếp.",
            "stack-mixed" => "Độ phức tạp của Stack: O(1) mỗi thao tác ở Top khi mảng đã có sẵn chỗ. Thực hiện n thao tác tốn O(n).",
            "queue-enqueue" => "Độ phức tạp: O(1) cho một lần ENQUEUE. Thêm thẻ ở cuối hàng và cập nhật Rear.",
            "queue-dequeue" => "Độ phức tạp: O(1) cho một lần DEQUEUE. Lấy thẻ ở đầu hàng và cập nhật Front.",
            "queue-peek" => "Độ phức tạp: O(1) cho một lần PEEK. Đọc thẻ ngay tại Front và giữ nguyên hàng đợi.",
            "queue-mixed" => "Độ phức tạp của Queue: O(1) mỗi thao tác với mảng vòng và hai chỉ số Front, Rear. Thực hiện n thao tác tốn O(n).",
            "tree-basics" => "Độ phức tạp: Dựng BST bằng n lần chèn tốn tối đa O(n × h), với h là chiều cao cây. Mỗi lần chèn đi theo một nhánh.",
            "tree-dfs" => "Độ phức tạp: O(n). Duyệt theo chiều sâu ghé mỗi nút đúng một lần, với n là số nút.",
            "tree-bfs" => "Độ phức tạp: O(n). Mỗi nút được đưa vào hàng đợi rồi lấy ra đúng một lần.",
            "bst-search" => "Độ phức tạp: O(h). Mỗi lần so sánh đi xuống một nhánh. Cây cân bằng cho O(log n), cây lệch có thể mất O(n).",
            "bst-insert" => "Độ phức tạp: O(h). Ta đi từ gốc tới một nhánh trống. Cây cân bằng cho O(log n), cây lệch có thể mất O(n).",
            "bst-delete" => "Độ phức tạp: O(h). Tìm nút cần xóa và tìm nút thay thế đều đi theo các nhánh của cây.",
            "graph-basics" => "Độ phức tạp: Kiểm tra các đỉnh có nối được với nhau tốn O(V + E) khi duyệt theo danh sách kề. V là số đỉnh, E là số cạnh.",
            "bfs" => "Độ phức tạp: O(V + E) với danh sách kề. Mỗi đỉnh vào hàng đợi một lần và các cạnh kề được xét khi lấy đỉnh ra.",
            "dfs" => "Độ phức tạp: O(V + E) với danh sách kề. Mỗi đỉnh được đánh dấu một lần và các cạnh kề được xét khi mở rộng đỉnh.",
            "dijkstra" => "Độ phức tạp: O(V²) khi quét các đỉnh chưa chốt để tìm khoảng cách nhỏ nhất ở mỗi lượt. V là số đỉnh.",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson), lesson, "Missing demo complexity."),
        };
    }
}

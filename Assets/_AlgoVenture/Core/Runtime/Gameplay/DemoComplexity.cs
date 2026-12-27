using System;
using System.Collections.Generic;
using System.Linq;

namespace AlgoVenture.Core
{
    public static class DemoComplexity
    {
        // Bước bổ sung dùng lại ảnh chụp trạng thái kết quả và không tính thêm thao tác thuật toán.
        public static T[] Append<T>(IReadOnlyList<T> frames) => frames.Append(frames[frames.Count - 1]).ToArray();

        public static string Text(string lesson) => lesson switch
        {
            "bubble" => "So sánh từng cặp thẻ kề nhau mất O(n²) ở trường hợp xấu nhất. Dãy đã xếp chỉ cần một lượt, O(n).",
            "selection" => "Mỗi lượt đều phải tìm số nhỏ nhất trong phần chưa xếp. Ngay cả dãy đã xếp cũng mất O(n²).",
            "insertion" => "Nếu mỗi lần chèn đều phải dịch cả phần đã xếp, thời gian là O(n²). Dãy đã có thứ tự chỉ cần O(n) thời gian.",
            "merge" => "Có khoảng log n tầng chia đôi. Mỗi tầng ghép tối đa n phần tử nên thời gian là O(n log n).",
            "quick" => "Thời gian trung bình là O(n log n). Nếu một nhóm liên tục chứa gần hết các thẻ, thời gian có thể lên đến O(n²).",
            "linear" => "Nếu chỉ thẻ cuối cùng khớp hoặc không có thẻ nào khớp, ta phải xét cả n thẻ. Việc này mất O(n) thời gian.",
            "binary" => "Mỗi lần so sánh loại gần nửa dãy còn lại. Với dãy đã xếp, tệ nhất ta mất O(log n).",
            "matrix" => "Mỗi ô được thăm đúng một lần. Thời gian duyệt là O(hàng × cột).",
            "matrix-transpose" => "Mỗi ô A[i][j] được chuyển sang vị trí [j][i] đúng một lần. Phép chuyển vị mất O(hàng × cột) thời gian.",
            "matrix-spiral" => "Mỗi vòng đi qua các ô ở biên rồi thu hẹp vào trong. Mỗi ô chỉ được thăm một lần nên thời gian là O(hàng × cột).",
            "matrix-bfs" => "Mỗi ô vào hàng đợi tối đa một lần. Xét V ô và E cạnh nối giữa các ô mất O(V + E) thời gian.",
            "matrix-dfs" => "Khi quay lui, ta tiếp tục từ ô kề chưa xét. Ghi nhớ vị trí này giúp duyệt V ô và E cạnh trong O(V + E) thời gian.",
            "linked-list" => "Tìm từ HEAD mất O(n). Nếu biết nút đứng trước, ta chỉ cần đổi liên kết để chèn hoặc xóa trong O(1).",
            "linked-traversal" => "Từ HEAD, ta theo liên kết next cho đến khi gặp NULL. Mỗi nút được thăm một lần nên thời gian là O(n).",
            "linked-search" => "Nếu chưa tìm thấy giá trị nào khớp, ta phải đi tới cuối danh sách. Kiểm tra cả n nút mất O(n) thời gian.",
            "linked-insertion" => "Khi đã biết nút đứng trước, chèn một nút chỉ mất O(1) thời gian. Tìm nút đứng trước từ HEAD có thể mất O(n).",
            "linked-deletion" => "Khi đã biết nút đứng trước, xóa một nút chỉ mất O(1) thời gian. Tìm nút đứng trước từ HEAD có thể mất O(n).",
            "linked-reversal" => "Ta đảo liên kết next của mỗi nút đúng một lần. Việc này mất O(n) thời gian và chỉ cần một số con trỏ cố định.",
            "stack-push" => "Thẻ mới được đặt ngay trên đỉnh ngăn xếp. Mỗi lần thêm mất O(1) thời gian.",
            "stack-pop" => "Ta lấy ngay thẻ trên cùng và cập nhật đỉnh ngăn xếp. Mỗi lần lấy mất O(1) thời gian.",
            "stack-peek" => "Ta đọc ngay giá trị trên thẻ ở đỉnh. Mỗi lần xem mất O(1) thời gian và giữ nguyên ngăn xếp.",
            "stack-mixed" => "Khi mảng còn chỗ, mỗi thao tác ở đỉnh ngăn xếp mất O(1) thời gian. Với n thao tác, tổng thời gian là O(n).",
            "queue-enqueue" => "Ta thêm thẻ ngay ở cuối hàng và cập nhật vị trí cuối. Mỗi lần thêm mất O(1) thời gian.",
            "queue-dequeue" => "Ta lấy thẻ đầu hàng và cập nhật vị trí đầu. Mỗi lần lấy mất O(1) thời gian.",
            "queue-peek" => "Ta đọc ngay giá trị trên thẻ đầu hàng. Mỗi lần xem mất O(1) thời gian và giữ nguyên hàng đợi.",
            "queue-mixed" => "Mảng vòng lưu vị trí đầu và cuối hàng nên mỗi thao tác mất O(1) thời gian. Với n thao tác, tổng thời gian là O(n).",
            "tree-basics" => "Mỗi lần chèn đi theo một nhánh của cây. Với chiều cao h, chèn n nút để dựng cây mất tối đa O(n × h) thời gian.",
            "tree-dfs" => "Mỗi nút được ghi vào kết quả đúng một lần. Với n nút, thời gian duyệt là O(n).",
            "tree-bfs" => "Mỗi nút vào hàng đợi một lần và ra một lần. Với n nút, thời gian duyệt là O(n).",
            "bst-search" => "Tìm trên cây cao h mất O(h). Cây cân bằng mất O(log n), cây lệch có thể mất O(n).",
            "bst-insert" => "Tìm chỗ chèn trên cây cao h mất O(h). Cây cân bằng mất O(log n), cây lệch có thể mất O(n).",
            "bst-delete" => "Tìm nút cần xóa và tìm nút thay thế đều đi theo nhánh cây. Với chiều cao h, thao tác xóa mất O(h) thời gian.",
            "graph-basics" => "Với danh sách kề, ta có thể kiểm tra tính liên thông bằng cách duyệt V đỉnh và E cạnh trong O(V + E) thời gian.",
            "bfs" => "Với danh sách kề, mỗi đỉnh vào hàng đợi một lần. Xét V đỉnh và E cạnh mất O(V + E) thời gian.",
            "dfs" => "Với danh sách kề, ta thăm V đỉnh và xét mỗi cạnh tối đa hai lần. Với E cạnh, thời gian là O(V + E).",
            "dijkstra" => "Mỗi lượt quét các đỉnh chưa chốt để tìm chi phí nhỏ nhất. Với V đỉnh, các lượt quét mất O(V²).",
            _ => throw new ArgumentOutOfRangeException(nameof(lesson), lesson, "Missing demo complexity."),
        };
    }
}

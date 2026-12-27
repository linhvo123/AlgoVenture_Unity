using System.Collections.Generic;

namespace AlgoVenture.Core
{
    public static partial class SandboxChallenge
    {
        public static IReadOnlyList<SandboxChallengeQuestion> ComplexityBank(SandboxAlgorithm algorithm)
        {
            var (worstPrompt, growthPrompt) = algorithm.Group switch
            {
                "matrix" => (
                    "Cận thời gian chặt nhất trong trường hợp xấu nhất của {0} trên ma trận m hàng, n cột là gì?",
                    "Nếu cả số hàng và số cột đều tăng gấp đôi, lượng công việc trong trường hợp xấu nhất tăng xấp xỉ bao nhiêu lần?"),
                "graph" => (
                    "Cận thời gian chặt nhất trong trường hợp xấu nhất của {0} với danh sách kề, V đỉnh và E cạnh là gì? Dijkstra chọn đỉnh bằng cách quét tuyến tính.",
                    "Nếu cả số đỉnh lẫn số cạnh đều tăng gấp đôi, lượng công việc trong trường hợp xấu nhất tăng xấp xỉ bao nhiêu lần, khi đã có danh sách kề?"),
                "stack" or "queue" when algorithm.Complexity == "O(1)" => (
                    "Cận thời gian chặt nhất cho một thao tác {0} trên cấu trúc liên kết có sẵn con trỏ đầu và cuối là gì?",
                    "Nếu số phần tử đang lưu tăng gấp đôi, chi phí của một thao tác trên cấu trúc liên kết có sẵn con trỏ đầu và cuối đổi thế nào?"),
                "stack" or "queue" => (
                    "Cận thời gian chặt nhất để chạy toàn bộ n lệnh của {0}, nếu mỗi lệnh có chi phí hằng số, là gì?",
                    "Nếu chạy gấp đôi số lệnh và mỗi lệnh có chi phí hằng số, tổng lượng công việc đổi thế nào?"),
                _ => (
                    "Với n phần tử, cận thời gian chặt nhất trong trường hợp xấu nhất của {0} là gì?",
                    "Khi kích thước đầu vào lớn và tăng gấp đôi, số bước trong trường hợp xấu nhất tăng gần theo hệ số nào?")
            };
            var worstOptions = algorithm.Group switch
            {
                "matrix" => new[] { "O(m + n)", "O(log(m × n))", "O(1)" },
                "graph" => new[] { "O(V + E)", "O(V²)", "O(V)", "O(E log V)" },
                _ => new[] { "O(1)", "O(n)", "O(n²)", "O(log n)", "O(n log n)" }
            };
            string growth = algorithm.Complexity switch
            {
                "O(n²)" or "O(m × n)" or "O(V²)" => "Gấp khoảng 4 lần",
                "O(1)" => "Giữ nguyên",
                "O(log n)" => "Chỉ tăng thêm một lượng hằng số",
                _ => "Gấp khoảng 2 lần"
            };
            return System.Array.AsReadOnly(new[]
            {
                new SandboxChallengeQuestion("worst", string.Format(worstPrompt, algorithm.Name), algorithm.Complexity, worstOptions),
                ComplexityScenario(algorithm),
                new SandboxChallengeQuestion("growth", growthPrompt, growth,
                    new[] { "Giữ nguyên", "Chỉ tăng thêm một lượng hằng số", "Gấp khoảng 2 lần", "Gấp khoảng 4 lần" }),
                new SandboxChallengeQuestion("batch-time",
                    "Mỗi lần chạy thuật toán mất T bước. Nếu chạy k lần tuần tự và mỗi lần đều xử lý từ đầu, cận thời gian chặt nhất là gì?",
                    "O(k × T)", new[] { "O(k + T)", "O(T)", "O(Tᵏ)" }),
                new SandboxChallengeQuestion("batch-space",
                    "Mỗi lần chạy cần S ô nhớ phụ. Chạy k lần tuần tự và giải phóng bộ nhớ sau mỗi lần. Cận chặt cho bộ nhớ phụ đạt đỉnh là gì?",
                    "O(S)", new[] { "O(k × S)", "O(k + S)", "O(S²)" }),
                new SandboxChallengeQuestion("preprocess",
                    "Thời gian chuẩn bị n phần tử tăng theo n log n. Sau đó một lượt thuật toán tăng tuyến tính theo n. Cận thời gian chặt nhất cho cả hai công đoạn là gì?",
                    "O(n log n)", new[] { "O(n)", "O(n²)", "O(n² log n)" }),
                new SandboxChallengeQuestion("amortized",
                    "Trong n thao tác, đúng một thao tác tốn n bước. Mỗi thao tác còn lại tốn một bước. Cận chặt của chi phí khấu hao cho một thao tác là gì?",
                    "O(1)", new[] { "O(log n)", "O(n)", "O(n²)" }),
                new SandboxChallengeQuestion("nested-halving",
                    "Có n lượt xử lý. Trong mỗi lượt, vùng làm việc bắt đầu ở kích thước n và giảm một nửa mỗi bước cho đến khi còn một phần tử. Cận chặt cho tổng số bước giảm là gì?",
                    "O(n log n)", new[] { "O(log n)", "O(n)", "O(n²)" }),
                new SandboxChallengeQuestion("compare-growth",
                    "Thời gian của hai cách cài đặt lần lượt tăng theo n² và n log n. Khi n tiến đến vô hạn, tỉ số thời gian của cách thứ nhất so với cách thứ hai thay đổi thế nào?",
                    "Tăng không giới hạn", new[] { "Tiến về 0", "Tiến về 1", "Hai cận chưa đủ để xác định chiều thay đổi về lâu dài" }),
                new SandboxChallengeQuestion("geometric",
                    "Thuật toán xử lý n phần tử ở lượt đầu. Mỗi lượt sau xử lý một nửa số phần tử của lượt trước cho đến khi còn một phần tử. Cận chặt của tổng số phần tử được xử lý là gì?",
                    "O(n)", new[] { "O(log n)", "O(n log n)", "O(n²)" })
            });
        }

        private static SandboxChallengeQuestion ComplexityScenario(SandboxAlgorithm algorithm)
        {
            SandboxChallengeQuestion C(string prompt, string answer, params string[] alternatives) =>
                new SandboxChallengeQuestion("scenario", prompt, answer, alternatives);
            SandboxChallengeQuestion N(string prompt, string answer) =>
                C(prompt, answer, "O(1)", "O(log n)", "O(n)", "O(n²)", "O(n log n)");

            return algorithm.Id switch
            {
                "bubble" => C("Nếu Bubble Sort dừng khi một lượt quét không có hoán đổi, trường hợp tốt nhất trên n phần tử có thời gian nào?",
                    "O(n)", "O(1)", "O(log n)", "O(n²)"),
                "selection" => C("Selection Sort quét toàn bộ phần chưa sắp ở mỗi lượt. Với n phần tử đã tăng dần, chính xác có bao nhiêu phép so sánh giá trị?",
                    "n(n − 1)/2", "n − 1", "n(n + 1)/2", "0"),
                "insertion" => N("Nếu n phần tử đã xếp tăng và mỗi lượt so sánh với phần tử liền trước rồi quyết định có dịch hay không, thời gian của Insertion Sort là bao nhiêu?", "O(n)"),
                "merge" => N("Merge Sort trên mảng n phần tử tái sử dụng một bộ đệm khi ghép. Cận chặt của bộ nhớ phụ, tính cả ngăn xếp đệ quy, là gì?", "O(n)"),
                "quick" => N("Quick Sort chọn chốt cuối. Nếu mỗi chốt liên tục chia đoạn thành hai nửa gần bằng nhau, cận thời gian chặt nhất là gì?", "O(n log n)"),
                "linear" => N("Linear Search trả về lần khớp đầu tiên. Giá trị cần tìm nằm ở đầu mảng n phần tử. Thời gian là bao nhiêu?", "O(1)"),
                "binary" => C("Khi Binary Search tiếp tục tìm lần khớp đầu tiên, mỗi phép so sánh thu hẹp đoạn còn lại xuống xấp xỉ bao nhiêu?",
                    "Một nửa đoạn hiện tại", "Bớt đúng một phần tử", "Còn một phần tử", "Giữ nguyên đoạn nếu gặp giá trị cần tìm"),
                "matrix-transpose" => C("Chuyển vị ma trận m × n không vuông bằng cách tạo ma trận kết quả riêng. Cận chặt của bộ nhớ dành cho kết quả là gì?",
                    "O(m × n)", "O(m + n)", "O(1)", "O(log(m × n))"),
                "matrix" or "matrix-spiral" => C("Khi duyệt hết ma trận m × n, chỉ giữ các chỉ số và biên hiện tại. Bộ nhớ phụ là bao nhiêu nếu bỏ qua dãy kết quả?",
                    "O(1)", "O(m + n)", "O(m × n)", "O(log(m × n))"),
                "matrix-bfs" or "matrix-dfs" => C("Duyệt lưới m × n giữ một ô đánh dấu đã thăm và một ô truy vết cha cho mỗi tọa độ. Cận chặt của bộ nhớ phụ là gì?",
                    "O(m × n)", "O(m + n)", "O(1)", "O(log(m × n))"),
                "linked-traversal" => N("Duyệt danh sách liên kết đơn bằng một con trỏ, xử lý từng nút ngay khi gặp. Bộ nhớ phụ ngoài danh sách là bao nhiêu?", "O(1)"),
                "linked-reversal" => N("Đảo danh sách liên kết đơn tại chỗ bằng ba con trỏ, dùng vòng lặp. Bộ nhớ phụ là bao nhiêu?", "O(1)"),
                "linked-search" => N("Tìm lần xuất hiện đầu tiên trong danh sách liên kết đơn. Nếu HEAD đã khớp thì thời gian là bao nhiêu?", "O(1)"),
                "linked-insertion" => N("Đã có con trỏ đến nút đứng ngay trước vị trí cần chèn trong danh sách liên kết đơn. Riêng thao tác chèn mất thời gian nào?", "O(1)"),
                "linked-deletion" => N("Xóa lần xuất hiện đầu tiên trong danh sách liên kết đơn. Nếu HEAD là nút cần xóa thì thời gian là bao nhiêu?", "O(1)"),
                "stack-push" or "stack-pop" or "stack-peek" => N("Thực hiện n thao tác liên tiếp trên Stack liên kết có con trỏ đỉnh. Tổng thời gian là bao nhiêu?", "O(n)"),
                "queue-enqueue" or "queue-dequeue" or "queue-peek" => N("Thực hiện n thao tác liên tiếp trên Queue liên kết có sẵn con trỏ đầu và cuối. Tổng thời gian là bao nhiêu?", "O(n)"),
                "stack" or "queue" => N("Bắt đầu rỗng và chạy n lệnh. Nếu chưa xóa phần tử nào trong khi n/2 lệnh đầu đều thêm, bộ nhớ đạt đỉnh là bao nhiêu?", "O(n)"),
                "tree-dfs" => N("Duyệt preorder đệ quy trên cây nhị phân cân bằng có n nút. Độ sâu lớn nhất của ngăn xếp lời gọi là bao nhiêu?", "O(log n)"),
                "tree-bfs" => N("Duyệt BFS trên cây nhị phân hoàn hảo có n nút. Số nút tối đa trong hàng đợi tăng theo cận nào?", "O(n)"),
                "bst-search" or "bst-insert" or "bst-delete" => N("Nếu BST có n nút và cân bằng trước thao tác, thời gian đi dọc nhánh để tìm nút hoặc vị trí cần thao tác có cận nào?", "O(log n)"),
                "bfs" or "dfs" => C("Nếu thay danh sách kề bằng ma trận kề, duyệt đủ V đỉnh và quét cả hàng ở mỗi đỉnh, cận thời gian chặt nhất là gì?",
                    "O(V²)", "O(V)", "O(V log V)", "O(log V)"),
                "dijkstra" => C("Với danh sách kề và heap nhị phân hỗ trợ decrease-key, cận thời gian chuẩn của Dijkstra khi xử lý toàn bộ đồ thị là gì?",
                    "O((V + E) log V)", "O(V + E)", "O(V log V + E)", "O(E)"),
                _ => throw new System.ArgumentException($"Unsupported Sandbox algorithm: {algorithm.Id}.")
            };
        }
    }
}

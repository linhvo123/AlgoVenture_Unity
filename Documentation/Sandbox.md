# Sandbox trong Unity

Từ **Chơi ngay → Bản đồ → Sandbox**, chọn **Thiết lập Sandbox** để đổi chế độ, thuật toán hoặc dữ liệu. **Áp dụng** chạy kiểm tra dữ liệu cho cả hai thuật toán nếu đang so sánh. Đóng cửa sổ thiết lập giữ nguyên dữ liệu và bước đang xem. Chọn **Về bản đồ** trong cửa sổ thiết lập để thoát trực tiếp khỏi Sandbox.

**Thử thách** chọn ngẫu nhiên 10 câu trắc nghiệm cho thuật toán đang chọn, gồm 5 câu dự đoán kết quả hoặc lần vết bước chạy và 5 câu độ phức tạp. Mỗi câu có bốn lựa chọn. Đề lần vết cho sẵn dữ liệu, có thể hỏi kết quả cuối, cặp giá trị đang được so sánh, trạng thái ở một bước hoặc thao tác được thực hiện. **Kiểm tra** chấm lựa chọn và hiển thị đáp án đúng. Trong **Kết quả**, **Xem lại** mở lượt vừa làm và **Bộ câu mới** lấy câu khác từ ngân hàng. Các câu được trộn theo từng chủ đề và chỉ lặp sau khi đã dùng hết câu của chủ đề đó.

| Nhóm | Ví dụ |
| --- | --- |
| Sắp xếp mảng | `8, 3, 6, 2, 5` (2–8 số nguyên từ -99 đến 99) |
| Tìm kiếm trên mảng | Nhập mảng `2, 3, 5, 6, 8` và giá trị cần tìm `5` ở hai ô riêng. Kết quả là chỉ số đầu tiên tính từ 0 hoặc `-1` nếu không tìm thấy. |
| Ma trận số | Chọn **Ma trận**, rồi nhập `8, 3, 6; 2, 5, 9` cho duyệt theo hàng, chuyển vị hoặc duyệt xoắn ốc. |
| Ma trận lưới BFS/DFS | Chọn **Ma trận**, rồi nhập `..#.; .#..; ....; ....` (`.` đi được, `#` là ô chắn). |
| Danh sách | Nhập dãy ban đầu. Bài tìm hoặc xóa có ô giá trị riêng. Bài chèn có ô giá trị mới và vị trí tính từ 0. |
| Stack | Nhập `10, 20, 30` cho bài Push, Pop hoặc Peek. Chọn **Stack (chuỗi lệnh)** để nhập `PUSH 10, PUSH 20, PEEK, POP`. |
| Queue | Nhập `10, 20, 30` cho bài Enqueue, Dequeue hoặc Peek. Chọn **Queue (chuỗi lệnh)** để nhập `ENQUEUE 10, ENQUEUE 20, FRONT, DEQUEUE`. |
| Cây/BST | Nhập các giá trị khác nhau theo tầng khi duyệt cây, hoặc theo thứ tự chèn khi thao tác trên BST. Ô giá trị cần tìm, thêm hoặc xóa xuất hiện theo bài BST. |
| Đồ thị | Nhập danh sách cạnh và đỉnh bắt đầu ở các ô riêng. Dijkstra có thêm ô đỉnh đích. Dùng `A-B:4` cho cạnh vô hướng hoặc `A>B:4` cho cạnh có hướng. Khai báo các đỉnh cô lập trong ô đỉnh bổ sung. |

Ma trận nhận từ 1 đến 4 hàng và từ 1 đến 4 cột, với số cột bằng nhau ở mọi hàng. Ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng. BFS và DFS trên lưới bắt đầu ở góc trên trái và tìm đích ở góc dưới phải. Hai ô này phải đi được.

Chế độ **So sánh** cho chọn hai thuật toán sắp xếp khác nhau hoặc một trong các cặp: tìm kiếm tuyến tính và nhị phân, duyệt ma trận theo hàng và xoắn ốc, BFS và DFS trên lưới, BFS và DFS trên cây, hoặc BFS và DFS trên đồ thị. Cặp tìm kiếm dùng chung một mảng đã sắp tăng và cùng một giá trị cần tìm. Khi thử nghiệm riêng, tìm kiếm tuyến tính giữ nguyên thứ tự nhập, còn tìm kiếm nhị phân dùng thứ tự đã sắp tăng.

Duyệt ma trận số tính một lượt đọc cho mỗi ô. Chuyển vị tính một lượt đọc và một lượt ghi, với ma trận kết quả được tính vào bộ nhớ phụ. Trên lưới, bộ đếm tính lượt đọc ô đang duyệt và các ô kề đi được, cùng lượt ghi đánh dấu. Bộ nhớ phụ gồm trạng thái duyệt, ô cha và Queue hoặc Stack.

Thanh thời gian dùng các snapshot của mô phỏng. Khi quay lại một bước, mảng, sơ đồ và bộ đếm đều trở về đúng trạng thái của bước đó. Hai bên so sánh dùng cùng đầu vào và cùng thanh thời gian; bên kết thúc trước giữ trạng thái cuối. Bộ đếm đo số phép so sánh, đọc/ghi dữ liệu và số ô phụ đạt đỉnh theo mô hình chi phí trên web; không bao gồm bộ nhớ dành cho hiển thị hoặc bản sao snapshot.

UI dùng lại font Nunito, nút, tile, icon và âm thanh của Bubble, cùng icon chủ đề từ hồ sơ người chơi. `button-secondary.png` được raster hóa từ `public/assets/sandbox-ui/button-secondary.svg` trong dự án web để dùng làm sprite 9-slice. Các sơ đồ và thanh số được dựng bằng uGUI.

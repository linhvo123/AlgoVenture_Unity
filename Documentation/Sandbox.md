# Sandbox trong Unity

Từ **Chơi ngay → Bản đồ → Sandbox**, chọn **Thiết lập Sandbox** để đổi chế độ, thuật toán hoặc dữ liệu. **Áp dụng** chạy kiểm tra dữ liệu cho cả hai thuật toán nếu đang so sánh. Đóng cửa sổ thiết lập giữ nguyên dữ liệu và bước đang xem. Thử thách dùng dữ liệu đã áp dụng và có hai câu: dự đoán kết quả và độ phức tạp thời gian xấu nhất. Sandbox không ghi điểm, mở khóa bài hay gửi nhật ký làm bài.

| Nhóm | Ví dụ |
| --- | --- |
| Mảng | `8, 3, 6, 2, 5` (2–8 số nguyên từ -99 đến 99) |
| Mảng · Matrix | `8, 3, 6; 2, 5, 9` cho duyệt theo hàng, chuyển vị và duyệt xoắn ốc |
| Mảng · Matrix BFS/DFS | `..#.; .#..; ....; ....` (`.` đi được, `#` là ô chắn) |
| Danh sách | `8, 3, 6; target=3; value=5; index=1` (chỉ số bắt đầu từ 0) |
| Stack | Nhập `10, 20, 30` cho bài Push, Pop hoặc Peek. Chọn **Stack (chuỗi lệnh)** để nhập `PUSH 10, PUSH 20, PEEK, POP`. |
| Queue | Nhập `10, 20, 30` cho bài Enqueue, Dequeue hoặc Peek. Chọn **Queue (chuỗi lệnh)** để nhập `ENQUEUE 10, ENQUEUE 20, FRONT, DEQUEUE`. |
| Cây/BST | `40, 20, 60; target=20; value=25` (các giá trị khác nhau) |
| Đồ thị | `A-B:4, A-C:2, C-B:1; start=A; end=B` (`>` hoặc `->` cho cạnh có hướng; `nodes=A,B,C` để khai báo đỉnh cô lập) |

Matrix nhận từ 1 đến 4 hàng và từ 1 đến 4 cột, với số cột bằng nhau ở mọi hàng. Ngăn hàng bằng dấu chấm phẩy hoặc xuống dòng. BFS và DFS bắt đầu ở góc trên trái và tìm đích ở góc dưới phải. Hai ô này phải đi được. Ở chế độ So sánh, ghép các bài dùng cùng kiểu dữ liệu đầu vào.

Duyệt ma trận số tính một lượt đọc cho mỗi ô. Chuyển vị tính một lượt đọc và một lượt ghi, với ma trận kết quả được tính vào bộ nhớ phụ. Trên lưới, bộ đếm tính lượt đọc ô đang duyệt và các ô kề đi được, cùng lượt ghi đánh dấu. Bộ nhớ phụ gồm trạng thái duyệt, ô cha và Queue hoặc Stack.

Thanh thời gian dùng các snapshot của mô phỏng. Khi quay lại một bước, mảng, sơ đồ và bộ đếm đều trở về đúng trạng thái của bước đó. Hai bên so sánh dùng cùng đầu vào và cùng thanh thời gian; bên kết thúc trước giữ trạng thái cuối. Bộ đếm đo số phép so sánh, đọc/ghi dữ liệu và số ô phụ đạt đỉnh theo mô hình chi phí trên web; không bao gồm bộ nhớ dành cho hiển thị hoặc bản sao snapshot.

UI dùng lại font Nunito, nút, tile, icon và âm thanh của Bubble, cùng icon chủ đề từ hồ sơ người chơi. `button-secondary.png` được raster hóa từ `public/assets/sandbox-ui/button-secondary.svg` trong dự án web để dùng làm sprite 9-slice. Các sơ đồ và thanh số được dựng bằng uGUI.

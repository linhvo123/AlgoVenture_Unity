# Sandbox trong Unity

Từ **Chơi ngay → Bản đồ → Sandbox**, chọn **Thiết lập Sandbox** để đổi chế độ, thuật toán hoặc dữ liệu. **Áp dụng** chạy kiểm tra dữ liệu cho cả hai thuật toán nếu đang so sánh. Đóng cửa sổ thiết lập giữ nguyên dữ liệu và bước đang xem. Thử thách dùng dữ liệu đã áp dụng và có hai câu: dự đoán kết quả và độ phức tạp thời gian xấu nhất. Sandbox không ghi điểm, mở khóa bài hay gửi nhật ký làm bài.

| Nhóm | Ví dụ |
| --- | --- |
| Mảng | `8, 3, 6, 2, 5` (2–8 số nguyên từ -99 đến 99) |
| Danh sách | `8, 3, 6; target=3; value=5; index=1` (chỉ số bắt đầu từ 0) |
| Stack | Nhập `10, 20, 30` cho bài Push, Pop hoặc Peek. Chọn **Stack (chuỗi lệnh)** để nhập `PUSH 10, PUSH 20, PEEK, POP`. |
| Queue | Nhập `10, 20, 30` cho bài Enqueue, Dequeue hoặc Peek. Chọn **Queue (chuỗi lệnh)** để nhập `ENQUEUE 10, ENQUEUE 20, FRONT, DEQUEUE`. |
| Cây/BST | `40, 20, 60; target=20; value=25` (các giá trị khác nhau) |
| Đồ thị | `A-B:4, A-C:2, C-B:1; start=A; end=B` (`>` hoặc `->` cho cạnh có hướng; `nodes=A,B,C` để khai báo đỉnh cô lập) |

Thanh thời gian dùng các snapshot của mô phỏng. Khi quay lại một bước, mảng, sơ đồ và bộ đếm đều trở về đúng trạng thái của bước đó. Hai bên so sánh dùng cùng đầu vào và cùng thanh thời gian; bên kết thúc trước giữ trạng thái cuối. Bộ đếm đo số phép so sánh, đọc/ghi dữ liệu và số ô phụ đạt đỉnh theo mô hình chi phí trên web; không bao gồm bộ nhớ dành cho hiển thị hoặc bản sao snapshot.

UI dùng lại font Nunito, nút, tile, icon và âm thanh của Bubble, cùng icon chủ đề từ hồ sơ người chơi. `button-secondary.png` được raster hóa từ `public/assets/sandbox-ui/button-secondary.svg` trong dự án web để dùng làm sprite 9-slice. Các sơ đồ và thanh số được dựng bằng uGUI.

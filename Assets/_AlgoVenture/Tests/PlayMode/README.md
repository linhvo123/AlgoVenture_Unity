Smoke/integration test cho scene, input, pause/resume và gameplay thật.

`AllLessonsServerTests` mở các lesson thật, lấy đề từ API, thực hiện thao tác qua model của game rồi gọi luồng lưu của lesson. Test đi qua 34 bài theo thứ tự tiên quyết, đủ ba chặng Linked List và ba vòng của mỗi bài cây, rồi tải lại tiến độ từ máy chủ. Có kiểm tra hoàn tác Insertion/Merge, đổi pivot Quick Sort, chơi lại vòng cây và ghi kết quả khi lượt trước còn đang đồng bộ.

Hai test server được đánh dấu `Explicit`. Trước khi chạy, cần backend cùng phiên bản tại `http://127.0.0.1:18081`, dùng database PostgreSQL tạm đã chạy migration. Không trỏ backend kiểm thử vào database người chơi. Test tạo tài khoản ngẫu nhiên và tự dọn thư mục lưu cục bộ; người chạy dừng backend và xóa database tạm sau khi kiểm tra. `LinkedConstructionServerTests` kiểm tra riêng thao tác nút và chuyển chặng Construction.

Chạy trong Unity Test Runner, chọn rõ `AllLessonsServerTests` hoặc `LinkedConstructionServerTests`. Setup của test dùng scene do Test Runner tạo và khôi phục scene khởi động sau khi chạy. Các test logic không cần backend nằm trong assembly `AlgoVenture.EditModeTests`.

Để chạy biến thể kiểm thử đồng bộ điểm, dùng DB riêng và Backend tại cổng 18081. Cấu hình Insertion Sort 80 điểm mỗi bước, trừ 25 mỗi lỗi và một luật bật tên `Unity online score` cho Insertion Sort với ngưỡng điểm 1, và một luật bật tên `Unity linked round` cho Linked List vòng 2. Chạy `python Tools/scoring-network-proxy.py`, đặt `ALGOVENTURE_SCORING_PROXY=http://127.0.0.1:18082` rồi chạy ca `EveryLessonSavesAndUnlocksItsSuccessor`. Proxy chỉ chuyển tiếp đến Backend local trên cổng 18081 và mô phỏng lỗi 503 cho fixture. Ca test kiểm tra hàng chờ khi mở lại, quyền theo tài khoản, điểm/sao hiển thị và huy hiệu lưu sau đăng nhập lại.

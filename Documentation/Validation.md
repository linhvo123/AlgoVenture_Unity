# Kết quả kiểm tra bộ khung

Đã kiểm tra ngày **07/11/2026**, trực tiếp trong Unity **6000.6.0f1** đang mở project này bằng Unity CLI/Pipeline. Dừng Play mode sau kiểm tra.

| Kiểm tra | Kết quả |
| --- | --- |
| Compile các assembly | Qua, không còn compile error |
| Scene/config/prefab validation | Qua: 4 scene starter, 6 prefab, 6 topic / 29 lesson |
| Asset import | 237 PNG có manifest và preset importer; font Nunito + UI Tap được copy vào project |
| EditMode tests | **13 passed, 0 failed** |
| Bootstrap → Entry | Qua; một AppRoot tồn tại qua đổi scene |
| Login/Register | Validation email/tên/password/confirm chạy; adapter unavailable không tạo phiên giả |
| Guest → Map → Home → Resume | Qua; giữ một AppRoot, không tạo trùng service |
| Map | 6 nút chủ đề, đọc catalog, đổi nội dung Tree và bật/tắt âm thanh |
| Input | EventSystem/InputSystemUIInputModule hoạt động; raycast trúng nút Home |
| Form text | 18 label có nội dung được render; nhãn tên/email/password/back hiện đầy đủ |
| Responsive | Form nằm trong viewport tại 540×960, 540×1170 và 960×540 |
| Console sau smoke | Không có runtime error/warning của bộ khung trong lần smoke |

Test bao phủ: completion lặp, tất cả prerequisite, save thất bại không commit state hoặc phát event, tên khách Unicode, email sai, mật khẩu vượt 72 byte UTF-8, không trim password trước confirm, lưu/đọc lại profile/progress, recovery từ backup và từ chối schema tương lai.

Ảnh kiểm tra được lưu ở [Previews](Previews); báo cáo máy đọc nằm tại `_Artifacts/Validation` (không commit). Tên/credential trong ảnh là fixture giả lập. File progress sinh bởi smoke đã được dọn sau kiểm tra; không để lại hồ sơ QA làm hồ sơ mặc định.

Scene template đang mở được giữ thêm một bản `Assets/Scenes/URP2DSceneTemplate_Preserved.unity` trước khi chuyển sang Bootstrap. Không xóa scene/settings URP của template. Menu Setup chỉ tạo prefab/scene/config còn thiếu và đã được sửa để tạo prefab trong scene tạm riêng.

Chưa chạy build Windows/Android/iOS/WebGL hoặc kiểm tra thiết bị thật. Các ảnh editor chứng minh bố cục starter, không chứng nhận bàn phím ảo, performance/thermal hoặc save lifecycle trên mobile. Chưa port gameplay và chưa nối API tài khoản.

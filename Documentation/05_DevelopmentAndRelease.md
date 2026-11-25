# Phát triển, kiểm thử và phát hành

## Kiểm tra hiện có

- **AlgoVenture → Validation → Validate project** kiểm tra Bootstrap/build scene, theme, catalog ID/prerequisite, missing script và reference hỏng trong prefab. Báo cáo ở `_Artifacts/Validation/ProjectValidation.json`.
- **Window → General → Test Runner → EditMode → Run All** chạy test cho validation tài khoản, prerequisite, completion lặp, save failure, reload, backup recovery và schema tương lai.
- Play smoke: Bootstrap → Home → Guest → Map → Home; kiểm tra input thật, đổi âm thanh, lưu và đọc lại hồ sơ.
- **AlgoVenture → Build → Windows Development** build vào `_Builds/Windows/AlgoVenture.exe`, có validation trước build. Chưa tạo Android/iOS/WebGL build profile.

Các lệnh Unity CLI được dùng trong lần thiết lập có thể điều khiển Editor đang mở thông qua package Pipeline. Không mở thêm một Unity batchmode cùng project khi Editor đó đang giữ project lock.

### Lưu hồ sơ khách trên WebGL

1. Chạy bản **AlgoVenture → Build → Web** qua HTTP cục bộ trong hồ sơ trình duyệt mới. Chọn **Chơi ngay**, nhập tên khách rồi vào bản đồ.
2. Tải lại cùng tab và chọn **Chơi ngay**. Game phải vào thẳng bản đồ với tên vừa nhập.
3. Tắt âm thanh trong **Cài đặt**, tải lại lần nữa và kiểm tra âm thanh vẫn tắt. Trong DevTools, mở IndexedDB → `/idbfs` → `FILE_DATA` để kiểm tra tệp `guest-progress.v1.json` và bản sao `.bak`.

## Git

Commit `Assets` cùng `.meta`, `Packages` (gồm manifest và lock file), `ProjectSettings`, Documentation, Tools và các file cấu hình gốc. `.gitignore` bỏ cache Unity, Library/Temp/Logs/UserSettings, build, `_Artifacts`, file IDE sinh tự động, cache Python và thông tin ký ứng dụng/bí mật cục bộ. `.gitattributes` chuẩn hóa file văn bản về LF và đánh dấu asset nhị phân để Git không đổi nội dung.

Repo dùng nhánh `main`. Sau khi sửa, kiểm tra bằng `git status` và `git diff`, rồi `git add -A`, `git commit -m "Mô tả thay đổi"` và `git push`. File bị ignore vẫn được giữ trên máy. Không dùng `git add -f` cho cache hoặc bí mật.

Di chuyển asset trong cửa sổ Project của Unity để .meta/GUID đi cùng. Không xóa `.meta` để “sửa lỗi” mất reference. Dependency đang giữ đúng phiên bản template; không tự cập nhật tất cả package trong lúc port gameplay.

Với asset nguồn lớn (.psd/.fbx/audio dung lượng cao), chọn Git LFS khi nhóm đã thống nhất và máy/CI đều cài LFS. Bộ khung không tự bật LFS để tránh tạo pointer mà máy khác chưa xử lý được.

## Trước khi coi là bản phát hành

| Phần | Hiện có | Cần kiểm chứng/triển khai tiếp |
| --- | --- | --- |
| Cấu trúc code | Assembly và ranh giới scene/service | Giữ đúng hướng khi thêm feature |
| UI | Prefab + TMP + SafeArea, starter portrait | Port bố cục hoàn chỉnh, bàn phím ảo, navigation/focus, thiết bị đích |
| Gameplay | Catalog và scene boundary | Luật/input/view/kết quả 29 bài |
| Guest save | JSON + atomic replace + backup/schema | Lifecycle và filesystem trên platform đích |
| Tài khoản | Contract + form/validation | API thật, session expiry, account-scoped progress, đồng bộ |
| Hiệu năng | Không update toàn UI mỗi frame | Profiler CPU/GPU/GC/memory, atlas/compression, FPS/thermal trên máy yếu |
| Build | Menu Windows development | Product IDs, signing, icon, mobile profiles, release build và CI theo nền tảng |
| Phân phối | Chưa cấu hình | Store/compliance/consent theo tính năng thực được chọn |

Những bài test trên là kiểm tra nền tảng, không chứng nhận bản build trên thiết bị chưa chạy. Dùng Development Build với Profiler trong lúc port và kiểm tra lại release build trước phát hành.

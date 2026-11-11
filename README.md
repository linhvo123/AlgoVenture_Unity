# AlgoVenture Unity

Nền tảng dự án hybrid casual cho AlgoVenture, Unity **6000.6.0f1**, Universal 2D/URP, uGUI + TextMeshPro + Input System. Code và asset riêng của game nằm trong `Assets/_AlgoVenture`.

## Chạy lần đầu

1. Mở project bằng đúng phiên bản ghi trong `ProjectSettings/ProjectVersion.txt` và chờ Unity import/compile.
2. Chọn **AlgoVenture → Setup → Create missing starter assets** nếu vừa clone hoặc cần khôi phục asset starter còn thiếu. Lệnh giữ nguyên prefab/scene/config đã có, không ghi đè chỉnh sửa thiết kế.
3. Nhấn **Play**. Editor khởi động từ `00_Bootstrap` rồi chuyển đến trang chủ.
4. Chọn **Chơi ngay**, nhập tên khách và vào bản đồ. Sáu chủ đề và 29 bài đã có dữ liệu cấu trúc; các bài chưa port hiển thị “Sắp ra mắt”.
5. Chỉnh UI bằng prefab trong `Features/Entry/Prefabs` và `Features/WorldMap/Prefabs`; mở prefab để xem cây GameObject và Inspector. Không cần sửa code để di chuyển khung/nút/chữ.

Nếu vào Play từ scene tính năng và không thấy dữ liệu: chạy menu Setup để đặt lại Play-mode start scene về Bootstrap. Không đặt thêm AppRoot vào Entry/WorldMap.

## Cấu trúc chính

```text
Assets/
  _AlgoVenture/
    App/                  Điểm khởi động, cấu hình và prefab hệ thống
    Core/                 Quy tắc, dữ liệu, interface C# độc lập Unity
    Infrastructure/       Lưu file, điều hướng scene, âm thanh, adapter tài khoản
    Features/
      Entry/              Trang chủ, hồ sơ khách, login/register
      WorldMap/           Danh mục 6 chủ đề / 29 bài, view bản đồ ban đầu
      Learning/           Ranh giới scene dành cho gameplay từng bài
    Shared/               UI tái sử dụng, font, âm thanh, hiệu ứng
    Editor/               Công cụ setup/import/validation/build, không vào player
    Tests/                Kiểm tra quy tắc và lưu tiến trình
  ThirdParty/             Tài nguyên ngoài UPM, giữ giấy phép riêng
  Settings/               Cấu hình URP của template
Packages/                 Dependency đã khóa bằng manifest + lock file
ProjectSettings/          Cấu hình Unity cần commit
Documentation/            Hướng dẫn làm việc, thiết kế, QA và nguồn asset
Tools/                    Script chuẩn bị asset ngoài Editor
```

Đọc tiếp theo thứ tự:

- [01_ProjectStructure.md](Documentation/01_ProjectStructure.md): mỗi phần chịu trách nhiệm gì.
- [02_UnityWorkflow.md](Documentation/02_UnityWorkflow.md): Scene, GameObject, Component, Prefab, ScriptableObject và cách thao tác.
- [03_UIAndArt.md](Documentation/03_UIAndArt.md): Canvas, responsive/safe area, sprite, font và 9-slice.
- [04_GameplayArchitecture.md](Documentation/04_GameplayArchitecture.md): thêm một bài học và chia logic/view.
- [05_DevelopmentAndRelease.md](Documentation/05_DevelopmentAndRelease.md): test, Git, build và phần còn phải làm trước phát hành.
- [Validation.md](Documentation/Validation.md): kết quả kiểm tra thực tế của lần thiết lập này.

## Phạm vi đã làm

Cấu trúc assembly có hướng phụ thuộc rõ ràng; Bootstrap duy nhất; nạp scene bất đồng bộ; truyền service tường minh cho scene; UI editable qua prefab; font Nunito tiếng Việt; import 237 sprite từ bộ Entry/Map đã chuẩn bị; lưu hồ sơ khách + tiến trình + âm thanh với bản sao dự phòng; test cho lưu dữ liệu, prerequisite và validation tài khoản; menu validation và build Windows development.

Home, Login và Map đã được bố trí theo bản web bằng asset Entry/WorldMap và font Nunito, có bố cục ngang/dọc. Mở `01_Entry` để chỉnh Home trong Scene; các form ở `Screen_login`, `Screen_register`, `Screen_guest`. Map nằm ở `02_WorldMap`. Xem [WebVisualLayout.md](Documentation/WebVisualLayout.md) và ảnh trong `Documentation/Previews/*_Web*.png`.

### Đăng nhập và chơi các bài sắp xếp

Chạy AlgoVenture Backend rồi chọn **Đăng nhập** trong Unity. `Game Api Base Url` trong [AppConfig_Default.asset](Assets/_AlgoVenture/App/Config/AppConfig_Default.asset) mặc định là `http://127.0.0.1:8081` cho Editor trên cùng máy. Với bản phát hành hoặc thiết bị khác, đặt URL HTTPS mà thiết bị truy cập được.

Tài khoản nhận đề Bubble Sort mức Khó từ backend. Unity lưu lượt chờ gửi theo tài khoản và gửi nhật ký trước khi yêu cầu ghi hoàn thành. Kết quả mức Khó đã xác nhận sẽ xuất hiện khi đăng nhập trên thiết bị khác. Hai nấc Dễ và Vừa lưu trên thiết bị theo tài khoản. **Chơi ngay** khi chưa đăng nhập tiếp tục dùng hồ sơ khách riêng.

Selection Sort mở sau khi hoàn thành Bubble Sort. Bài có Demo từng bước và ba mức thử thách, hỗ trợ kéo thả hoặc bấm chọn số rồi bấm ô đích. Với tài khoản, Unity gửi kết quả mức Khó qua API tiến độ, còn hai mức đầu lưu trên thiết bị. Chế độ khách lưu toàn bộ tiến độ trên thiết bị.

Mở **Sandbox** từ bản đồ để chạy 29 mô phỏng trên sáu nhóm cấu trúc dữ liệu. **Thiết lập Sandbox** cho phép chuyển giữa Thử nghiệm, So sánh trên cùng đầu vào và Thử thách dự đoán kết quả. Sandbox chạy cục bộ, dùng được cả khi chơi khách và không ghi tiến trình bài học. Xem [Sandbox.md](Documentation/Sandbox.md) để biết cú pháp dữ liệu và cách tính bộ đếm.

Extra practice, Leaderboard và Classroom đang được phát triển.

Giữ định hướng gameplay/tiến trình học của AlgoVenture. Chỉ thêm SDK hoặc hệ thống monetization khi có yêu cầu sản phẩm cụ thể.

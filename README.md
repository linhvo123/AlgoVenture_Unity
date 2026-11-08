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

Đây là **nền tảng để phát triển**, chưa phải bản game sẵn sàng phát hành. Đăng nhập/đăng ký có form và validation nhưng adapter trả “chưa khả dụng”; chưa gọi backend, chưa tạo phiên tài khoản hoặc ghép tiến trình khách vào tài khoản. Gameplay 29 bài, các công cụ Extra practice/Sandbox/Leaderboard/Classroom, haptics, analytics/ads/IAP và cloud save chưa triển khai.

Giữ định hướng gameplay/tiến trình học của AlgoVenture. Chỉ thêm SDK hoặc hệ thống monetization khi có yêu cầu sản phẩm cụ thể.

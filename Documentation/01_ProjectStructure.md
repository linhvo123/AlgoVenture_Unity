# Tổ chức dự án

## Chia theo tính năng, dùng chung theo trách nhiệm

Mỗi tính năng giữ `Runtime`, `Prefabs`, `Scenes`, `Art`, `Data` gần nhau. Khi sửa đăng nhập, bạn chủ yếu làm trong Entry; khi sửa một board, bạn làm trong Learning. Asset dùng thực sự ở nhiều tính năng mới chuyển sang Shared. URP và asset template vẫn nằm riêng để phân biệt với phần game tự làm.

| Vị trí | Đặt gì ở đây | Không đặt ở đây |
| --- | --- | --- |
| App | AppBootstrap, AppConfig, AppRoot, Bootstrap scene | Logic từng thuật toán, chi tiết form |
| Core | Quy tắc unlock/hoàn thành, save schema, validation, interface dịch vụ | MonoBehaviour, UI, file IO, SDK |
| Infrastructure | Triển khai interface: JSON/file, scene loading, audio, server adapter | Luật thắng/thua, vị trí nút |
| Features/Entry | Luồng home/guest/login/register, prefab form | Mã truy cập file hoặc lưu mật khẩu |
| Features/WorldMap | Catalog chủ đề/bài học, tiến trình hiển thị, chọn chủ đề | Tự thưởng hoàn thành cho bài chưa chơi |
| Features/Learning | Board/controller/HUD từng bài, lesson scene | Tạo AppRoot lần nữa |
| Shared/UI | SafeArea, UiScreen, ScreenRouter, ButtonFeedback, Theme | State riêng của một màn hình |
| Editor | Importer, generator, kiểm tra asset, build command | Code gọi lúc chơi trong bản phát hành |
| Tests | Test hành vi, lỗi và tương tác giữa thành phần | Test chỉ khẳng định một field có giá trị đã gán |

## Assembly và hướng phụ thuộc

```text
Core                     C# thuần, noEngineReferences=true
  ↑          ↑
Infrastructure       Features.Entry / WorldMap / Learning
  ↑                       ↑             ↑
App                  Shared.UI ──────────┘
  │
  └── tạo ApplicationServices → truyền cho ISceneEntryPoint

Editor → các assembly runtime, chỉ compile trên Editor
Tests  → Core / Infrastructure, chỉ dùng trong test
```

App không tham chiếu từng feature cụ thể: nó tìm `ISceneEntryPoint` trong scene vừa nạp và truyền `ApplicationServices`. Features không tìm service bằng `FindObjectOfType`, không truy cập singleton App. Chỉ AppBootstrap có chốt chống tạo hai AppRoot để giữ vòng đời ứng dụng.

## Scene và lifetime

| Scene | Nội dung | Vòng đời |
| --- | --- | --- |
| 00_Bootstrap | Instance PF_AppRoot | Giữ qua scene bằng DontDestroyOnLoad |
| 01_Entry | Camera, Canvas, SafeArea, PF_EntryScreen, EventSystem | Load Single; chứa các màn home/guest/login/register |
| 02_WorldMap | Canvas và PF_WorldMapScreen | Scene UI bản đồ, đọc catalog và progress |
| 03_Learning | PF_LearningScreen và chỗ dành cho bài học | Ranh giới gameplay; hiện mới có placeholder |

`SceneNavigator` chặn tải chồng khi một lần chuyển scene đang chạy. Hệ thống chưa hỗ trợ hủy scene đang load hoặc tải additive gameplay nền; thêm khi có nhu cầu và phép đo tương ứng.

## Nơi lưu dữ liệu

- **Thiết kế**: AppConfig, UiTheme, CurriculumCatalog là asset ScriptableObject trong project, được commit.
- **Người chơi khách**: `Application.persistentDataPath/guest-progress.v1.json`, không nằm trong Assets/Git.
- **Phiên tài khoản**: chỉ có contract, chưa có adapter hoạt động; không ghi password/token vào file progress hoặc ScriptableObject.
- **Báo cáo phát triển**: `_Artifacts`, không commit; ghi tóm tắt kiểm chứng vào Documentation/Validation.md.

Save có schemaVersion. Bản tương lai chưa hỗ trợ sẽ bị từ chối để không ghi đè nhầm. Save commit sau khi ghi file thành công; hoàn thành lặp cùng ID không nhân đôi dữ liệu. Bản sao `.bak` giữ lần lưu trước; nếu primary sai định dạng sẽ giữ bản `.corrupt-*` và thử backup. IO/quyền truy cập không được coi là “corrupt” rồi tự xóa.

File store hiện dùng File.Replace và đã hướng tới desktop; trước build Android/iOS/WebGL cần kiểm tra persistence trên thiết bị, đặc biệt WebGL cần adapter đồng bộ IDBFS. Không coi save khách cục bộ là nguồn có thẩm quyền cho tài khoản online.

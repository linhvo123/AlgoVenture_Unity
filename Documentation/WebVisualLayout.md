# Home, Login và Map theo bản web

Cập nhật ngày 08/11/2026, Unity 6000.6.0f1.

## Xem và chỉnh trong Editor

- Home: `Assets/_AlgoVenture/Features/Entry/Scenes/01_Entry.unity`. Chọn các đối tượng trong `Canvas/SafeArea/PF_EntryScreen/Screen_home/HomeContent` để chỉnh. Scene view đã được căn vào toàn bộ giao diện sau lần cập nhật này.
- Nút Home: `HomeContent/WelcomeActions`. Hình ảnh: `HomeContent/CharacterScene/Art`.
- Login/Register/Guest: mở `PF_EntryScreen.prefab`, tắt `Screen_home`, bật màn muốn sửa và đặt CanvasGroup alpha = 1. Mỗi màn có `FormStage`, `BrandLogo`, `CharacterScene` và panel form. Khi lưu, trả Home về hiện và các màn khác về ẩn; runtime ScreenRouter cũng đặt lại trạng thái này.
- Map: `Assets/_AlgoVenture/Features/WorldMap/Scenes/02_WorldMap.unity`, prefab `PF_WorldMapScreen`. `MapPanel/Header` chứa thanh điều hướng, `Journey` chứa đường đi và sáu chủ đề. Các `Branch_*` mặc định ẩn, bật từng nhánh trong Prefab để chỉnh.
- Chạy ứng dụng từ `00_Bootstrap`; nút Play tự tải Entry rồi khởi tạo các dịch vụ cần cho nút chuyển màn. Menu thiết kế cũng đặt Bootstrap làm Play-mode start scene cho phiên Editor.

## Bố cục và tài nguyên

Home/Login dùng stage desktop 1180×720 theo `Documentation/AssetSources/Entry/SceneAssembly.md`. Portrait dùng stage 390×740. Map desktop rộng 1536 đơn vị, header bám trên và hành trình căn giữa; portrait dùng hành trình dọc. CanvasScaler tham chiếu 1536×864, Scale With Screen Size.

`ReferenceStage` chỉ áp dụng lại kích thước/vị trí khi viewport hoặc thông số Inspector đổi; các đối tượng vẫn là RectTransform, Image, TMP và Button. Chỉnh `placements` trên component để lưu riêng vị trí ngang/dọc. Hình cáo, đảo, hành tinh và logo là các Image riêng; chữ và icon nút vẫn tách khỏi nền nút.

Các ảnh khung xuất từ CSS có lề trong suốt. Sprite ở `Assets/_AlgoVenture/Shared/UI/Sprites/Web` tham chiếu vùng có hình trên texture gốc, giữ bóng và không sửa PNG nguồn. Đường nhánh hiện dùng `MapRouteGraphic` với đường cong lấy từ SVG/mã web, giữ nét viền 8 và lõi 4 đơn vị UI. Tham chiếu sprite Trunk/Fork gốc vẫn được giữ trên component. Xem [MapPortRepair.md](MapPortRepair.md).

Menu `AlgoVenture → Design → Apply web layout to Entry and Map` áp dụng lại thiết kế tham chiếu lên prefab hiện có, giữ các reference điều hướng. Đây là lệnh đưa bố cục về thông số trong mã, nên chỉ chạy khi muốn áp dụng lại thiết kế đó. Bản trước lần áp dụng đầu được giữ ở `_Artifacts/WebParity/Before`.

## Kiểm tra thực tế

- Compile qua; project validation: 4 scene, 6 prefab, 6 topic, 29 lesson, không có lỗi.
- Play từ Bootstrap có frame tiếp tục tăng, một AppRoot và tải Entry.
- Login: lỗi email trống, adapter tài khoản chưa khả dụng, hiện/ẩn mật khẩu, quay lại Home đều hoạt động.
- Register: kiểm tra thiếu tên và mật khẩu xác nhận không khớp qua bài smoke hiện có.
- Guest: mở form và kiểm tra tên trống; không thay đổi tên hồ sơ đã lưu.
- Map: sáu chủ đề mở/đóng, chỉ một nhánh hiện; chọn bài hiển thị trạng thái; Settings mở/đóng và âm thanh bật/tắt. Khôi phục nội dung save trước kiểm tra sau khi thử âm thanh.
- Bản sửa Map bổ sung nhánh thật có cuộn ở portrait, Queue ở lower/right, đủ 29 điểm nối; sáu cue được gắn vào AppRoot và đã đo tín hiệu phát khi bấm các nút tương ứng.
- Đã xem ảnh Home/Login/Map ở 1536×724 và 540×960. Ảnh lưu trong `Documentation/Previews`.

Phạm vi lần này là hình ảnh và bố cục UI. Backend tài khoản, gameplay các bài và các công cụ trên header chưa được port. Header hiển thị thông báo chưa khả dụng; bài chưa port hiển thị “Sắp ra mắt”. Bộ đếm dùng tiến trình thật, không dùng giá trị hoàn thành 29/29 từ ảnh tham chiếu. Chưa kiểm tra thiết bị thật hoặc bàn phím ảo.

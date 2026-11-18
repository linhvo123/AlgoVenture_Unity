# UI, thiết kế và asset

## Lựa chọn UI

Starter dùng **uGUI + TextMeshPro** vì cần sprite 9-slice, prefab, Inspector và board GameObject. Unity 6.6 hiện [khuyến nghị uGUI cho runtime](https://docs.unity.com/en-us/engine/6000.6/manual/uitoolkits/ui-system-compare). Đây là lựa chọn cho dự án này; không cần trộn UI Toolkit vào các màn runtime khi chưa có nhu cầu.

## Canvas và vùng nhìn

Scene UI có Canvas Screen Space Overlay, CanvasScaler Scale With Screen Size, reference **1080×1920**, Match Height = 1. Starter ưu tiên mobile portrait; landscape vẫn scale theo chiều cao và giữ panel giữa màn. Đây là bố cục nền để học cách ghép, không phải bản port pixel-perfect từ web.

SafeArea chỉ bọc nội dung bấm/chữ, còn Background phủ viewport. Component cập nhật anchor khi kích thước màn/vùng an toàn đổi, không tính lại mỗi frame nếu không thay đổi. ResponsivePanelWidth giới hạn panel ở 900 đơn vị UI và thu hẹp theo vùng cha trừ lề hai bên trên màn cao/hẹp. TMP label có khoảng auto-size hữu hạn để nhãn và nút back vẫn hiện khi chiều cao nhỏ. Khi thêm bàn phím ảo, form dài hoặc landscape riêng, dùng ScrollRect và layout phù hợp; keyboard avoidance chưa có trong starter.

ResponsiveLayout là component sẵn có để chuyển giữa hai root portrait/landscape theo aspect ratio; chưa được gắn mặc định vì starter đang dùng một bố cục. Khi gắn, mỗi root cần tham chiếu view/controller hợp lệ, không nhân đôi service/state.

## Sprite và 9-slice

237 PNG đã được copy từ bộ Entry và Map vào `Features/<feature>/Art/Sprites`. `Art/ImportManifest.json` chỉ định border và nguồn xuất. AlgoSpriteImporter đặt Sprite Single, Full Rect, PPU 100, alpha transparency, không mipmap, Bilinear, Clamp, Uncompressed, Max Size 4096. Đây là preset ưu tiên kiểm tra độ khớp; trước phát hành cần profile memory và chọn compression/platform overrides cho từng nhóm.

Với nút xuất 2x có border 24 pixel, Image Sliced dùng Pixels Per Unit Multiplier = 2 để border hiển thị thành 12 đơn vị UI khi Canvas Reference PPU = 100. Nền trắng/tím tint và biểu tượng đặt riêng; chữ luôn là TMP, không bake nhãn nút hoặc dữ liệu người chơi vào PNG.

Sprite xuất từ CSS có thể có padding trong suốt để giữ bóng/focus. File AssetManifest nguồn trong `Documentation/AssetSources` có `contentRect`, `nativeSize`, `pngScale`: cần dùng các thông số này khi dựng lại panel đúng web. Không ép ảnh có padding vào một RectTransform bằng đúng kích thước phần nội dung rồi kỳ vọng góc/bóng khớp.

Không chạy menu **Reapply prepared sprite settings** sau khi chủ động tùy chỉnh importer mà muốn giữ các thay đổi đó: menu này đặt lại preset của bộ nguồn. Setup **Create missing starter assets** giữ nguyên prefab/config đã có; thay đổi theme không tự ghi lại prefab đã tạo, hãy sửa prefab hoặc tạo tool áp theme có phạm vi rõ ràng.

Trên mobile, Learning Map dùng `map-settings-gear-mobile.png` (96×96), xuất ở 4× từ `01_Map/07_Settings/SVG/Map_Icon_Settings_Gear.svg` trong bộ asset nguồn. Giữ đường dẫn và thiết lập import của sprite trong manifest WorldMap khi xuất lại. Đường nối của Map tính độ mềm mép theo pixel hiển thị. Hộp Cài đặt mobile dùng 9-slice trên sprite panel 2× để góc và bóng giữ cùng kích thước khi xoay màn hình.

Icon nav mobile dùng nét mesh liên tục, đầu nét tròn và số đoạn đường cong theo kích thước pixel. `MobileUiMesh` đo phép chiếu cuối cùng để giữ mép chuyển alpha ở cùng độ rộng pixel khi đổi DPI hoặc xoay màn hình. `MobileUiImage` vẽ trực tiếp các surface của `ProfileUi`, nền nút và icon Back/Reload/Settings/Previous/Next/Play/Pause dùng chung trên mobile; vẫn giữ `Image`, tint, raycast và sprite trạng thái. Sprite ngoài nhóm này dùng cách vẽ `Image` sẵn có. PC luôn dùng renderer và asset cũ; không chỉnh importer của asset dùng chung để sửa riêng mobile. Kiểm tra ảnh chụp ở độ phân giải thiết bị trước khi đánh giá ảnh Simulator đang Fit to Screen.

## Font

Shared/Fonts/Source giữ Nunito TTF và Shared/Fonts/TMP giữ hai TMP Font Asset Body/Heading. Font được warm từ nội dung UI tiếng Việt rồi dùng Dynamic để nạp thêm glyph khi cần. TextMeshPro Essential Resources nằm ở thư mục tiêu chuẩn `Assets/TextMesh Pro`; đây là dependency, không phải nơi đặt UI riêng của game. Giấy phép ở `Documentation/Licenses`.

## Quy trình làm một màn hoàn chỉnh

1. Chọn ảnh reference tương ứng trong `D:/TaiNguyen/AlgoVenture_Unity_Assets` để biết bố cục cần tái hiện.
2. Tách ba lớp: art trang trí; khung/nút/input; chữ và state tương tác.
3. Dựng prefab bằng RectTransform/LayoutGroup. Nối view vào controller; controller chỉ nhận dữ liệu và phát lệnh, không vẽ lại toàn bộ cây UI mỗi lần bấm.
4. Kiểm tra Game view ở portrait, màn cao, tablet, landscape và safe area. Xem chữ dài/Unicode/empty/error/loading, không chỉ trạng thái đẹp ban đầu.
5. Đo Profiler/Frame Debugger trước khi chia Canvas, gộp atlas hoặc pool effect. Tách Canvas theo tần suất cập nhật khi có bằng chứng, không chia mỗi button thành một Canvas.

Khi hoàn thiện art có thể tạo SpriteAtlas theo feature/chapter. Không gom tất cả art của 29 bài vào một atlas phải luôn nạp. Starter chưa ép Addressables hoặc tạo atlas khổng lồ; direct reference đủ để kiểm tra luồng ban đầu, sau này chuyển nhóm level sang Addressables khi xác định ngân sách tải/bộ nhớ.

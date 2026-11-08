# Sửa nhánh Map và âm thanh theo bản web

Đối chiếu ngày 08/11/2026 với `D:/CodeGame/AlgoVenture_Game`, trực tiếp chạy web bằng Vite và chụp bằng Edge/Playwright ở 1536×724, 540×960. Mã nguồn web không bị sửa.

## Những chỗ đã sửa

- Chia nhánh đúng `src/engine/curriculumMap.ts`: Array Search/Sort; Linked List Basics/Operations; Stack upper Operations; **Queue lower Operations**; Tree Basics/BST; Graph Traversal/Shortest Path.
- Bỏ cách ghép từ kích thước PNG và tọa độ ước lượng. `MapBranchView` dùng cùng viewBox, quy tắc tọa độ lá và cubic Bézier như `src/components/CurriculumMap.tsx` (`ROW = 49`). Mọi fork và nút bài dùng chung một điểm neo.
- `MapRouteGraphic` giữ viền 8, lõi 4 đơn vị UI, đầu bo tròn và joint, theo `src/curriculumMap.css`. Cách này tránh nét bị mỏng khi PNG route ở độ phân giải 2× được thu nhỏ hoặc kéo dãn. Component vẫn tham chiếu sprite route gốc; các asset hình thoi, lock/check, label, topic, waypoint giữ nguyên.
- Scale nút bài được chọn quanh tâm. Nhánh không trượt khỏi nút khi scale 1.08.
- Màn dọc mở **nhánh thật bên trái/phải**, có viewport mask và ScrollRect để xem hết lộ trình. Không thay bằng popup danh sách chữ. Header đứng ngoài vùng cuộn; popup chỉ mở khi chọn bài.
- Label được chọn dùng sprite đã bỏ lề trong suốt như label thường, tránh bị co nhỏ.

## Âm thanh

`PF_AppRoot/UiAudioService` đã nối sáu clip, AudioSource 2D volume 1. Theo yêu cầu tăng âm lượng, `Effects Gain` hiện là **4** (khoảng +12 dB), áp dụng chung cho các hiệu ứng qua PlayOneShot; có thể chỉnh trong Inspector của prefab AppRoot. Các WAV nguồn vẫn giữ nguyên. Đã đo cả sáu cue sau khi tăng: peak lớn nhất khoảng 0.152, dưới ngưỡng clipping 1.0; mute vẫn chặn phát.

| Sự kiện | Cue / clip |
| --- | --- |
| Nút thông thường, form, nút mắt mật khẩu | `tap` / `Map_SFX_tap.wav` |
| Mở/đóng chủ đề; chọn bài hợp lệ | `island-select` / `Map_SFX_island_select.wav` |
| Chọn bài khóa/chưa port | `locked` / `Map_SFX_locked.wav` |
| Mở Settings | `ui-open` / `Map_SFX_ui_open.wav` |
| Đóng Settings hoặc popup | `ui-close` / `Map_SFX_ui_close.wav` |
| Bật lại âm thanh | `sound-on` / `Map_SFX_sound_on.wav` |

Năm clip có sẵn được copy nguyên byte từ `D:/TaiNguyen/AlgoVenture_Unity_Assets/01_Map/08_Audio`. Clip `ui-open` được xuất từ `src/audio/gameAudio.ts::renderCue` với OfflineAudioContext 48 kHz stereo, gain 1.3 và limiter đúng thông số web. Không thêm nhạc nền vì CurriculumMap web không có nhạc nền riêng. Các clip nằm trong `Assets/_AlgoVenture/Shared/Audio/Clips`.

Tắt âm thanh dừng tiếng đang phát và chặn cue mới. Trạng thái tiếp tục lưu qua ProgressService. Nút bật lại dùng cue `sound-on`, không dùng tap thay thế.

## Chỉnh và xem trong Unity

Mở `02_WorldMap`, chọn `Canvas/SafeArea/PF_WorldMapScreen/MapPanel/JourneyScroll/Viewport/Journey`. Component **MapJourneyLayout → Expanded Topic** nhận `-1` để đóng, `0..5` để xem từng chủ đề ngay ở Edit mode. Các `Branch_* / Group_*` chứa title, route và từng nút bài riêng, không phải ảnh gộp.

Menu `AlgoVenture → Design → Repair Map branches and audio` cập nhật riêng Map/AppRoot, giữ Home/Login. Bản prefab trước sửa nằm trong `_Artifacts/MapRepair/Before`. Lệnh cần dừng Play và lưu các scene đang chỉnh trước khi chạy. Menu bố trí web chung cũng sử dụng renderer/layout nhánh mới.

## Kiểm tra

- Compile và project validation qua: 29 MapLessonView, 6 cue, không thiếu reference.
- Đo tất cả 29 điểm nối ở cả desktop và portrait, kể cả bài đang được chọn: sai lệch tối đa dưới 0.001 đơn vị.
- Raycast vào tâm hình thoi trúng đúng Button bài học và mở popup. Cuộn portrait làm content di chuyển.
- Đo PCM thực từ AudioSource cho đủ sáu cue, peak > 0.0001; khi mute không phát.
- Bấm nút thật qua onClick: topic/lesson khóa/open/close/sound-on/tap đều có tín hiệu đúng cue. Khôi phục nguyên byte các file save có sẵn sau bài thử toggle âm thanh.
- Báo cáo trong `_Artifacts/MapRepair/{Geometry_Desktop,Geometry_Portrait,AudioChecks,EventAudioChecks}.json`; ảnh kết quả trong `Documentation/Previews/Map_Repaired_*.png`.

Chưa build player hoặc kiểm tra loa/thiết bị thật. Gameplay/backend không thuộc lần sửa này; bài chưa port vẫn có trạng thái khóa/chưa khả dụng theo dữ liệu Unity, không giả lập tiến trình của web.

## Sửa vị trí khi vào Map và kích thước thẻ

`ReferenceStage.Refresh` hiện bỏ qua component không hoạt động. Unity vẫn có thể gọi `OnRectTransformDimensionsChange` trên component đã tắt; trước đây ReferenceStage cũ trên Journey đã ghi đè anchor trong lúc MapJourneyLayout đang đặt vùng cuộn, khiến Map lệch nửa viewport sang phải khi vừa tải. Layout cũng luôn đưa X của content về 0 vì không có cuộn ngang, đồng thời giữ vị trí cuộn dọc hợp lệ.

Thẻ tên bài dùng kích thước chữ đo bởi TextMeshPro, không xuống dòng và giữ nguyên cỡ chữ: rộng = ceil(preferredWidth) + 14, cao = ceil(preferredHeight) + 6. Nền dùng Sliced để giữ góc bo. Hình thoi và thẻ cùng căn giữa vào điểm nối, vùng bấm vẫn bao cả hai. Với font hiện tại, “Pop” rộng 38, “Linear Search” rộng 96, “Selection Sort” rộng 100; thẻ cao 23 thay vì cùng rộng 136/cao 28.

Đã kiểm tra vào Home → Map lại 5 lần, sai lệch gốc ngang bằng 0; kiểm tra chuyển portrait → landscape, đủ 29 thẻ khớp chữ, 29 điểm nối ở cả hai bố cục, raycast, cuộn portrait và smoke form Entry. Báo cáo bổ sung: `_Artifacts/MapRepair/EntryAndCardChecks.json`. Ảnh: `Documentation/Previews/Map_Cards_Fitted.png` và `Map_Cards_Fitted_Portrait.png`.

## Card chọn Demo / Challenge

Đã đối chiếu lại `CurriculumMap.tsx::select` và `.roadmap-popup` trong `curriculumMap.css`. Card mở tại bài vừa chọn, rộng tối đa 300 đơn vị UI, căn theo tâm nút và cách nút 10; tự đặt lên trên khi thiếu chỗ dưới, giữ lề 12 trong vùng an toàn. Tên bài dùng Nunito Heading 18. Hai nút dùng đúng sprite/icon Demo, Challenge và mũi tên; không còn nút Close hay đoạn thông báo chuyển Unity trong card bài học.

Chọn bài khác cập nhật cùng một card, nhãn bài đã chọn giữ màu tím. Esc/bấm ra ngoài đóng card, thao tác bên ngoài vẫn đến được nút bài khác trong cùng một lần bấm. Đổi chủ đề hoặc mở Settings đóng card. Card theo vị trí bài khi cuộn hoặc đổi viewport.

Giống web, cả hai nút luôn hiện; bài chưa khả dụng hoặc thiếu prerequisite làm mờ/vô hiệu hóa hai nút và có dòng trạng thái ngắn. Dữ liệu hiện tại chưa port gameplay nên hai nút đang khóa. Không thay cờ khả dụng hay tiến trình để làm nút trông như hoạt động. Với bài khả dụng, Demo/Challenge truyền `LessonLaunch` gồm ID/tên/chế độ vào scene Learning; cảnh Learning hiện vẫn là khung nội dung, chưa phải thuật toán đã port.

Card là `MapPanel/TopicPopup` trong prefab WorldMap, có component `MapLessonPopup`, title/status và `Actions/{Demo,Challenge}` riêng. Menu `AlgoVenture → Design → Apply lesson action popup` cập nhật riêng prefab card và các reference Learning. Các menu bố trí Map khác cũng giữ cấu hình card này.

Kiểm tra: đủ 29 card ở desktop/portrait nằm trong viewport, cả hướng trên/dưới; trạng thái unavailable/ready; đóng bằng Escape và pointer ngoài; một raycast click chuyển Linear → Binary; cả hai chế độ truyền đúng ID/chế độ đến Learning. Test trạng thái khả dụng chỉ dùng fixture trong bộ nhớ và khôi phục ngay, không ghi vào catalog/save. Script và kết quả: `_Artifacts/LessonPopup`; ảnh thật với dữ liệu mặc định: `Documentation/Previews/Map_Lesson_Actions*.png`.

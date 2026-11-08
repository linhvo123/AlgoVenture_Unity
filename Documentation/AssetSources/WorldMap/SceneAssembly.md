# Tham chiếu ghép màn Map

Đây là sơ đồ tổ chức tài nguyên, chưa phải scene/prefab Unity.

```text
Canvas_Map
├── Background                         01_Background
├── Header                             05_Header
│   ├── HomeLogo                       logo + frame, bấm về trang chủ
│   ├── Practice / Sandbox / Leaderboard / Classroom
│   │                                  nền nút vàng + icon + chữ
│   ├── PlayerAvatar                   frame + mask + ảnh/chữ tên người dùng
│   ├── Completion                     progress track + fill + số
│   └── SettingsTrigger                nền vuông + icon Gear
├── Journey                            02_Journey
│   ├── MainSpine                      Horizontal hoặc Vertical
│   ├── Start                          lều + khung nhãn + chữ
│   ├── Topics                         03_Topics
│   │   ├── Array                      01_Array
│   │   ├── LinkedList                 02_LinkedList
│   │   ├── Stack                      03_Stack
│   │   ├── Queue                      04_Queue
│   │   ├── Tree                       05_Tree
│   │   └── Graph                      06_Graph
│   └── Finish                         cờ + nút tròn + khung nhãn + chữ
├── LessonPopup                        06_LessonPopup
│   ├── Panel                          khung nền
│   ├── LessonTitle / Status           chữ động
│   └── Demo / Challenge               nền nút + icon + chữ
└── SettingsOverlay                    07_Settings
    ├── DimBackground                  UI Image màu #21143280
    └── SettingsPanel                  nền + tiêu đề/icon + dòng âm thanh/ngôn ngữ
```

Mỗi Topic có lớp khung nút, tên, badge `x/y` và dấu +/−; nhánh upper/lower chỉ hiển thị khi topic mở. Game hiện tại chỉ mở một topic tại một thời điểm. Tên nhóm Search/Sort/Basics/Operations/BST/Traversal/Shortest Path là chữ, không phải hình.

Trong từng nhánh, thứ tự lớp từ dưới lên: Trunk → Fork Open/Complete → Joint (đã nằm trong Fork) → Diamond → số hoặc Check/Lock → khung nhãn → tên bài. Đường nối trong thư mục chủ đề đã có joint, không thêm joint lần hai.

Trạng thái bài:

| Trạng thái | Hình thoi | Icon/chữ | Nền nhãn |
| --- | --- | --- | --- |
| Mở | Diamond_Open | số thứ tự 01... | Label_Normal |
| Khóa / chưa có | Diamond_Locked | Icon_Lesson_Lock | Label_Normal, chữ #7B6B8E |
| Hoàn thành | Diamond_Complete | Icon_Lesson_Check trắng | Label_Normal |
| Đang chọn | Giữ hình thoi theo trạng thái trên | Giữ icon/số tương ứng | Label_Selected, chữ trắng |

Hiệu ứng có sẵn cần dựng lại khi chuyển Unity: mở nhánh khoảng 240–500 ms; các nút bài xuất hiện lệch nhau 45 ms; hình thoi được chọn scale 1.08; chủ đề được gợi ý có glow xanh; chủ đề đang mở glow vàng; nhấn nút hạ xuống khoảng 2 px. Bản PNG khung Expanded/Suggested đã giữ glow để có thể dùng Sprite Swap. Chỉ chọn một trong hai cách: dùng PNG có glow hoặc thêm glow trong Unity.

Các hình thoi gốc chưa chứa hiệu ứng CSS `drop-shadow(0 2px 1px #66507b55)`. Khi ghép có thể thêm một lớp bóng riêng theo thông số này; không cần sửa ảnh SVG gốc. Logo góc trái có frame riêng `Map_Header_Home_Logo_Frame`, ảnh logo được mask theo góc bo của frame.

Nền nút Demo/Challenge được giữ nguyên màu khi disabled trong game; trạng thái vô hiệu hóa dùng opacity 0.55 trên cả nút (gồm icon và chữ). Không có bộ artwork hover riêng cho map hiện tại.

Âm thanh: `island_select` khi mở topic/chọn bài hợp lệ; `locked` khi chọn bài khóa; `tap` là âm mặc định cho nút giao diện. `ui_close` và `sound_on` giữ tên cue gốc; handler hiện tại có một số điều kiện theo nhãn tiếng Việt. Xem Source_Notes và manifest nếu cần port đúng từng sự kiện. Không có nhạc nền riêng cho màn CurriculumMap.

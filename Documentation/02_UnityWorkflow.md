# Làm việc với Unity từ dự án này

## Hiểu các thành phần

| Unity | Hiểu đơn giản | Ví dụ của AlgoVenture |
| --- | --- | --- |
| Scene | Một không gian/màn lớn chứa cây đối tượng | Entry, WorldMap, Learning |
| GameObject | Một nút trong cây Hierarchy, tự nó chưa có hành vi | Play, Canvas, Fox, AppRoot |
| Component | Khả năng gắn lên GameObject | Image, Button, TMP_InputField, EntryFlow |
| RectTransform | Vị trí/kích thước/anchor/pivot của đối tượng UI | Khung login, nhãn nút |
| Prefab | Mẫu GameObject có thể đặt vào nhiều nơi và chỉnh nguồn chung | PF_PrimaryButton, PF_EntryScreen |
| ScriptableObject | Asset dữ liệu thiết kế, chỉnh qua Inspector | AppConfig_Default, Theme_Default, Curriculum_Main |
| Material | Cách shader vẽ bề mặt | Material SDF của font, hiệu ứng sprite |
| Sprite | Ảnh 2D đã được import đúng kiểu | Logo, cáo, nút 9-slice |

ScriptableObject giữ thông số thiết kế; object runtime giữ state ván chơi; progress service giữ dữ liệu người chơi. Không ghi state người chơi vào asset thiết kế vì nó là nguồn chung của mọi người chơi/build.

## Bắt đầu chỉnh giao diện

1. Trong Project, mở `Assets/_AlgoVenture/Features/Entry/Prefabs/PF_EntryScreen.prefab` bằng double-click.
2. Hierarchy chứa `Screen_home`, `Screen_guest`, `Screen_login`, `Screen_register`. Bật root màn cần thiết khi thiết kế để xem bố cục; runtime ScreenRouter sẽ chọn một màn.
3. Chọn GameObject con. Inspector cho biết Image đang dùng sprite nào, TMP Text dùng font nào, RectTransform/VerticalLayoutGroup đang điều khiển vị trí ra sao.
4. Lưu prefab. Play từ project sẽ dùng instance prefab đã lưu. Thay đổi trong Play mode sẽ bị hoàn tác khi Stop; thực hiện chỉnh sửa lâu dài ngoài Play mode.
5. Scene Entry chứa Canvas và instance prefab, không cần kéo từng nút vào scene lại.

Ở starter, EntryFlow/AuthFormView tham chiếu nút/input/chữ qua field `[SerializeField]`. Mở component sẽ thấy dây nối trong Inspector. Khi tạo mới một nút tương tác, cần nối reference vào controller hoặc handler; chỉ có Image là chưa nhận hành vi Button.

## Hai kiểu bố cục

- **Bố cục theo dòng/cột**: VerticalLayoutGroup/HorizontalLayoutGroup điều khiển children; chỉnh padding/spacing/LayoutElement, không cố kéo tọa độ child vì layout sẽ đặt lại. Form starter dùng cách này.
- **Bố cục tự do**: RectTransform anchor/pivot/anchoredPosition điều khiển trực tiếp; phù hợp đảo/hành tinh/board. Art phức tạp nên dùng root riêng, tránh vừa LayoutGroup vừa animation cùng một RectTransform.

Khi một object nằm trong LayoutGroup, animate một child graphic bên trong thay vì tranh quyền kích thước/vị trí với layout. ButtonFeedback hiện chỉ đổi localScale của nút cho phản hồi nhấn, không rebuild layout.

## Tạo prefab dùng lại

1. Đặt một nút từ PF_PrimaryButton hoặc field từ PF_TextInput vào UI đang làm.
2. Chỉnh label/icon/size trong instance. Nếu cùng một loại biến thể được dùng nhiều, tạo Prefab Variant, ví dụ `PF_ConfirmButton` hoặc `PF_DangerButton`.
3. Sửa nền chung ở prefab gốc; sửa nội dung/ngữ cảnh ở variant hoặc instance.
4. Tách component nhỏ khi nó có trách nhiệm riêng. Tránh một MonoBehaviour điều khiển mọi màn, thuật toán, save và API.

## Thêm một tính năng

Tạo `Features/TenTinhNang/{Runtime,Prefabs,Scenes,Art,Data}`. Chỉ thêm assembly mới khi cần ranh giới dependency rõ; một bài học nhỏ có thể nằm trong assembly Learning. Nếu scene cần dịch vụ hệ thống, controller implement `ISceneEntryPoint` và nhận `ApplicationServices`. Đăng ký scene trong AppConfig và Build Settings qua công cụ Editor, không đặt path ở nhiều controller.

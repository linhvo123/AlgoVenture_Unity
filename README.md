# AlgoVenture Unity

Nền tảng dự án hybrid casual cho AlgoVenture, Unity **6000.6.0f1**, Universal 2D/URP, uGUI + TextMeshPro + Input System. Code và asset riêng của game nằm trong `Assets/_AlgoVenture`.

## Chạy lần đầu

Chuẩn bị **Unity Hub**, Editor **6000.6.0f1** theo [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt), tài khoản/license Unity hợp lệ và **Git** có trong `PATH`. Lần mở đầu cần Internet để Unity tải package; NativeGallery được lấy từ Git ở commit đã khóa. [manifest.json](Packages/manifest.json) và [packages-lock.json](Packages/packages-lock.json) đã có trong repository.

1. Clone repository rồi thêm thư mục gốc `AlgoVenture_Unity` vào Unity Hub; đây là thư mục chứa `Assets`, `Packages`, `ProjectSettings`. Mở bằng phiên bản Editor trên.
2. Chờ Package Manager tải dependency và Unity import/compile xong. Scene, prefab và config starter đã được commit. Nếu thiếu asset, chọn **AlgoVenture → Setup → Create missing starter assets**; lệnh giữ nguyên asset đã có.
3. Mở [00_Bootstrap.unity](Assets/_AlgoVenture/App/Scenes/00_Bootstrap.unity), nhấn **Play** và chờ trang chủ xuất hiện.
4. Chọn **Chơi ngay**, nhập tên khách và vào bản đồ. Bản đồ có sáu chủ đề và 34 bài, gồm nhánh Matrix trong Array.
5. Chỉnh UI bằng prefab trong `Assets/_AlgoVenture/Features/Entry/Prefabs` và `Assets/_AlgoVenture/Features/WorldMap/Prefabs`; mở prefab để xem cây GameObject và Inspector. Không cần sửa code để di chuyển khung/nút/chữ.

Chế độ khách và Sandbox chạy cục bộ, không cần Backend hoặc Admin UI. Để đăng nhập, đồng bộ tiến độ và dùng lớp học/xếp hạng, chạy Backend theo phần bên dưới.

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
      WorldMap/           Danh mục 6 chủ đề / 34 bài, view bản đồ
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

## Phạm vi đã làm

Cấu trúc assembly có hướng phụ thuộc rõ ràng; Bootstrap duy nhất; nạp scene bất đồng bộ; truyền service tường minh cho scene; UI editable qua prefab; font Nunito tiếng Việt; import 237 sprite từ bộ Entry/Map đã chuẩn bị; lưu hồ sơ khách + tiến trình + âm thanh với bản sao dự phòng; test cho lưu dữ liệu, prerequisite và validation tài khoản; menu validation và build Windows development.

Home, Login và Map đã được bố trí theo bản web bằng asset Entry/WorldMap và font Nunito, có bố cục ngang/dọc. Mở `01_Entry` để chỉnh Home trong Scene; các form ở `Screen_login`, `Screen_register`, `Screen_guest`. Map nằm ở `02_WorldMap`. Xem [WebVisualLayout.md](Documentation/WebVisualLayout.md) và ảnh trong `Documentation/Previews/*_Web*.png`.

### Đăng nhập và chơi các bài sắp xếp

Chạy Backend theo [README Backend](../AlgoVenture_Backend/README.md) và kiểm tra [API local](http://127.0.0.1:8081/api/health). Unity Editor và bản desktop mặc định gọi Backend tại `http://127.0.0.1:8081`. Để đổi địa chỉ, đặt `BACKEND_URL` trong môi trường khởi chạy Unity hoặc trong `AlgoVenture_Backend/.env` hay `Backend/.env` cạnh project. Unity ưu tiên biến môi trường và lưu địa chỉ vào bản build. Khi chỉ đặt `PORT`, Unity dùng cổng đó trên `127.0.0.1`.

**WebGL.** Chọn **AlgoVenture → Build → Web** để tạo `_Builds/Web`. Sau khi cài dependency của Admin UI, từ thư mục gốc repo Unity chạy lệnh sau rồi mở [game WebGL local](http://localhost:5175). Server phục vụ game và chuyển các request `/api` tới Backend. Nếu Backend dùng cổng khác, đặt `BACKEND_URL` trong terminal chạy server.

```sh
node ../AlgoVenture_AdminUI/algoventure-admin/node_modules/vite/bin/vite.js preview --config Tools/WebGL/vite.config.mjs
```

Để dùng **Đăng nhập bằng Google** trên WebGL, đăng ký chính xác `http://localhost:5175/google-callback.html` làm Authorized redirect URI trong Google Cloud và đặt `GOOGLE_GAME_WEB_REDIRECT_URI` của Backend thành cùng giá trị. Mở game bằng tên máy `localhost` để cửa sổ đăng nhập trả về cùng origin.

**Android.** Với emulator hoặc điện thoại nối USB đã bật USB debugging, chạy `adb reverse tcp:8081 tcp:8081` để game dùng địa chỉ API mặc định. Khi dùng Google, chạy thêm `adb reverse tcp:5175 tcp:5175` và bật server WebGL ở trên để trình duyệt trên thiết bị mở callback local. Với Android Development Build qua Wi-Fi, đặt `SERVER_ADDRESS` của Backend thành IP LAN của máy và khởi động lại Backend. Đặt `BACKEND_URL` thành `http://<IP-LAN>:8081` trong môi trường build Unity. Android Emulator cũng có thể dùng `http://10.0.2.2:8081` trong Development Build khi Backend chạy trên loopback của máy chủ.

**Đăng ký** và **Quên mật khẩu** trong Unity cần SMTP và khóa OTP được cấu hình ở Backend để gửi và xác thực mã. Quên mật khẩu yêu cầu bật `PASSWORD_RESET_ENABLED` ở Backend. Sau khi đăng nhập, mở **Hồ sơ người chơi → Đổi mật khẩu**.

Trên Unity desktop, **Đăng nhập bằng Google** xuất hiện khi Backend đã cấu hình [OAuth client Desktop](../AlgoVenture_Backend/README.md#đăng-nhập-bằng-google). Hoàn tất trên trình duyệt rồi quay lại game. Email đã có tài khoản dùng lại tiến độ. Email mới cần nhập tên đăng nhập, mật khẩu và thông tin cá nhân trước khi vào bản đồ.

Màn đăng nhập nhận email hoặc tên đăng nhập cùng mật khẩu. Tài khoản hiện có đặt tên đăng nhập ở **Hồ sơ người chơi → Tên đăng nhập**.

Tài khoản nhận đề Bubble Sort theo độ khó từ backend. Unity gửi nhật ký trước khi đồng bộ kết quả và gợi ý tiếp theo. Màn kết quả và chuông thông báo trên bản đồ cùng dùng gợi ý đã lưu. **Chơi ngay** khi chưa đăng nhập dùng tiến độ và gợi ý trên thiết bị.

Với tài khoản người học, thẻ **Bài nên chơi tiếp theo** lấy bài và chặng từ
`GET /api/game/me/next-play`. Khi Backend chọn một đề AI, Unity dùng định
danh của đề để nhận đúng bàn chơi. Gợi ý theo lộ trình mở đúng bài và chặng
đã chọn, qua cùng quy trình cấp đề như khi người chơi tự chọn trên bản đồ.

Selection Sort mở khi qua Bubble Sort mức Dễ. Chuông hiện ô mở bài khi người chơi chưa bắt đầu Selection Sort. Bài có demo từng bước và ba mức thử thách, hỗ trợ kéo thả hoặc bấm chọn số rồi bấm ô đích. Với tài khoản, vượt mức Khó của Selection Sort ghi nhận hoàn thành toàn bài trên bản đồ.

Trên bản đồ cá nhân của tài khoản đã đăng nhập, vượt mức Dễ của một bài mở bài đầu tiên của chủ đề kế tiếp. Với bài theo chặng, chỉ cần vượt chặng 1. Với bài có một màn, cần thắng màn đó. Ví dụ, thắng Bubble Sort Dễ mở bài đầu của Danh sách liên kết dù bạn còn bài chưa chơi trong Mảng. Chọn **Xem demo chủ đề mới** ở màn tổng kết để xem hướng dẫn, rồi chọn **Thử sức bài này** để chơi. Các bài còn lại giữ tiến độ thực tế của người chơi.

Mở **Sandbox** từ bản đồ để chạy 36 mô phỏng trên sáu nhóm cấu trúc dữ liệu. Nhóm **Mảng** có thêm năm mô phỏng Matrix. **Thiết lập Sandbox** cho phép chuyển giữa Thử nghiệm, So sánh trên cùng đầu vào và Thử thách dự đoán kết quả. Sandbox chạy cục bộ, dùng được cả khi chơi khách và không ghi tiến trình bài học. Xem [Sandbox.md](Documentation/Sandbox.md) để biết cú pháp dữ liệu và cách tính bộ đếm.

Mở **Xếp hạng** trên bản đồ để xem Top 3, danh sách người chơi và hạng của bạn theo **Tuần này** hoặc **Tất cả**. Bảng xếp hạng yêu cầu tài khoản và dùng dữ liệu từ cùng API với bản web.

Admin, Instructor và Learner dùng chung bản đồ, gameplay, Sandbox, hồ sơ và tiến độ cá nhân. Mục **Lớp học** chỉ hiện với Learner. Admin/Instructor có thể xem bảng xếp hạng học viên nhưng không được tính hạng; tiến độ chơi của họ không được tính vào báo cáo học viên của lớp. Quản lý lớp tiếp tục thực hiện trên Portal.

Instructor có mục **Xem thử bài giao** trên bản đồ: chọn lớp mình phụ trách, rồi chọn minigame hoặc trắc nghiệm (kể cả bản nháp và bài đã đóng, trong lớp chưa lưu trữ). Minigame giữ cấu hình bài giao; năm bài sắp xếp hỗ trợ đầu vào, độ khó và thời gian tùy chỉnh. Lượt xem thử dùng tiến độ tạm trong bộ nhớ, không gửi nhật ký/completion hoặc lưu vào hồ sơ cá nhân. Trắc nghiệm chấm thử theo trọng số ngay trên máy, không tạo bài nộp. Khi trở về bản đồ, tiến độ thật không thay đổi. Đề ngẫu nhiên là một mẫu xem thử, không phải đề đã cấp cho một học viên cụ thể.

### Bài luyện Bubble với simpleKT và TC 70%

Sau khi đăng nhập và chơi minigame Bubble, màn kết quả tự nhận gợi ý từ Backend.
Nút **Chơi lại** mở đúng đề simpleKT chọn khi có lịch sử phù hợp. Mục **Thông báo**
đọc lại đề đã lưu và đặt **Tiếp tục hành trình** theo tiến độ. Lượt ôn được lưu
cùng mã đề và mã đề xuất.

Mục **Thông báo → Bài luyện bổ trợ · AI** cho phép chọn thủ công. Màn hình tải
ngân hàng bài đang mở từ Backend, hiển thị thống kê câu trả lời đầu tiên được
server chấm, và cho phép **Đề xuất cho tôi** hoặc tự chọn bài. Nút **Chơi bài AI
chọn** mở đúng đầu vào của bài được đề xuất; nhật ký giữ `exerciseId` và
`recommendationId` để Backend đối chiếu. Danh sách lấy từ API, không khóa cứng mã
bài trong Unity.

Model hiện dùng lịch sử **minigame Bubble**. Khi thiếu lịch sử, chọn **Chơi
minigame Bubble**, chơi và đồng bộ rồi quay lại. Tự luyện bài bổ trợ vẫn ghi kết
quả nhưng không được tính thay cho lịch sử minigame của model này. Unity không
tạo dự đoán khi AI lỗi hoặc không hỗ trợ dữ liệu; bài luyện thủ công vẫn mở được.

Xác suất hiển thị là khả năng trả lời đúng ở **bước đổi chỗ đầu tiên**, với mục
tiêu chọn bài gần 70%. Thống kê tỷ lệ đúng quan sát được và ước
lượng trên ngân hàng bài được trình bày riêng, không gọi chúng là mức thành thạo.
Model chưa xác nhận chất lượng giữ nhãn **AI thử nghiệm**.

Kiểm tra logic ở `AdaptivePracticeTests`; kiểm tra màn hình, xử lý thiếu lịch sử,
retry và việc truyền định danh vào gameplay thật ở `AdaptivePracticeSceneTests`.
`AdaptivePracticeServerTests` kiểm tra toàn luồng HTTP với model thật, từ tài
khoản mới chưa có lịch sử đến minigame, đề xuất và nhật ký bài bổ trợ. Test chỉ
chạy khi tiến trình Unity có biến môi trường
`ALGOVENTURE_AI_TEST_BACKEND=http://127.0.0.1:18081`; cần Backend tại địa chỉ này
dùng cơ sở dữ liệu riêng cho kiểm thử, bật tính năng `practice` và `adaptive`,
kết nối AI và cho phép tạo tài khoản fixture qua `LEGACY_GAME_REGISTRATION_ENABLED=true`
trên riêng tiến trình test. Test hoàn thành bài được đề xuất và đọc lại số lượt
trả lời đã lưu. Kết quả đường chơi lại từ màn kết quả và Thông báo được ghi
vào `.runtime/adaptive-unity/result-replay-e2e.txt`.

**Array → Matrix** gồm năm bài mở Demo hoặc Thử thách theo thứ tự:

1. **Duyệt theo hàng** (`matrix`): chọn tọa độ, kéo số vào ô, rồi duyệt từng hàng.
2. **Chuyển vị** (`matrix-transpose`): kéo ô A[i][j] sang B[j][i], gồm cả bảng chữ nhật.
3. **Duyệt xoắn ốc** (`matrix-spiral`): từ góc trên trái, theo chiều kim đồng hồ, mỗi ô một lần.
4. **BFS trên lưới** (`matrix-bfs`): Queue, bốn hướng, chi phí mỗi bước bằng 1, hiện đường ngắn nhất.
5. **DFS trên lưới** (`matrix-dfs`): Stack, đi sâu và quay lui; không chấm theo đường ngắn nhất.

Mỗi bài có ba chặng, hướng dẫn ngắn và dùng chung asset Matrix. BFS/DFS dùng cùng các mê cung và xét ô kề theo thứ tự trên → phải → dưới → trái. Demo có lùi/tiến, phát/dừng và tốc độ, không ghi hoàn thành. Thử thách lưu riêng từng bài sau cả ba chặng, qua tiến độ khách hoặc hàng đợi tài khoản chờ máy chủ xác nhận. ID `matrix` được giữ để bảo toàn tiến độ cũ. Nhánh map cong từ Sort sang phải, đi xuống và có năm nút xen kẽ trên desktop; màn hình hẹp cuộn dọc. Backend cần khởi động lại để nạp danh mục và đăng ký bốn bài mới.

Giữ định hướng gameplay/tiến trình học của AlgoVenture. Chỉ thêm SDK hoặc hệ thống monetization khi có yêu cầu sản phẩm cụ thể.

## Redis integration
See [redis.md](redis.md) for the Backend projection flow and opt-in Play Mode contract test. Unity uses Backend HTTP APIs; it never connects directly to Redis.

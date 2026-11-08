# Thêm bài học và vòng lặp hybrid casual

AlgoVenture có **core loop** là thử thách học thuật toán, và **meta loop** là bản đồ mở khóa/tiến trình. Giữ hai phần này độc lập: hoàn thành thử thách mới ghi progress, rồi map đọc progress để mở bài tiếp theo. Không để animation/nút Next tự quyết định rằng người chơi thắng.

## Các lớp cho một bài

```text
LessonDefinition / ScriptableObject   cấu hình: ID, dữ liệu, độ khó, giới hạn
AlgorithmModel (C# thuần)             trạng thái hợp lệ, bước thuật toán, luật kết thúc
LessonController (MonoBehaviour)      nhận input, gọi model, phát thay đổi cho view
BoardView / HUDView                   hình ảnh, số, hiệu ứng, thanh thời gian
ResultView                           trình bày Win/Lose/Retry
ProgressService                      ghi đúng một completion đã được chấp nhận
```

Ví dụ Bubble Sort: Model giữ mảng và luật swap; BoardView hiện các ô; Controller đổi model khi người chơi kéo/bấm; View chạy animation phản ánh thay đổi; Controller kiểm tra hoàn thành rồi mới gọi CompleteLesson("bubble"). Khi chạy online, hoàn thành cần qua API/luật chấp nhận từ server theo thiết kế backend hiện tại; local progress không thay thế server.

## Dữ liệu curriculum

`Features/WorldMap/Data/Curriculum_Main.asset` có 6 chủ đề / 29 lesson ID và prerequisite được copy từ catalog map hiện tại. `CurriculumSeed.json` chỉ là nguồn tạo lần đầu; khi asset đã tồn tại, menu Setup không ghi đè dữ liệu designer chỉnh trong Inspector.

Tất cả lesson bắt đầu với `hasPlayableContent = false`. Bản đồ starter chỉ cho xem danh mục và hiển thị Sắp ra mắt, chưa có nút chơi từng bài. Khi triển khai một lesson thật, thêm controller/prefab/config, nối selection/navigation của map rồi mới bật cờ. Không chỉ bật cờ mà kỳ vọng gameplay tự có.

## Cách thêm Bubble Sort

1. Tạo `Learning/Runtime/Algorithms/Bubble` cho controller/view. Đặt model thuần C# vào Core khi nó cần kiểm thử độc lập hoặc dùng lại ở demo/challenge.
2. Tạo prefab Board/HUD/Result ở `Learning/Prefabs/Bubble`, sprite riêng ở `Learning/Art/Bubble`, config ScriptableObject ở `Learning/Data/Bubble`.
3. Gắn lesson controller vào Learning scene hoặc tạo scene riêng nếu bài cần không gian khác. Khi dùng một Learning scene cho nhiều bài, thêm `LessonLaunchRequest` chứa lessonId/mode/difficulty qua một contract; không giữ lựa chọn bằng string static rải rác.
4. Nối input bằng Input System và event của Button. Dùng layout/animation unscaled cho menu; pause gameplay có thể dùng state riêng thay vì chỉ đổi Time.timeScale.
5. Kiểm thử luật thắng, các bước sai, Retry, tạm dừng/tiếp tục, và ghi completion lặp. Sau đó mới bật entry trên map.

## Ranh giới mở rộng

- Haptics: thêm adapter riêng theo platform, cài đặt bật/tắt; không nhét lời gọi platform vào model thuật toán.
- Analytics: sự kiện semantic như lesson_start/lesson_complete; không gửi email/password/token. Chỉ thêm adapter sau khi xác định đo lường và yêu cầu consent cụ thể.
- Rewarded ads/IAP: giữ ngoài model; cấp quyền lợi chỉ từ kết quả dịch vụ thực đã xác nhận. Không có SDK quảng cáo hoặc tiền tệ giả trong starter này.
- Remote config: cấu hình có version/default, không ghi state của người chơi vào ScriptableObject thiết kế.
- Cloud save: tiến trình theo userId, có migration/conflict policy; guest và account là hai scope riêng. Hành vi ghép progress phải theo yêu cầu backend, không tự ghép khi login.

Những mục trên là hướng mở rộng, chưa phải service đã triển khai. Tập trung port một lesson chạy trọn vòng input → luật → kết quả → save → map trước khi bổ sung hệ thống phụ.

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

Mô hình thuật toán và `LessonRoundSession` nằm trong `AlgoVenture.Core` (`noEngineReferences: true`). Mỗi bài nhận thao tác theo dữ liệu miền như chỉ số ô, đỉnh hoặc nút. Adapter Unity đổi thao tác chạm/kéo thành lệnh và truyền thời gian đã trôi cho lượt chơi khi hoạt động. Core quyết định thao tác hợp lệ, điểm, hết giờ và hoàn thành. Khi người chơi chốt một đỉnh trong Dijkstra, Core cập nhật các khoảng cách và trả về các trạng thái trung gian để Unity phát hoạt ảnh. Lượt chơi có thể chạy ngay cả khi không vẽ khung hình nào.

Có thể biên dịch cùng bộ mã nguồn thành thư viện .NET Standard 2.1 bằng lệnh `dotnet build Standalone/AlgoVenture.Core.csproj`. Một client C# khác có thể tham chiếu project này để dùng các mô hình và luật chơi.

## Thêm bài vào curriculum

1. Định nghĩa trạng thái, bước, lệnh và điều kiện kết thúc trong Core. Kiểm thử thao tác đúng/sai, hết giờ và bước cuối bằng dữ liệu đầu vào cùng thời gian truyền vào.
2. Tạo controller và view trong `Features/Learning`. Controller gọi Core khi nhận lệnh, chuyển kết quả sang giao diện và phát các hiệu ứng. Ghi kết quả lượt khi Core xác nhận hoàn thành để việc rời màn hình trong lúc phát hoạt ảnh vẫn giữ được kết quả.
3. Nối bài vào `LearningSceneEntry` và catalog `Features/WorldMap/Data/Curriculum_Main.asset`. Luồng online dùng phiên thử thách và kết quả xác nhận từ backend. Kiểm tra cả luồng chơi từ bản đồ và từ bài giao nếu bài hỗ trợ cả hai.

## Ranh giới mở rộng

- Haptics: thêm adapter riêng theo platform, cài đặt bật/tắt; không nhét lời gọi platform vào model thuật toán.
- Analytics: sự kiện semantic như lesson_start/lesson_complete; không gửi email/password/token. Chỉ thêm adapter sau khi xác định đo lường và yêu cầu consent cụ thể.
- Rewarded ads/IAP: giữ ngoài model; cấp quyền lợi chỉ từ kết quả dịch vụ thực đã xác nhận. Không có SDK quảng cáo hoặc tiền tệ giả trong starter này.
- Remote config: cấu hình có version/default, không ghi state của người chơi vào ScriptableObject thiết kế.
- Cloud save: tiến trình theo userId, có migration/conflict policy; guest và account là hai scope riêng. Hành vi ghép progress phải theo yêu cầu backend, không tự ghép khi login.

Những mục trên là hướng mở rộng, chưa phải service đã triển khai. Tập trung port một lesson chạy trọn vòng input → luật → kết quả → save → map trước khi bổ sung hệ thống phụ.

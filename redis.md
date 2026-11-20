# Redis — tích hợp Unity

Cập nhật 20/11/2026. Đã hợp nhất bản Redis từ dev vào main bằng fast-forward, không có conflict source Unity. Source nền là main b3f8a13; gameplay, API client và test giữ nguyên bản dev đã nghiệm thu, chỉ cập nhật trạng thái trong báo cáo này.

## Luồng

Unity gửi gameplay qua HTTP API hiện có → Backend xác minh → PostgreSQL lưu điểm chặng/completion/tiến độ và dirty outbox cùng transaction → worker cập nhật Redis Sorted Set → Unity đọc leaderboard qua Backend.

Unity không kết nối Redis, không thêm Redis SDK hoặc credential. PostgreSQL tiếp tục giữ kết quả chính thức. Auth/role/status/attempt không được quyết định từ cache.

## Điểm hiện hành

Main Backend V48 lưu game_stage_scores. Ranking cộng điểm tốt nhất từng người/bài/chặng, lọc thời gian theo kỳ trước MAX; weekly bắt đầu thứ Hai 00:00 Asia/Ho_Chi_Minh. Redis V49 theo công thức này, không tự cộng 100 cho một completion hoặc chuyển tiến độ lịch sử thành điểm chưa được xác minh.

Kết quả chính thức có TimeScore từ Backend; UI/gameplay mới từ main giữ nguyên. Test so điểm bảng hạng với TimeScore đã xác nhận, không hardcode 100.

## Thay đổi trong repo

Thêm Assets/_AlgoVenture/Tests/PlayMode/RedisBackendContractTests.cs và .meta. Test opt-in qua ALGOVENTURE_REDIS_TEST_API đến Backend loopback trên DB riêng:

1. Tạo tài khoản fixture và đăng nhập.
2. Refresh settings/lesson rules qua API thật.
3. Chơi Bubble với thao tác gameplay thật, nộp bài.
4. Xác nhận leaderboard bằng điểm chặng chính thức.
5. Đăng xuất và đăng nhập bằng client mới.
6. Đọc lại completion qua API và đối chiếu TimeScore, Score, sao và tiến độ.

Không thay gameplay hoặc bản offline để thêm Redis. Sandbox giữ offline. Unity refresh cấu hình khoảng 10 giây/focus theo luồng hiện có; invalidation Backend không phải push trực tiếp vào màn hình.

## Kết quả
Edit Mode: 320/320 đạt. Play Mode: 48 đạt, 0 lỗi, 11 bỏ qua theo fixture/điều kiện. Ca live Redis bật: 1/1 đạt, Bubble 1000 điểm và 3 sao; login client mới khôi phục đúng dữ liệu. Ca live Redis tắt thật: 1/1 đạt; worker tự phục hồi outbox khi Redis bật lại, không mất điểm chặng/completion và không restart Backend.

Fixture live lần đầu chạy quá sớm khi seed chưa commit nên leaderboard chưa bật; đã chuẩn bị lại fixture sau commit và chạy đạt. Không dùng kết quả lỗi setup làm nghiệm thu.

Fixture chỉ dùng DB PostgreSQL riêng, không đụng .env/DB gốc. Các file ProjectSettings/font/packages do Editor tự sinh không đưa vào commit Redis.

Báo cáo đầy đủ và cấu hình Redis ở [Backend redis.md](https://github.com/nhatminh1008/AlgoVenture_Backend/blob/main/redis.md). Các client phải dùng cùng phiên bản API Backend trên origin/main; Redis mặc định tắt cho tới khi Backend cấu hình dịch vụ phù hợp.

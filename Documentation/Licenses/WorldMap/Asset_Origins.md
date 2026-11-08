# Nguồn tài nguyên

- `copied-original-svg` và `copied-original-png`: bản sao nguyên byte từ project AlgoVenture. Đường dẫn gốc và SHA-256 từng file được ghi trong manifest/checksums.
- `rasterized-existing-css`: ảnh xuất từ style hiện tại của map trong trình duyệt, loại bỏ chữ động và icon để tách lớp. CSS chọn lọc được lưu trong manifest và bản chụp nguồn ở `90_Reference/Source_Notes`.
- `derived-from-existing-game`: nền đơn sắc, trục đường và các đường SVG được tách theo màu/hình học của màn hiện tại. Không dùng bộ map cũ hoặc asset trong PaidGame.
- `exported-existing-lucide-icon`: icon từ bản `lucide-react` mà game đang cài; giữ `Lucide_LICENSE.txt`.
- `rendered-existing-procedural-audio`: WAV render bằng `renderCue` của game, OfflineAudioContext 48 kHz, stereo PCM16, gain 1.3 và limiter giống game. Không lấy audio ngoài.
- Font Nunito: game dùng họ font này qua Google Fonts. TTF được sao chép từ `https://github.com/google/fonts/tree/main/ofl/nunito`; file variable gốc giữ nguyên, các bản tĩnh được trích từ trục wght. Giữ `Nunito_OFL.txt`.

Không tạo hoặc thay đổi giấy phép cho asset gốc của dự án.

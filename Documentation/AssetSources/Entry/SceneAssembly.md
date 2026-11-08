# Ghép các màn Entry

```text
Canvas
├── BackgroundSolid                 01_Background, stretch full viewport
├── WorldOverlay                    cover theo viewport, tách khỏi stage
└── EntryStage                      căn giữa, fit giữ tỉ lệ
    ├── BrandLogo                   02_Brand
    ├── CharacterScene              03_Character_Scene
    │   ├── Island                  lớp 0
    │   ├── OrbitRing               nền trang trí
    │   ├── PlanetsBehind           lớp 1
    │   ├── Fox                     lớp 2
    │   ├── PlanetsFront            lớp 3
    │   └── Sparks
    ├── WelcomeActions              Chơi ngay; Đăng nhập; Đăng ký
    └── FormPanel                   chỉ hiện khi login/register/guest
        ├── HeadingPlate + TMP title
        ├── BackHomeButton          ArrowLeft + House
        ├── Notice                 tùy tình huống
        ├── Fields                 icon + TMP_InputField + eye button
        ├── ErrorMessage           tăng chiều cao theo nội dung
        ├── SubmitButton           TMP label + ArrowRight hoặc spinner
        └── AccountModeSwitch      TMP label + Button
```

## Stage và responsive

Chọn portrait khi viewport width < 600. Desktop stage cơ sở 1180×720; portrait 390×740. Scale = min(viewportWidth/designWidth, viewportHeight/designHeight). Nếu form có lỗi/thông báo, tăng designHeight vừa phần đáy form: mode login lấy panelHeight+80, các mode còn lại lấy panelTop+panelHeight+40; tối thiểu vẫn là 720/740. Căn stage giữa màn hình. Với Unity, có thể đặt khung EntryStage và áp dụng phép fit này; nền và hoa văn phủ viewport riêng. Kiểm tra lại khi bàn phím ảo thay đổi vùng nhìn.

Mọi tọa độ dưới đây là CSS px, gốc trên trái, Y hướng xuống. Chọn RectTransform anchor/pivot trên trái và đổi dấu Y khi đặt trong Unity.

| Thành phần | Desktop | Portrait |
| --- | --- | --- |
| Logo trang chủ | left 100, top 108, width 430; xoay web -3° | left 30, top 77, width 330 |
| Logo form | left 70, top 115, width 440 | left 30, top 78, width 330; chỉ hiện VENTURE, size 38 |
| CharacterScene trang chủ | top 140, right 65, 520×390 | left -65, top 208, scale .58 quanh top center |
| CharacterScene form | left 25, top 320, scale .8 quanh top center | ẩn |
| WelcomeActions | left 105, top 365, width 420 | left 25, top 470, width 340 |
| Play button | 420×77 | 340×65 |
| Hai nút phụ | gap 12, margin-top 15 | gap 10, margin-top 10 |
| Panel form | right 90, width 450, padding 45 27 20 | left 20, width 350, padding 43 20 17 |
| Panel login | center Y = stageHeight/2 | center Y = stageHeight/2 |
| Panel register | top 94 | top 150 |

Quy tắc login ở cuối auth.css ghi đè top của portrait: `top:50%; transform:translateY(-50%)`, nên form login căn giữa theo chiều dọc trên cả desktop lẫn mobile. Với logo desktop dùng đúng bản Home/Form vì khung thiết kế lần lượt rộng 430/440; kích thước chữ giữ nguyên.

Nội dung panel: tiêu đề nằm ngoài panel ở top -25, left/right 18 (portrait 12), cao tối thiểu 61, xoay web -1°. Ô nhập cao 46, nền bo 12, icon bên trái margin 11. Nhãn 12 px/900, input 16 px/700, placeholder 12 px. Nút mắt 44×42. Submit cao tối thiểu 50, top margin 16 (register 12). Link đổi mode dưới form có margin 10.

Thông số chính xác theo từng kích thước và từng trạng thái lỗi/pending nằm trong LayoutReference.json. Các ảnh ref là bitmap theo viewport, còn PNG sprite là lớp riêng đã pad để giữ bóng.

## CharacterScene và chuyển động

Trong khung 520×390: đảo left 5, bottom -38, 510×165; nhóm cáo left 115, bottom 68, ảnh 285×310 giữ tỉ lệ. Ring left 35, top 20, 450×290, xoay web -12°; portrait top 65, cao 230. Spark lớn left 10/top 0; spark nhỏ right 1/bottom 60. Bóng cáo offset (0,6), màu #36284d22; đảo offset (0,15), #36284d14; hành tinh offset (0,6), #36284d18. Các file SVG/PNG gốc chưa chứa bóng CSS này. Dùng một lớp bóng hoặc material riêng nếu muốn khớp.

Ba hành tinh có khung 138×138. Ellipse chuyển động desktop có tâm (260,165), bán kính (225,145); portrait tâm (260,180), bán kính (225,115). Quỹ đạo chạy 24 giây/vòng; bubble phase 0, tree phase 1/3, graph phase 2/3. Hướng tăng offset-distance theo CSS ellipse; góc 0 ở bên phải, tiến theo chiều kim đồng hồ trong hệ Y-down. Đổi lớp trước/sau cáo tại mốc 50% mỗi vòng. Ring chỉ là chi tiết trang trí, không phải đường đi chuyển động được xoay cùng hành tinh.

Reduced motion tắt animation: giữ offset-distance 0%, 33.333%, 66.666% và z-index auto như nguồn. Ảnh tham chiếu chụp chế độ này để bố cục nhất quán. Sprite PNG không chứa animation. Logo ảnh được xuất chưa xoay, xoay Unity Z +3° để khớp web -3°; ring Unity Z +12°; heading Unity Z +1°. Spinner quay 0.8 giây/vòng, không cần sprite sheet.

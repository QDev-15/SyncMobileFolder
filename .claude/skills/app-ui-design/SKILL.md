---
name: app-ui-design
description: Thiết kế UI/UX cho web (landing page, website, dashboard, web app), app điện thoại và phần mềm máy tính theo quy trình khảo sát, làm mockup bấm được, chờ duyệt, rồi mới code. Dùng khi người dùng muốn thiết kế hoặc làm lại trang/màn hình, làm responsive, chọn màu/chữ/khoảng cách, thêm trạng thái, spinner, skeleton, tiến độ, animation, form, bảng, màn trống, hộp thoại, thông báo, hoặc nhờ đánh giá giao diện. Áp dụng cho HTML/CSS, React, Vue, Blazor, Razor, .NET MAUI, WPF/WinUI, Flutter, React Native, Android và iOS. Không dùng cho logic nghiệp vụ, dữ liệu, build hay slide.
---

# Thiết kế UI cho web, app và phần mềm

Mục tiêu: giao diện bám đúng sản phẩm thật, người dùng luôn biết hệ thống đang làm gì, và bản thiết kế được duyệt trước khi sửa code.

`assets/mau-giao-dien.html` chỉ để người dùng xem trước phong cách. Không đọc và không dùng nó làm khuôn khi thiết kế.

## 1. Quy trình

1. **Khảo sát.** Đọc CLAUDE.md, tài liệu và mockup đã duyệt của dự án; quy định của dự án thắng skill này. Đọc file màu/style, 2-3 màn hiện có, và code quyết định trạng thái (store, view model, service, API). Ghi ra: phong cách đang dùng, các trạng thái có thật, dữ liệu đã có và dữ liệu phải làm thêm. Mockup cũ khác code thì lấy sản phẩm đang chạy làm chuẩn và báo chỗ khác. Dự án mới: xác định ai dùng, việc chính, thiết bị.
2. **Chốt phạm vi.** Liệt kê màn, trạng thái, cỡ màn hình. Chọn phong cách theo thứ tự: người dùng chỉ định, phong cách của dự án, phong cách mặc định ở mục 7. Chỉ hỏi khi câu trả lời làm đổi hướng thiết kế; chi tiết nhỏ tự quyết và nêu giả định. Không thêm tính năng ngoài yêu cầu.
3. **Làm mockup.** Dùng công cụ thiết kế hoặc artifact nếu có, không thì HTML tĩnh trong thư mục tạm. Có mockup cũ thì thêm trang mới, giữ nguyên màn đã duyệt. Mỗi trạng thái quan trọng một màn; web vẽ ít nhất cỡ điện thoại và máy tính. Có chuyển động hoặc nhiều bước thì thêm bản bấm được. Nội dung giống thật, số liệu khớp giữa các màn; không lorem ipsum, không bịa đánh giá hay số liệu bán hàng, thiếu thì ghi [CẦN BỔ SUNG].
4. **Tự kiểm tra.** Dựng ảnh nếu được, nhìn tận mắt, rồi soát mục 9.
5. **Trình duyệt rồi DỪNG.** Đưa link hoặc file, tóm tắt quyết định chính, nói rõ phần nào phải sửa logic, API hay giao thức mới hiển thị được. Chưa duyệt thì không sửa code giao diện, trừ khi đã được bảo làm luôn.
6. **Đưa vào code.** Dùng lại style và component sẵn có; màu mới thành token có tên; không thêm thư viện UI khi chưa hỏi. Build, chạy, chụp màn thật so với mockup. Chưa thử ở đâu thì nói rõ.

## 2. Nguyên tắc chung

- **Màu:** một màu thương hiệu cho hành động chính, còn lại trung tính. Màu trạng thái giữ nghĩa cố định: xanh dương hoặc màu thương hiệu = đang chạy, xanh lá = xong, hổ phách = cần chú ý và hệ thống tự xử lý, đỏ = dừng hoặc xóa, xám = tắt.
- **Chữ:** thử font với tiếng Việt đủ dấu. Phân cấp bằng cỡ và độ đậm; màn công cụ tối đa khoảng 4 cỡ.
- **Khoảng cách, bo góc:** theo một thang cố định.
- **Nút:** mỗi màn hoặc mỗi khối một nút chính. Nhãn là động từ nói đúng việc sẽ xảy ra. Xóa hoặc gỡ thì tách riêng và có xác nhận.
- **Màn trống:** đang thiếu gì, bước tiếp theo, nút để làm.
- **Hộp thoại:** nêu hậu quả cụ thể; nút ghi việc sẽ làm, không ghi "OK".
- **Lời văn:** ngắn, không từ kỹ thuật. Lỗi gồm chuyện gì xảy ra và cách xử lý: "Mất kết nối. Tự thử lại sau 5 giây." Một khái niệm một tên trên mọi màn và nền tảng.
- **Tiếp cận:** vùng chạm từ 44×44; tương phản chữ 4.5:1, chữ lớn và icon 3:1 ở mọi theme; trạng thái luôn có icon hoặc chữ ngoài màu; nút chỉ có icon phải có nhãn đọc màn hình; tắt animation vẫn hiểu được trạng thái.
- **Tránh:** gradient trang trí, emoji thay icon, thẻ lồng trong thẻ, chữ xám nhạt khó đọc.

## 3. Trạng thái và chuyển động

Người dùng phải trả lời được: đang làm gì, còn bao nhiêu, tôi có cần làm gì không. Chỉ vẽ trạng thái có thật.

| Trạng thái | Hình | Lời | Hành động |
|---|---|---|---|
| Tắt / nghỉ | Xám, đứng yên | Bật thế nào | Nút bắt đầu |
| Đang kết nối | Spinner | Đang tìm ai | Huỷ |
| Đang chuẩn bị | Thanh chạy qua lại | Đã xem bao nhiêu | Dừng |
| Đang chạy | Thanh tiến độ thật | x/y, %, mục hiện tại | Dừng |
| Xong | Dấu tích nảy một lần | Kết quả, thời điểm | Bước tiếp theo |
| Tự thử lại | Hổ phách, đếm ngược | Lý do, còn mấy giây, đã giữ gì | Thử lại ngay |
| Lỗi phải xử lý | Đỏ, đứng yên | Lý do, cách sửa | Nút sửa đúng lỗi |
| Đang dừng | Spinner trong nút bị khóa | Đang làm nốt gì | Không |

- **Chọn kiểu báo:** dưới 0,3 giây chỉ phản hồi nút; 0,3-2 giây spinner tại chỗ; trên 2 giây dùng thanh tiến độ. Không biết tổng thì hiện số đã xử lý, không bịa phần trăm hay thời gian còn lại. Nhiều bước thì dùng danh sách bước.
- **Chống nhấp nháy:** trễ 300 ms mới hiện spinner, đã hiện thì giữ ít nhất 600 ms. Việc lặp nền chỉ hiện khi có thay đổi thật. Cập nhật tối đa khoảng 10 lần/giây. Tiến độ không chạy lùi.
- **Thời lượng:** nhấn 100-150 ms; đổi trạng thái 200-350 ms; dấu tích 400-500 ms một lần; vòng spinner 0,8-1 giây.
- Chỉ phần đang làm việc mới chuyển động liên tục. Hướng chạy theo chiều gửi hoặc nhận. Dừng animation khi màn bị ẩn.
- **Nhiều thiết bị:** hai bên nói cùng một việc theo góc nhìn của mình ("Đang gửi" / "Đang nhận"), cùng số x/y. Kiểm tra bên bị động có biết tổng số không. Mất kết nối thì cả hai cùng báo.

## 4. Web

- **Landing page, website:** cần cá tính theo thương hiệu, không bê nguyên phong cách mặc định. Màn đầu nói làm được gì cho ai, một nút chính, hình sản phẩm thật. Mỗi khối trả lời một câu hỏi của khách; không có thông tin thì bỏ. Tránh hàng ba thẻ icon giống nhau, nhãn nhỏ viết hoa trên mọi tiêu đề.
- **Web app, dashboard:** menu bên hoặc trên, tiêu đề trang, nội dung; số quan trọng trước, chi tiết sau.
- **Trang đọc:** một cột 60-75 ký tự, mục lục nếu dài.
- **Responsive:** viết từ cỡ nhỏ lên, kiểm tra ở 360, 768, 1280, 1440 px. Khung tối đa 1120-1280 px, lề 16 px trên điện thoại, 24-32 px ở cỡ lớn. Trên điện thoại cột xếp chồng, bảng cuộn trong khung riêng hoặc thành danh sách. Trang không cuộn ngang, không khóa phóng to, không giấu chức năng sau hover.
- **Tương tác:** đúng thẻ `<a>`, `<button>`, `<dialog>`, `<label>`. Đủ trạng thái thường, hover, focus, nhấn, đang chạy, khóa. Luôn thấy viền focus; đi hết luồng chính bằng Tab, Enter, Esc. Bộ lọc, tab nằm trong URL.
- **Form:** nhãn luôn hiện; chữ ô nhập từ 16 px trên điện thoại; lỗi cạnh ô, giữ dữ liệu đã nhập; chặn gửi hai lần; đúng `type`, `inputmode`, `autocomplete`.
- **Tải và lỗi:** skeleton khi biết trước hình dạng, spinner cho phần nhỏ. Tải lại thì giữ nội dung cũ. Chừa chỗ sẵn để trang không nhảy. Mỗi vùng dữ liệu có đủ đang tải, trống, lỗi kèm Thử lại. Vẽ cả mất mạng, hết phiên, không có quyền, 404. Toast chỉ cho việc đã xong.
- **Bảng:** số căn phải, chữ số đều bề rộng; hành động của dòng luôn thấy; nhiều dòng thì có tìm, lọc, phân trang.
- **Hiệu năng:** animate `transform` và `opacity`; tối đa 2 họ font; ảnh có kích thước và `alt`.

## 5. Điện thoại và máy tính

- **Điện thoại:** vẽ 390×844, thử bề rộng 360 và cỡ chữ hệ thống lớn. Việc chính trong tầm ngón cái. Thanh dưới 3-5 mục, icon kèm chữ. Nút Back đúng. Chừa vùng an toàn; bàn phím không che ô nhập. Xin quyền lúc cần, bị từ chối thì chỉ đường khác. Chạy nền có thông báo cùng lời, cùng số với trong app.
- **Máy tính:** vẽ 1280×800, thử cửa sổ nhỏ nhất và mức phóng 125%, 150%. Cột trái 240-280 px, bên phải là chi tiết. Có hover, focus, phím tắt, Esc. Đường dẫn dùng font đơn cách, rút gọn ở giữa. Đóng cửa sổ khi đang chạy thì nói rõ việc đó tiếp tục hay dừng.
- **Nhiều nền tảng:** dùng chung màu, icon, tên gọi, lời báo, số liệu. Làm riêng bố cục, điều hướng, mật độ, cử chỉ.

## 6. Khi code .NET MAUI

- Một enum trạng thái trong view model; chữ, màu, icon suy ra từ enum. Màu theo cách dự án đang làm; app có Light/Dark thì đủ hai giá trị. `colors.xml` của Android tách riêng với `Colors.xaml`.
- Spinner dùng `ActivityIndicator`, hoặc `GraphicsView` cho vòng tiến độ và đường nối. Đổi trạng thái dùng `FadeToAsync`, `ScaleToAsync`, `TranslateToAsync` (bản cũ không có `Async`). Lặp dùng `Animation.Commit`, gọi `AbortAnimation` khi rời màn.
- Cập nhật từ luồng khác qua `MainThread.BeginInvokeOnMainThread`, có giới hạn tần suất.
- Không đặt `TouchBehavior` và `TapGestureRecognizer` trên cùng phần tử. Nút con trong `SwipeView` có thể không nhận chạm. View native đi qua `ViewHandler<,>`. Màu vẽ bằng C# phải nghe `RequestedThemeChanged`. Danh sách dài dùng `CollectionView`, không đặt trong `ScrollView`.
- Icon font thành chữ lạ ở Release: dọn `obj`, `bin` rồi build lại; hỏi trước nếu dự án cấm tự xóa file.

## 7. Phong cách mặc định

Dùng cho app, phần mềm, web app khi dự án chưa có phong cách riêng: sáng, gọn, thẻ trắng trên nền xám xanh, một màu nhấn đổi theo thương hiệu. Chỉ có giao diện sáng; cần giao diện tối thì thiết kế bộ màu riêng.

| Vai trò | Màu |
|---|---|
| Nền / thẻ | `#f1f5f9` / `#ffffff` |
| Viền thẻ / viền nút phụ | `#e2e8f0` / `#cbd5e1` |
| Chữ chính / nhãn / phụ | `#0f172a` / `#334155` / `#475569` |
| Chữ phụ, chỉ trên nền trắng | `#64748b` |
| Nhấn / hover / nhấn xuống | `#2563eb` / `#1d4ed8` / `#1e40af` |

| Trạng thái | Chữ | Nền nhạt | Viền | Khối đặc |
|---|---|---|---|---|
| Đang chạy | `#1d4ed8` | `#dbeafe` | `#bfdbfe` | `#2563eb` |
| Xong | `#166534` | `#dcfce7` | `#bbf7d0` | `#16a34a` (chỉ đặt icon lớn) |
| Tự xử lý | `#92400e` | `#fef3c7` | `#fcd34d` | `#b45309` |
| Lỗi | `#991b1b` | `#fef2f2` | `#fecaca` | `#dc2626` |
| Tắt | `#475569` | `#e2e8f0` | `#e2e8f0` | `#94a3b8` |

- **Chữ:** Inter, dự phòng `system-ui`. Tên trang 19-21/700, tiêu đề trạng thái 16-18/700, tiêu đề mục 13-15/600, nội dung 13-14, chú thích 12.
- **Kích thước:** khoảng cách 4/8/12/16/20/24/32. Bo góc nút nhỏ 8-10, nút lớn 14, thẻ 12-18, hộp thoại 16. Nút chính điện thoại cao 52, nút máy tính khoảng 36. Thẻ dùng viền 1 px, bóng chỉ cho lớp nổi. Icon nét 2 px.
- **Thẻ trạng thái:** huy hiệu tròn 48-52, tiêu đề, thanh tiến độ cao 8, dòng chi tiết; viền thẻ theo màu trạng thái. App nối hai thiết bị thì vẽ hai ô thiết bị với đường chấm ở giữa.
- **Nhãn trạng thái:** chấm hoặc spinner nhỏ kèm chữ, cùng lời với thẻ. **Danh sách hoạt động:** mục đang chạy ở trên cùng, mục mới trượt vào.

## 8. Đánh giá giao diện có sẵn

Xem màn thật hoặc ảnh chụp, soát theo mục 9, rồi liệt kê vấn đề theo mức ảnh hưởng tới người dùng. Mỗi vấn đề kèm vị trí và cách sửa cụ thể. Chỉ sửa khi được yêu cầu.

## 9. Soát trước khi trình duyệt

- [ ] Mọi trạng thái trong code đều có hình, kể cả lỗi, trống, mất kết nối
- [ ] Mỗi hành động có phản hồi ngay; chờ lâu có Huỷ hoặc Thử lại
- [ ] Không có chữ tràn, bị cắt, chồng nhau; tên dài được rút gọn
- [ ] Số liệu và cách gọi khớp nhau giữa các màn
- [ ] Đạt vùng chạm và tương phản
- [ ] Web: không cuộn ngang ở 360 px, dùng được bằng bàn phím
- [ ] Dữ liệu trên mockup lấy được từ hệ thống, hoặc đã ghi là phải làm thêm

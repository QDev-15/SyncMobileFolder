# Checklist các trường hợp đồng bộ

Cập nhật: 2026-12-31. Bản theo ý tưởng "PC khóa khi chưa có điện thoại", đã chốt.
Trạng thái dựa trên code và test hiện có trong `SyncMobile.Core`. Khi khác `DESIGN.md` thì theo file này.

## Cách hoạt động

| Giai đoạn | Folder trên PC | Hướng đồng bộ |
|---|---|---|
| 1. Chưa kết nối | **Khóa và mã hóa**: không xem, mở, thêm, sửa được, kể cả quản trị máy. Chỉ xóa được bản trên PC | Không có |
| 2. Vừa kết nối | App so với điện thoại, chưa cho dùng | **Chỉ điện thoại → PC** (ngoại lệ duy nhất: N4, có hỏi) |
| 3. Đang kết nối | Mở, dùng bình thường | Hai chiều, mâu thuẫn thì điện thoại thắng |
| 4. Ngắt kết nối | Khóa lại | Không có |

## Ghép đôi và chọn folder

1. PC: bấm "Thêm điện thoại", chọn folder trên máy tính, hiện mã QR (dùng một lần, hết hạn sau 10 phút).
2. Điện thoại quét mã. **Đã từng ghép với PC này**: tiếp tục luôn với folder cũ.
3. **Chưa từng ghép**: chọn một folder có sẵn hoặc tạo folder mới trên điện thoại. Mỗi PC chỉ đi với **một** folder.
4. Sau này đổi được folder trên điện thoại bằng nút "Đổi" (N10).

## Nguyên tắc

1. **Điện thoại là bản gốc.** PC là bản sao, chỉ dùng được khi có điện thoại.
2. Xóa trên PC lúc chưa kết nối **không bao giờ** làm mất file trên điện thoại.
3. Bản thua của PC không mất ngay: thành bản "(xung đột từ PC …)" hoặc vào thùng rác 30 ngày.
4. Đồng bộ **không phải** sao lưu: điện thoại xóa thì PC xóa theo. Muốn giữ riêng thì dùng Sao lưu (nhóm S).
5. Không chắc chắn thì **không xóa**: bỏ qua, báo cho người dùng.

## Tổng quan

| Ký hiệu | Nghĩa | Số lượng |
|---|---|---|
| ✅ | Xong, đã có test | 44 |
| 🟡 | Theo code thì đúng, chưa có test | 2 |
| 🔴 | Chưa xử lý, **có thể mất dữ liệu hoặc lộ file** | 0 |
| ⬜ | Chưa làm, hoặc ít nguy hiểm hơn | 25 |
| ➖ | Chấp nhận, không làm | 3 |
| | **Tổng** | **74** |

## K. Khóa và mã hóa folder PC khi chưa kết nối

Chìa khóa giải mã nằm ở điện thoại, chỉ gửi sang PC khi kết nối và PC chỉ giữ trong RAM.

| # | Tình huống | Cách giải quyết | |
|---|---|---|---|
| K1 | Xem, mở file, kể cả quản trị máy hoặc tháo ổ cứng sang máy khác | Nội dung lưu trên ổ đã mã hóa, PC không có chìa khóa | ⬜ |
| K2 | Thêm, sửa file hoặc folder | Chặn bằng quyền Windows (đã thử: chặn được). Quản trị cố tình thêm thì xử lý như N5 | ⬜ |
| K3 | Xóa | Nút "Xóa bản trên PC" trong app, không cần chìa khóa | ⬜ |
| K4 | Đổi tên, di chuyển folder đang khóa | App không thấy folder thì báo, chọn lại vị trí hoặc chép lại từ điện thoại | ⬜ |
| K5 | App hoặc máy tắt đột ngột khi folder đang mở | Có thể còn file chưa mã hóa trên ổ. App chạy cùng Windows và dọn ngay; file PC đang sửa dở thì giữ bản mã hóa cho N4 | ⬜ |
| K6 | File đang mở trong phần mềm khác lúc bị khóa | Nhắc đóng file, khóa ngay khi file được đóng; có sửa thì hỏi như N4 | ⬜ |
| K7 | Wi-Fi chập chờn vài giây | Chờ 30 giây rồi mới khóa | ⬜ |
| K8 | Ổ không phải NTFS (USB, thẻ nhớ) | Không cho chọn | ⬜ |
| K9 | Lúc đang kết nối, phần mềm hoặc quản trị trên PC đọc file | Chấp nhận: file đang mở thì không mã hóa nào chặn được | ➖ |
| K10 | Gỡ ghép đôi hoặc gỡ app | Đang kết nối: hỏi "giải mã và giữ file" hay "xóa bản trên PC". Không có điện thoại: chỉ xóa được | ⬜ |
| K11 | Gửi chìa khóa sang PC | Chỉ gửi cho máy đã ghép đôi, qua kênh mã hóa. Phải có F1, F3 trước | ⬜ |
| K12 | Mất hoặc hỏng điện thoại | Bản trên PC vẫn khóa, coi như bỏ. Không có mã khôi phục; chỉ lấy lại được từ bản sao lưu | ➖ |
| K13 | Tên file, tên folder | Cũng được giấu | ⬜ |
| K14 | Folder lớn, ổ gần đầy | Giải mã từng file khi mở, không giải mã cả folder | ⬜ |

## N. Lúc vừa kết nối (điện thoại → PC)

| # | Tình huống | Cách giải quyết | |
|---|---|---|---|
| N1 | PC chưa có gì | Chép toàn bộ từ điện thoại | ✅ |
| N2 | PC có dữ liệu từ lần trước | So sánh, chỉ chép phần điện thoại thêm, sửa; phần điện thoại đã xóa thì PC xóa theo (vào thùng rác) | ✅ |
| N3 | PC thiếu file, hoặc cả folder, do bị xóa lúc khóa | Chép lại từ điện thoại. | ✅ |
| N4 | Lần trước PC đang thêm, sửa, xóa thì mất kết nối, chưa gửi xong | PC hiện danh sách file và hỏi "Đồng bộ các thay đổi này sang điện thoại?". **Có**: gửi sang; điện thoại cũng đã đổi file đó thì điện thoại giữ tên gốc, bản PC thành bản xung đột. **Không**: lấy theo điện thoại, bản PC vào thùng rác. Chưa trả lời thì để riêng các file đó, file khác vẫn đồng bộ | ✅ |
| N5 | PC khác điện thoại mà không có trong danh sách chờ | Theo điện thoại, bản PC vào thùng rác và báo | ✅ |
| N6 | Lần đầu ghép, folder chọn trên PC đã có file cá nhân | Không khóa, không đụng các file đó; tạo folder con riêng bên trong để đồng bộ | ✅ |
| N7 | Người dùng xóa nhiều hoặc xóa hết file trên điện thoại | PC xóa theo, bản PC vào thùng rác 30 ngày. Không hỏi | ✅ |
| N8 | App **không đọc được** folder điện thoại (mất quyền, thẻ nhớ lỗi) | Không phải là xóa: dừng đồng bộ và báo lỗi | ✅ |
| N9 | Đổi điện thoại, cài lại app | Ghép đôi mới, folder mới. Folder PC cũ vẫn khóa; lấy lại dữ liệu bằng bản sao lưu (S2) | 🟡 |
| N10 | Đang ghép, người dùng đổi sang folder khác trên điện thoại | Mọi file của folder cũ trên PC vào thùng rác 30 ngày, rồi chép folder mới sang. Các thay đổi PC đang chờ trả lời (N4) cũng bỏ, vì thuộc folder cũ. File ở folder cũ trên điện thoại giữ nguyên | ✅ |

## A. Thêm, sửa, xóa khi đang kết nối

Hai bên có thể đổi cùng một file trước khi kịp đồng bộ, nên vẫn cần đủ các case.

"–" nghĩa là bên đó không đổi gì.

| # | Điện thoại | PC | Cách giải quyết | |
|---|---|---|---|---|
| A1 | Thêm | – | Chép sang PC | ✅ |
| A2 | – | Thêm | Chép sang điện thoại | ✅ |
| A3 | Thêm | Thêm, cùng nội dung | Không làm gì | ✅ |
| A4 | Thêm | Thêm cùng tên, khác nội dung | Điện thoại giữ tên gốc, PC thành bản xung đột | ✅ |
| A5 | Sửa | – | Chép sang PC | ✅ |
| A6 | – | Sửa | Chép sang điện thoại | ✅ |
| A7 | Sửa | Sửa giống hệt | Không làm gì | ✅ |
| A8 | Sửa | Sửa khác | Điện thoại giữ tên gốc, PC thành bản xung đột | ✅ |
| A9 | Xóa | – | Xóa ở PC (vào thùng rác) | ✅ |
| A10 | – | Xóa | Xóa ở điện thoại (vào thùng rác) | ✅ |
| A11 | Xóa | Xóa | Không làm gì | ✅ |
| A12 | Sửa | Xóa | Giữ bản điện thoại, chép lại sang PC | ✅ |
| A13 | Xóa | Sửa | **Xóa theo điện thoại**, bản PC vừa sửa vào thùng rác. | ✅ |

## B. Đổi tên, di chuyển, thư mục

Hiện app hiểu đổi tên là "xóa tên cũ, thêm tên mới".

| # | Tình huống | Cách giải quyết | |
|---|---|---|---|
| B1 | Điện thoại đổi tên, PC không đổi | PC đổi theo | ✅ |
| B2 | PC đổi tên, điện thoại không đổi | Điện thoại đổi theo | ✅ |
| B3 | Điện thoại đổi tên, PC sửa file tên cũ | Lấy tên mới của điện thoại, bản sửa của PC thành bản xung đột | ⬜ |
| B4 | PC đổi tên, điện thoại sửa file tên cũ | Giữ bản của điện thoại, file tên mới của PC cũng được giữ | ✅ |
| B5 | Hai bên đổi cùng một file thành hai tên khác nhau | Lấy tên của điện thoại, bản tên của PC vào thùng rác. Hiện còn lại cả hai file | ⬜ |
| B6 | Hai bên đổi hai file khác nhau thành cùng một tên | Như A4 | ✅ |
| B7 | Điện thoại xóa thư mục, PC vừa thêm file mới vào đó | Giữ file mới, xóa các file còn lại | ✅ |
| B8 | Thư mục rỗng | Không đồng bộ | ➖ |
| B9 | Cùng một tên: bên này là file, bên kia là thư mục | Giữ của điện thoại, của PC đổi tên | ⬜ |

## C. Thay đổi hoặc gián đoạn lúc đang đồng bộ

| # | Tình huống | Hiện tại | Cách giải quyết | |
|---|---|---|---|---|
| C1 | Thêm file trong lúc đồng bộ (bên khởi động) | Lượt sau đồng bộ tiếp | Chỉ ghi nhớ những file đã đồng bộ thật | ✅ |
| C2 | Sửa file trong lúc đồng bộ (bên khởi động) | Lượt sau đồng bộ tiếp | Như C1 | ✅ |
| C3 | File đích bị sửa sau khi quét, trước khi chép đè | Không đè, báo lại, lượt sau xử lý | Kiểm tra lại ngay trước khi ghi hoặc xóa; đã đổi thì để lần sau | ✅ |
| C4 | Mất mạng, app bị tắt giữa chừng | Nối lại thì làm tiếp | Giữ nguyên, thêm test | ✅ |
| C5 | Mất điện, đầy ổ khi đang ghi | File cũ còn nguyên | Ghi vào file tạm, xong mới thay file thật | ✅ |
| C6 | Một file đang bị khóa (ví dụ đang mở trong Word) | Bỏ qua, làm tiếp file khác, báo lại | Bỏ qua file đó, làm tiếp, báo lại | ✅ |
| C7 | File chưa ghi xong (đang quay video, đang tải) | Có thể chép bản dở | Chờ file ngừng thay đổi vài giây | ⬜ |
| C8 | Hai bên cùng bấm đồng bộ | Phiên mới thay phiên cũ, không chạy chồng | Mỗi cặp chỉ một phiên, điện thoại được chạy trước | ✅ |

## D. Chống xóa nhầm hàng loạt

| # | Tình huống | Hiện tại | Cách giải quyết | |
|---|---|---|---|---|
| D1 | File bị xóa hoặc bị ghi đè | Vào thùng rác `.syncmobile/trash` | Thùng rác ở mỗi bên, giữ 30 ngày | ✅ |
| D4 | Bản ghi nhớ bị hỏng | Tự phục hồi; file PC khác thì hỏi như N4 | So thẳng với điện thoại, không tự bỏ bản nào | ✅ |
| D5 | Một folder điện thoại ghép với hai PC | Mỗi cặp ghép có bản ghi nhớ riêng | Mỗi cặp ghép có bản ghi nhớ riêng | ✅ |
| D6 | Gỡ ghép đôi | Lõi đã có, chưa có nút | Không đụng file trên điện thoại; trên PC theo K10 | ✅ |

## E. Tên file và file đặc biệt

| # | Tình huống | Hiện tại | Cách giải quyết | |
|---|---|---|---|---|
| E1 | Điện thoại có cả `Anh.jpg` và `anh.jpg` (Windows coi là một) | Bỏ qua file thứ hai và báo | Chép một file, bỏ qua file còn lại và báo; không xóa trên điện thoại | ✅ |
| E2 | Tên có ký tự Windows cấm, như `12:30.jpg` | Bỏ qua và báo | Bỏ qua và báo; không xóa trên điện thoại | ✅ |
| E3 | Tên quá dài, hoặc tên Windows dành riêng (`CON`, `NUL`) | Bỏ qua và báo (tên quá dài chưa thử) | Như E2 | 🟡 |
| E4 | Tên bản xung đột đã tồn tại | Tự thêm số | Thêm `_(1)`, `_(2)`… | ✅ |
| E5 | Giờ trong tên bản xung đột | Ghi giờ quốc tế, lệch 7 tiếng | Ghi giờ địa phương của máy khởi động | ⬜ |
| E6 | File lớn | Trên 250 MB: bỏ qua và báo | Truyền từng phần, đứt thì nối tiếp | ⬜ |
| E7 | Ngày của ảnh, video | Bị đổi thành ngày chép | Giữ ngày gốc | ⬜ |
| E8 | File rác, file tạm (`Thumbs.db`, `~$…`, `.trashed-…`) | Chép hết | Danh sách bỏ qua | ⬜ |
| E9 | Tên tiếng Việt mã hóa hai kiểu | Coi là hai file | Quy về một kiểu khi so sánh | ⬜ |

## F. Kết nối

| # | Tình huống | Hiện tại | Cách giải quyết | |
|---|---|---|---|---|
| F1 | Máy lạ cùng Wi-Fi kết nối vào | Bị từ chối; mã QR dùng một lần, có hạn | Chỉ nhận máy đã ghép bằng QR/PIN | ✅ |
| F2 | Bên kia gửi đường dẫn trỏ ra ngoài folder (`../…`) | Bị từ chối | Từ chối mọi đường dẫn ra ngoài folder | ✅ |
| F3 | Nghe lén trên mạng | TLS hai chiều, đã thử trên Note 10+ | Mã hóa kênh truyền | ✅ |

## P. Báo tiến độ cho giao diện

| # | Tình huống | Hiện tại | Cách giải quyết | |
|---|---|---|---|---|
| P1 | Đồng bộ nhiều file | Đếm đủ từng file rồi báo xong; không có gì để chép cũng báo xong | Số đã xong / tổng số, tên file, chiều chép | ✅ |
| P2 | Đang nối, không ai sửa gì | Im lặng, không nhấp nháy | Vòng kiểm tra nền chỉ báo khi có thay đổi thật | ✅ |
| P3 | Một file lỗi ở mọi vòng | Báo một lần | Không báo lại khi vẫn là file đó | ✅ |
| P4 | Hai máy cùng xem tiến độ | Cùng một số | Điện thoại gửi tiến độ sang PC (`Op.Progress`) | ✅ |
| P5 | Phân biệt chủ động ngắt và mất kết nối | PC báo riêng `Lost` | Có lời chào cuối là ngắt, không có là mất kết nối | ✅ |
| P6 | Một máy còn bản cũ | Vẫn đồng bộ, chỉ thiếu tiến độ bên PC | PC cũ không hiểu thì điện thoại thôi gửi | ✅ |
| P7 | Bấm Huỷ lúc đang kết nối | Dừng ngay, không báo lỗi | Huỷ được từ bước mở kết nối | ✅ |
| P8 | Đứt giữa lần chép đầu | N4 hỏi cả những file PC vừa nhận từ điện thoại | Bỏ khỏi câu hỏi những file PC chỉ nhận, không sửa | ⬜ |
| P9 | Bấm Ngắt lúc đang quét hoặc đang chép dở | Dừng ở giữa hai tệp, PC báo là ngắt | Cho 2 giây làm nốt, rồi chào PC trước khi đóng; chỉ cắt ngang khi kẹt ở một tệp lớn | ✅ |

## S. Sao lưu và khôi phục (chức năng riêng)

| # | Tình huống | Cách giải quyết | |
|---|---|---|---|
| S1 | Tạo bản sao lưu | Chép sang một folder khác, tách hẳn folder đồng bộ | ⬜ |
| S2 | Khôi phục | Chọn bản sao lưu, chép vào **folder mới** trên điện thoại, không đè file đang có | ⬜ |
| S3 | Điện thoại xóa, sửa file sau khi sao lưu | Bản sao lưu không đổi | ⬜ |
| S4 | Bảo mật bản sao lưu | Phải mở được khi **không còn điện thoại**, nên khóa bằng mật khẩu riêng người dùng đặt lúc sao lưu | ⬜ |

## Thứ tự làm

| Đợt | Mục tiêu | Các mục |
|---|---|---|
| 1 (xong) | Luồng mới, không mất dữ liệu | N1–N9 · C1 C2 C3 C5 · D1 D4 D5 · E4 · F2 · A13, và test cho 8 mục 🟡 |
| 2 (xong phần lõi, còn màn hình) | Ghép đôi an toàn (làm cùng "Thêm điện thoại") | F1 F3 · D6 · C8 |
| 3 | Khóa và mã hóa folder PC | K1–K8 K10 K11 K13 K14 |
| 4 | Sao lưu, khôi phục | S1–S4 |
| 5 | Chạy ổn với file thật | E3 E5 E6 E7 E8 E9 · C7 |
| 6 | Đổi tên thông minh | B3 B5 B9 |

Một mục chỉ được chuyển sang ✅ khi có test chạy đạt.

## Đã chốt với anh Quỳnh

- [x] Đang kết nối: PC thêm, sửa, xóa thì điện thoại theo.
- [x] N4: mất kết nối khi PC đang sửa thì hỏi trước khi gửi sang điện thoại.
- [x] N7, S: đồng bộ theo đúng điện thoại; sao lưu, khôi phục là chức năng riêng, folder riêng.
- [x] Điện thoại: người dùng tự chọn folder qua hộp thoại của Android (SAF), mỗi PC một folder.
- [x] N10: đổi folder trên điện thoại thì PC bỏ hết file cũ và chép folder mới.
- [x] K1: mã hóa để quản trị máy cũng không mở được.
- [x] K12: không có mã khôi phục. Mất điện thoại mà không có bản sao lưu thì bỏ.

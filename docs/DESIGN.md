# SyncMobile — Thiết kế tổng thể (kiến trúc, workflow & UI)

> Tài liệu này viết cho: anh Quỳnh (chủ dự án) và lập trình viên sẽ làm SyncMobile.
> Mục đích: chốt concept, kiến trúc, luồng hoạt động (workflow) và hướng thiết kế UI cho **cả phía PC
> và phía mobile** trước khi viết code. Mọi quyết định còn để ngỏ đều được đánh dấu **[CẦN CHỐT]**.

> **Cập nhật 2026-12-31 — các quyết định mới, thay cho phần nói khác ở bên dưới:**
> - Điện thoại là bản gốc. Folder trên PC bị khóa và mã hóa khi chưa có điện thoại kết nối (phần khóa **chưa làm**).
> - Ghép đôi bằng mã QR, không dùng PIN 6 số.
> - Người dùng tự chọn **một** folder trên điện thoại cho mỗi PC (thay cho tự tạo folder ở §3.1), và đổi được về sau.
> - Chi tiết và trạng thái từng trường hợp: `SYNC-CASES.md`.

---

## 1. Concept (ý tưởng cốt lõi)

SyncMobile cho phép **đồng bộ hai chiều** file/thư mục giữa **điện thoại Android** và **máy tính
Windows**, qua Wi-Fi (nhanh, không dây), trải nghiệm giống **Google Drive cho desktop**:

- Phía PC cài một phần mềm chạy nền. Mỗi điện thoại ghép đôi sẽ xuất hiện như **"một ổ đĩa riêng"**
  trong Windows Explorer.
- **Quan trọng (anh Quỳnh chốt):** đó **KHÔNG phải ổ đĩa ảo thật**. Bên dưới chỉ là **một folder bình
  thường trên ổ cứng PC**, được app **đăng ký** và **ghim vào Explorer** để *trông giống* một ổ đĩa/
  khu vực riêng — đúng cách OneDrive/Google Drive hiển thị một mục riêng trong Explorer. Nhờ vậy
  **không cần driver filesystem** (Dokan/WinFsp), không vướng license, cài đặt nhẹ.
- Mỗi điện thoại kết nối → **một folder sync riêng** trên PC (vd `…\SyncMobile\<Tên điện thoại>\`).
- Lưu trữ: **mirror đầy đủ** — file được tải và giữ thật trên PC (mở nhanh, dùng được offline).

### Vì sao bỏ Bluetooth
Bluetooth Classic chỉ ~1–2 MB/s → quá chậm cho đồng bộ file. Thay bằng:
- **Ưu tiên Wi-Fi LAN (TCP)** khi 2 máy cùng mạng — ~10–100 MB/s.
- **Fallback Wi-Fi Direct** khi không có Wi-Fi chung (dự phòng: hotspot — xem §9).

---

## 2. Kiến trúc tổng thể

```
┌───────────────────────── ĐIỆN THOẠI (Android, .NET MAUI) ─────────────────────────┐
│  UI (chọn folder, ghép đôi, trạng thái sync)                                       │
│  SyncService (nền, foreground service)                                             │
│  ├── SnapshotScanner / DiffEngine / SyncEngine  ← CHUNG (SyncMobile.Core)          │
│  ├── PlatformFileSystem (SAF — Storage Access Framework)                           │
│  └── Transport: LanTcp + LanDiscovery (UDP) / WifiDirect                           │
└───────────────────────────────────────────────────────────────────────────────────┘
                 ▲   Wi-Fi LAN (TCP) ưu tiên  /  Wi-Fi Direct khi không có LAN   ▼
┌───────────────────────── MÁY TÍNH (Windows) ──────────────────────────────────────┐
│  SyncMobile.Agent — app nền (system tray), KHÔNG cần cửa sổ mở suốt                │
│  ├── Cùng SyncMobile.Core (SnapshotScanner/DiffEngine/SyncEngine)                  │
│  ├── PlatformFileSystem (System.IO) + FileSystemWatcher (theo dõi thay đổi)        │
│  ├── ExplorerIntegration (ghim folder vào Navigation Pane + icon)                  │
│  └── Transport: LanTcp + LanDiscovery / WifiDirect                                 │
│  SyncMobile.App (cửa sổ quản lý — WinUI/MAUI-Windows) mở khi cần cấu hình          │
└───────────────────────────────────────────────────────────────────────────────────┘
```

**Dùng chung tối đa:** lõi sync (`SyncMobile.Core`, .NET thuần, không phụ thuộc UI/nền tảng) chạy
y hệt ở cả 2 phía; chỉ `IFileSystem` và `ITransport` có bản triển khai riêng mỗi nền tảng.

**[CẦN CHỐT] Công nghệ phía PC:** hai phương án đều dùng chung Core:
- **(A) .NET MAUI target `net10.0-windows`** — đồng bộ với toàn workspace (đang toàn MAUI), chung
  nhiều code UI với mobile. Tray icon làm qua `H.NotifyIcon` (MIT).
- **(B) WinUI 3 / WPF riêng** — "Windows-native" hơn cho một tray app, nhưng tách khỏi pattern MAUI
  của workspace. → *Em khuyến nghị (A)* để thống nhất, trừ khi anh muốn tray app thuần Windows.

---

## 3. "Hiển thị giống ổ đĩa" trên PC — làm thế nào (không cần driver)

3 mức, từ nhẹ tới giống thật, chọn theo mong muốn:

| Mức | Cách làm | Trông ra sao | Độ khó |
|---|---|---|---|
| 1 | Ghim folder vào **Quick Access** | Mục trong "Quick access" ở sidebar | Rất dễ |
| 2 ⭐ | Đăng ký **Navigation Pane entry** (registry CLSID, như OneDrive) | Một mục riêng có tên + icon điện thoại ở **sidebar trái** Explorer, ngang hàng OneDrive/This PC | Vừa |
| 3 | **Shell Namespace Extension** hiện trong "This PC" như một thiết bị | Hiện trong "This PC" như ổ đĩa/điện thoại cắm USB | Khó (COM) |

**[CẦN CHỐT] — Em khuyến nghị Mức 2** (giống OneDrive nhất, khả thi, không driver). Mức 3 để nâng
cấp sau nếu anh muốn hiện hẳn trong "This PC". Icon dùng hình điện thoại + badge trạng thái sync.

Vị trí folder thật mặc định: `%USERPROFILE%\SyncMobile\<Tên điện thoại>\` — đổi được trong Settings.

### 3.1. Quy tắc đặt tên folder (anh Quỳnh chốt)

Mỗi "cặp sync" gồm **folder phía PC** ↔ **folder phía điện thoại**, hai bên tên khác nhau:

- **Phía PC**: người dùng **tự chọn folder** lúc ghép đôi (§5.1), hoặc để app tạo mặc định
  `%USERPROFILE%\SyncMobile\<Tên điện thoại>\`. Trùng tên → tăng `_(n)`.
- **Phía điện thoại**: khi quét mã kết nối, app **tự tạo** folder đồng bộ, đặt tên theo
  **`<Tên máy tính>_<Ngày tháng>`**. Nếu đã tồn tại → tự tăng hậu tố `_(n)`.
  - Ví dụ: ghép với máy `QUYNH-PC` ngày 30/12/2026 → `QUYNH-PC_2026-12-30`.
  - Quét lại cùng ngày (tạo cặp mới) → `QUYNH-PC_2026-12-30_(1)`, `QUYNH-PC_2026-12-30_(2)`…
  - **[CẦN CHỐT nhỏ]** định dạng ngày: dùng `YYYY-MM-DD` (sắp xếp đẹp, không dính ký tự `/` cấm
    trong tên file) thay cho `DD/MM/YYYY`. Vị trí gốc trên điện thoại: `/storage/emulated/0/SyncMobile/`
    (hoặc folder người dùng chọn qua SAF).

---

## 4. Lõi đồng bộ hai chiều (SyncMobile.Core)

- **Snapshot**: quét folder → danh sách {đường dẫn tương đối, kích thước, thời gian sửa, hash nội dung}.
- **Base snapshot**: lưu trạng thái lần sync thành công gần nhất (file state ẩn trong folder app-data).
- **3-way merge**: so `base↔local` và `base↔remote` để biết *bên nào đổi gì* (thêm/sửa/xóa/đổi tên),
  tránh nhầm "file mới ở A" thành "A đã xóa".
- **Truyền theo chunk** + checksum từng chunk → resume được khi đứt mạng.
- **Xung đột** (cùng file đổi khác nhau 2 bên): **giữ cả hai**, bản xung đột đổi tên
  `tên (xung đột từ <thiết bị> <giờ>).ext`. **Không bao giờ tự ghi đè mất dữ liệu.**
  **Ưu tiên điện thoại** (anh Quỳnh chốt 2026-12-31): bản điện thoại giữ tên gốc, bản PC mang tên xung đột.
- **Xóa**: đồng bộ cả thao tác xóa (có "thùng rác" nội bộ giữ N ngày để chống xóa nhầm — xem §9).

---

## 5. Workflow phía PC (từng bước)

### 5.1. Lần đầu — cài đặt & ghép đôi
1. Cài `SyncMobile` (installer). App khởi động cùng Windows, nằm ở **system tray**.
2. Click tray → "Thêm điện thoại". **Bước này cho người dùng CHỌN FOLDER trước**: chọn một folder
   PC có sẵn để làm nơi đồng bộ, **hoặc** để app tự tạo folder mặc định (xem §3.1). Chọn xong mới
   sang bước tạo mã.
3. App hiện **mã QR + mã PIN 6 số** + tên máy tính (mã đã gắn với folder vừa chọn ở bước 2).
4. Trên điện thoại: mở app → "Kết nối máy tính" → quét QR (hoặc nhập PIN).
5. Hai máy khám phá nhau (UDP broadcast trên LAN), bắt tay, xác thực PIN, trao khóa mã hóa.
6. PC ghim folder đã chọn vào Explorer (Mức 2). Thông báo "Đã kết nối".
   - *Phương án thay thế:* nếu bước 2 bỏ qua (tạo mã ngay), thì sau khi mobile quét, PC **mới** hiện
     hộp thoại "Chọn folder đồng bộ với <tên điện thoại>" — tức chọn folder **sau** khi ghép đôi.
     Cả hai thứ tự đều hỗ trợ; mặc định là chọn-trước-khi-tạo-mã cho rõ ràng.

### 5.2. Hằng ngày — tự động đồng bộ
- Điện thoại vào cùng mạng Wi-Fi → tray tự phát hiện, nối lại, icon chuyển "đang đồng bộ" → "đã đồng bộ".
- Người dùng kéo/thả file vào folder đó trên PC → `FileSystemWatcher` bắt được → đẩy sang điện thoại.
- Người dùng sửa file trên điện thoại → đẩy về PC. Hai chiều, liên tục khi online.
- Không có mạng chung → app gợi ý **Wi-Fi Direct** (hoặc bật hotspot) để nối trực tiếp.

### 5.3. Quản lý
- Cửa sổ chính (mở từ tray): danh sách điện thoại đã ghép, trạng thái từng cái, dung lượng, nhật ký
  sync, nút tạm dừng/đồng bộ ngay, chọn folder nào được sync, gỡ ghép đôi.

### 5.4. Tray menu
`Đồng bộ ngay · Tạm dừng · Mở folder <điện thoại> · Mở cửa sổ quản lý · Cài đặt · Thoát`

---

## 6. Workflow phía Mobile (Android)

1. **Mở app lần đầu** → màn giới thiệu ngắn → cấp quyền (storage/SAF, vị trí mạng).
2. **Kết nối máy tính**: quét QR / nhập PIN hiện trên PC → ghép đôi.
3. **Tự tạo folder đồng bộ**: ngay sau khi ghép đôi thành công, app **tự tạo** folder trên điện thoại
   tên `<Tên máy tính>_<Ngày>` (trùng → `_(n)`, xem §3.1). Đây là folder mirror với folder PC đã chọn.
   - Người dùng vẫn có thể **thêm cặp folder khác** sau đó (chọn folder có sẵn qua SAF `OpenDocumentTree`
     để đồng bộ với một folder PC khác). Mỗi folder = một "cặp sync".
4. **Đồng bộ**: tự động khi cùng mạng; màn chính hiện trạng thái (đang gửi/nhận, %, tốc độ, số file).
5. **Chạy nền**: foreground service + thông báo "SyncMobile đang đồng bộ" để Android không kill.
6. **Khi rời mạng**: tạm dừng, nối lại khi về mạng; hoặc chủ động chọn Wi-Fi Direct.

---

## 7. Thiết kế UI — phía PC

### 7.1. Cửa sổ chính (Quản lý)
```
┌──────────────────────────────── SyncMobile ─────────────────────────────┐
│  [≡]  SyncMobile                                        — □ ✕            │
├──────────────┬───────────────────────────────────────────────────────────┤
│ THIẾT BỊ     │   📱  Galaxy Note10+                     ● Đã đồng bộ      │
│ ● Note10+    │   ───────────────────────────────────────────────────────  │
│ ○ iPad (off) │   Folder PC:  C:\Users\Quynh\SyncMobile\Note10+   [Mở]     │
│              │   Đồng bộ:    2 folder · 1.248 file · 3,4 GB              │
│ + Thêm thiết │   Lần cuối:   2 phút trước                                 │
│   bị          │                                                           │
│              │   [ Đồng bộ ngay ]  [ Tạm dừng ]  [ ⚙ Cấu hình ]  [ Gỡ ]  │
│              │   ───────────────────────────────────────────────────────  │
│              │   Các cặp folder đang đồng bộ:                             │
│              │   ☑ DCIM/Camera        ⇄   \Camera          [Đổi]         │
│              │   ☑ Documents          ⇄   \Documents       [Đổi]         │
│              │   + Thêm cặp folder                                        │
│              │   ───────────────────────────────────────────────────────  │
│              │   Nhật ký:  ↑ báo-cáo.pdf · ↓ IMG_0423.jpg · ⚠ 1 xung đột │
└──────────────┴───────────────────────────────────────────────────────────┘
```

### 7.2. Màn "Thêm thiết bị" (ghép đôi)
```
┌──────────── Thêm điện thoại ────────────┐
│  Quét mã QR này bằng app SyncMobile     │
│  trên điện thoại:                       │
│            ┌───────────┐                │
│            │ ▓▓ QR  ▓▓ │                │
│            └───────────┘                │
│  Hoặc nhập mã:   4 2 7 9 1 3            │
│  Máy tính này:   QUYNH-PC               │
│            [ Hủy ]                       │
└──────────────────────────────────────────┘
```

### 7.3. Trong Explorer (Mức 2 — sidebar)
```
> ☁ OneDrive
> 📱 Note10+ (SyncMobile)   ← mục được ghim, mở ra là folder thật
> 💻 This PC
```
Icon có badge: ✔ đã đồng bộ · ↻ đang đồng bộ · ⏸ tạm dừng · ⚠ lỗi/xung đột.

---

## 8. Thiết kế UI — phía Mobile (Android)

### 8.1. Màn chính (Trang chủ)
```
┌──────── SyncMobile ────────┐
│ Máy tính                   │
│ ┌────────────────────────┐ │
│ │ 💻 QUYNH-PC    ● Online │ │
│ │ Đã đồng bộ · 2 phút    │ │
│ │ ↑12  ↓3  · 3,4 GB      │ │
│ └────────────────────────┘ │
│                            │
│ Folder đang đồng bộ         │
│ ☑ DCIM/Camera      ⇄ ✔    │
│ ☑ Documents        ⇄ ↻    │
│ ☑ Download         ⇄ ✔    │
│ + Thêm folder              │
│                            │
│ [ Đồng bộ ngay ]           │
│                            │
│  ⌂ Trang chủ  ⚙ Cài đặt   │
└────────────────────────────┘
```

### 8.2. Màn "Kết nối máy tính"
```
┌──── Kết nối máy tính ────┐
│  [ 📷 Quét mã QR ]        │
│  ───────  hoặc  ───────   │
│  Nhập mã 6 số từ máy tính:│
│      [_][_][_][_][_][_]   │
│      [ Kết nối ]          │
└───────────────────────────┘
```

### 8.3. Trạng thái & màu
- ✔ xanh = đã đồng bộ · ↻ xanh dương (xoay) = đang đồng bộ · ⏸ xám = tạm dừng · ⚠ cam = xung đột/lỗi.
- Trạng thái luôn kèm **chữ**, không chỉ dựa màu (quy tắc UI của workspace).

---

## 9. Các tình huống đặc biệt

- **Xóa nhầm**: file bị xóa chuyển vào "thùng rác" nội bộ của app giữ N ngày (mặc định 30) trước khi
  xóa hẳn ở bên kia → chống mất dữ liệu do xóa nhầm/xung đột xóa-sửa.
- **Xung đột xóa ↔ sửa**: một bên xóa, bên kia sửa → **giữ bản đã sửa** (ưu tiên dữ liệu), báo người dùng.
- **Không cùng mạng**: thử Wi-Fi Direct; nếu bất ổn (Android↔Windows P2P khó) → hướng dẫn **bật hotspot**
  điện thoại cho PC nối vào, rồi chạy LAN như bình thường (tin cậy hơn).
- **File đang mở/khóa**: bỏ qua, thử lại lượt sau (không làm hỏng sync cả folder).
- **File lớn**: truyền theo chunk, hiện tiến độ, resume khi đứt.

---

## 10. Bảo mật
- Ghép đôi bằng **PIN/QR** (chống thiết bị lạ trong cùng mạng).
- Kênh truyền **mã hóa** (TLS tự ký trao khóa lúc ghép đôi, hoặc Noise/libsodium — chốt ở thiết kế protocol).
- Chỉ thiết bị đã ghép đôi mới kết nối lại được (lưu khóa thiết bị).

---

## 11. Lộ trình (cập nhật theo concept mới)

- **GĐ 0** — Skeleton: solution + 3 project (Core, Core.Tests, app MAUI multi-target Android+Windows).
- **GĐ 1** — Lõi sync + LAN + mirror hai chiều chạy thật; ghép đôi PIN; folder PC + ghim Explorer (Mức 2);
  chọn folder mobile (SAF). Test lõi bằng xUnit trên fs ảo.
- **GĐ 2** — Tự động theo dõi thay đổi (FileSystemWatcher/FileObserver), chạy nền; Wi-Fi Direct/hotspot.
- **GĐ 3** — Mã hóa, thùng rác/khôi phục, nhật ký, Settings, icon/badge trạng thái, cửa sổ quản lý hoàn chỉnh.

---

## 12. Các điểm [CẦN CHỐT] tổng hợp (chờ anh Quỳnh)
1. **PC dùng .NET MAUI (net10.0-windows)** như khuyến nghị, hay WinUI/WPF riêng? (§2)
2. **Mức "hiển thị giống ổ đĩa"**: Mức 2 (sidebar như OneDrive) như khuyến nghị, hay cần Mức 3 (hiện
   trong "This PC")? (§3)
3. Vị trí folder mặc định `%USERPROFILE%\SyncMobile\<tên>` có hợp lý không? (§3)
4. Thùng rác giữ 30 ngày có hợp lý không? (§9)

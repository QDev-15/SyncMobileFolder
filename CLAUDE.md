# CLAUDE.md — SyncMobile

Hướng dẫn cho Claude Code khi làm việc trong dự án này. Kế thừa quy tắc toàn cục của anh Quỳnh
(trả lời tiếng Việt, gọi "anh Quỳnh"/"Claude", **không tự ý xóa file**, **không tự commit code**).

## Dự án là gì

App **đồng bộ folder hai chiều** giữa điện thoại **Android** và máy tính **Windows**, qua **Wi-Fi LAN**
(không Bluetooth vì quá chậm). Mỗi điện thoại ghép đôi đi với **một** folder thật trên PC, lưu đầy đủ file.

Ý tưởng anh Quỳnh đã chốt (khác `DESIGN.md` thì theo đây và `SYNC-CASES.md`):

- **Điện thoại là bản gốc.** Vừa kết nối: chỉ điện thoại → PC. Đang kết nối: hai chiều, mâu thuẫn thì điện thoại thắng
  (bản PC giữ lại thành bản xung đột hoặc vào thùng rác 30 ngày).
- PC đang sửa mà mất kết nối: lần sau **hỏi** có gửi sang điện thoại không (case N4).
- Chưa có điện thoại kết nối: folder PC bị **khóa + mã hóa**, quản trị máy cũng không mở được, chỉ xóa được.
  **CHƯA LÀM (đợt 3)**; hiện folder PC vẫn mở bình thường.
- Mất điện thoại thì bỏ, **không có mã khôi phục**. Sao lưu/khôi phục là chức năng riêng, folder riêng (chưa làm).
- Ghép đôi: quét QR trên PC. Đã từng ghép thì tiếp tục luôn; chưa thì chọn **một** folder có sẵn hoặc tạo mới (SAF).
- Đổi folder trên điện thoại: file cũ trên PC vào thùng rác, rồi chép folder mới (case N10).
- UI phải bám mockup.

- Thiết kế đầy đủ (kiến trúc + workflow + UI): `docs/DESIGN.md`.
- Checklist mọi trường hợp đồng bộ + trạng thái (ưu tiên điện thoại): `docs/SYNC-CASES.md` — cập nhật mỗi khi sửa lõi.
- Mockup UI trực quan (canvas Design): https://claude.ai/artifact/3PuBhJrw6GHd7SokCkyW9D
- Quy tắc đặt tên folder, truyền tải, bảo mật: xem `docs/DESIGN.md` §3.1, §2, §10.

## Kiến trúc & cấu trúc thư mục

```
SyncMobile.Core/          .NET thuần (net10.0), KHÔNG phụ thuộc MAUI — dùng chung cho mọi nền tảng.
  Models/                 FileEntry, FolderSnapshot
  Abstractions/           IFileSystem (+ FileStat)
  FileSystems/            PhysicalFileSystem (System.IO), InMemoryFileSystem (test)
  Diff/                   SnapshotScanner (quét+hash SHA-256), DiffEngine (base↔current)
  Sync/                   SyncSession (một lần kết nối), SyncProgress (báo tiến độ), SyncPlanner (TRÁI TIM), SyncExecutor, SyncEndpoint, PairStore, PcFolder
  Security/               DeviceKey (khóa riêng của máy), SecureChannel (TLS hai chiều, so vân tay)
  Protocol/               PcHost (phía PC), PhoneLink (phía điện thoại), PairRegistry, Frame/Op, Payload, SnapshotJson+SnapshotStore, SyncServer/SyncClient (RPC),
                          NetworkSync (mở phiên qua mạng), Transport (TCP + LanDiscovery UDP), Pairing
SyncMobile.Core.Tests/    xUnit — 128 test, PHỦ planner + end-to-end + TCP loopback + conflict + báo tiến độ.
SyncMobile.Cli/           Console chạy lõi trên folder thật (serve/sync/scan). CHẠY ĐƯỢC NGAY trên PC.
SyncMobile/               App MAUI, một dự án, hai giao diện khác nhau (csproj loại file theo nền tảng):
  Android                 MainPage, Phone/ (ScanPage, ChooseFolderPage), ViewModels/HomeViewModel, Services/SyncService,
                          Platforms/Android/Storage/ (SafFileSystem, SafPairStore, FolderPicker), SyncForegroundService
  Windows                 DesktopPage, Desktop/PairingViewModel (hộp QR), ViewModels/DashboardViewModel, Services/PcSyncService
  Chung                   App, MauiProgram (DI), Services/DeviceIdentity, Services/ProgressFeed (giãn nhịp, chống nhấp nháy),
                          ViewModels/ActivityItem, ViewModels/SyncText (lời báo + số kiểu Việt),
                          Controls/ (StatusBadge, LinkTrack, SyncBar, SpinnerView, PulseView; hoạt ảnh đi qua MotionView)
```

**Nguyên tắc thiết kế đẹp đã dùng**: lõi không biết mạng; `IFileSystem` trừu tượng hoá folder;
`SyncPlanner` thuần tuý (test kỹ); phía mạng chỉ là bản dựng khác của cùng luồng (manifest → plan →
truyền tệp → commit base). Phía chủ động (initiator) lái, phía bị động (SyncServer) phục vụ; sau phiên
cả hai chốt cùng một base đã hội tụ.

## Trạng thái (cập nhật 2027-01-01)

### ✅ Xong và đã kiểm chứng
- **Lõi**: đợt 1 và phần lõi đợt 2 trong `SYNC-CASES.md`. **128/128 test đạt**; tên test bắt đầu bằng mã case.
- **App Windows**: đã chạy thật. Hiện QR, ghép đôi bằng nội dung đọc từ QR, đồng bộ hai chiều, danh sách hoạt động,
  gỡ ghép đôi. Phía điện thoại trong lần thử này là `SyncMobile.Cli`, không phải điện thoại thật.
- **Lõi mạng trên Note 10+ (Android 12)**: ghép + đồng bộ hai chiều qua TLS, bằng màn hình tạm cũ và folder riêng của app.

- **App Android mới trên Note 10+**: quét QR bằng camera, chọn folder qua SAF, đồng bộ lần đầu với app Windows (mới thử 1 file, hash khớp).
- **Bộ cài Windows**: `installer/build.ps1` tạo `artifacts/SyncMobile-Setup-1.0.exe` (khoảng 80 MB, kèm .NET). App trong gói đã mở được;
  chưa thử chạy chính bộ cài.

- **Giao diện trạng thái mới** (kết nối, kiểm tra, tiến độ, xong, mất kết nối, đếm ngược, ngắt; thông báo nền): đã đi hết vòng giữa
  app Windows và máy ảo Android 16, 400 file khớp hash. Chưa chạy trên Note 10+.

### 🟡 Đã viết, CHƯA thử kỹ
- Trên điện thoại: sửa/xóa/đổi tên qua `SafFileSystem`, đổi folder (N10), chạy nền khi tắt màn hình, tự nối lại.
- Khóa chiều dọc trên Android: sửa sau lần cài gần nhất, chưa có trên máy.
- Hộp hỏi N4 trên PC: lõi có test, nhưng chưa bấm thử trên giao diện.

### ⬜ Còn lại
- Đợt 3: khóa + mã hóa folder PC. Đợt 4: sao lưu/khôi phục. Đợt 5: file đặc biệt. Đợt 6: đổi tên thông minh.
- File trên 250 MB (hiện đọc cả file vào RAM, chưa cắt chunk và chưa tiếp tục khi đứt).
- PC đổi địa chỉ IP thì điện thoại chưa tự tìm lại; ghim folder vào Explorer; chạy nền ở khay hệ thống; Wi-Fi Direct/hotspot.

### ⚠️ Môi trường
- Đĩa: 2027-01-01 C còn khoảng 26 GB, D khoảng 59 GB. Kiểm tra trước khi build MAUI.
- .NET SDK 11 nằm ở `%LOCALAPPDATA%\Microsoft\dotnet`, không có trong PATH: đặt `DOTNET_ROOT` và gọi `dotnet.exe` ở đó.
  Lõi, test và CLI dùng `dotnet` 10 bình thường.
- Build Android phải thêm `"-p:AndroidSdkDirectory=$env:LOCALAPPDATA\Android\Sdk"` (SDK trong Program Files thiếu API 37).
- Chạy thử app Windows cạnh bản đã cài (chỉ bản Debug): đặt `SYNCMOBILE_PORT` và `SYNCMOBILE_DATA`,
  nếu không app thử sẽ ghi vào danh sách ghép đôi thật.
- `NUGET_PACKAGES` (biến User) trỏ tới `D:\NuGetPackages`, nhưng phiên chưa nạp biến này sẽ dùng `C:\Users\<user>\.nuget\packages`.
- PC nghe cố định cổng **45500**. Chỉ mở một cửa sổ app; đóng app trước khi build Windows.
- `AppShell.xaml` là file thừa của template, không ai dùng.

## Git
- Kho: https://github.com/QDev-15/SyncMobileFolder.git, nhánh `master`. Gốc kho là folder `syncmobile`,
  không đưa các dự án khác trong `Mobile` vào.
- Không đưa lên: file build, APK/AAB, khóa ký (`.gitignore`).

## Lệnh hay dùng

```bash
# Build + test lõi (nhẹ, offline được vì NuGet đã cache ở D)
dotnet build SyncMobile.Core/SyncMobile.Core.csproj -c Debug
dotnet test  SyncMobile.Core.Tests/SyncMobile.Core.Tests.csproj -c Debug

# Chạy thử đồng bộ 2 folder thật trên PC (2 cửa sổ terminal):
dotnet run --project SyncMobile.Cli -- serve "D:\path\B" --port 45500 --name PhoneSim
dotnet run --project SyncMobile.Cli -- sync  "D:\path\A" --code "MÃ_SERVE_IN_RA" --name Phone --watch 60
dotnet run --project SyncMobile.Cli -- scan  "D:\path\A"

# Bộ cài Windows (cần Inno Setup 6, khoảng 5 phút):
powershell -ExecutionPolicy Bypass -File installer/build.ps1

# Build MAUI (kiểm tra dung lượng đĩa và $env:NUGET_PACKAGES trước):
dotnet build SyncMobile/SyncMobile.csproj -f net11.0-android -p:EmbedAssembliesIntoApk=true   # cờ này cần khi cài bằng adb
dotnet build SyncMobile/SyncMobile.csproj -f net11.0-windows10.0.19041.0
```

## Quy ước
- Lõi (`SyncMobile.Core`) giữ THUẦN .NET, không kéo MAUI/UI vào — để test được và chạy mọi nơi.
- **Điện thoại là bản gốc.** Vừa kết nối: chỉ điện thoại → PC (trừ thay đổi PC chưa kịp gửi, phải HỎI). Đang kết nối: hai chiều.
- PC mất mạng phải gọi `LocalEndpoint.RecordUnsent()` TRƯỚC khi khoá folder (SyncServer tự làm).
- UI trả lời câu hỏi N4 bằng `PairStore.Answer(...)` trên CÙNG đối tượng `PairStore` mà phiên đang dùng.
- "Không đọc được" không bao giờ được coi là "đã xoá" (`FolderUnavailableException`, `FolderSnapshot.Unreadable`).
- Mọi logic đồng bộ rủi ro cao phải có test trong `SyncMobile.Core.Tests` trước khi tin là đúng.
- Đường dẫn trong snapshot luôn tương đối + chuẩn hoá '/'. So path bằng Ordinal (đúng cho cả 2 OS).

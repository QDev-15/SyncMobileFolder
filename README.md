# SyncMobile

Đồng bộ folder **hai chiều** giữa điện thoại **Android** và máy tính **Windows** qua **Wi-Fi** cùng mạng.
Ghép đôi bằng mã QR, kênh truyền mã hóa. Điện thoại là bản gốc: khi hai bên mâu thuẫn, bản trên điện thoại được giữ.

> Đang phát triển. Giao diện Android mới chưa được thử trên máy thật; khóa folder PC và sao lưu chưa làm.

## Dự án con

| Dự án | Vai trò | Trạng thái |
|---|---|---|
| `SyncMobile.Core` | Lõi đồng bộ + mạng (thuần .NET, dùng chung) | ✅ xong, build sạch |
| `SyncMobile.Core.Tests` | 117 test xUnit (theo mã case trong docs/SYNC-CASES.md) | ✅ 117/117 đạt |
| `SyncMobile.Cli` | Chạy đồng bộ folder thật trên PC (serve/sync/scan) | ✅ chạy thật OK |
| `SyncMobile` | App MAUI (Android + Windows) — giao diện | Windows ✅ chạy thật · Android 🟡 build được, chưa thử trên máy |

## Chạy thử nhanh (trên PC, 2 terminal)

```bash
dotnet run --project SyncMobile.Cli -- serve "D:\ThuMucB" --port 45500 --name PC
dotnet run --project SyncMobile.Cli -- sync  "D:\ThuMucA" --code "MÃ_IN_Ở_CỬA_SỔ_SERVE" --name DienThoai --watch 60
```

Chi tiết kiến trúc, workflow, thiết kế UI: [`docs/DESIGN.md`](docs/DESIGN.md).
Hướng dẫn cho Claude + trạng thái đầy đủ: [`CLAUDE.md`](CLAUDE.md).
Mockup giao diện: https://claude.ai/artifact/3PuBhJrw6GHd7SokCkyW9D

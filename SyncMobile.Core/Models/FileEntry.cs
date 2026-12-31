namespace SyncMobile.Core.Models;

/// <summary>
/// Một tệp trong snapshot: đường dẫn tương đối (đã chuẩn hoá '/'), kích thước, thời gian sửa
/// (Unix mili-giây, UTC) và hash nội dung (SHA-256 hex). Hash là cơ sở phát hiện thay đổi;
/// ModifiedUnixMs chỉ dùng để quyết định bên thắng khi xung đột.
/// </summary>
public sealed record FileEntry(string Path, long Size, long ModifiedUnixMs, string Hash);

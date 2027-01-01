namespace SyncMobile.Core.Sync;

public enum SyncPhase { Scanning, Syncing, Done }

/// <summary>
/// Tiến độ của lượt đang chạy, để hai máy cùng hiện một con số. Scanning: Done = số tệp đã xem, chưa biết
/// tổng. Syncing: đã xong Done trên Total tệp, đang làm Path. Done: hai bên đã khớp.
/// </summary>
/// <param name="ToPc">Chiều của tệp đang làm: điện thoại → PC, hoặc ngược lại.</param>
/// <param name="Copying">Đang chép nội dung; false khi chỉ xoá hoặc đổi tên.</param>
public sealed record SyncProgress(SyncPhase Phase, int Done = 0, int Total = 0, string Path = "", bool ToPc = true, bool Copying = true, long Size = 0);

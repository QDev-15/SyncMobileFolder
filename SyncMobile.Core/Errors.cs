namespace SyncMobile.Core;

/// <summary>Tệp đã thay đổi so với lúc quét. Bỏ qua, lần sau xử lý lại.</summary>
public sealed class FileChangedException(string path)
    : IOException($"Tệp '{path}' vừa thay đổi, để lần sau.");

/// <summary>Đường dẫn trỏ ra ngoài folder, hoặc tên mà hệ điều hành này không nhận.</summary>
public sealed class UnsafePathException(string path, string reason)
    : IOException($"Đường dẫn '{path}' không dùng được: {reason}.");

/// <summary>Không đọc được folder gốc. Phải dừng cả phiên, tuyệt đối không coi là folder trống.</summary>
public sealed class FolderUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Lỗi của riêng MỘT tệp: bỏ qua tệp đó và làm tiếp. Mất kết nối thì không dùng lỗi này.</summary>
public sealed class SyncFileException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Không được phép bắt đầu phiên (sai loại thiết bị, folder chưa ghép mà đã có file…).</summary>
/// <param name="phoneFolderReplaced">Cách sửa là chọn lại folder trên điện thoại.</param>
public sealed class SyncRefusedException(string message, bool phoneFolderReplaced = false) : Exception(message)
{
    public bool PhoneFolderReplaced { get; } = phoneFolderReplaced;
}

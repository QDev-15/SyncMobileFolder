namespace SyncMobile.Core.Abstractions;

/// <summary>Thông tin ngắn của một tệp: kích thước và thời gian sửa (Unix ms, UTC).</summary>
public readonly record struct FileStat(long Size, long ModifiedUnixMs);

/// <summary>
/// Trừu tượng hoá một "folder gốc" để lõi đồng bộ không phụ thuộc nền tảng. Mọi đường dẫn là
/// TƯƠNG ĐỐI so với gốc và đã chuẩn hoá '/'.
///
/// Các thao tác thay đổi đều nhận <c>expected</c> = trạng thái tệp lúc quét. Tệp đã khác đi thì ném
/// <see cref="FileChangedException"/> và KHÔNG đụng vào tệp. Bản bị xoá/ghi đè luôn vào thùng rác.
/// </summary>
public interface IFileSystem
{
    /// <summary>
    /// Danh sách tệp (đệ quy). Ném <see cref="FolderUnavailableException"/> nếu không đọc được folder
    /// gốc: "không đọc được" không được hiểu nhầm thành "đã xoá hết".
    /// </summary>
    IReadOnlyList<string> ListFiles();

    bool Exists(string path);
    FileStat Stat(string path);
    Stream OpenRead(string path);

    /// <summary>Ghi trọn tệp (ghi tạm rồi mới thay). expected = null: tệp phải chưa tồn tại.</summary>
    void Write(string path, Stream content, FileStat? expected);

    void Delete(string path, FileStat expected);

    /// <summary>Đổi tên/di chuyển. Đích phải chưa tồn tại.</summary>
    void Move(string from, string to, FileStat expected);

    /// <summary>Tạo folder gốc nếu chưa có (chỉ dùng cho PC, là bên giữ bản sao).</summary>
    void EnsureRoot();

    /// <summary>Dọn bản trong thùng rác cũ hơn <paramref name="maxAge"/>.</summary>
    void PurgeTrash(TimeSpan maxAge);
}

using System.Security.Cryptography;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Diff;

/// <summary>Quét một IFileSystem thành FolderSnapshot, tính hash SHA-256 nội dung từng tệp.</summary>
public static class SnapshotScanner
{
    /// <param name="known">Lần quét trước: tệp có cùng cỡ và giờ sửa thì dùng lại hash, khỏi đọc lại nội dung.</param>
    /// <param name="onFile">Gọi trước mỗi tệp với số tệp đã xem xong.</param>
    public static FolderSnapshot Scan(IFileSystem fs, FolderSnapshot? known = null, Action<int>? onFile = null)
    {
        var entries = new List<FileEntry>();
        var unreadable = new List<string>();
        foreach (var path in fs.ListFiles())
        {
            onFile?.Invoke(entries.Count + unreadable.Count);
            try
            {
                var stat = fs.Stat(path); // lấy TRƯỚC khi đọc: sửa trong lúc đọc sẽ lộ ra ở bước kiểm tra lại
                if (known?.Get(path) is { } k && k.Size == stat.Size && k.ModifiedUnixMs == stat.ModifiedUnixMs)
                {
                    entries.Add(k);
                    continue;
                }
                using var s = fs.OpenRead(path);
                entries.Add(new FileEntry(path, stat.Size, stat.ModifiedUnixMs, Hash(s)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unreadable.Add(path); // có tồn tại nhưng không đọc được: KHÔNG được coi là đã xoá
            }
        }
        return new FolderSnapshot(entries, unreadable);
    }

    public static string Hash(Stream content)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(content));
    }

    public static string HashBytes(byte[] data)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(data));
    }
}

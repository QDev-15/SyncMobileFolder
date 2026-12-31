namespace SyncMobile.Core;

/// <summary>
/// Chuẩn hoá đường dẫn tương đối: luôn dùng dấu '/', bỏ dấu đầu/cuối.
/// Dùng chung để so khớp path giữa Windows ('\') và Android ('/').
/// </summary>
public static class PathUtil
{
    public static string Normalize(string path)
        => path.Replace('\\', '/').Trim('/');

    /// <summary>Tách thư mục cha (kèm '/'), tên tệp, phần gốc tên (stem) và phần mở rộng (ext, kèm '.').</summary>
    public static (string Dir, string Stem, string Ext) Split(string path)
    {
        var p = Normalize(path);
        var slash = p.LastIndexOf('/');
        var dir = slash >= 0 ? p[..(slash + 1)] : string.Empty;
        var name = slash >= 0 ? p[(slash + 1)..] : p;
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;
        var ext = dot > 0 ? name[dot..] : string.Empty;
        return (dir, stem, ext);
    }

    private static readonly HashSet<string> WindowsReserved = new(
        new[] { "CON", "PRN", "AUX", "NUL" }
            .Concat(Enumerable.Range(1, 9).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Chặn đường dẫn trỏ ra ngoài folder hoặc vào thư mục trạng thái. Với Windows còn chặn tên mà
    /// Windows không nhận (nếu cứ ghi, Windows âm thầm ghi sang tên khác, ví dụ "12:30.jpg").
    /// </summary>
    public static void EnsureSafe(string path, bool windows)
    {
        if (string.IsNullOrEmpty(path)) throw new UnsafePathException(path, "rỗng");
        var parts = path.Split('/');
        if (string.Equals(parts[0], FileSystems.PhysicalFileSystem.StateDir, StringComparison.OrdinalIgnoreCase))
            throw new UnsafePathException(path, "thư mục nội bộ của app");
        foreach (var part in parts)
        {
            if (part is "" or "." or "..") throw new UnsafePathException(path, "trỏ ra ngoài folder");
            if (part.Contains('\0')) throw new UnsafePathException(path, "ký tự không hợp lệ");
            if (!windows) continue;
            if (part.Any(c => c < 32 || "\\:*?\"<>|".Contains(c)))
                throw new UnsafePathException(path, "có ký tự Windows không cho dùng");
            if (part[^1] is '.' or ' ') throw new UnsafePathException(path, "tên kết thúc bằng dấu chấm hoặc dấu cách");
            if (WindowsReserved.Contains(part.Split('.')[0].TrimEnd()))
                throw new UnsafePathException(path, "tên Windows dành riêng");
        }
    }
}

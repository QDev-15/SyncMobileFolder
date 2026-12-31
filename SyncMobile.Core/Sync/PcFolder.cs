using SyncMobile.Core.FileSystems;

namespace SyncMobile.Core.Sync;

/// <summary>Chọn folder thật trên PC để giữ bản sao của điện thoại.</summary>
public static class PcFolder
{
    /// <summary>
    /// Folder trống (hoặc đã ghép với điện thoại này) thì dùng luôn. Đã có file riêng thì KHÔNG đụng
    /// tới, mà tạo folder con "&lt;tên điện thoại&gt;", trùng thì thêm _(1), _(2)…
    /// </summary>
    public static string Prepare(string chosen, string phoneName, string phoneId)
    {
        if (new FilePairStore(chosen, phoneId).FolderId is not null) return chosen;
        if (!Directory.Exists(chosen) || !Directory.EnumerateFileSystemEntries(chosen).Any())
        {
            Directory.CreateDirectory(chosen);
            return chosen;
        }

        var name = SafeName(phoneName);
        var target = Path.Combine(chosen, name);
        for (int n = 1; Directory.Exists(target) || File.Exists(target); n++)
        {
            if (new FilePairStore(target, phoneId).FolderId is not null) return target;
            target = Path.Combine(chosen, $"{name}_({n})");
        }
        Directory.CreateDirectory(target);
        return target;
    }

    private static string SafeName(string name)
    {
        var safe = string.Concat(name.Select(c => c < 32 || "\\/:*?\"<>|".Contains(c) ? '-' : c)).Trim().TrimEnd('.', ' ');
        try { PathUtil.EnsureSafe(safe, windows: true); return safe; }
        catch (UnsafePathException) { return "Điện thoại"; }
    }
}

using SyncMobile.Core.Models;

namespace SyncMobile.Core.Diff;

/// <summary>Kiểu thay đổi của một tệp so với snapshot nền (base).</summary>
public enum ChangeKind { Unchanged, Added, Modified, Deleted }

/// <summary>So sánh snapshot nền (base) với snapshot hiện tại để biết bên đó đã đổi gì.</summary>
public static class DiffEngine
{
    public static ChangeKind Classify(FileEntry? baseEntry, FileEntry? current)
    {
        if (baseEntry is null && current is null) return ChangeKind.Unchanged; // không liên quan
        if (baseEntry is null) return ChangeKind.Added;
        if (current is null) return ChangeKind.Deleted;
        return baseEntry.Hash == current.Hash ? ChangeKind.Unchanged : ChangeKind.Modified;
    }

    /// <summary>Trả về chỉ những path CÓ thay đổi (bỏ Unchanged).</summary>
    public static IReadOnlyDictionary<string, ChangeKind> Diff(FolderSnapshot baseSnap, FolderSnapshot current)
    {
        var result = new Dictionary<string, ChangeKind>(StringComparer.Ordinal);
        foreach (var path in AllPaths(baseSnap, current))
        {
            var kind = Classify(baseSnap.Get(path), current.Get(path));
            if (kind != ChangeKind.Unchanged) result[path] = kind;
        }
        return result;
    }

    public static IReadOnlyCollection<string> AllPaths(params FolderSnapshot[] snapshots)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var snap in snapshots)
            foreach (var p in snap.Paths)
                set.Add(p);
        return set;
    }
}

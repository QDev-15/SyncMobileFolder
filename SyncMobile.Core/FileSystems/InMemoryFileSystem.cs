using SyncMobile.Core.Abstractions;

namespace SyncMobile.Core.FileSystems;

/// <summary>
/// IFileSystem trong bộ nhớ — dùng cho unit test (và làm tham chiếu đúng đắn). Có đồng hồ logic
/// để gán thời gian sửa tăng dần, nên test điều khiển được "bên nào mới hơn" khi xung đột.
/// </summary>
public sealed class InMemoryFileSystem : IFileSystem
{
    private readonly Dictionary<string, Entry> _files = new(StringComparer.Ordinal);
    private long _clock = 1_700_000_000_000; // ~2023-11, mốc Unix ms khởi đầu

    private sealed record Entry(byte[] Data, long ModifiedUnixMs);

    public long Tick() => ++_clock;

    /// <summary>Bản bị xoá/ghi đè bởi đồng bộ.</summary>
    public List<(string Path, string Text)> Trash { get; } = new();

    /// <summary>Giả lập tệp đang bị phần mềm khác khoá.</summary>
    public HashSet<string> Locked { get; } = new(StringComparer.Ordinal);

    /// <summary>Giả lập mất quyền đọc / thẻ nhớ lỗi.</summary>
    public bool Unavailable { get; set; }

    public IReadOnlyList<string> ListFiles()
    {
        if (Unavailable) throw new FolderUnavailableException("Không đọc được folder.");
        var keys = _files.Keys.ToList();
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    public bool Exists(string path) => _files.ContainsKey(path);

    public FileStat Stat(string path)
    {
        var e = _files[path];
        return new FileStat(e.Data.Length, e.ModifiedUnixMs);
    }

    public Stream OpenRead(string path)
    {
        ThrowIfLocked(path);
        return new MemoryStream(_files[path].Data, writable: false);
    }

    public void Write(string path, Stream content, FileStat? expected)
    {
        PathUtil.EnsureSafe(path, windows: false);
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        Check(path, expected);
        if (expected is not null) Trash.Add((path, ReadText(path)));
        _files[path] = new Entry(ms.ToArray(), Tick());
    }

    public void Delete(string path, FileStat expected)
    {
        Check(path, expected);
        Trash.Add((path, ReadText(path)));
        _files.Remove(path);
    }

    public void Move(string from, string to, FileStat expected)
    {
        PathUtil.EnsureSafe(to, windows: false);
        Check(from, expected);
        Check(to, null);
        _files[to] = _files[from];
        _files.Remove(from);
    }

    public void EnsureRoot() { }
    public void PurgeTrash(TimeSpan maxAge) { }

    private void Check(string path, FileStat? expected)
    {
        ThrowIfLocked(path);
        if (Exists(path) != expected is not null || (Exists(path) && Stat(path) != expected))
            throw new FileChangedException(path);
    }

    private void ThrowIfLocked(string path)
    {
        if (Locked.Contains(path)) throw new IOException($"Tệp '{path}' đang được phần mềm khác dùng.");
    }

    // ----- Tiện ích cho test: thao tác của NGƯỜI DÙNG (không qua thùng rác) -----
    public void Write(string path, byte[] data, long? modifiedUnixMs = null)
        => _files[PathUtil.Normalize(path)] = new Entry(data, modifiedUnixMs ?? Tick());

    public void Write(string path, string text, long? modifiedUnixMs = null)
        => Write(path, System.Text.Encoding.UTF8.GetBytes(text), modifiedUnixMs);

    public void Delete(string path) => _files.Remove(path);

    public void Rename(string from, string to)
    {
        _files[to] = _files[from];
        _files.Remove(from);
    }

    public string ReadText(string path) => System.Text.Encoding.UTF8.GetString(_files[path].Data);
}

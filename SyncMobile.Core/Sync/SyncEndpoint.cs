using SyncMobile.Core.Abstractions;
using SyncMobile.Core.Diff;
using SyncMobile.Core.Models;

namespace SyncMobile.Core.Sync;

/// <summary>Trạng thái cặp ghép ở một đầu, đọc khi mở phiên.</summary>
public sealed record PairState(string? FolderId, FolderSnapshot Base, PcJournal Journal);

/// <summary>
/// Một đầu của phiên đồng bộ: folder trên máy này (<see cref="LocalEndpoint"/>) hoặc ở máy kia qua
/// mạng (SyncClient). Lỗi của riêng một tệp ném <see cref="SyncFileException"/>; lỗi khác dừng cả phiên.
/// </summary>
public interface ISyncEndpoint
{
    PeerInfo Info { get; }

    PairState Open();
    FolderSnapshot Scan();
    byte[] Read(string path);
    void Write(string path, byte[] data, FileStat? expected);
    void Delete(string path, FileStat expected);
    void Move(string from, string to, FileStat expected);

    void MarkPaired(string folderId);
    IReadOnlyDictionary<string, bool?> GetPending();
    void SetPending(IReadOnlyCollection<string> paths);
    void SetSessionOpen(bool open);
    void Commit(FolderSnapshot newBase);
}

public sealed class LocalEndpoint : ISyncEndpoint
{
    public static readonly TimeSpan TrashAge = TimeSpan.FromDays(30);

    private readonly IFileSystem _fs;
    private readonly PairStore _store;
    private FolderSnapshot? _last;

    public LocalEndpoint(IFileSystem fs, PeerInfo info, PairStore store)
    {
        _fs = fs;
        _store = store;
        Info = info;
    }

    public PeerInfo Info { get; }

    /// <summary>Số tệp đã xem trong lúc quét; null = không báo.</summary>
    public Action<int>? OnScanning { get; set; }

    public PairState Open()
    {
        // Chỉ PC được tự tạo folder: folder điện thoại biến mất là lỗi, không phải folder trống.
        if (Info.Kind == DeviceKind.Pc) _fs.EnsureRoot();
        _fs.PurgeTrash(TrashAge);
        return new PairState(_store.FolderId, _store.LoadBase(), _store.LoadJournal());
    }

    public FolderSnapshot Scan() => _last = SnapshotScanner.Scan(_fs, _last, OnScanning);

    public byte[] Read(string path) => Read(path, int.MaxValue);

    public byte[] Read(string path, int maxSize) => PerFile(() =>
    {
        if (_fs.Stat(path).Size > maxSize) throw new SyncFileException($"Tệp '{path}' lớn quá, chưa hỗ trợ.");
        using var ms = new MemoryStream();
        using (var s = _fs.OpenRead(path)) s.CopyTo(ms);
        return ms.ToArray();
    });

    public void Write(string path, byte[] data, FileStat? expected)
        => PerFile(() => { _fs.Write(path, new MemoryStream(data, writable: false), expected); return 0; });

    public void Delete(string path, FileStat expected) => PerFile(() => { _fs.Delete(path, expected); return 0; });

    public void Move(string from, string to, FileStat expected) => PerFile(() => { _fs.Move(from, to, expected); return 0; });

    public void MarkPaired(string folderId) => _store.MarkPaired(folderId);
    public IReadOnlyDictionary<string, bool?> GetPending() => _store.LoadJournal().Pending;
    public void SetPending(IReadOnlyCollection<string> paths) => _store.SetPending(paths);
    public void SetSessionOpen(bool open) => _store.SetSessionOpen(open);
    public void Commit(FolderSnapshot newBase) => _store.SaveBase(newBase);

    /// <summary>
    /// Gọi trên PC ngay khi mất kết nối: ghi lại những gì PC đã đổi mà chưa kịp gửi, để lần kết nối
    /// sau hỏi người dùng. Phải chạy trước khi khoá folder.
    /// </summary>
    public void RecordUnsent()
    {
        var journal = _store.LoadJournal();
        if (Info.Kind != DeviceKind.Pc || !journal.SessionOpen) return;
        var now = Scan();
        var changed = DiffEngine.Diff(_store.LoadBase(), now).Keys.Where(p => !now.Unreadable.Contains(p));
        // Tệp đang bị khoá có thể đang được sửa dở: cũng đưa vào danh sách để hỏi.
        _store.SetPending(journal.Pending.Keys.Union(changed).Union(now.Unreadable).ToArray());
        _store.SetSessionOpen(false);
    }

    private static T PerFile<T>(Func<T> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException or ArgumentException or NotSupportedException)
        {
            throw new SyncFileException(ex.Message, ex);
        }
    }
}

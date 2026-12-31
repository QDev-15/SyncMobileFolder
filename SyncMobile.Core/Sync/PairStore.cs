using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Protocol;

namespace SyncMobile.Core.Sync;

/// <summary>
/// Sổ của PC: phiên có đang mở không, và những thay đổi của PC chưa sang tới điện thoại.
/// Giá trị trong Pending: null = chưa hỏi người dùng, true = gửi sang điện thoại, false = lấy theo điện thoại.
/// </summary>
public sealed record PcJournal(bool SessionOpen, Dictionary<string, bool?> Pending)
{
    public static PcJournal Empty => new(false, new(StringComparer.Ordinal));
}

/// <summary>
/// Trạng thái của MỘT cặp ghép (folder này ↔ một thiết bị). Mỗi thiết bị ghép có bản riêng, nên một
/// folder điện thoại ghép với hai PC không lẫn nhau.
/// </summary>
public abstract class PairStore
{
    private readonly object _gate = new();

    /// <summary>
    /// Mã của folder điện thoại mà cặp ghép này đang theo; null = chưa ghép. Mỗi lần người dùng chọn folder
    /// là một mã mới, nên hai bên lệch mã nghĩa là điện thoại đã đổi folder.
    /// </summary>
    public abstract string? FolderId { get; }
    public abstract void MarkPaired(string folderId);

    /// <summary>Lần đồng bộ thành công gần nhất. Hỏng/thiếu thì trả về rỗng (so thẳng với điện thoại).</summary>
    public abstract FolderSnapshot LoadBase();
    public abstract void SaveBase(FolderSnapshot snapshot);

    protected abstract PcJournal ReadJournal();
    protected abstract void WriteJournal(PcJournal journal);

    public PcJournal LoadJournal() { lock (_gate) return ReadJournal(); }

    /// <summary>Đặt lại danh sách chờ; câu trả lời đã có của tệp còn trong danh sách được giữ.</summary>
    public void SetPending(IEnumerable<string> paths) => Update(j =>
    {
        var next = new Dictionary<string, bool?>(StringComparer.Ordinal);
        foreach (var p in paths) next[p] = j.Pending.GetValueOrDefault(p);
        return j with { Pending = next };
    });

    /// <summary>Người dùng trả lời "đồng bộ các thay đổi này sang điện thoại?".</summary>
    public void Answer(bool sendToPhone, IEnumerable<string>? paths = null) => Update(j =>
    {
        foreach (var p in (paths ?? j.Pending.Keys).ToArray())
            if (j.Pending.ContainsKey(p)) j.Pending[p] = sendToPhone;
        return j;
    });

    public void SetSessionOpen(bool open) => Update(j => j with { SessionOpen = open });

    private void Update(Func<PcJournal, PcJournal> change)
    {
        lock (_gate) WriteJournal(change(ReadJournal()));
    }
}

/// <summary>Lưu trạng thái trong chính folder: .syncmobile/peers/&lt;mã thiết bị&gt;/.</summary>
public sealed class FilePairStore : PairStore
{
    private readonly string _root;
    private readonly string _dir;

    public FilePairStore(string folder, string peerId)
    {
        _root = folder;
        // Băm id: id do máy bên kia gửi tới nên không được dùng thẳng làm tên thư mục.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(peerId)))[..16];
        _dir = Path.Combine(folder, PhysicalFileSystem.StateDir, "peers", key);
    }

    private string BasePath => Path.Combine(_dir, "base.json");
    private string JournalPath => Path.Combine(_dir, "journal.json");
    private string PairedPath => Path.Combine(_dir, "paired");

    public override string? FolderId
        => File.Exists(PairedPath) ? File.ReadAllText(PairedPath) : null;

    public override void MarkPaired(string folderId)
    {
        if (FolderId != folderId) WriteAtomic(PairedPath, Encoding.UTF8.GetBytes(folderId));
    }

    public override FolderSnapshot LoadBase()
    {
        try { return SnapshotJson.Deserialize(File.ReadAllBytes(BasePath)); }
        catch (Exception ex) when (IsMissingOrCorrupt(ex)) { return new FolderSnapshot(); }
    }

    public override void SaveBase(FolderSnapshot snapshot) => WriteAtomic(BasePath, SnapshotJson.Serialize(snapshot));

    protected override PcJournal ReadJournal()
    {
        try
        {
            return JsonSerializer.Deserialize<PcJournal>(File.ReadAllBytes(JournalPath)) is { Pending: not null } j ? j : Damaged;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return PcJournal.Empty; }
        catch (Exception ex) when (IsMissingOrCorrupt(ex)) { return Damaged; }
    }

    // Sổ hỏng: coi như phiên trước đóng không sạch, để thay đổi của PC được HỎI thay vì bị bỏ.
    private static PcJournal Damaged => PcJournal.Empty with { SessionOpen = true };

    protected override void WriteJournal(PcJournal journal) => WriteAtomic(JournalPath, JsonSerializer.SerializeToUtf8Bytes(journal));

    private static bool IsMissingOrCorrupt(Exception ex)
        => ex is FileNotFoundException or DirectoryNotFoundException or JsonException or ArgumentException or NullReferenceException;

    private void WriteAtomic(string path, byte[] data)
    {
        // Folder gốc biến mất mà tạo lại ở đây thì lần quét sau thấy folder trống = "đã xoá hết".
        if (!Directory.Exists(_root)) throw new FolderUnavailableException($"Không tìm thấy folder '{_root}'.");
        Directory.CreateDirectory(_dir);
        var temp = path + ".tmp";
        using (var o = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            o.Write(data);
            o.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>Bản trong bộ nhớ, dùng cho test.</summary>
public sealed class MemoryPairStore : PairStore
{
    private string? _folderId;
    private FolderSnapshot _base = new();
    private PcJournal _journal = PcJournal.Empty;

    public override string? FolderId => _folderId;
    public override void MarkPaired(string folderId) => _folderId = folderId;
    public override FolderSnapshot LoadBase() => _base.Clone();
    public override void SaveBase(FolderSnapshot snapshot) => _base = snapshot.Clone();
    protected override PcJournal ReadJournal() => _journal with { Pending = new(_journal.Pending, StringComparer.Ordinal) };
    protected override void WriteJournal(PcJournal journal) => _journal = journal;
}

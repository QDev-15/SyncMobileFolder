using System.Security.Cryptography;
using System.Text;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;

namespace SyncMobile.Storage;

/// <summary>
/// Phía điện thoại chỉ cần nhớ "folder này đã ghép với PC nào", và phải nhớ NGAY TRONG folder: folder bị
/// thay bằng folder trống thì dấu này mất theo, app sẽ dừng thay vì xoá hết trên PC.
/// </summary>
public sealed class SafPairStore(SafFileSystem fs, string pcId) : PairStore
{
    private readonly string _name = "pc-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pcId)))[..16];

    public override string? FolderId => fs.ReadState(_name);
    public override void MarkPaired(string folderId) { if (FolderId != folderId) fs.WriteState(_name, folderId); }

    // Bản ghi nhớ và sổ chờ do PC giữ.
    public override FolderSnapshot LoadBase() => new();
    public override void SaveBase(FolderSnapshot snapshot) { }
    protected override PcJournal ReadJournal() => PcJournal.Empty;
    protected override void WriteJournal(PcJournal journal) { }
}

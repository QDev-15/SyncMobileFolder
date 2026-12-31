namespace SyncMobile.Core.Models;

/// <summary>
/// Ảnh chụp trạng thái một folder tại một thời điểm: tập các tệp theo đường dẫn tương đối.
/// So sánh path bằng Ordinal (phân biệt hoa/thường) để đúng trên cả Android lẫn Windows —
/// hai tệp chỉ khác hoa/thường được coi là khác nhau, an toàn hơn là gộp nhầm.
/// </summary>
public sealed class FolderSnapshot
{
    private readonly Dictionary<string, FileEntry> _files;

    public FolderSnapshot(IEnumerable<FileEntry>? entries = null, IEnumerable<string>? unreadable = null)
    {
        _files = entries?.ToDictionary(e => e.Path, StringComparer.Ordinal)
                 ?? new Dictionary<string, FileEntry>(StringComparer.Ordinal);
        Unreadable = new HashSet<string>(unreadable ?? [], StringComparer.Ordinal);
    }

    /// <summary>Tệp có tồn tại nhưng lúc quét không đọc được (đang bị khoá…): lượt này bỏ qua.</summary>
    public IReadOnlySet<string> Unreadable { get; }

    public IReadOnlyCollection<FileEntry> Files => _files.Values;
    public IReadOnlyCollection<string> Paths => _files.Keys;
    public int Count => _files.Count;

    public FileEntry? Get(string path) => _files.TryGetValue(path, out var e) ? e : null;
    public bool Contains(string path) => _files.ContainsKey(path);

    public void Set(FileEntry entry) => _files[entry.Path] = entry;
    public void Remove(string path) => _files.Remove(path);

    public FolderSnapshot Clone() => new(_files.Values.ToArray(), Unreadable);
}

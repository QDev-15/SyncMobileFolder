using System.Text.Json;

namespace SyncMobile.Core.Protocol;

/// <summary>Một điện thoại đã ghép, lưu trên PC.</summary>
public sealed record PairedPhone(string Id, string Name, string Folder);

/// <summary>Một PC đã ghép, lưu trên điện thoại.</summary>
public sealed record PairedPc(string Id, string Name, IReadOnlyList<string> Hosts, int Port, string Folder, string FolderId)
{
    /// <summary>Đổi sang folder khác. Lần kết nối sau PC sẽ bỏ nội dung cũ và nhận folder mới.</summary>
    public PairedPc WithFolder(string folder) => this with { Folder = folder, FolderId = Guid.NewGuid().ToString("N") };
}

/// <summary>Danh sách máy đã ghép, lưu trong một tệp JSON ở vùng dữ liệu riêng của app.</summary>
public sealed class PairRegistry<T> where T : class
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly Func<T, string> _id;
    private readonly List<T> _items;

    public PairRegistry(string path, Func<T, string> id)
    {
        _path = path;
        _id = id;
        try { _items = JsonSerializer.Deserialize<List<T>>(File.ReadAllBytes(path)) ?? []; }
        // Hỏng thì coi như chưa ghép máy nào: phải ghép lại, an toàn hơn là cho vào nhầm.
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException) { _items = []; }
    }

    public IReadOnlyList<T> All { get { lock (_gate) return _items.ToArray(); } }
    public T? Get(string id) { lock (_gate) return _items.Find(x => _id(x) == id); }

    public void Set(T item) => Change(() => { _items.RemoveAll(x => _id(x) == _id(item)); _items.Add(item); });
    public void Remove(string id) => Change(() => _items.RemoveAll(x => _id(x) == id));

    private void Change(Action change)
    {
        lock (_gate)
        {
            change();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            File.WriteAllBytes(_path + ".tmp", JsonSerializer.SerializeToUtf8Bytes(_items));
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
    }
}

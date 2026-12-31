using IFileSystem = SyncMobile.Core.Abstractions.IFileSystem;
using System.Globalization;
using Android.Content;
using Android.Provider;
using SyncMobile.Core;
using SyncMobile.Core.Abstractions;
using SyncMobile.Core.FileSystems;
using AUri = Android.Net.Uri;
using Doc = Android.Provider.DocumentsContract.Document;
using IOException = System.IO.IOException;

namespace SyncMobile.Storage;

/// <summary>
/// Folder do người dùng chọn qua hộp thoại của Android (Storage Access Framework). App chỉ được phép vào
/// đúng folder đó. Không dùng được đường dẫn thường, mọi thao tác đi qua DocumentsContract.
/// </summary>
public sealed class SafFileSystem : IFileSystem
{
    private const string DirMime = Doc.MimeTypeDir, FileMime = "application/octet-stream";
    private const string TrashDateFormat = "yyyy-MM-dd";
    private const string Trash = PhysicalFileSystem.StateDir + "/trash", Temp = PhysicalFileSystem.StateDir + "/tmp";

    private sealed record Node(string Id, string Name, bool IsDir, bool IsVirtual, FileStat Stat);

    private readonly ContentResolver _resolver = global::Android.App.Application.Context.ContentResolver!;
    private readonly AUri _folder;
    private readonly string _rootId;
    private readonly string _swapFile;
    private Dictionary<string, Node> _files = new(StringComparer.Ordinal);
    private Dictionary<string, string> _dirs = new(StringComparer.Ordinal);

    public SafFileSystem(string folderUri)
    {
        _folder = AUri.Parse(folderUri)!;
        _rootId = RootIdOf(_folder);
        _dirs[""] = _rootId;
        var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folderUri)))[..16];
        _swapFile = Path.Combine(FileSystem.AppDataDirectory, $"swap-{key}.txt");
    }

    /// <summary>Folder gốc là chính folder được cấp quyền, hoặc một folder con nằm trong đó.</summary>
    public static string RootIdOf(AUri folder)
        => (DocumentsContract.IsDocumentUri(global::Android.App.Application.Context, folder)
            ? DocumentsContract.GetDocumentId(folder) : DocumentsContract.GetTreeDocumentId(folder))!;

    // ----- Đọc -----

    public IReadOnlyList<string> ListFiles()
    {
        try
        {
            FinishInterruptedSwap();
            if (Find(_rootId) is not { IsDir: true }) throw new FolderUnavailableException("Folder trên điện thoại không còn nữa.");

            var files = new Dictionary<string, Node>(StringComparer.Ordinal);
            var dirs = new Dictionary<string, string>(StringComparer.Ordinal) { [""] = _rootId };
            var queue = new Queue<(string Path, string Id)>();
            queue.Enqueue(("", _rootId));
            while (queue.TryDequeue(out var dir))
            {
                foreach (var n in Children(dir.Id))
                {
                    if (n.Name == PhysicalFileSystem.StateDir || n.IsVirtual) continue;
                    var path = dir.Path + n.Name;
                    if (!n.IsDir) { files[path] = n; continue; }
                    dirs[path] = n.Id;
                    queue.Enqueue((path + "/", n.Id));
                }
            }
            (_files, _dirs) = (files, dirs);
            return files.Keys.Order(StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // Mất quyền, tháo thẻ nhớ…: đọc dở mà coi là đủ thì phần còn lại sẽ bị hiểu là "đã xoá".
            throw new FolderUnavailableException("Không đọc được folder trên điện thoại. Hãy chọn lại folder.", ex);
        }
    }

    public bool Exists(string path) => _files.ContainsKey(path);

    /// <summary>Trạng thái lúc quét gần nhất (hỏi từng tệp rất chậm). Trước khi ghi/xoá luôn hỏi lại bản mới nhất.</summary>
    public FileStat Stat(string path) => _files.TryGetValue(path, out var n) ? n.Stat : throw new IOException($"Không thấy tệp '{path}'.");

    public Stream OpenRead(string path) => Io(() =>
        _resolver.OpenInputStream(UriOf(_files[path].Id)) ?? throw new IOException($"Không mở được '{path}'."));

    // ----- Ghi -----

    public void Write(string path, Stream content, FileStat? expected) => Io(() =>
    {
        PathUtil.EnsureSafe(path, windows: false);
        var (dir, name) = SplitPath(path);

        var tmpDir = EnsureDir(Temp);
        foreach (var old in Children(tmpDir)) Remove(old.Id); // tệp tạm bỏ dở của lần trước
        var temp = Create(tmpDir, FileMime, name);
        try
        {
            using (var pfd = _resolver.OpenFileDescriptor(UriOf(temp), "w") ?? throw new IOException($"Không ghi được '{path}'."))
            using (var o = new Java.IO.FileOutputStream(pfd.FileDescriptor))
            {
                var buffer = new byte[1 << 16];
                for (int n; (n = content.Read(buffer)) > 0;) o.Write(buffer, 0, n);
                o.Flush();
                pfd.FileDescriptor!.Sync();
            }

            Check(path, expected);
            var target = EnsureDir(dir);
            // Hai bước dưới không thể gộp làm một. Ghi chú lại để nếu app bị tắt ở giữa thì lần sau làm nốt,
            // thay vì hiểu nhầm là người dùng đã xoá tệp.
            File.WriteAllText(_swapFile, path);
            if (expected is not null) MoveToTrash(path);
            Relocate(temp, tmpDir, target);
            File.Delete(_swapFile);
        }
        catch
        {
            if (!File.Exists(_swapFile)) TryRemove(temp);
            throw;
        }
        return 0;
    });

    public void Delete(string path, FileStat expected) => Io(() =>
    {
        Check(path, expected);
        MoveToTrash(path);
        RemoveEmptyParents(SplitPath(path).Dir);
        return 0;
    });

    public void Move(string from, string to, FileStat expected) => Io(() =>
    {
        PathUtil.EnsureSafe(to, windows: false);
        Check(from, expected);
        Check(to, null);
        var (fromDir, fromName) = SplitPath(from);
        var (toDir, toName) = SplitPath(to);
        var id = _files[from].Id;
        if (fromDir != toDir) id = Relocate(id, _dirs[fromDir], EnsureDir(toDir));
        if (fromName != toName) Rename(id, toName);
        RemoveEmptyParents(fromDir);
        return 0;
    });

    public void EnsureRoot() { } // folder điện thoại do người dùng chọn, app không tự tạo lại

    public void PurgeTrash(TimeSpan maxAge)
    {
        try
        {
            if (FindDir(Trash) is not { } trash) return;
            foreach (var day in Children(trash))
                if (DateTime.TryParseExact(day.Name, TrashDateFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) && DateTime.UtcNow - d > maxAge)
                    Remove(day.Id);
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // Dọn không được thì để lần sau.
        }
    }

    // ----- Trạng thái nhỏ lưu ngay trong folder (đánh dấu đã ghép) -----

    public string? ReadState(string name) => Io(() =>
    {
        if (FindDir(PhysicalFileSystem.StateDir) is not { } dir || FindChild(dir, name) is not { } node) return null;
        using var s = _resolver.OpenInputStream(UriOf(node.Id))!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    });

    public void WriteState(string name, string text) => Io(() =>
    {
        var dir = EnsureDir(PhysicalFileSystem.StateDir);
        var id = FindChild(dir, name)?.Id ?? Create(dir, FileMime, name);
        using var s = _resolver.OpenOutputStream(UriOf(id), "wt") ?? throw new IOException("Không ghi được trạng thái.");
        s.Write(System.Text.Encoding.UTF8.GetBytes(text));
        return 0;
    });

    // ----- Nội bộ -----

    private void FinishInterruptedSwap()
    {
        if (!File.Exists(_swapFile)) return;
        var path = File.ReadAllText(_swapFile);
        var (dir, name) = SplitPath(path);
        if (path.Length > 0 && FindDir(Temp) is { } tmp && FindChild(tmp, name) is { } temp)
        {
            var target = EnsureDir(dir);
            if (FindChild(target, name) is null) Relocate(temp.Id, tmp, target);
        }
        File.Delete(_swapFile);
    }

    private void Check(string path, FileStat? expected)
    {
        FileStat? now;
        if (expected is null)
        {
            var (dir, name) = SplitPath(path);
            now = FindDir(dir) is { } d ? FindChild(d, name)?.Stat : null;
        }
        else
        {
            now = _files.TryGetValue(path, out var n) ? Find(n.Id)?.Stat : null;
        }
        if (now != expected) throw new FileChangedException(path);
    }

    private void MoveToTrash(string path)
    {
        var (dir, _) = SplitPath(path);
        var day = DateTime.UtcNow.ToString(TrashDateFormat, CultureInfo.InvariantCulture);
        var target = EnsureDir($"{Trash}/{day}/{Guid.NewGuid().ToString("N")[..12]}{(dir.Length > 0 ? "/" + dir : "")}");
        Relocate(_files[path].Id, _dirs[dir], target);
    }

    private void RemoveEmptyParents(string dir)
    {
        try
        {
            for (; dir.Length > 0; dir = SplitPath(dir).Dir)
            {
                if (Children(_dirs[dir]).Count > 0) return;
                Remove(_dirs[dir]);
                _dirs.Remove(dir);
            }
        }
        catch (Exception ex) when (ex is Java.Lang.Throwable or IOException)
        {
            // Thư mục rỗng còn sót không quan trọng.
        }
    }

    private string? FindDir(string path)
    {
        if (_dirs.TryGetValue(path, out var known)) return known;
        var (parent, name) = SplitPath(path);
        if (FindDir(parent) is not { } p || FindChild(p, name) is not { IsDir: true } node) return null;
        return _dirs[path] = node.Id;
    }

    private string EnsureDir(string path)
    {
        if (FindDir(path) is { } known) return known;
        var (parent, name) = SplitPath(path);
        return _dirs[path] = Create(EnsureDir(parent), DirMime, name);
    }

    private static (string Dir, string Name) SplitPath(string path)
    {
        var i = path.LastIndexOf('/');
        return i < 0 ? ("", path) : (path[..i], path[(i + 1)..]);
    }

    private AUri UriOf(string id) => DocumentsContract.BuildDocumentUriUsingTree(_folder, id)!;

    private Node? FindChild(string dirId, string name) => Children(dirId).Find(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));

    private List<Node> Children(string dirId)
        => Query(DocumentsContract.BuildChildDocumentsUriUsingTree(_folder, dirId)!)
           ?? throw new IOException("Không đọc được danh sách tệp.");

    private Node? Find(string id)
    {
        try { return Query(UriOf(id))?.FirstOrDefault(); }
        catch (Exception ex) when (ex is Java.IO.FileNotFoundException or Java.Lang.IllegalArgumentException) { return null; }
    }

    private List<Node>? Query(AUri uri)
    {
        using var c = _resolver.Query(uri,
            [Doc.ColumnDocumentId, Doc.ColumnDisplayName, Doc.ColumnMimeType, Doc.ColumnSize, Doc.ColumnLastModified, Doc.ColumnFlags],
            null, null, null);
        if (c is null) return null;
        var list = new List<Node>(c.Count);
        while (c.MoveToNext())
            list.Add(new Node(c.GetString(0)!, c.GetString(1)!, c.GetString(2) == DirMime,
                (c.GetInt(5) & (int)DocumentContractFlags.VirtualDocument) != 0,
                new FileStat(c.IsNull(3) ? 0 : c.GetLong(3), c.IsNull(4) ? 0 : c.GetLong(4))));
        return list;
    }

    private string Create(string dirId, string mime, string name)
    {
        var uri = DocumentsContract.CreateDocument(_resolver, UriOf(dirId), mime, name) ?? throw new IOException($"Không tạo được '{name}'.");
        return RequireName(DocumentsContract.GetDocumentId(uri)!, name);
    }

    private void Rename(string id, string name)
    {
        var uri = DocumentsContract.RenameDocument(_resolver, UriOf(id), name);
        RequireName(uri is null ? id : DocumentsContract.GetDocumentId(uri)!, name);
    }

    // Android tự đổi tên khi trùng hoặc khi tên có ký tự lạ ("a (1).txt"): không được để lọt.
    private string RequireName(string id, string name)
    {
        if (Find(id)?.Name == name) return id;
        TryRemove(id);
        throw new IOException($"Android không nhận tên '{name}'.");
    }

    private string Relocate(string id, string fromDirId, string toDirId)
        => DocumentsContract.GetDocumentId(DocumentsContract.MoveDocument(_resolver, UriOf(id), UriOf(fromDirId), UriOf(toDirId))
           ?? throw new IOException("Không chuyển được tệp."))!;

    private void Remove(string id) => DocumentsContract.DeleteDocument(_resolver, UriOf(id));

    private void TryRemove(string id)
    {
        try { Remove(id); }
        catch (Exception ex) when (ex is Java.Lang.Throwable) { }
    }

    /// <summary>Lỗi Java → IOException, để lõi hiểu là lỗi của riêng tệp này.</summary>
    private static T Io<T>(Func<T> action)
    {
        try { return action(); }
        catch (Java.Lang.Throwable ex) { throw new IOException(ex.Message ?? ex.GetType().Name, ex); }
    }

    private enum DocumentContractFlags { VirtualDocument = 1 << 9 }
}

using System.Globalization;
using SyncMobile.Core.Abstractions;

namespace SyncMobile.Core.FileSystems;

/// <summary>
/// Bản dựng IFileSystem trên System.IO — dùng cho folder thật trên PC (Windows) và trên Android.
/// Thư mục nội bộ ".syncmobile/" (trạng thái, thùng rác, tệp tạm) không bao giờ được đồng bộ.
/// </summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    public const string StateDir = ".syncmobile";
    private const string TrashDateFormat = "yyyy-MM-dd";

    private readonly string _root;

    public PhysicalFileSystem(string root) => _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public string Root => _root;
    public string TrashRoot => Path.Combine(_root, StateDir, "trash");
    private string TempRoot => Path.Combine(_root, StateDir, "tmp");

    private string Full(string rel)
    {
        PathUtil.EnsureSafe(rel, OperatingSystem.IsWindows());
        var full = Path.GetFullPath(Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(Path.EndsInDirectorySeparator(_root) ? _root : _root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new UnsafePathException(rel, "trỏ ra ngoài folder");
        return full;
    }

    private void RequireRoot()
    {
        if (!Directory.Exists(_root)) throw new FolderUnavailableException($"Không tìm thấy folder '{_root}'.");
    }

    public void EnsureRoot() => Directory.CreateDirectory(_root);

    public IReadOnlyList<string> ListFiles()
    {
        RequireRoot();
        var list = new List<string>();
        try
        {
            foreach (var f in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(_root, f).Replace(Path.DirectorySeparatorChar, '/');
                if (rel.StartsWith(StateDir + "/", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(rel);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Đọc được một nửa mà coi là đủ thì nửa còn lại sẽ bị hiểu là "đã xoá".
            throw new FolderUnavailableException($"Không đọc được folder '{_root}': {ex.Message}", ex);
        }
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    public bool Exists(string path) => File.Exists(Full(path));

    public FileStat Stat(string path) => StatFull(Full(path));

    private static FileStat StatFull(string full)
    {
        var fi = new FileInfo(full);
        return new FileStat(fi.Length, new DateTimeOffset(fi.LastWriteTimeUtc).ToUnixTimeMilliseconds());
    }

    public Stream OpenRead(string path)
        => new FileStream(Full(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    public void Write(string path, Stream content, FileStat? expected)
    {
        var full = Full(path);
        RequireRoot();
        Directory.CreateDirectory(TempRoot);
        var temp = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        try
        {
            using (var o = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                content.CopyTo(o);
                o.Flush(flushToDisk: true);
            }

            Check(path, full, expected);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            // SAO CHÉP bản cũ vào thùng rác rồi thay một phát: không có lúc nào tệp bị thiếu.
            if (expected is not null) File.Copy(full, NewTrashPath(path));
            File.Move(temp, full, overwrite: expected is not null);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public void Delete(string path, FileStat expected)
    {
        var full = Full(path);
        Check(path, full, expected);
        File.Move(full, NewTrashPath(path));
        TryRemoveEmptyParents(Path.GetDirectoryName(full));
    }

    public void Move(string from, string to, FileStat expected)
    {
        var src = Full(from);
        var dst = Full(to);
        Check(from, src, expected);
        Check(to, dst, null);
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        File.Move(src, dst);
        TryRemoveEmptyParents(Path.GetDirectoryName(src));
    }

    private static void Check(string path, string full, FileStat? expected)
    {
        bool exists = File.Exists(full);
        if (exists != expected is not null || (exists && StatFull(full) != expected)) throw new FileChangedException(path);
    }

    // trash/<ngày>/<mã ngẫu nhiên>/<đường dẫn gốc> — giữ được mọi bản dù trùng tên.
    private string NewTrashPath(string path)
    {
        var target = Path.Combine(TrashRoot, DateTime.UtcNow.ToString(TrashDateFormat, CultureInfo.InvariantCulture),
            Guid.NewGuid().ToString("N")[..12], path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        return target;
    }

    public void PurgeTrash(TimeSpan maxAge)
    {
        try
        {
            if (Directory.Exists(TrashRoot))
                foreach (var dir in Directory.GetDirectories(TrashRoot))
                    if (DateTime.TryParseExact(Path.GetFileName(dir), TrashDateFormat, CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)
                        && DateTime.UtcNow - day > maxAge)
                        Directory.Delete(dir, recursive: true);

            if (Directory.Exists(TempRoot))
                foreach (var f in Directory.GetFiles(TempRoot))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(1)) File.Delete(f);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dọn dẹp không được thì để lần sau, không được làm hỏng phiên đồng bộ.
        }
    }

    private void TryRemoveEmptyParents(string? dir)
    {
        try
        {
            while (!string.IsNullOrEmpty(dir)
                   && !string.Equals(Path.GetFullPath(dir), _root, StringComparison.OrdinalIgnoreCase)
                   && Directory.Exists(dir)
                   && !Directory.EnumerateFileSystemEntries(dir).Any())
            {
                Directory.Delete(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Tệp đã xử lý xong; thư mục rỗng còn sót không quan trọng.
        }
    }
}

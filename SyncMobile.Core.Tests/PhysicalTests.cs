using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;
using Xunit;

namespace SyncMobile.Core.Tests;

/// <summary>Các case phụ thuộc ổ đĩa thật: thùng rác, ghi tạm, tên file, trạng thái lưu trên đĩa.</summary>
public sealed class PhysicalTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("syncmobile-test-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Dir(string name) => Path.Combine(_root, name);
    private static Stream Text(string s) => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(s));

    private PhysicalFileSystem NewFs(string name = "f")
    {
        var fs = new PhysicalFileSystem(Dir(name));
        fs.EnsureRoot();
        return fs;
    }

    private static string[] TrashTexts(PhysicalFileSystem fs)
        => Directory.Exists(fs.TrashRoot)
            ? Directory.GetFiles(fs.TrashRoot, "*", SearchOption.AllDirectories).Select(File.ReadAllText).Order().ToArray() : [];

    [Fact]
    public void D1_delete_and_overwrite_go_to_trash_and_are_not_listed()
    {
        var fs = NewFs();
        fs.Write("d/a.txt", Text("v1"), null);
        fs.Write("d/a.txt", Text("v2"), fs.Stat("d/a.txt"));
        fs.Delete("d/a.txt", fs.Stat("d/a.txt"));
        Assert.Equal(["v1", "v2"], TrashTexts(fs));
        Assert.Empty(fs.ListFiles());
        Assert.False(Directory.Exists(Path.Combine(fs.Root, "d")));
    }

    [Fact]
    public void D1_trash_older_than_30_days_is_purged()
    {
        var fs = NewFs();
        var old = Directory.CreateDirectory(Path.Combine(fs.TrashRoot, DateTime.UtcNow.AddDays(-32).ToString("yyyy-MM-dd")));
        var recent = Directory.CreateDirectory(Path.Combine(fs.TrashRoot, DateTime.UtcNow.AddDays(-29).ToString("yyyy-MM-dd")));
        fs.PurgeTrash(LocalEndpoint.TrashAge);
        Assert.False(Directory.Exists(old.FullName));
        Assert.True(Directory.Exists(recent.FullName));
    }

    [Fact]
    public void C5_failed_write_keeps_old_file_and_leaves_no_temp()
    {
        var fs = NewFs();
        fs.Write("a", Text("bản cũ"), null);
        Assert.Throws<IOException>(() => fs.Write("a", new BrokenStream(), fs.Stat("a")));
        Assert.Equal("bản cũ", File.ReadAllText(Path.Combine(fs.Root, "a")));
        Assert.Empty(Directory.GetFiles(Path.Combine(fs.Root, PhysicalFileSystem.StateDir, "tmp")));
    }

    [Fact]
    public void C3_write_delete_move_refuse_when_file_changed()
    {
        var fs = NewFs();
        fs.Write("a", Text("cũ"), null);
        var old = fs.Stat("a");
        File.WriteAllText(Path.Combine(fs.Root, "a"), "người dùng vừa sửa");
        Assert.Throws<FileChangedException>(() => fs.Write("a", Text("x"), old));
        Assert.Throws<FileChangedException>(() => fs.Write("a", Text("x"), null));
        Assert.Throws<FileChangedException>(() => fs.Delete("a", old));
        Assert.Throws<FileChangedException>(() => fs.Move("a", "b", old));
        Assert.Equal("người dùng vừa sửa", File.ReadAllText(Path.Combine(fs.Root, "a")));
    }

    [Theory]
    [InlineData("../ngoài.txt")]
    [InlineData("a/../../ngoài.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("a//b")]
    [InlineData("")]
    [InlineData(".syncmobile/peers/x")]
    [InlineData(".SyncMobile/peers/x")]
    public void F2_paths_outside_folder_are_rejected(string path)
    {
        var fs = NewFs();
        Assert.Throws<UnsafePathException>(() => fs.Write(path, Text("x"), null));
        Assert.Throws<UnsafePathException>(() => fs.OpenRead(path));
        Assert.Throws<UnsafePathException>(() => fs.Delete(path, default));
        Assert.Equal(["f"], Directory.GetFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("C:/x.txt")]
    [InlineData("..\\x.txt")]
    [InlineData("12:30.jpg")]
    [InlineData("a?.txt")]
    [InlineData("NUL")]
    [InlineData("con.txt")]
    [InlineData("chấm.")]
    public void E2_E3_names_windows_rejects(string path)
        => Assert.Throws<UnsafePathException>(() => PathUtil.EnsureSafe(path, windows: true));

    [Fact]
    public void E1_E2_unsupported_names_are_skipped_and_stay_on_phone()
    {
        if (!OperatingSystem.IsWindows()) return;
        var phone = new InMemoryFileSystem();
        phone.Write("Anh.jpg", "HOA");
        phone.Write("anh.jpg", "thường");
        phone.Write("12:30.jpg", "giờ");
        phone.Write("ok.jpg", "ok");
        var pcFs = NewFs();
        var session = new SyncSession(
            new LocalEndpoint(phone, new PeerInfo("Phone", "ph", DeviceKind.Mobile), new MemoryPairStore()),
            new LocalEndpoint(pcFs, new PeerInfo("PC", "pc", DeviceKind.Pc), new FilePairStore(pcFs.Root, "ph")), "f");

        for (var r = session.Connect(); ; r = session.SyncOnce())
        {
            Assert.Equal(["12:30.jpg", "anh.jpg"], r.Skipped.Select(s => s.Path).Order(StringComparer.Ordinal));
            Assert.Equal(["Anh.jpg", "ok.jpg"], pcFs.ListFiles());
            Assert.Equal("HOA", File.ReadAllText(Path.Combine(pcFs.Root, "Anh.jpg")));
            Assert.Equal(4, phone.ListFiles().Count);
            if (r.Plan.Ops.Count == 2) break; // lượt sau chỉ còn hai tệp bị bỏ qua
        }
    }

    [Fact]
    public void N8_missing_folder_throws_instead_of_looking_empty()
    {
        var fs = new PhysicalFileSystem(Dir("không có"));
        Assert.Throws<FolderUnavailableException>(() => fs.ListFiles());
        Assert.Throws<FolderUnavailableException>(() => fs.Write("a", Text("x"), null));
        Assert.Throws<FolderUnavailableException>(() => new FilePairStore(fs.Root, "p").SetSessionOpen(true));
        Assert.False(Directory.Exists(fs.Root));
    }

    [Fact]
    public void D5_each_peer_has_its_own_state()
    {
        var root = NewFs().Root;
        new FilePairStore(root, "pc1").MarkPaired("f");
        new FilePairStore(root, "pc1").SaveBase(TestHelpers.Snap(("a", "H", 1)));
        Assert.NotNull(new FilePairStore(root, "pc1").FolderId);
        Assert.Equal(1, new FilePairStore(root, "pc1").LoadBase().Count);
        Assert.Null(new FilePairStore(root, "pc2").FolderId);
        Assert.Equal(0, new FilePairStore(root, "pc2").LoadBase().Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{hỏng")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void D4_corrupt_state_recovers_without_losing_files(string garbage)
    {
        var phoneFs = NewFs("phone");
        var pcFs = NewFs("pc");
        SyncSession Session() => new(
            new LocalEndpoint(phoneFs, new PeerInfo("Phone", "ph", DeviceKind.Mobile), new FilePairStore(phoneFs.Root, "pc")),
            new LocalEndpoint(pcFs, new PeerInfo("PC", "pc", DeviceKind.Pc), new FilePairStore(pcFs.Root, "ph")), "f");
        File.WriteAllText(Path.Combine(phoneFs.Root, "a"), "gốc");
        File.WriteAllText(Path.Combine(phoneFs.Root, "b"), "gốc");
        var s = Session();
        s.Connect();
        s.Close();

        foreach (var f in Directory.GetFiles(Path.Combine(pcFs.Root, ".syncmobile", "peers"), "*.json", SearchOption.AllDirectories))
            File.WriteAllText(f, garbage);
        File.WriteAllText(Path.Combine(pcFs.Root, "a"), "PC khác");

        s = Session();
        Assert.Equal(["a"], s.Connect().Plan.Held); // sổ hỏng thì hỏi, không tự bỏ bản PC
        new FilePairStore(pcFs.Root, "ph").Answer(false);
        s.SyncOnce();
        TestHelpers.AssertConverged(phoneFs, pcFs);
        Assert.Equal("gốc", File.ReadAllText(Path.Combine(phoneFs.Root, "a")));
        Assert.Contains("PC khác", TrashTexts(pcFs));
    }

    [Fact]
    public void N3_whole_pc_folder_deleted_is_rebuilt()
    {
        var phone = new InMemoryFileSystem();
        phone.Write("a", "1");
        var phoneStore = new MemoryPairStore();
        var dir = Dir("pc");
        SyncSession Session() => new(
            new LocalEndpoint(phone, new PeerInfo("Phone", "ph", DeviceKind.Mobile), phoneStore),
            new LocalEndpoint(new PhysicalFileSystem(dir), new PeerInfo("PC", "pc", DeviceKind.Pc), new FilePairStore(dir, "ph")), "f");
        var s = Session();
        s.Connect();
        s.Close();
        Directory.Delete(dir, recursive: true);
        Session().Connect();
        Assert.Equal("1", File.ReadAllText(Path.Combine(dir, "a")));
        Assert.True(phone.Exists("a"));
    }

    [Fact]
    public void N6_folder_with_own_files_gets_a_subfolder()
    {
        var empty = Dir("trống");
        Assert.Equal(empty, PcFolder.Prepare(empty, "Máy: A", "ph"));

        var used = Directory.CreateDirectory(Dir("có file")).FullName;
        File.WriteAllText(Path.Combine(used, "riêng.doc"), "x");
        var first = PcFolder.Prepare(used, "Máy: A", "ph");
        Assert.Equal(Path.Combine(used, "Máy- A"), first);
        new FilePairStore(first, "ph").MarkPaired("f");
        Assert.Equal(first, PcFolder.Prepare(used, "Máy: A", "ph"));            // cùng điện thoại: dùng lại
        Assert.Equal(first + "_(1)", PcFolder.Prepare(used, "Máy: A", "ph2")); // điện thoại khác: folder khác
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override void CopyTo(Stream destination, int bufferSize)
        {
            destination.Write("dở dang"u8);
            throw new IOException("đầy ổ");
        }
    }
}

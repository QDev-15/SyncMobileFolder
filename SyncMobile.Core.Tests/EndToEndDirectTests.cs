using SyncMobile.Core.FileSystems;
using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

/// <summary>Đồng bộ trọn vẹn trên hai InMemoryFileSystem — kiểm chứng kết quả HỘI TỤ, không mất dữ liệu.</summary>
public class EndToEndDirectTests
{
    private FolderSnapshot _base = new();
    private readonly InMemoryFileSystem _local = new();
    private readonly InMemoryFileSystem _remote = new();

    private SyncPlan Sync()
    {
        var r = SyncRunner.Run(_local, _remote, _base, "PC", "Phone");
        _base = r.NewBase;
        AssertConverged(_local, _remote);
        return r.Plan;
    }

    [Fact]
    public void New_file_on_local_appears_on_remote()
    {
        _local.Write("docs/a.txt", "xin chào");
        Sync();
        Assert.Equal("xin chào", _remote.ReadText("docs/a.txt"));
    }

    [Fact]
    public void Edit_propagates_both_directions_across_rounds()
    {
        _local.Write("a.txt", "v1");
        Sync();

        // sửa ở remote -> về local
        _remote.Write("a.txt", "v2");
        Sync();
        Assert.Equal("v2", _local.ReadText("a.txt"));

        // sửa ở local -> sang remote
        _local.Write("a.txt", "v3");
        Sync();
        Assert.Equal("v3", _remote.ReadText("a.txt"));
    }

    [Fact]
    public void Delete_on_one_side_removes_on_other()
    {
        _local.Write("keep.txt", "k");
        _local.Write("gone.txt", "g");
        Sync();
        Assert.True(_remote.Exists("gone.txt"));

        _local.Delete("gone.txt");
        Sync();
        Assert.False(_remote.Exists("gone.txt"));
        Assert.True(_remote.Exists("keep.txt"));
    }

    [Fact]
    public void Independent_adds_on_both_sides_merge()
    {
        _local.Write("from-pc.txt", "pc");
        _remote.Write("from-phone.txt", "phone");
        Sync();
        Assert.Equal("phone", _local.ReadText("from-phone.txt"));
        Assert.Equal("pc", _remote.ReadText("from-pc.txt"));
    }

    [Fact]
    public void Conflict_keeps_both_versions_without_data_loss()
    {
        _local.Write("note.txt", "chung");
        Sync(); // cả hai cùng "chung"

        _local.Write("note.txt", "sửa ở PC", modifiedUnixMs: 5000);     // mới hơn -> thắng
        _remote.Write("note.txt", "sửa ở điện thoại", modifiedUnixMs: 4000);

        var plan = Sync();

        Assert.Single(plan.Conflicts);
        // Bản thắng giữ tên gốc ở cả hai bên
        Assert.Equal("sửa ở PC", _local.ReadText("note.txt"));
        Assert.Equal("sửa ở PC", _remote.ReadText("note.txt"));

        // Bản thua vẫn còn (không mất) dưới tên (xung đột), ở cả hai bên
        var conflictPath = plan.Conflicts[0].ConflictPath;
        Assert.Equal("sửa ở điện thoại", _local.ReadText(conflictPath));
        Assert.Equal("sửa ở điện thoại", _remote.ReadText(conflictPath));
    }

    [Fact]
    public void Nested_folders_and_many_files_converge()
    {
        for (int i = 0; i < 20; i++) _local.Write($"a/b/c/f{i}.dat", $"local-{i}");
        for (int i = 0; i < 15; i++) _remote.Write($"x/y/g{i}.dat", $"remote-{i}");
        Sync();
        Assert.Equal(35, SyncMobile.Core.Diff.SnapshotScanner.Scan(_local).Count);
    }
}

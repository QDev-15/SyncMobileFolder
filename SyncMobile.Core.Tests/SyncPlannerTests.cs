using SyncMobile.Core.Models;
using SyncMobile.Core.Sync;
using Xunit;
using static SyncMobile.Core.Tests.TestHelpers;

namespace SyncMobile.Core.Tests;

public class SyncPlannerTests
{
    private readonly SyncPlanner _planner = new();

    private SyncPlan Plan(Core.Models.FolderSnapshot b, Core.Models.FolderSnapshot l, Core.Models.FolderSnapshot r)
        => _planner.Plan(b, l, r, "PC", "Phone");

    [Fact]
    public void Local_added_pushes_to_remote()
    {
        var plan = Plan(Empty(), Snap(("a", "H1", 1)), Empty());
        Assert.Single(plan.Ops);
        Assert.Equal(new SyncOp(SyncOpKind.CopyLocalToRemote, "a"), plan.Ops[0]);
    }

    [Fact]
    public void Remote_added_pulls_to_local()
    {
        var plan = Plan(Empty(), Empty(), Snap(("a", "H1", 1)));
        Assert.Equal(new SyncOp(SyncOpKind.CopyRemoteToLocal, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Local_modified_only_pushes()
    {
        var plan = Plan(Snap(("a", "H0", 1)), Snap(("a", "H1", 2)), Snap(("a", "H0", 1)));
        Assert.Equal(new SyncOp(SyncOpKind.CopyLocalToRemote, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Local_deleted_only_deletes_remote()
    {
        var plan = Plan(Snap(("a", "H0", 1)), Empty(), Snap(("a", "H0", 1)));
        Assert.Equal(new SyncOp(SyncOpKind.DeleteRemote, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Remote_deleted_only_deletes_local()
    {
        var plan = Plan(Snap(("a", "H0", 1)), Snap(("a", "H0", 1)), Empty());
        Assert.Equal(new SyncOp(SyncOpKind.DeleteLocal, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Both_added_same_content_is_noop()
        => Assert.True(Plan(Empty(), Snap(("a", "H1", 1)), Snap(("a", "H1", 2))).IsEmpty);

    [Fact]
    public void Both_deleted_is_noop()
        => Assert.True(Plan(Snap(("a", "H0", 1)), Empty(), Empty()).IsEmpty);

    [Fact]
    public void Delete_vs_modify_keeps_modified_content()
    {
        // local xoá, remote sửa -> giữ bản remote (phục hồi về local)
        var plan = Plan(Snap(("a", "H0", 1)), Empty(), Snap(("a", "H1", 5)));
        Assert.Equal(new SyncOp(SyncOpKind.CopyRemoteToLocal, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Modify_vs_delete_keeps_modified_content()
    {
        var plan = Plan(Snap(("a", "H0", 1)), Snap(("a", "H1", 5)), Empty());
        Assert.Equal(new SyncOp(SyncOpKind.CopyLocalToRemote, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Conflict_newer_local_wins_and_keeps_both()
    {
        // cả hai sửa khác nhau; local mtime mới hơn -> local thắng tên gốc, remote thành bản (xung đột)
        var plan = Plan(Snap(("a.txt", "H0", 1)), Snap(("a.txt", "HL", 200)), Snap(("a.txt", "HR", 100)));

        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal("PC", conflict.WinnerDevice);
        Assert.Equal("Phone", conflict.LoserDevice);

        Assert.Contains(plan.Ops, o => o.Kind == SyncOpKind.RenameRemote && o.Path == "a.txt" && o.NewPath == conflict.ConflictPath);
        Assert.Contains(plan.Ops, o => o == new SyncOp(SyncOpKind.CopyLocalToRemote, "a.txt"));
        Assert.Contains(plan.Ops, o => o == new SyncOp(SyncOpKind.CopyRemoteToLocal, conflict.ConflictPath));
        Assert.Contains("xung đột từ Phone", conflict.ConflictPath);
    }

    [Theory]
    [InlineData(DeviceKind.Pc, DeviceKind.Mobile)]
    [InlineData(DeviceKind.Mobile, DeviceKind.Pc)]
    [InlineData(DeviceKind.Unknown, DeviceKind.Mobile)]
    public void Conflict_phone_wins_even_when_pc_is_newer(DeviceKind localKind, DeviceKind remoteKind)
    {
        // Bản của máy KHÔNG phải điện thoại luôn mới hơn, nhưng điện thoại vẫn giữ tên gốc.
        bool localIsPhone = localKind == DeviceKind.Mobile;
        var plan = _planner.Plan(Snap(("a.txt", "H0", 1)),
            Snap(("a.txt", "HL", localIsPhone ? 100 : 900)), Snap(("a.txt", "HR", localIsPhone ? 900 : 100)),
            localIsPhone ? "Phone" : "PC", localIsPhone ? "PC" : "Phone", localKind, remoteKind);

        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal("Phone", conflict.WinnerDevice);
        Assert.Contains("xung đột từ PC", conflict.ConflictPath);
        Assert.Equal(3, plan.Ops.Count); // đổi tên + chép hai chiều: không bản nào bị bỏ
    }

    [Fact]
    public void A13_phone_delete_beats_pc_modify()
    {
        var plan = _planner.Plan(Snap(("a", "H0", 1)), Snap(("a", "H1", 5)), Empty(), "PC", "Phone", DeviceKind.Pc, DeviceKind.Mobile);
        Assert.Equal(new SyncOp(SyncOpKind.DeleteLocal, "a"), Assert.Single(plan.Ops));
    }

    [Fact]
    public void Conflict_tie_breaks_by_device_name_deterministically()
    {
        // mtime bằng nhau -> so tên thiết bị Ordinal: "Phone" > "PC" nên remote thắng.
        var plan = Plan(Snap(("a", "H0", 1)), Snap(("a", "HL", 50)), Snap(("a", "HR", 50)));
        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal("Phone", conflict.WinnerDevice);
        Assert.Equal("PC", conflict.LoserDevice);
    }
}
